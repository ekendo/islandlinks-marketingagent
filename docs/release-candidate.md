# Marketing Agent 1.0.0-rc.3

Private candidate for review. The Angular 20 and PrimeNG 20 client displays
currency by ISO precision (including JPY and KWD), while the API and exports
continue to use integer minor units. Enter ungrouped major-unit amounts. On new
forms a currency change clears entered amounts. Existing campaign currency stays
fixed in the editor. Basis-point inputs remain basis points.

A sale now records a marketplace source code, external order reference and
transaction date. The source and reference are trimmed and matched without
case differences. The unique index covers identified sales across products.
Refunds and cancellations link to the stable sale ID. Old sales remain readable
and retryable. When an old sale lacks an identity its picker shows a short
internal ID and ledger recording date. Legacy API calls without identity remain
supported and are unattributed.

## Upgrade and recovery

See the [catalog and currency guide](catalog-currency.md) for manual physical
and digital entry, SellReady import and compatibility scales.

The migration adds nullable identity columns and a unique index to Ledger.
Existing entries and immutable ledger triggers are preserved. Follow the
[delivery guide](local-delivery.md) to back up the existing volume before
upgrading. For rollback, stop the candidate, back up any candidate writes
separately, restore the pre-upgrade copy, then start the prior images. Reconcile
any subsequent sales manually. Never remove the volume.

## Security, licenses and publication
See the [RC3 security review](rc3-security.md) for advisory changes,
source mapping and the separate distribution gates.

Use the raw npm, NuGet, Trivy and SPDX output from the candidate CI job. Findings
remain visible even if they only affect build stages. Trivy uses a current
advisory database, so results may change without a source change. The image audit
includes both delivered runtimes and both pinned toolchain bases. Component
detection and declared licenses do not establish redistribution clearance.

The [dependency review](delivery-dependency-review.md) identifies the exact
JsonSchema.Net, Json.More.Net and JsonPointer.Net terms. The current API
build compiles those assemblies from verified MIT source with a .NET 10
target and locks for its build tools. It no longer restores the three
upstream precompiled packages. Historical upgrade checks still build the
previous revisions for comparison. No commercial terms were accepted.
Complete the container notices and any applicable OS source obligations
before public binary distribution.

The clean-build check uses an extracted source archive and a second build
without layer cache. It compares image IDs and uncompressed layer digests.
The images pin base manifests, with package repository resolution and image
creation metadata remaining possible sources of nondeterminism. Preserve
the actual comparison report with the candidate.

After explicit owner approval, import the audited source archive into a new
Apache-2.0 repository as a fresh initial commit. Review the exact archive and
scan the public checkout again before making it public. A proposed publication
workflow would run only on manual dispatch for a reviewed version tag, use a
protected release environment with owner approval and grant contents/packages
write only to its publishing job. It would verify signed-off checksums and
SBOMs, push reviewed image digests to GHCR under immutable version tags, and
attach the source, checksums, notes and notices to the matching GitHub Release.
No publishing workflow is enabled.

## Offline laptop acceptance
See the [container review](container-redistribution.md) for notices and public distribution gates.

1. Verify the candidate SHA256SUMS and load both Linux x86-64 images.
2. Disconnect external networking, keep loopback up, and start with
   docker compose up -d --wait --no-build --pull never.
3. Import a synthetic SellReady ZIP, choose an item and inspect its listing
   media, then approve and export a campaign with localized copy.
4. Record two sales of that item with distinct references. Refund the second
   by selecting the reference, transaction date, currency and total. Compare
   both ledgers. Test USD, JPY, KWD and Arabic display.
5. Restart Compose and compare records. Use the backup and restore commands
   from Settings against a separate test volume and verify the reopened
   catalog, approval, sale identities and ledger.
