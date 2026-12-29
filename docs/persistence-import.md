# Local persistence and SellReady import

The API is a single-user loopback pilot. It rejects non-loopback requests
and unexpected Host values. All writes require `X-MarketingAgent-Local: 1`.
No CORS or external credentials are configured. Do not expose this API over
a tunnel, reverse proxy or public bind. Authentication and tenant isolation
are separate requirements for any shared deployment.

## Catalog

```sh
curl -fsS http://127.0.0.1:5088/ready
curl -fsS -H 'X-MarketingAgent-Local: 1' \
  -F catalog=@catalog.v1.json \
  -F sourceInstance=20000000-0000-4000-8000-000000000001 \
  -F selectedId=10000000-0000-4000-8000-000000000001 \
  http://127.0.0.1:5088/api/v1/catalog/import
```

Substitute the UUIDs from your chosen catalog and repeat `selectedId` for
more items. For later imports use the same source-instance UUID to preserve
identity. A repeated identical projection returns the same product ID.
Changed projections return conflict and leave existing data intact. The ZIP
receiver accepts the manifest-backed backup format from SellReady 1.0.0.
It validates the pinned JSON Schema, manifest, catalog CSV and entry checksums,
and keeps a limited projection of the chosen product, selected item copy and
verified listing media. SellReady still owns inventory. The import confirms
the seller's selection of copy and media. It grants no campaign approval.
Shareable Markdown/photo archives return a version-specific explanation.

Media is stored as content-addressed SQLite BLOBs in the database volume.
No server-side path is derived from an uploaded filename. The import permits
bounded baseline JPEG and metadata-limited PNG listing files, verifies image
headers and PNG chunk CRCs, and rejects JPEG application metadata outside
its allowlist. These checks are structural. They do not fully decode every
compressed image stream. Fuzzing and richer decoder-level image validation
are follow-up items. Raw backups and originals are not stored in the
database. ASP.NET may buffer an uploaded form temporarily before validation.
ZIP64, comments, nested archives and WebP are out of scope.

`GET /api/v1/catalog` lists active products. `GET /api/v1/catalog/{id}` reads
one product. `GET /api/v1/media/{sha256}` returns a verified listing copy.
Use `POST /api/v1/catalog/software` with a name, an HTTPS download URL and
optional currency and cost basis. Software updates and archives use PUT and
DELETE on `/api/v1/catalog/software/{id}`. Imported products are read-only
projections until explicit conflict-resolution workflow is designed.

## Ledger

`POST /api/v1/ledger` accepts a command with unique `eventId`, stable
`saleId`, `productId` and `kind`. Look up the stream with
`GET /api/v1/ledger/{saleId}`. The integration test contains complete
synthetic JSON examples.

- A sale supplies actual minor-unit amounts and a currency. An optional
  versioned commercial agreement requires explicit local operator
  attestation with `agreementAccepted`. This pilot doesn't implement
  seller identity or the agreement signature workflow. Recorded commission
  and allocations are simulated, with no payout or payment integration.
- An expense adds a positive actual amount in the sale currency. Types are
  marketplace, fulfillment, advertising and provider.
- A refund supplies incremental credited amounts and a cancellation reverses
  remaining revenue. Item cost, fees and other expenses are recovered only
  when recorded explicitly. The event records the differences in calculated
  net profit, commission and allocations from the preceding snapshot.
- A missing cost basis sets `costBasisUnknown` with the provisional input
  cost set to zero. Settlement and its deltas remain null. The provisional
  amount does not stand in for an actual financial result. A later cost
  basis correction workflow is deferred.

SQLite migrations apply at startup. Transactions, unique event IDs and
request hashes make identical retries repeatable. Different payloads using
the same ID fail with 409. SQLite triggers and the EF write guard reject
ledger and approval snapshot changes or deletions. Preserve the DB file to
retain the media and ledger across restarts. The portable model uses EF
mappings and no database calls from the domain finance core. PostgreSQL
needs its own migrations, concurrency tests and immutability triggers.

Campaign, approval snapshot and nullable metric tables are scaffolded.
Campaign operations, approval/export enforcement and UI remain deferred.

## Verify locally

```sh
dotnet restore src/MarketingAgent.Api --locked-mode
dotnet build src/MarketingAgent.Api --no-restore
python3 tests/integration/check_api.py "$(command -v dotnet)" \
  src/MarketingAgent.Api/bin/Debug/net10.0/MarketingAgent.Api.dll
```

Use an idle port 5088. This suite creates a temporary database and restarts
the process. Its synthetic fixtures model the actual v1 JSON, manifest ZIP,
and separate listing-share ZIP. It tests malformed and duplicate imports,
bad checksums, traversal, symlinks, restored Arabic copy and media, replayed
ledger events, refunds, cancellations, unknown basis and SQLite immutability.

For the physical Pixel test, create an item with synthetic localized copy and
one photo in SellReady 1.0.0. Export data-only JSON, the catalog backup ZIP,
and the separate shareable listing ZIP. Over a local file transfer, confirm
JSON imports copy without photos, the backup adds the photo when imported as
a separate test source, and the listing ZIP is rejected with the explanatory
message. Compare digests, check that intentionally included originals are
absent, then run the sale and refund flow and restart the API. No device test
was performed in this PR.
