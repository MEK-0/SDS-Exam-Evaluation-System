#!/bin/sh
# Onay aldıktan sonra yedeği ayrı bir veritabanına yükler ve başarılıysa mevcut veritabanıyla değiştirir.
set -eu

root_dir=$(cd "$(dirname "$0")/.." && pwd)

compose() {
    docker compose --project-directory "$root_dir" -f "$root_dir/docker-compose.yml" "$@"
}

in_api() {
    compose run --rm --no-deps -T --entrypoint sh api -c "$@"
}

if [ $# -ne 1 ]; then
    echo "Kullanım: scripts/geri-yukle.sh <yedek-adı | yerel-dosya-yolu>"
    echo "Yedek volume içindeki dosyalar:"
    in_api 'ls -1 /var/lib/sds/backups' </dev/null
    exit 2
fi

source_file=$1
name=$(basename "$source_file")
case $name in
    -* | *[!A-Za-z0-9._-]*)
        echo "Geçersiz yedek adı: yalnız harf, rakam, nokta, alt çizgi ve tire kullanılabilir." >&2
        exit 2
        ;;
esac

if [ -f "$source_file" ]; then
    in_api 'set -eu
target="/var/lib/sds/backups/$1"
if [ -e "$target" ]; then
    echo "Yedek volume içinde aynı adlı dosya var; onu kullanmak için yalnız adını verin." >&2
    exit 1
fi
cat >"$target"' sh "$name" <"$source_file"
fi

if ! in_api 'pg_restore --list "/var/lib/sds/backups/$1" >/dev/null' sh "$name" </dev/null; then
    echo "Yedek bulunamadı ya da okunamıyor: $name" >&2
    exit 1
fi

echo "DİKKAT: Veritabanındaki tüm veriler $name yedeğindeki hâle döndürülecek."
echo "Önce mevcut verinin yedeği alınır; işlem sırasında api ve web durdurulur."
printf "Devam etmek için EVET yazın: "
answer=
read -r answer || true
if [ "$answer" != "EVET" ]; then
    echo
    echo "Geri yükleme iptal edildi; veritabanı değiştirilmedi."
    exit 1
fi

restart_services() {
    compose start api web
}

trap restart_services EXIT
compose stop web api

safety="sds-geri-yukleme-oncesi-$(date -u +%Y%m%d-%H%M%S).dump"
in_api 'pg_dump --format=custom --file="/var/lib/sds/backups/$1"' sh "$safety" </dev/null
echo "Mevcut verinin yedeği: $safety"

compose run --rm --no-deps -T --entrypoint sh api -s -- "$name" <<'REMOTE'
set -eu
staging=sds_geri_yukleme
previous=sds_onceki
dropdb --if-exists --force --maintenance-db=postgres "$staging"
createdb --maintenance-db=postgres "$staging"
pg_restore --exit-on-error --no-owner --dbname="$staging" "/var/lib/sds/backups/$1"
dropdb --if-exists --force --maintenance-db=postgres "$previous"
psql --quiet --set=ON_ERROR_STOP=1 --set=db="$PGDATABASE" --set=staging="$staging" --set=previous="$previous" --dbname=postgres <<'SQL'
\o /dev/null
SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = :'db' AND pid <> pg_backend_pid();
BEGIN;
ALTER DATABASE :"db" RENAME TO :"previous";
ALTER DATABASE :"staging" RENAME TO :"db";
COMMIT;
SQL
dropdb --force --maintenance-db=postgres "$previous"
REMOTE

echo "Geri yükleme tamamlandı: $name"
