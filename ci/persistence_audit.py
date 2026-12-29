"""Produce an initial API dependency and license inventory and check tracked files."""
import base64
import json
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from datetime import datetime, timezone
from hashlib import sha256
from pathlib import Path

out = Path(sys.argv[1])
out.mkdir(parents=True, exist_ok=True)
lock = json.loads(Path("src/MarketingAgent.Api/packages.lock.json").read_text())
package_root = Path(os.getenv("NUGET_PACKAGES", Path.home() / ".nuget" / "packages"))
packages = []
for library, package in sorted(lock["dependencies"]["net10.0"].items()):
    if package["type"].lower() == "project":
        continue
    version = package["resolved"]
    name = library.lower()
    nuspec = package_root / name / version / f"{name}.nuspec"
    metadata = ET.parse(nuspec).find(".//{*}metadata")
    license_node = metadata.find("{*}license")
    declaration = metadata.findtext("{*}licenseUrl") if license_node is None else license_node.text
    digest = base64.b64decode(package["contentHash"]).hex()
    component = {
        "type": "library", "name": library, "version": version,
        "purl": f"pkg:nuget/{library}@{version}",
        "hashes": [{"alg": "SHA-512", "content": digest}],
        "properties": [{"name": "nuget:declared-license", "value": declaration or "UNRESOLVED"}],
    }
    packages.append(component)

(out / "api-sbom.cdx.json").write_text(json.dumps({
    "bomFormat": "CycloneDX", "specVersion": "1.5", "version": 1, "components": packages
}, indent=2) + "\n")
(out / "license-inventory.tsv").write_text("package\tversion\tdeclaredLicense\n" + "".join(
    f"{item['name']}\t{item['version']}\t{item['properties'][0]['value']}\n" for item in packages
))
files = subprocess.check_output(["git", "ls-files", "-z"]).decode().strip("\0").split("\0")
pattern = re.compile(rb"-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----|\bgh[pousr]_[A-Za-z0-9]{25,}|\bAKIA[A-Z0-9]{16}\b")
violations = [file for file in files if pattern.search(Path(file).read_bytes())]
if violations:
    raise SystemExit("Potential credentials in tracked paths: " + ", ".join(violations))
print(f"Secret-pattern scan passed for {len(files)} paths. Inventory includes {len(packages)} NuGet components.")

# Keep SPDX separate from the richer CycloneDX lockfile evidence.

lock_hash = sha256(Path("src/MarketingAgent.Api/packages.lock.json").read_bytes()).hexdigest()
spdx_packages = []
for index, component in enumerate(packages):
    declaration = component["properties"][0]["value"]
    spdx_packages.append({
        "SPDXID": f"SPDXRef-NuGet-{index}",
        "name": component["name"],
        "versionInfo": component["version"],
        "downloadLocation": "NOASSERTION",
        "filesAnalyzed": False,
        "licenseConcluded": "NOASSERTION",
        "licenseDeclared": declaration if re.fullmatch(r"[A-Za-z0-9-]+(?: (?:AND|OR) [A-Za-z0-9-]+)*", declaration) else "NOASSERTION",
        "copyrightText": "NOASSERTION",
        "checksums": [{"algorithm": "SHA512", "checksumValue": component["hashes"][0]["content"]}],
        "externalRefs": [{"referenceCategory": "PACKAGE-MANAGER", "referenceType": "purl",
                          "referenceLocator": component["purl"]}],
    })
provenance = json.loads(Path("licenses/json-everything-provenance.json").read_text())
for component in provenance["components"]:
    if component["name"] in lock["dependencies"]["net10.0"]:
        raise SystemExit(f"Upstream precompiled package returned: {component['name']}")
    spdx_packages.append({
        "SPDXID": f"SPDXRef-Source-{len(spdx_packages)}",
        "name": component["name"],
        "versionInfo": component["version"],
        "downloadLocation": f"{provenance['repository']}/archive/{component['sourceCommit']}.tar.gz",
        "filesAnalyzed": False,
        "licenseConcluded": "MIT",
        "licenseDeclared": "MIT",
        "copyrightText": "Copyright (c) .NET Foundation and Contributors",
        "comment": "Checksum identifies the verified upstream source archive.",
        "checksums": [{"algorithm": "SHA256", "checksumValue": component["sourceArchiveSha256"]}],
    })
(out / "json-source-provenance.json").write_text(json.dumps(provenance, indent=2) + "\n")
(out / "api.spdx.json").write_text(json.dumps({
    "spdxVersion": "SPDX-2.3",
    "dataLicense": "CC0-1.0",
    "SPDXID": "SPDXRef-DOCUMENT",
    "name": "Marketing Agent locked API NuGet packages",
    "documentNamespace": "https://spdx.org/spdxdocs/marketing-agent-api-" + lock_hash,
    "creationInfo": {"created": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
                     "creators": ["Tool: MarketingAgent-ci-persistence-audit"]},
    "packages": spdx_packages,
    "relationships": [{"spdxElementId": "SPDXRef-DOCUMENT", "relationshipType": "DESCRIBES",
                       "relatedSpdxElement": item["SPDXID"]} for item in spdx_packages],
}, indent=2) + "\n")
