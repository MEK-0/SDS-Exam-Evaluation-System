#!/bin/sh
# Her gece 03:00'te yedek-al.sh çalıştıran cron kaydını ekler ve yalnız son 14 gece yedeğini (sds-elle-*) tutar. Tekrar çalıştırılabilir.
set -eu

root_dir=$(cd "$(dirname "$0")/.." && pwd)
marker="# sds-gece-yedegi"
log_file="$root_dir/yedek.log"

job="0 3 * * * cd $root_dir && ./scripts/yedek-al.sh >>$log_file 2>&1 && docker compose -f docker-compose.yml run --rm --no-deps -T --entrypoint sh api -c 'ls -1t /var/lib/sds/backups/sds-elle-*.dump | tail -n +15 | xargs -r rm -f' >>$log_file 2>&1 $marker"

existing=$(crontab -l 2>/dev/null || true)
cleaned=$(printf '%s\n' "$existing" | grep -vF "$marker" || true)

{
    if [ -n "$cleaned" ]; then
        printf '%s\n' "$cleaned"
    fi
    printf '%s\n' "$job"
} | crontab -

echo "Cron kaydı eklendi: her gece 03:00, son 14 yedek tutulur. Günlük: $log_file"
crontab -l | grep -F "$marker"
