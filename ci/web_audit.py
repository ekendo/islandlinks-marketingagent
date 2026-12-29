"""Summarize the locked npm inventory, preserving advisory and license evidence."""
import json
from pathlib import Path
import sys

out = Path(sys.argv[1])
packages = json.loads((out / "web-package-metadata.json").read_text())
licenses = sorted({(p.get("name", ""), p.get("version", ""), str(p.get("license") or "UNRESOLVED"))
                   for p in packages if p.get("location")})
(out / "web-licenses.tsv").write_text("package\tversion\tdeclaredLicense\n" + "".join(
    "\t".join(row) + "\n" for row in licenses
))
for scope in ("all", "production"):
    data = json.loads((out / f"npm-audit-{scope}.json").read_text())
    if "error" in data or "metadata" not in data:
        raise SystemExit(f"npm audit feed unavailable for {scope}")
    print(f"npm audit {scope}: {data['metadata']['vulnerabilities']}")
print(f"License declarations inventoried: {len(licenses)}")
