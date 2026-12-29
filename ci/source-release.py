"""Verify the curated source archive before packaging it."""
from pathlib import Path, PurePosixPath
import re
import sys
import tarfile

pattern = re.compile(rb"-----BEGIN (?:[A-Z]+ )?PRIVATE KEY-----|\bgh[pousr]_[A-Za-z0-9]{25,}|\bAKIA[A-Z0-9]{16}\b")
with tarfile.open(Path(sys.argv[1]), "r:gz") as archive:
    files = 0
    for item in archive:
        path = PurePosixPath(item.name)
        if path.is_absolute() or any(part in {".git", "..", "AGENTS.md", ".env", "evidence"} for part in path.parts):
            raise SystemExit(f"Forbidden archive path: {path}")
        if item.isdir():
            continue
        if not item.isfile() or path.suffix in {".sqlite", ".backup", ".zip", ".apk", ".dll", ".pem", ".p12"}:
            raise SystemExit(f"Unexpected archive payload: {path}")
        payload = archive.extractfile(item).read()
        if b"\0" in payload or pattern.search(payload):
            raise SystemExit(f"Unexpected binary or potential credentials: {path}")
        files += 1
    print(f"Source-only archive scanned: {files} regular text files.")
