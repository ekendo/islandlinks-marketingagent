"""Populate a PR #3 database, upgrade it, then restore and replay API checks."""
from copy import deepcopy
from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path
import sqlite3
import sys
import tempfile
from zipfile import ZipFile

from check_api import backup, png, request, run, upload

ROOT = Path(__file__).resolve().parents[2]
API = "/api/v1"
CAMPAIGNS = API + "/campaigns"
SALE_ID = "50000000-0000-4000-8000-000000000010"


def stop(server):
    server.terminate()
    server.wait(timeout=10)


with tempfile.TemporaryDirectory() as folder:
    database = str(Path(folder) / "upgrade.sqlite")
    server = run(database, sys.argv[3])
    try:
        payload, image_hash = backup(original=True)
        product = upload(payload, "catalog.zip")["ids"][0]
        sale = request(API + "/ledger", {
            "eventId": "50000000-0000-4000-8000-000000000001", "saleId": SALE_ID,
            "productId": product, "kind": "sale", "agreementAccepted": False,
            "sale": {"currency": "USD", "merchandiseMinor": 2500, "shippingRevenueMinor": 0,
                     "itemCostMinor": 800, "marketplaceFeesMinor": 300, "fulfillmentMinor": 400,
                     "adSpendMinor": 200, "providerFeesMinor": 50}
        })
    finally:
        stop(server)

    server = run(database)
    try:
        entries = request(API + f"/ledger/{SALE_ID}")
        assert len(entries) == 1
        fields = ("id", "eventId", "saleId", "productId", "netDeltaMinor", "commissionDeltaMinor")
        assert all(entries[0][field] == sale[field] for field in fields)
        assert request(API + f"/media/{image_hash}") == png()
        agreement = request(API + "/commercial-agreements", {
            "seller": "Synthetic seller", "version": "v1", "currency": "USD",
            "commissionBps": 1000, "accepted": True, "basis": "merchandise"
        })
        draft = json.loads((ROOT / "contracts/examples/campaign-draft.v1.json").read_text())
        draft.update(productId=product, mediaHashes=[image_hash], agreementId=agreement["id"])
        for invalid in ({"schemaVersion": 2}, {"approval": True}, {"budgetMinor": 9007199254740992}):
            request(CAMPAIGNS + "/import", {**draft, **invalid}, expect=400)
        duplicate = ('{"schemaVersion":1,' + json.dumps(draft)[1:]).encode()
        request(CAMPAIGNS + "/import", duplicate, expect=400)
        unknown = deepcopy(draft)
        unknown["assumptions"]["providerFeesMinor"] = None
        unknown_id = request(CAMPAIGNS, unknown)["id"]
        assert request(f"{CAMPAIGNS}/{unknown_id}/preview")["estimateStatus"] == "UNKNOWN"

        created = request(CAMPAIGNS + "/import", draft)
        path = f"{CAMPAIGNS}/{created['id']}"
        assert created["version"] == 1 and created["requiresReview"]
        request(path + "/export?revision=1", method="POST", expect=409)
        before = request(path)
        recommendation = request(path + "/recommendation")
        assert recommendation["schemaVersion"] == 1 and recommendation["code"] == "collect-observations"
        assert request(path) == before

        preview = request(path + "/preview")
        expected_digest = sha256(json.dumps(draft, ensure_ascii=False, sort_keys=True,
                                           separators=(",", ":")).encode()).hexdigest()
        assert preview["digest"] == expected_digest
        assert preview["creatives"][0]["direction"] == "rtl"
        assert preview["existingLedgerEventCount"] == 1
        assert preview["estimate"]["netProfitMinor"] == 500
        assert preview["estimate"]["overDeductionCap"]
        assert preview["breakEvenMerchandiseMinor"] == 1944

        approval = {"revision": 1, "digest": preview["digest"], "actor": "Pilot reviewer", "exceptionReason": None}
        request(path + "/approval", approval, expect=409)
        approval["exceptionReason"] = "Explicit synthetic 30 percent exception"
        request(path + "/approval", {**approval, "digest": "0" * 64}, expect=409)
        recorded = request(path + "/approval", approval)
        assert recorded["digest"] == expected_digest
        request(path + "/approval", approval, expect=409)
        exported = request(path + "/export?revision=1", method="POST")
        with ZipFile(BytesIO(exported)) as bundle:
            manifest = json.loads(bundle.read("manifest.json"))
            assert manifest["payloadSha256"] == expected_digest
            assert set(bundle.namelist()) == {
                "manifest.json", "campaign-draft.v1.json", "copy/ar.txt", "copy/en.txt",
                "tracking-reference.txt", f"media/00-{image_hash}.png"
            }
            assert {entry["path"] for entry in manifest["entries"]} == set(bundle.namelist()) - {"manifest.json"}
            for entry in manifest["entries"]:
                contents = bundle.read(entry["path"])
                assert entry["byteLength"] == len(contents)
                assert entry["sha256"] == sha256(contents).hexdigest()
            assert "كوب تجريبي" in bundle.read("copy/ar.txt").decode()
            assert bundle.read(f"media/00-{image_hash}.png") == png()

        # A PNG with valid framing, CRC and manifest hash can still fail decoding.
        undecodable, broken_hash = backup(image=png(compressed=b"invalid deflate stream"))
        broken_product = upload(undecodable, "catalog.zip",
                                source="20000000-0000-4000-8000-000000000007")["ids"][0]
        broken = request(CAMPAIGNS, {**draft, "productId": broken_product, "mediaHashes": [broken_hash]})
        broken_path = f"{CAMPAIGNS}/{broken['id']}"
        broken_preview = request(broken_path + "/preview")
        request(broken_path + "/approval", {**approval, "digest": broken_preview["digest"]})
        request(broken_path + "/export?revision=1", method="POST", expect=409)

        draft["creatives"][0]["headline"] = "كوب جديد"
        request(path + "/creatives?revision=1", draft["creatives"], method="PUT")
        assert request(path + "/creatives") == draft["creatives"]
        request(path + "?revision=1", draft, method="PUT", expect=409)
        request(path + "/export?revision=1", method="POST", expect=409)
        request(path + "/export?revision=2", method="POST", expect=409)
        request(path + "/approval", approval, expect=409)
        revision2 = request(path + "/preview")
        request(path + "/approval", {**approval, "revision": 2, "digest": revision2["digest"]})
    finally:
        stop(server)

    restored = str(Path(folder) / "restored.sqlite")
    with sqlite3.connect(database) as source, sqlite3.connect(restored) as destination:
        source.backup(destination)
        assert destination.execute("PRAGMA integrity_check").fetchone() == ("ok",)
        for table in ("Ledger", "ApprovalSnapshot", "SellerAgreement"):
            try:
                destination.execute(f"DELETE FROM {table}")
            except sqlite3.IntegrityError:
                pass
            else:
                raise AssertionError(f"{table} unexpectedly accepted deletion")
    server = run(restored)
    try:
        entries = request(API + f"/ledger/{SALE_ID}")
        assert len(entries) == 1
        fields = ("id", "eventId", "saleId", "productId", "netDeltaMinor", "commissionDeltaMinor")
        assert all(entries[0][field] == sale[field] for field in fields)
        assert request(path)["version"] == 2
        request(path + "/export?revision=2", method="POST")
    finally:
        stop(server)

print("PR #3 upgrade, immutable approval, Arabic export, manifest, recommendation and backup/restore passed.")
