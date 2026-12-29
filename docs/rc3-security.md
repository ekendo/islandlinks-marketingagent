# RC3 security and redistribution review

RC3 keeps the RC2 feature set. The Vite 7.3.8 override addresses
[GHSA-p4f5-76q4-ffq7](https://github.com/advisories/GHSA-p4f5-76q4-ffq7).
The two critical npm entries represented the Vite advisory and its
propagation through the Angular builder. The override keeps Angular and
Vite on their existing major versions. The tar 8.2.3 override is scoped
to the build dependency graph. It passed a clean locked install and web
build. Review both overrides when upstream Angular moves its pins.

The initial post-patch npm audit reported no critical matches and 17
remaining matches. The high entries were in the build-time HTML/CSS
parser dependency chain. npm recommends an Angular major upgrade for
that chain. The current Glob major has no fixed release in the tested
range. Build-tool findings remain in the evidence, separate from web
production packages and runtime OS findings. The installed app serves
static web assets and the local API. CI does not run the Vite server or
extract seller archives through node-tar. The updated Node 24 build base
and Ubuntu runtime package upgrade are rescanned on the candidate.

The package source maps tie each installed runtime package to an exact
source version. The Ubuntu map records matching signed repository index
metadata and SHA-256 filenames where available, with exact-version
Launchpad references for follow-up. The Alpine map records pinned aports
recipes where available. Those records are leads for collecting source,
including patches and packaging instructions. They do not constitute a
corresponding-source delivery or a verified offer. An unresolved row
requires additional evidence. Runtime notices remain bundled. The managed
notice report uses the shipped API dependency manifest and lists any exact
NuGet package without a notice at the root of its restored package.
For those components the package includes [pinned upstream texts and checksums](../licenses/managed-notice-provenance.json).
This coverage refers to managed components. Exact distro correspondence and
licenses still require verification before public container distribution.

Before container distribution, close missing source and notice items
against the delivered binaries, choose a compliant source delivery
method for applicable licenses and verify the exact downloads, including
distro packaging and patches. Public source publication is a separate
review of the curated source archive, upstream attribution and any
build-tool findings. The archive contains source and build definitions.
The container archive remains a separate private artifact payload.

The exporter uses BuildKit 0.35.2, which is the upstream patched release
for [GHSA-vwjg-v86h-w7hx](https://github.com/advisories/GHSA-vwjg-v86h-w7hx)
and [GHSA-43mw-2ggh-m759](https://github.com/advisories/GHSA-43mw-2ggh-m759).
The exporter image is scanned under the build-tool scope.

Two clean builds use separate pinned BuildKit instances with a common
source commit timestamp and layer timestamp rewriting. The evidence
compares image IDs, uncompressed layer digests, image timestamps and
the source-built JSON library hashes.
Root filesystem manifests also distinguish changed file bytes and links
from metadata changes, excluding Docker's generated container-local files. The apt and apk indexes remain
live inputs, so matching rebuilds in one CI run do not establish
reproducibility across later package repository updates.
