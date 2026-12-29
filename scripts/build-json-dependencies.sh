#!/bin/sh
set -eu
root=$(CDPATH='' cd -- "$(dirname -- "$0")/.." && pwd)
cd "$root"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
schema=80d9275053255c705878c3a31468433ee3dd9a43
transitive=9eb24816d575e2af45d28185eafa836d91667eb2

fetch() {
    revision=$1
    checksum=$2
    curl --fail --silent --show-error --location --retry 3 \
        "https://codeload.github.com/json-everything/json-everything/tar.gz/$revision" -o "$work/$revision.tar.gz"
    printf '%s  %s\n' "$checksum" "$work/$revision.tar.gz" | sha256sum -c -
    mkdir "$work/$revision"
    tar -xzf "$work/$revision.tar.gz" --strip-components=1 -C "$work/$revision"
    cmp licenses/json-everything-MIT.txt "$work/$revision/LICENSE"
}

fetch "$schema" aa090cc3e27c0f084b206ab472a3f0dffe4eb2dc07c09ba1b994069e1a59c3e5
fetch "$transitive" 0694c087673f7daf3bc2424273e2f9e967a583d16e6f0f85607f3b6b3e9be5aa

# Both referenced child project trees match their declared earlier revisions.
for project in JsonPointer Json.More; do
    diff -qr "$work/$schema/src/$project" "$work/$transitive/src/$project"
done
for project in JsonSchema JsonPointer Json.More; do
    cp "contracts/upstream/json-everything/$project/packages.lock.json" "$work/$schema/src/$project/"
done

project="$work/$schema/src/JsonSchema/JsonSchema.csproj"
common="-p:TargetFrameworks=net10.0"
dotnet restore "$project" --locked-mode "$common" -p:ResourceLanguage=base -p:ArtifactsPath="$work/build"
dotnet build "$project" --no-restore -c Release "$common" -p:ResourceLanguage=base \
    -p:ArtifactsPath="$work/build" -p:EnableSourceLink=false -p:ContinuousIntegrationBuild=true \
    -p:PathMap="$work=/build/json-everything"

target=${JSON_DEPENDENCY_OUTPUT:-"$root/.generated/json-everything"}
mkdir -p "$target"
cp "$work/build/bin/JsonSchema/release_net10.0/JsonSchema.Net.dll" "$target/"
cp "$work/build/bin/JsonPointer/release_net10.0/JsonPointer.Net.dll" "$target/"
cp "$work/build/bin/Json.More/release_net10.0/Json.More.dll" "$target/"
(cd "$target" && sha256sum JsonSchema.Net.dll JsonPointer.Net.dll Json.More.dll > SHA256SUMS)
if [ -n "${JSON_DEPENDENCY_EVIDENCE:-}" ]; then
    mkdir -p "$JSON_DEPENDENCY_EVIDENCE"
    cp "$target/SHA256SUMS" "$JSON_DEPENDENCY_EVIDENCE/json-source-assemblies.sha256"
    ArtifactsPath="$work/build" TargetFrameworks=net10.0 ResourceLanguage=base dotnet package list --project "$project" --no-restore --framework net10.0 \
        --vulnerable --include-transitive --format json > "$JSON_DEPENDENCY_EVIDENCE/json-build-advisories.json"
fi
