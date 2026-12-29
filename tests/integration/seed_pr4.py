"""Populate the exact PR #4 API with synthetic data for the Compose upgrade test."""
import json
from pathlib import Path
import sys

from check_api import backup, request, run, upload

ROOT = Path(__file__).resolve().parents[2]
api = "/api/v1"
server = run(sys.argv[3])
try:
    payload, digest = backup(original=True)
    product = upload(payload, "catalog.zip")["ids"][0]
    draft = json.loads((ROOT / "contracts/examples/campaign-draft.v1.json").read_text())
    draft.update(productId=product, mediaHashes=[digest])
    campaign = request(api + "/campaigns/import", draft)
    path = f"{api}/campaigns/{campaign['id']}"
    preview = request(path + "/preview")
    request(path + "/approval", {"revision": 1, "digest": preview["digest"], "actor": "Synthetic reviewer",
                                 "exceptionReason": None})
    request(api + "/ledger", {
        "eventId": "50000000-0000-4000-8000-000000000001", "saleId": "50000000-0000-4000-8000-000000000010",
        "productId": product, "kind": "sale",
        "sale": {"currency": "USD", "merchandiseMinor": 2500, "shippingRevenueMinor": 0,
                 "itemCostMinor": 800, "marketplaceFeesMinor": 300, "fulfillmentMinor": 400,
                 "adSpendMinor": 200, "providerFeesMinor": 50}
    })
finally:
    server.terminate()
    server.wait(timeout=10)
