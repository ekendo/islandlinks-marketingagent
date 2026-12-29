# Local delivery dependency review

## NuGet maintenance terms and redistribution

The following locked packages declare the same OSMFEULA.txt bytes
(SHA-256 5c805ac94dfdb4a3be55547f04a2f4b9f1bb87d7e9ee6d6fe54b0e72093900c3).

| Package | Version | Git source from package metadata |
| --- | --- | --- |
| JsonSchema.Net | 9.7.3 | [80d9275](https://github.com/json-everything/json-everything/tree/80d9275053255c705878c3a31468433ee3dd9a43) |
| Json.More.Net | 3.1.1 | [9eb2481](https://github.com/json-everything/json-everything/tree/9eb24816d575e2af45d28185eafa836d91667eb2) |
| JsonPointer.Net | 7.1.1 | [9eb2481](https://github.com/json-everything/json-everything/tree/9eb24816d575e2af45d28185eafa836d91667eb2) |

The root [MIT license](../licenses/json-everything-MIT.txt) is byte-identical
at both revisions. Its SHA-256 is
baebca0309090f4eca1b7a82c836cc91e48b2b92139c2280fb0ff69af922c2ae.
The distribution source and API image include this verified attribution.

The bundled notice applies a maintenance fee to upstream precompiled
access for revenue-generating use at annual gross revenue of at least
US$10,000. It states exemptions below that threshold and for separate
maintenance or support payments. The earlier delivery restored the upstream binaries.
Private or local execution alone does not establish an exemption. Your
Nerds' revenue and support arrangements were outside the verification
scope. The owner must confirm applicability before commercial use.

Sections 2–4 preserve MIT source and redistribution rights. Keep the
copyright and permission notice in distributions of the software or
substantial portions. An independently built NuGet artifact from the
verified source falls outside the upstream binary fee agreement. A
compatible replacement remains another option. No payment or legal
acceptance was made.

## Source-built assemblies in 1.0.0-rc.1

The preceding precompiled review describes the earlier delivery. This
candidate uses [verified source provenance](../licenses/json-everything-provenance.json)
and a locked build. The two child project directories at the schema revision
are compared byte for byte with the earlier pinned transitive revision.
The build targets .NET 10, includes only base schema resources, and outputs
three assemblies directly. The runtime project has no NuGet reference to
their precompiled packages. The API image includes the MIT permission
notice and assembly checksums. Previous-version builds in upgrade tests
retain their historical locks.

## Angular and container inventories

The npm production graph flagged fflate 0.8.2. Updating to the compatible
0.8.4 cleared the only runtime advisory. The lock then reported zero
production matches and 19 development dependency matches, including two
critical entries for Vite and its dependent Angular builder. The Vite
advisory applies to a network-exposed development server. This delivery
uses the builder on checked-in sources, serves static files with Nginx
and never runs Vite as a listener. CI preserves the full raw reports,
including package extraction and selector-parser findings. Review these
build-tool findings before public release. CI uses ephemeral runners and
locked inputs with read-only repository permissions.

Keep the generated npm and NuGet inventories with attributed license
texts for any later public redistribution. Review OS-layer obligations
and advisories before that release. Base images are pinned by digest.
Debian package resolution remains repository-dependent, so independent
rebuilds of the container images are not claimed to match byte for byte.
The CI checksums identify the exact delivered package.

The selected stb_image MIT notice is included in the candidate. It comes
from the generator input at the [exact StbImageSharp source revision](https://github.com/StbSharp/StbImageSharp/blob/125af70cb557033f2c46aec8e82eaaf72ac49817/generation/StbImageSharp.Generator/stb_image.h).
