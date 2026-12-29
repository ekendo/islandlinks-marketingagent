"""Exercise the local API with synthetic fixtures following the pinned SellReady formats."""
import hashlib
import io
import json
import os
import sqlite3
import struct
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request
import zipfile
import zlib

ROOT = "http://127.0.0.1:5088"
ITEM = "10000000-0000-4000-8000-000000000001"
SOURCE = "20000000-0000-4000-8000-000000000001"
STAMP = "2026-01-01T12:00:00Z"
COPY = "كوب قهوة · 咖啡杯 · Tas kafe"

def request(path, data=None, method=None, content_type="application/json", expect=200):
    if data is not None and not isinstance(data, bytes):
        data = json.dumps(data).encode()
    req = urllib.request.Request(ROOT + path, data=data, method=method, headers={
        "Content-Type": content_type, "X-MarketingAgent-Local": "1"
    })
    try:
        result = urllib.request.urlopen(req, timeout=10)
    except urllib.error.HTTPError as error:
        result = error
    with result:
        contents = result.read()
        assert result.code == expect, (path, result.code, contents)
        if "json" in result.headers.get("Content-Type", ""):
            return json.loads(contents)
        return contents

def catalog():
    return {
        "schemaVersion": 1, "exportedAt": STAMP, "items": [
            {"id": ITEM, "sku": "SYN-01", "name": "Cup", "archived": False, "updatedAt": STAMP,
             "notes": "PRIVATE_TEST_TEXT", "acquisitionCostPerUnit": {"currency": "USD", "minorUnits": 800}}
        ], "media": [], "localizedContents": [
            {"id": "30000000-0000-4000-8000-000000000001", "itemId": ITEM, "locale": "ar",
             "title": COPY, "description": "Synthetic listing."}
        ], "listingDrafts": [], "inventoryLedger": []
    }

def png(pixel=0, compressed=None):
    def chunk(kind, payload):
        return struct.pack(">I", len(payload)) + kind + payload + struct.pack(">I", zlib.crc32(kind + payload))
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", 1, 1, 8, 2, 0, 0, 0)) +
            chunk(b"IDAT", zlib.compress(bytes((0, pixel, 0, 0))) if compressed is None else compressed) + chunk(b"IEND", b""))

class StreamingZip(io.BytesIO):
    def seek(self, *args):
        raise OSError("Streaming writer")

def archive(entries, symlink=False):
    output = StreamingZip()
    with zipfile.ZipFile(output, "w", compression=zipfile.ZIP_DEFLATED) as z:
        for name, payload in entries.items():
            info = zipfile.ZipInfo(name)
            info.create_system = 3
            info.external_attr = (0o120777 if symlink and name.endswith(".png") else 0o100644) << 16
            z.writestr(info, payload)
    return output.getvalue()

def backup(corrupt=False, traversal=False, symlink=False, original=False, image=None):
    image = png() if image is None else image
    digest = hashlib.sha256(image).hexdigest()
    source_image = png(1)
    original_digest = hashlib.sha256(source_image).hexdigest()
    name = "media/" + digest + ".png"
    doc = catalog()
    doc["media"] = [{"id": "40000000-0000-4000-8000-000000000001", "itemId": ITEM, "sha256": digest,
                     "mimeType": "image/png", "byteLength": len(image), "width": 1, "height": 1, "position": 0}]
    if original:
        doc["media"][0].update({"sourceSha256": original_digest, "privateOriginal": True})
    entries = {
        "catalog.v1.json": json.dumps(doc).encode(),
        "catalog.csv": ("catalog_version,item_id,sku,name,updated_at,archived,asking_currency,asking_price_minor\r\n"
                        f"1,{ITEM},SYN-01,Cup,{STAMP},false,,\r\n").encode(),
        name: image
    }
    if original:
        entries["originals/" + original_digest + ".bin"] = source_image
    if traversal:
        entries["../escape.png"] = entries.pop(name)
    manifest = {"format": "sellready.catalog.zip", "version": 1, "exportedAt": STAMP, "entries": [
        {"path": path, "role": "catalog" if path.endswith(".json") else "summary" if path.endswith(".csv") else
         "original" if path.startswith("originals/") else "media",
         "byteLength": len(payload), "sha256": hashlib.sha256(payload).hexdigest()}
        for path, payload in sorted(entries.items())
    ]}
    if corrupt:
        entries[name] = image[:-1] + b"!"
    entries["manifest.json"] = json.dumps(manifest).encode()
    return archive(entries, symlink), digest

def upload(payload, name, expect=200, source=SOURCE):
    boundary = "SyntheticBoundary"
    buf = io.BytesIO()
    for field, value in [("sourceInstance", source), ("selectedId", ITEM)]:
        buf.write(f'--{boundary}\r\nContent-Disposition: form-data; name="{field}"\r\n\r\n{value}\r\n'.encode())
    buf.write(f'--{boundary}\r\nContent-Disposition: form-data; name="catalog"; filename="{name}"\r\n\r\n'.encode())
    buf.write(payload)
    buf.write(f"\r\n--{boundary}--\r\n".encode())
    return request("/api/v1/catalog/import", buf.getvalue(), content_type=f"multipart/form-data; boundary={boundary}", expect=expect)

def run(database, assembly=None):
    log = open(database + ".log", "ab")
    server = subprocess.Popen([sys.argv[1], assembly or sys.argv[2]], env={**os.environ, "DatabasePath": database}, stdout=log, stderr=log)
    log.close()
    for _ in range(100):
        if server.poll() is not None:
            raise RuntimeError(open(database + ".log").read())
        try:
            request("/ready")
            return server
        except OSError:
            time.sleep(0.1)
    server.terminate()
    server.wait(timeout=10)
    raise RuntimeError("API did not become ready.")

if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as folder:
        database = os.path.join(folder, "test.sqlite")
        server = run(database)
        try:
            request("/health")
            payload = json.dumps(catalog()).encode()
            first = upload(payload, "catalog.json")
            assert first["added"] == 1 and upload(payload, "catalog.json")["ids"] == first["ids"]
            bad = catalog()
            bad["items"].append(bad["items"][0])
            upload(json.dumps(bad).encode(), "catalog.json", 400)
            upload(archive({"listing.md": b"# Cup", "cup.png": png()}), "share.zip", 415)
            for options in ({"corrupt": True}, {"traversal": True}, {"symlink": True}):
                upload(backup(**options)[0], "catalog.zip", 400)
            zipped, digest = backup(original=True)
            product = upload(zipped, "catalog.zip", source="20000000-0000-4000-8000-000000000002")["ids"][0]
            record = request(f"/api/v1/catalog/{product}")
            assert record["copy"][0]["title"] == COPY
            assert "PRIVATE_TEST_TEXT" not in json.dumps(record)
            assert request(f"/api/v1/media/{digest}") == png()
            assert request("/api/v1/media/" + hashlib.sha256(png(1)).hexdigest(), expect=404) == b""
            sale = {
                "eventId": "50000000-0000-4000-8000-000000000001", "saleId": "50000000-0000-4000-8000-000000000010",
                "productId": product, "kind": "sale", "agreementAccepted": True,
                "agreement": {"version":"synthetic", "currency":"USD", "commissionBps":1000, "allocationAuthorized": True},
                "sale": {"currency":"USD", "merchandiseMinor":2500, "shippingRevenueMinor":0, "itemCostMinor":800,
                         "marketplaceFeesMinor":300, "fulfillmentMinor":400, "adSpendMinor":200, "providerFeesMinor":50}
            }
            entry = request("/api/v1/ledger", sale)
            assert entry["netDeltaMinor"] == 500 and entry["commissionDeltaMinor"] == 250
            assert request("/api/v1/ledger", sale)["id"] == entry["id"]
            request("/api/v1/ledger", {**sale, "agreementAccepted": False}, expect=409)
            refund = {k: sale[k] for k in ("saleId", "productId")}
            refund.update(eventId="50000000-0000-4000-8000-000000000002", kind="refund", recovery={"merchandiseMinor": 500})
            reversal = request("/api/v1/ledger", refund)
            assert reversal["netDeltaMinor"] == -450 and reversal["commissionDeltaMinor"] == -50
            assert request("/api/v1/ledger", refund)["id"] == reversal["id"]
            expense = {k: sale[k] for k in ("saleId", "productId")}
            expense.update(eventId="50000000-0000-4000-8000-000000000003", kind="expense", expenseType="provider", expenseMinor=15)
            assert request("/api/v1/ledger", expense)["netDeltaMinor"] == -15
            cancel = {k: sale[k] for k in ("saleId", "productId")}
            cancel.update(eventId="50000000-0000-4000-8000-000000000004", kind="cancel", recovery={"itemCostRecoveredMinor": 800})
            assert request("/api/v1/ledger", cancel)["commissionDeltaMinor"] == -200
            unknown = {**sale, "eventId": "50000000-0000-4000-8000-000000000005",
                       "saleId": "50000000-0000-4000-8000-000000000011", "costBasisUnknown": True,
                       "sale": {**sale["sale"], "itemCostMinor": 0}}
            assert request("/api/v1/ledger", unknown)["netDeltaMinor"] is None
            software = request("/api/v1/catalog/software", {"name": "Synthetic tool", "downloadUrl": "https://example.com/tool"}, expect=201)
            assert software["kind"] == "software"
        finally:
            server.terminate()
            server.wait(timeout=10)
        with sqlite3.connect(database) as connection:
            try:
                connection.execute("DELETE FROM Ledger")
            except sqlite3.IntegrityError as error:
                assert "Immutable event" in str(error)
            else:
                raise AssertionError("Raw mutation of ledger unexpectedly succeeded")
        server = run(database)
        try:
            assert request(f"/api/v1/catalog/{product}")["copy"][0]["title"] == COPY
            entries = request(f"/api/v1/ledger/{sale['saleId']}")
            assert len(entries) == 4 and entries[0]["id"] == entry["id"]
            assert request(f"/api/v1/media/{digest}") == png()
        finally:
            server.terminate()
            server.wait(timeout=10)
    print("SellReady JSON, ZIP and listing-share checks, SQLite migrations, ledger, and restart checks passed.")
