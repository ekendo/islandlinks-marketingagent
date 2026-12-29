"""Fingerprint the exported root filesystem without extracting anything."""
import hashlib
import json
from pathlib import PurePosixPath
import sys
import tarfile

records = {}
# Docker adds these files when it creates the temporary audit container.
docker_files = {".dockerenv", "etc/hostname", "etc/hosts", "etc/resolv.conf"}
with tarfile.open(fileobj=sys.stdin.buffer, mode="r|*") as archive:
    for entry in archive:
        name = str(PurePosixPath(entry.name))
        if name in docker_files:
            continue
        digest = None
        if entry.isfile():
            with archive.extractfile(entry) as stream:
                digest = hashlib.file_digest(stream, "sha256").hexdigest()
        records[name] = {
            "sha256": digest, "type": entry.type.decode("ascii"), "mode": entry.mode,
            "uid": entry.uid, "gid": entry.gid, "mtime": entry.mtime, "link": entry.linkname,
        }
json.dump(records, sys.stdout, sort_keys=True, separators=(",", ":"))
sys.stdout.write("\n")
