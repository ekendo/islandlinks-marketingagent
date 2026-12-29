#!/bin/sh
set -eu
builder=$1
: "${SOURCE_DATE_EPOCH:?Supply the release commit timestamp}"

# The docker-container driver gives each clean build an independent BuildKit
# content store. The Docker exporter rewrites layer times before docker load.
engine='moby/buildkit:v0.35.2@sha256:806a47f64ca083ba5729962932a9a5221cce2caf09948e20e671161835091f0c'
docker buildx create --name "$builder" --driver docker-container --driver-opt "image=$engine"
trap 'docker buildx rm "$builder"' EXIT
for target in api web; do
    docker buildx build --builder "$builder" --platform linux/amd64 --no-cache \
        --target "$target" --provenance=false --sbom=false \
        --build-arg "SOURCE_DATE_EPOCH=$SOURCE_DATE_EPOCH" \
        --output "type=docker,name=marketing-agent-$target:local,rewrite-timestamp=true" .
done
