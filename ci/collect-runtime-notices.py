"""Collect available notices for exact managed packages in the API image."""
from hashlib import sha256
import json
import os
from pathlib import Path
import shutil
import sys

evidence = Path(sys.argv[1])
deps = json.loads((evidence / "api-runtime.deps.json").read_text())
target = deps["targets"][deps["runtimeTarget"]["name"]]
packages = Path(os.environ.get("NUGET_PACKAGES", Path.home() / ".nuget" / "packages"))
notices = evidence / "api-nuget-notices"
notices.mkdir(exist_ok=True)
pinned = json.loads(Path("licenses/managed-notice-provenance.json").read_text())
rows = []
for key, details in sorted(target.items()):
    if deps["libraries"][key]["type"] != "package" or not (details.get("runtime") or details.get("runtimeTargets")):
        continue
    name, version = key.split("/", 1)
    directory = packages / name.lower() / version.lower()
    matches = []
    if directory.exists():
        for file in directory.iterdir():
            if file.is_file() and file.name.lower().startswith(("license", "notice", "thirdparty", "third-party", "copying")):
                output = notices / f"{name}-{version}"
                output.mkdir(exist_ok=True)
                shutil.copyfile(file, output / file.name)
                matches.append(file.name)
    source_notices = pinned.get(key, [])
    for notice in source_notices:
        path = Path(notice["file"])
        if sha256(path.read_bytes()).hexdigest() != notice["sha256"]:
            raise SystemExit(f"Verified notice digest mismatch: {path}")
    rows.append({"package": name, "version": version, "noticeFiles": sorted(matches),
                 "pinnedSourceNotices": source_notices})
(notices / "coverage.json").write_text(json.dumps(rows, indent=2) + "\n")
missing = [row["package"] for row in rows if not row["noticeFiles"]]
print(f"Managed API notices present in {len(rows) - len(missing)} of {len(rows)} runtime nupkgs")
print("No root notice in restored nupkg: " + ", ".join(missing))
uncovered = [row["package"] for row in rows if not row["noticeFiles"] and not row["pinnedSourceNotices"]]
print("No bundled package or pinned source notice: " + (", ".join(uncovered) or "none"))
