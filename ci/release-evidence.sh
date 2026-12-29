#!/usr/bin/env bash
set -euo pipefail
output=$(realpath "$1")
scratch=$(mktemp -d)
trap 'rm -rf "$scratch"' EXIT
trivy='aquasec/trivy:0.69.3@sha256:bcc376de8d77cfe086a917230e818dc9f8528e3c852f7b1aff648949b6258d1c'
syft='anchore/syft:v1.42.3@sha256:5999d209a342e55e9edf70bf8930fb5b86d8f2a783fa401178372c50e21b1d36'
mkdir "$scratch/cache"
for name in api web sdk node buildkit; do
    case "$name" in
        api|web) image="marketing-agent-$name:local";;
        sdk) image=$(awk '/^FROM .* AS api-build$/ {print $2}' Dockerfile); docker pull "$image";;
        buildkit) image=$(sed -n "s/^engine='\([^']*\)'$/\1/p" ci/build-release-images.sh); docker pull "$image";;
        node) image=$(awk '/^FROM .* AS web-build$/ {print $2}' Dockerfile); docker pull "$image";;
    esac
    if [[ "$name" = sdk || "$name" = node || "$name" = buildkit ]]; then
        docker tag "$image" "marketing-audit-$name:local"
        image="marketing-audit-$name:local"
    fi
    if [[ "$name" = api ]]; then
        docker run --rm --entrypoint sh "$image" -c 'dpkg-query -W' > "$output/api-installed-packages.txt"
        docker run --rm --entrypoint cat "$image" /app/MarketingAgent.Api.deps.json > "$output/api-runtime.deps.json"
        docker run --rm --entrypoint sh "$image" -c '
            set -- /usr/share/doc /app/licenses
            for path in /usr/share/dotnet/LICENSE.txt /usr/share/dotnet/ThirdPartyNotices.txt; do
                if [ -f "$path" ]; then set -- "$@" "$path"; fi
            done
            tar -czf - "$@"
        ' > "$output/api-distro-notices.tar.gz"
    elif [[ "$name" = web ]]; then
        docker run --rm --entrypoint sh "$image" -c 'apk info -vv' > "$output/web-installed-packages.txt"
        docker run --rm --entrypoint sh "$image" -c '
            set -- /lib/apk/db/installed /usr/share/nginx/html/LICENSE /usr/share/nginx/html/NOTICE /usr/share/nginx/html/third-party-licenses.txt
            for path in /usr/share/licenses /usr/share/doc; do
                if [ -d "$path" ]; then set -- "$@" "$path"; fi
            done
            tar -czf - "$@"
        ' > "$output/web-distro-notices.tar.gz"
    fi
    docker image save "$image" > "$scratch/image.tar"
    docker run --rm -v "$scratch/image.tar:/scan/image.tar:ro" "$syft"         docker-archive:/scan/image.tar -o spdx-json > "$output/$name.spdx.json"
    docker run --rm --user "$(id -u):$(id -g)" -v "$scratch:/scan" "$trivy" image --cache-dir /scan/cache         --input /scan/image.tar --scanners vuln,license --format json > "$output/$name.trivy.json"
    rm "$scratch/image.tar"
done
python3 - "$output" <<'PY' | tee "$output/container-audit-summary.txt"
from collections import Counter
from pathlib import Path
import json
import sys
for report in sorted(Path(sys.argv[1]).glob('*.trivy.json')):
    results = json.loads(report.read_text()).get('Results') or []
    findings = Counter((r.get('Class'), v.get('Severity'))
                       for r in results for v in r.get('Vulnerabilities') or [])
    print(report.stem, dict(findings))
    rows = sorted({(v["Severity"], v["VulnerabilityID"], v["PkgName"], v["InstalledVersion"],
                    v.get("FixedVersion") or "none listed")
                   for result in results for v in result.get("Vulnerabilities") or []
                   if v["Severity"] in {"CRITICAL", "HIGH"}})
    report.with_suffix(".high-critical.tsv").write_text(
        "severity\tadvisory\tpackage\tinstalled\tfixed\n" +
        "".join("\t".join(row) + "\n" for row in rows)
    )
PY
