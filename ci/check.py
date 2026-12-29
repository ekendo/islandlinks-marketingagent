"""Check M0 contracts and internal documentation references."""
import copy
import hashlib
import json
import re
from datetime import datetime
from pathlib import Path

from jsonschema import Draft202012Validator, FormatChecker

ROOT = Path(__file__).resolve().parents[1]
CONTRACTS = ROOT / "contracts"
formats = FormatChecker()


@formats.checks("date-time", raises=(ValueError, TypeError))
def utc_timestamp(value):
    return value.endswith("Z") and datetime.fromisoformat(value).utcoffset().total_seconds() == 0


def unique_keys(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"Duplicate JSON key: {key}")
        result[key] = value
    return result


def read(path):
    return json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=unique_keys)


def canonical_digest(payload):
    # This synthetic fixture contains only ASCII keys and integer numeric fields.
    canonical = json.dumps(payload, sort_keys=True, separators=(",", ":"), ensure_ascii=False)
    return hashlib.sha256(canonical.encode("utf-8")).hexdigest()


valid = {}
for name in ("sellready-projection.v1", "campaign-approval.v1", "settled-sale.v1", "campaign-draft.v1"):
    schema = read(CONTRACTS / f"{name}.schema.json")
    Draft202012Validator.check_schema(schema)
    validator = Draft202012Validator(schema, format_checker=formats)
    data = read(CONTRACTS / "examples" / f"{name}.json")
    validator.validate(data)
    assert not validator.is_valid({**data, "schemaVersion": 2})
    assert not validator.is_valid({**data, "unexpected": True})
    valid[name] = (data, validator)
    print(f"{name}: valid fixture and invalid version/field checks passed")

projection, validator = valid["sellready-projection.v1"]
assert not validator.is_valid({**projection, "exportedAt": "2026-02-30T12:00:00Z"})
assert not validator.is_valid({**projection, "items": []})

campaign, validator = valid["campaign-approval.v1"]
# A synthetic persisted projection maps the upstream identity to a local ID.
local_projections = {
    (projection["sourceInstanceId"], projection["items"][0]["sourceItemId"]):
        "00000000-0000-4000-8000-000000000008"
}
source_key = (projection["sourceInstanceId"], projection["items"][0]["sourceItemId"])
assert campaign["payload"]["productProjectionId"] == local_projections[source_key]
assert campaign["payload"]["productProjectionId"] != source_key[1]
assert canonical_digest(campaign["payload"]) == campaign["approval"]["payloadSha256"]
tampered = copy.deepcopy(campaign)
tampered["payload"]["title"] = "Changed after approval"
assert canonical_digest(tampered["payload"]) != tampered["approval"]["payloadSha256"]
tampered["approval"]["scope"] = "spend"
assert not validator.is_valid(tampered)

sale, validator = valid["settled-sale.v1"]
assert sale["campaignId"] == campaign["payload"]["campaignId"]
assert sale["channel"] == campaign["payload"]["channel"]
assert not validator.is_valid({**sale, "status": "pending"})
settlement, commission = sale["settlement"], sale["commission"]
assert settlement["currency"] == campaign["payload"]["budget"]["currency"]
assert commission["eligibleMinor"] == settlement["merchandiseMinor"] - settlement["refundMinor"]
earned = (commission["eligibleMinor"] * commission["rateBps"] + 5000) // 10000
assert earned == commission["earnedMinor"] == 250
profit = settlement["merchandiseMinor"] + settlement["buyerShippingMinor"] - sum(
    settlement[key] for key in ("refundMinor", "itemCostMinor", "feesMinor", "fulfillmentMinor", "campaignCostMinor", "thirdPartyServiceFeesMinor")
) - earned
assert profit == 550
with_service_fee = copy.deepcopy(sale)
with_service_fee["settlement"]["thirdPartyServiceFeesMinor"] = 50
validator.validate(with_service_fee)
assert profit - with_service_fee["settlement"]["thirdPartyServiceFeesMinor"] == 500
missing_fee = copy.deepcopy(sale)
del missing_fee["settlement"]["thirdPartyServiceFeesMinor"]
assert not validator.is_valid(missing_fee)
print("Synthetic pilot: approved payload, completed sale, 250 commission and 550 net profit in USD minor units")

integrator = ROOT / "src/MarketingAgent.Api/Integrator"
for implementation in integrator.glob("*.cs"):
    source = implementation.read_text()
    assert re.findall(r"^using ([^;]+);", source, re.MULTILINE) == ["MarketingAgent.Core"]
    assert re.search(r"class LocalRecommendation\(IPerformanceDataPort \w+\)", source)
    for forbidden in ("DbContext", "IServiceProvider", "ICampaignPort", "ILedgerReadPort", "MarketingAgent.Api.Infrastructure"):
        assert forbidden not in source, f"{implementation.name} depends on {forbidden}"
print("Integrator boundary check passed")

for document in sorted(ROOT.rglob("*.md")):
    if any(part.startswith(".") for part in document.relative_to(ROOT).parts):
        continue
    for target in re.findall(r"\]\(([^)]+)\)", document.read_text(encoding="utf-8")):
        if "://" in target or target.startswith("#"):
            continue
        assert (document.parent / target.split("#", 1)[0]).exists(), f"{document.name}: missing {target}"
print("Internal documentation links passed")
