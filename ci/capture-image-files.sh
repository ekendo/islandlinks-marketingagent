#!/bin/bash
set -euo pipefail
for target in api web; do
    container=$(docker create "marketing-agent-$target:local")
    trap 'docker rm "$container" >/dev/null' EXIT
    docker export "$container" | python3 ci/image-files.py > "$1/$target-files-$2.json"
    docker rm "$container" >/dev/null
    trap - EXIT
done
