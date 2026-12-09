#!/usr/bin/env bash
# Brings two downloads in line with the versions they're pinned to, which is all Renovate changes when it updates them
# (.github/renovate.json5, docs/dependencies.md):
#
# - MapLibre GL JS, kept as the npm package's files in src/Essence.UI/wwwroot/lib/maplibre-gl. Its version is the one the
#   licence comment at the top of maplibre-gl.mjs names. The files are fetched again from npm's tarball of that version,
#   checked against the integrity npm records for it, and replace the folder's.
# - Photon, whose jar src/Essence.Geocoding/Dockerfile downloads. Its version is PHOTON_VERSION. When the jar's URL names
#   another, the URL is pointed at PHOTON_VERSION's and the checksum is that jar's. A URL that already names it is left
#   alone, checksum included: a changed jar under the same URL is for a person to look at.
#
# With --check, nothing is written: it exits with 1 when something would change (the Pinned files workflow).
#
# Usage: refresh-pinned.sh [--check]
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"

check=false
[ "${1-}" = --check ] && check=true
stale=false
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

maplibre=src/Essence.UI/wwwroot/lib/maplibre-gl
version_pattern='maplibre-gl-js/blob/v\K[0-9]+\.[0-9]+\.[0-9]+(?=/LICENSE\.txt)'
version=$(grep -oP "$version_pattern" "$maplibre/maplibre-gl.mjs" | head -n 1 || true)
[ -n "$version" ] || { echo "No MapLibre version in $maplibre/maplibre-gl.mjs's licence comment." >&2; exit 2; }

integrity=$(curl -fsSL "https://registry.npmjs.org/maplibre-gl/$version" | grep -oE '"integrity":"sha512-[^"]+"' | head -n 1 \
    | sed -E 's/.*"sha512-([^"]+)"/\1/')
[ -n "$integrity" ] || { echo "npm has no maplibre-gl $version." >&2; exit 2; }
curl -fsSL "https://registry.npmjs.org/maplibre-gl/-/maplibre-gl-$version.tgz" -o "$work/maplibre.tgz"
[ "$(openssl dgst -sha512 -binary "$work/maplibre.tgz" | base64 | tr -d '\n')" = "$integrity" ] \
    || { echo "maplibre-gl $version's tarball doesn't match npm's integrity." >&2; exit 2; }
tar -xzf "$work/maplibre.tgz" -C "$work"

# The files the map loads (essenceMap.js), and the licence.
for file in LICENSE.txt dist/maplibre-gl.mjs dist/maplibre-gl-shared.mjs dist/maplibre-gl-worker.mjs dist/maplibre-gl.css; do
    target="$maplibre/$(basename "$file")"
    if ! cmp -s "$work/package/$file" "$target"; then
        stale=true
        if $check; then echo "$target isn't maplibre-gl $version's."; else cp "$work/package/$file" "$target"; echo "Fetched $target ($version)."; fi
    fi
done
# A banner that no longer names the version would leave Renovate with nothing to update.
$check || grep -qP "$version_pattern" "$maplibre/maplibre-gl.mjs" \
    || echo "::warning::maplibre-gl.mjs's licence comment no longer names its version: update the pattern here and in .github/renovate.json5."

dockerfile=src/Essence.Geocoding/Dockerfile
photon=$(sed -nE 's/^ENV PHOTON_VERSION=(.+)$/\1/p' "$dockerfile")
url_version=$(sed -nE 's|.*komoot/photon/releases/download/([^/]+)/photon-.*\.jar.*|\1|p' "$dockerfile")
[ -n "$photon" ] && [ -n "$url_version" ] || { echo "No Photon version or URL in $dockerfile." >&2; exit 2; }
if [ "$photon" != "$url_version" ]; then
    stale=true
    if $check; then
        echo "$dockerfile downloads Photon $url_version, not PHOTON_VERSION's $photon."
    else
        url="https://github.com/komoot/photon/releases/download/$photon/photon-$photon.jar"
        curl -fsSL "$url" -o "$work/photon.jar"
        sum=$(sha256sum "$work/photon.jar" | cut -d ' ' -f 1)
        sed -i -E "s|--checksum=sha256:[0-9a-f]+|--checksum=sha256:$sum|; s|https://github.com/komoot/photon/releases/download/[^ ]+\.jar|$url|" "$dockerfile"
        echo "Pointed $dockerfile at Photon $photon (sha256 $sum)."
    fi
fi

if $check && $stale; then
    echo "Run bash .github/scripts/refresh-pinned.sh and commit what it changes."
    exit 1
fi
$stale || echo "MapLibre $version and Photon $photon are as pinned."
