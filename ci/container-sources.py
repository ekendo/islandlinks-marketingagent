"""Map exact Ubuntu and Alpine runtime binaries to their source metadata."""
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
from pathlib import Path
import subprocess
import sys
from urllib.error import HTTPError, URLError
from urllib.parse import quote
from urllib.request import urlopen

OUTPUT = Path(sys.argv[1])


def container(image, command, *, root=False):
    args = ["docker", "run", "--rm", "--entrypoint", "sh"]
    if root:
        args += ["--user", "0"]
    return subprocess.check_output([*args, image, "-ec", command], text=True)


def paragraphs(text):
    for paragraph in text.strip().split("\n\n"):
        fields = {}
        key = ""
        for line in paragraph.splitlines():
            if line.startswith((" ", "\t")) and key:
                fields[key] += "\n" + line.strip()
            elif ":" in line:
                key, value = line.split(":", 1)
                fields[key] = value.strip()
        if fields:
            yield fields


def ubuntu():
    image = "marketing-agent-api:local"
    inventory = container(image, r"""dpkg-query -W -f='${binary:Package}\t${Version}\t${source:Package}\t${source:Version}\n'""")
    packages = [line.split("\t") for line in inventory.splitlines()]
    metadata = container(image, r"""
        for file in /etc/apt/sources.list.d/*.sources; do
            if [ -f "$file" ]; then sed -i 's/^Types: deb$/Types: deb deb-src/' "$file"; fi
        done
        apt-get update >&2
        dpkg-query -W -f='${source:Package}\n' | sort -u | xargs -r apt-cache showsrc --only-source
    """, root=True)
    versions = {(item.get("Package"), item.get("Version")): item for item in paragraphs(metadata)}
    result = []
    for binary, binary_version, source, source_version in packages:
        match = versions.get((source, source_version), {})
        checksums = match.get("Checksums-Sha256", "").splitlines()
        result.append({
            "binary": binary, "version": binary_version, "source": source, "sourceVersion": source_version,
            "directory": match.get("Directory"),
            "sourceFiles": [{"sha256": digest, "bytes": int(size), "name": name}
                            for digest, size, name in (line.split() for line in checksums if line)],
            "launchpadVersion": f"https://launchpad.net/ubuntu/+source/{quote(source)}/{quote(source_version)}",
            "status": "indexed-exact-version" if checksums else "exact-version-not-in-current-index",
        })
    return result


def alpine():
    database = container("marketing-agent-web:local", "cat /lib/apk/db/installed")

    def recipe(item):
        row = {"binary": item["P"], "version": item["V"], "origin": item.get("o", item["P"]),
               "license": item.get("L"), "aportsCommit": item.get("c"), "status": "recipe-unverified"}
        commit = row["aportsCommit"]
        origin = row["origin"]
        if not commit or len(commit) != 40:
            return row
        for channel in ("main", "community", "testing"):
            url = f"https://raw.githubusercontent.com/alpinelinux/aports/{commit}/{channel}/{quote(origin)}/APKBUILD"
            try:
                with urlopen(url, timeout=10) as response:
                    payload = response.read(1024 * 1024)
            except (HTTPError, URLError, TimeoutError):
                continue
            recipe_path = OUTPUT / "alpine-recipes" / (origin + "-" + commit + ".APKBUILD")
            recipe_path.parent.mkdir(exist_ok=True)
            recipe_path.write_bytes(payload)
            row.update(recipe=url, recipeSha256=hashlib.sha256(payload).hexdigest(),
                       status="pinned-recipe-retrieved")
            return row
        return row

    with ThreadPoolExecutor(max_workers=8) as pool:
        return list(pool.map(recipe, (item for item in paragraphs(database) if "P" in item and "V" in item)))


for name, audit in (("api", ubuntu), ("web", alpine)):
    records = audit()
    if not records:
        raise SystemExit(f"No exact package records for {name}")
    (OUTPUT / f"{name}-source-map.json").write_text(json.dumps(records, indent=2) + "\n")
    counts = {state: sum(row["status"] == state for row in records) for state in {r["status"] for r in records}}
    print(f"{name} corresponding-source evidence: {counts}")
