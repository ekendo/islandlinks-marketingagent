# Security, licensing, testing and release

Use tenant-scoped authorization, separate seller/approver/managed operator
roles, deny-by-default API routes, explicit capability checks, replay protection
and append-only approval and money audit events. Keep secrets in an approved
vault when integrations arrive. CI has read-only GitHub permissions and uses
synthetic data. Never commit seller records, private prompts, agreements or
credentials. Scrub identifiers from diagnostic logs and minimize stored inputs.
Require an owner review of retention, access, export and deletion before launch.

Treat imported records and media as untrusted. Bound uploaded bytes and record
counts before decoding. Reject duplicate JSON keys, unsupported schema versions,
invalid IDs, stale revisions and unsafe text. Block archive extraction in the
JSON-only MVP. Later ZIP support must enforce normalized paths, size and entry
limits, MIME validation, decompression bounds and staged atomic writes. Do not
fetch external media during import. No proprietary tracking SDK or remote pixels.

Apache-2.0 source and NOTICE are in this foundation. M1 must pin coordinated
Angular, Node, .NET SDK, SQLite and Docker Compose versions. Commit npm and
NuGet locks, verify package provenance and container base-image digests, and
generate SPDX or CycloneDX SBOMs and redistribution notices. Require license,
secret and vulnerability reviews, pinned Actions and least-privilege CI.

M0 CI validates schemas, synthetic fixtures and internal documentation links.
M1 adds unit tests for approvals, money and reversals, integration tests for
SQLite transactions and idempotency, contract compatibility checks, a11y and
RTL checks, and end-to-end synthetic pilot tests. Build twice in clean
environments, compare artifact hashes and record differences. Local Compose
must listen on loopback until a separate exposure review. No deployment or
external merchant connections in M0.

Open decisions include auth provider and role delegation, exact stable
toolchain versions, tax/commission jurisdiction, retention policy, provider
capabilities and access, and attribution evidence thresholds. Resolve them
before the relevant milestone promotes a capability.

Vendor integration release gates include capability discovery, platform
permission and currency checks, independent emergency pause and resume tests,
audit-backed reconciliation, and explicit service-fee disclosure. Validate
large, stale and UNKNOWN metrics and duplicate requests in deterministic mocks.
Do not provision production tokens, buy a plan or call external channels in M0.
