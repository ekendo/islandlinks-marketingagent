"""Report whether image differences originate in layers or image metadata."""
import json
import sys
from pathlib import Path

before = json.loads(Path(sys.argv[1]).read_text())
after = json.loads(Path(sys.argv[2]).read_text())
for previous, current in zip(before, after, strict=True):
    old_layers = previous["RootFS"]["Layers"]
    new_layers = current["RootFS"]["Layers"]
    changed = [index + 1 for index, (a, b) in enumerate(zip(old_layers, new_layers)) if a != b]
    changed.extend(range(min(len(old_layers), len(new_layers)) + 1, max(len(old_layers), len(new_layers)) + 1))
    tag = previous["RepoTags"][0]
    if previous["Id"] == current["Id"]:
        print(f"{tag}: image IDs and layers match")
    elif not changed:
        print(f"{tag}: image IDs differ with identical filesystem layers")
    else:
        print(f"{tag}: image IDs differ, filesystem layers changed at {changed}")
    print(f"  configuration creation times: {previous.get('Created')} / {current.get('Created')}")

if len(sys.argv) > 3:
    evidence = Path(sys.argv[3])
    for name in ("api", "web"):
        first = json.loads((evidence / f"{name}-files-first.json").read_text())
        second = json.loads((evidence / f"{name}-files-second.json").read_text())
        added = sorted(second.keys() - first.keys())
        removed = sorted(first.keys() - second.keys())
        payload = []
        metadata = []
        for path in sorted(first.keys() & second.keys()):
            a, b = first[path], second[path]
            if (a["sha256"], a["type"], a["link"]) != (b["sha256"], b["type"], b["link"]):
                payload.append(path)
            elif a != b:
                metadata.append(path)
        print(f"{name} exported filesystem: {len(added)} added, {len(removed)} removed, "
              f"{len(payload)} payload and {len(metadata)} metadata changes")
        (evidence / f"{name}-filesystem-diff.json").write_text(json.dumps({
            "added": added, "removed": removed, "payload": payload, "metadata": metadata,
        }, indent=2) + "\n")
