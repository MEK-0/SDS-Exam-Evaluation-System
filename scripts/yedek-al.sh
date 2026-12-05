#!/bin/sh
# Tam yığın veritabanının yedeğini yedek volume'una alır; dizin verilirse bir kopyasını da oraya yazar.
set -eu

root_dir=$(cd "$(dirname "$0")/.." && pwd)
copy_dir=${1:-}

compose() {
    docker compose --project-directory "$root_dir" -f "$root_dir/docker-compose.yml" "$@"
}

in_api() {
    compose run --rm --no-deps -T --entrypoint sh api -c "$@"
}

name="sds-elle-$(date -u +%Y%m%d-%H%M%S).dump"

in_api 'set -eu
target="/var/lib/sds/backups/$1"
pg_dump --format=custom --file="$target.tmp"
mv "$target.tmp" "$target"' sh "$name" </dev/null

echo "Yedek alındı (yedek volume): $name"

if [ -n "$copy_dir" ]; then
    mkdir -p "$copy_dir"
    umask 077
    in_api 'cat "/var/lib/sds/backups/$1"' sh "$name" </dev/null >"$copy_dir/$name"
    echo "Kopya yazıldı: $copy_dir/$name"
fi
