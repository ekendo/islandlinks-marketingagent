# Local campaign approval and export

Start the API using the [README](../README.md). All URLs below use
`http://127.0.0.1:5088/api/v1`. The existing loopback and Host checks apply
to all routes. Send `X-MarketingAgent-Local: 1` on writes. The reviewer name
is a local attribution field. It is neither authenticated identity nor a
commercial signature. Do not expose this API outside the local workstation.

## Draft and review

The [v1 schema](../contracts/campaign-draft.v1.schema.json) and
[synthetic example](../contracts/examples/campaign-draft.v1.json) define
the portable Navigator contract. Use a local product UUID from the catalog
import response and an ordered list of eligible listing-media hashes from
that product. The UI locale and creative locales are independent. The
preview marks Arabic as RTL. Use `null` for unknown estimate inputs.

| Method | Path | Behavior |
| --- | --- | --- |
| POST | `/campaigns`, `/campaigns/import` | Validate the same v1 JSON and create a draft requiring review |
| GET | `/campaigns/{id}` | Read the current draft and revision |
| PUT | `/campaigns/{id}?revision=1` | Replace the draft if revision 1 is current |
| GET | `/campaigns/{id}/creatives` | Read the localized creatives |
| PUT | `/campaigns/{id}/creatives?revision=1` | Replace the creative array under the same revision guard |
| GET | `/campaigns/{id}/preview` | Read the current digest, creative preview, estimate, deduction headroom, and break-even |
| GET | `/campaigns/{id}/recommendation` | Read a deterministic suggestion with policy version, provenance and explanation |
| POST | `/commercial-agreements` | Record an explicitly accepted, immutable seller/version and merchandise commission rate |
| POST | `/campaigns/{id}/approval` | Record approval for the exact current revision and digest |
| POST | `/campaigns/{id}/export?revision=1` | Create a manual ZIP for the current approved revision |

Example after replacing the fixture's `productId` with the imported ID:

```sh
api=http://127.0.0.1:5088/api/v1
curl -fsS "$api/campaigns/import" -H 'X-MarketingAgent-Local: 1' \
  -H 'Content-Type: application/json' --data-binary @draft.json
curl -fsS "$api/campaigns/$id/preview"
curl -fsS "$api/campaigns/$id/recommendation"
curl -fsS "$api/campaigns/$id/approval" -H 'X-MarketingAgent-Local: 1' \
  -H 'Content-Type: application/json' \
  --data "{\"revision\":1,\"digest\":\"$digest\",\"actor\":\"Local reviewer\",\"exceptionReason\":null}"
curl -fsS -X POST "$api/campaigns/$id/export?revision=1" \
  -H 'X-MarketingAgent-Local: 1' -o campaign.zip
```

Set `id` and `digest` from the API responses. For an optional commission
agreement, post
`{"seller":"Synthetic seller","version":"v1","currency":"USD","commissionBps":1000,"accepted":true,"basis":"merchandise"}`
to `/commercial-agreements` and use its ID as `agreementId` in the draft.
The referenced terms are immutable and the preview displays the version,
currency, commission rate and basis before review. A different agreement
requires a draft revision and a new approval.

The preview assumes the full proposed budget is spent and holds modeled
costs fixed for break-even. Missing inputs yield an UNKNOWN estimate and
block approval. A modeled deduction above 25% requires the reviewer to
provide an explicit `exceptionReason`. The synthetic sample with a 10%
agreement gives 500 minor units of estimated profit, 30% deductions and
break-even at 1,944 minor units. Actual ledger entries remain separate.

Every successful edit advances the revision. Past approvals are retained,
and export requires an unexpired current approval whose saved snapshot
matches the current bytes and whose RFC 8785 digest verifies. Import
accepts draft fields only. An approval authorizes preparation of the manual
package only. The ZIP contains approved draft JSON, UTF-8 creative copy,
an inert tracking reference, eligible JPEG/PNG files in their approved order,
and a SHA-256 manifest of each payload. The API limits package media to
32 MiB, verifies each content hash and decodes images before release.

## Boundaries and database upgrade

Peer orchestrates the workflow through the Core catalog, campaign, ledger
read and media ports. SQLite/EF implements these ports inside the API.
Integrator reads a versioned performance projection and has no writer
dependency. Marketplace listing and advertising have separate future
contracts. The local manual adapter is the only registered channel output.
The port extraction covers this workflow. Older PR #3 endpoints still
use their existing persistence implementation.

For a live SQLite database, take a backup with SQLite's backup API before
applying migrations. Copy a database file directly only after stopping its
writer and closing it cleanly. Restore and verify locally on a separate path
before replacing operational data. The integration suite creates data using
the PR #3 API, upgrades it, checks ledger immutability, and opens a restored
SQLite backup with the current API. Historical approval rows remain stored
but require a new versioned review before export.

## Dependency notices

`JsonSchema.Net` 9.7.3, `Json.More.Net` 3.1.1 and `JsonPointer.Net`
7.1.1 each declare `OSMFEULA.txt` in the locked NuGet artifact. All three
notice files have SHA-256
`5c805ac94dfdb4a3be55547f04a2f4b9f1bb87d7e9ee6d6fe54b0e72093900c3`.
The notice identifies the upstream source as MIT and states a commercial
maintenance fee condition for access to the upstream precompiled binaries
when used in qualifying revenue-generating activities. Sections 2–4 say
that MIT rights govern, that redistribution with required notices remains
permitted under MIT, and that independently built binaries are outside
the fee agreement. Commercial applicability to Your Nerds has not been
determined. Before distributing binaries, capture the exact upstream MIT
copyright and permission text and review how the release build obtains
these binaries. A source-built or replacement package is an option if a
fee-free release build is required.

The new `StbImageSharp` 2.30.16 package declares `Unlicense OR MIT` and
identifies upstream revision `125af70cb557033f2c46aec8e82eaaf72ac49817`
in its NuGet metadata. Include its selected license, copyrights and
upstream stb attribution in any release notices. The API audit produces
the locked component inventory and SBOM. This PR does not approve a
public binary redistribution or commercial terms.
