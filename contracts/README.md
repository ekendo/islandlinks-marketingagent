# Versioned JSON contracts

Draft 2020-12 schemas define the Marketing Agent v1 import projection,
campaign approval envelope and settled sale envelope. Envelopes reject unknown
fields. Fail closed on additional major versions. Compatibility changes use
new schemas and migration tests.

SellReady is the inventory authority. The importer first validates the source
catalog.v1 JSON against the upstream schema, then asks the seller to select
items and creates an allowlisted projection. A seller-selected source instance
UUID namespaces source item IDs. The upstream export has an item updatedAt,
not a catalog instance identifier. UTC timestamps and a canonical digest of
the normalized projection distinguish stale or conflicting imports. Upstream
costs and notes are not copied automatically. Quantity, ledger and sales are
never imported as authoritative Marketing Agent state. Import does not publish
or authorize spending. Initial limits are 2 MiB and 100 selected products;
reject before committing and retain no raw backup.

The source schema was checked against the [SellReady v1 contract](https://github.com/ekendo/islandlinks-sellready/blob/9287a138acbc320c415a437fa9911d8a11a8a5ed/contracts/catalog.v1.schema.json).
Marketing Agent does not reinterpret the original format. Examples here use
synthetic data.

Use UTC RFC 3339 timestamps and ISO 4217 minor-unit amounts. Wire integers
stay within JavaScript safe numeric bounds. Application validation handles
cross-record references, currency equality, approval expiry, capacity and
accounting rules. Define a canonical JSON serialization for payload hashing
and verify it in both clients before deploying approval signing. SHA-256 is
an immutable payload binding, not proof of approval by itself.

The [campaign draft v1 schema](campaign-draft.v1.schema.json) accepts
portable campaign proposals from a user or assistant. A draft references
a local product and may reference an existing versioned commercial
agreement. It contains no approval or execution authority. See the
[synthetic example](examples/campaign-draft.v1.json).
