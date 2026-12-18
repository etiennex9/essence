#!/bin/sh
# Writes the Blazor app's appsettings.json from the environment at container start, so one image works with any API address,
# and the app's Content-Security-Policy, which follows the same addresses.
# nginx serves them from /tmp (see default.conf) because the image runs as a non-root user that can't write to the web root.
set -eu

# /api/ is this container's own proxy to the api service (see default.conf).
api_base_url="${ESSENCE_API_BASE_URL:-/api/}"
map_style_url="${ESSENCE_MAP_STYLE_URL:-https://tiles.openfreemap.org/styles/positron}"
map_dark_style_url="${ESSENCE_MAP_DARK_STYLE_URL:-https://tiles.openfreemap.org/styles/dark}"
mkdir -p /tmp/essence
cat > /tmp/essence/appsettings.json <<EOF
{
  "Api": {
    "BaseUrl": "${api_base_url}"
  },
  "Map": {
    "StyleUrl": "${map_style_url}",
    "DarkStyleUrl": "${map_dark_style_url}"
  }
}
EOF
echo "essence: the app calls the API at ${api_base_url}"

# The app's Content-Security-Policy: scripts only from here (and the import map dotnet publish writes into index.html, by its
# hash), WebAssembly, and connections only to here, the API, the map's server and OpenStreetMap (where an account signs in
# and edits go; the api's Osm__AuthUrl and Osm__ApiUrl). ESSENCE_CSP_CONNECT_SRC adds sources to connect-src, separated by
# spaces: another OpenStreetMap, or the other servers of a map style. ESSENCE_CSP is report (the default for now: browsers
# only report what it would block, in their console) or enforce.
case "${ESSENCE_CSP:-report}" in
    report) csp_header=Content-Security-Policy-Report-Only ;;
    enforce) csp_header=Content-Security-Policy ;;
    *) echo "essence: ESSENCE_CSP is report or enforce, not '${ESSENCE_CSP}'" >&2; exit 1 ;;
esac

extra_connect_src="${ESSENCE_CSP_CONNECT_SRC:-}"
case "$extra_connect_src" in
    *[!A-Za-z0-9.:/*\ -]*) echo "essence: ESSENCE_CSP_CONNECT_SRC holds sources like https://example.org, separated by spaces" >&2; exit 1 ;;
esac

# scheme://host[:port] of an absolute URL; nothing for a relative one (/api/), which 'self' covers. An absolute URL without
# such an origin (a user:password@, a quote, a $) stops the container: it would break the header nginx writes.
origin() {
    case "$1" in
        *://* | //*) ;;
        *) return 0 ;;
    esac
    url_origin="$(printf '%s\n' "$1" | sed -nE 's#^([Hh][Tt][Tt][Pp][Ss]?)://([A-Za-z0-9.-]+(:[0-9]+)?)([/?#].*)?$#\1://\2#p' | tr 'A-Z' 'a-z')"
    if [ -z "$url_origin" ]; then
        echo "essence: '$1' isn't a URL the Content-Security-Policy can name (https://host[:port]/path)" >&2
        exit 1
    fi
    printf '%s\n' "$url_origin"
}

connect_src="'self'"
add_connect_src() {
    case " $connect_src " in
        *" $1 "*) ;;
        *) connect_src="$connect_src $1" ;;
    esac
}
for url in "$api_base_url" "$map_style_url" "$map_dark_style_url" https://www.openstreetmap.org https://api.openstreetmap.org; do
    src="$(origin "$url")" || exit 1
    if [ -n "$src" ]; then
        add_connect_src "$src"
    fi
done
# Split on spaces, without expanding a wildcard source (https://*.example.org) into file names.
set -f
for src in $extra_connect_src; do
    add_connect_src "$src"
done
set +f

# The import map, by its hash: the text between its tags, as the browser hashes it (with line ends as \n).
index_html="$(cat /usr/share/nginx/html/index.html)"
import_map_tag='<script type="importmap">'
import_map_hash=""
case "$index_html" in
    *"$import_map_tag"*)
        import_map="${index_html#*"$import_map_tag"}"
        import_map="${import_map%%</script>*}"
        hash="$(printf '%s' "$import_map" | tr -d '\r' | sha256sum | cut -d ' ' -f 1 | xxd -r -p | base64)"
        if [ "${#hash}" -ne 44 ]; then
            echo "essence: couldn't hash index.html's import map" >&2
            exit 1
        fi
        import_map_hash=" 'sha256-${hash}'"
        ;;
    *importmap*)
        echo "essence: index.html's import map isn't written as ${import_map_tag}: the Content-Security-Policy can't allow it" >&2
        exit 1
        ;;
esac

# frame-ancestors, object-src and base-uri are in headers.conf, enforced either way.
policy="default-src 'self'; script-src 'self' 'wasm-unsafe-eval'${import_map_hash}; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self'; connect-src ${connect_src}; worker-src 'self'; form-action 'self'"
cat > /tmp/essence/csp.conf <<EOF
# Written by 40-essence-config.sh at container start.
add_header ${csp_header} "${policy}" always;
EOF
echo "essence: ${csp_header}: ${policy}"
