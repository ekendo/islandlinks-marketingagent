#!/bin/sh
set -eu
umask 077
if [ "$#" -ne 2 ]; then
  echo "Usage: $0 backup|restore PATH" >&2
  exit 2
fi

case "$1" in
  backup)
    if [ -e "$2" ]; then
      echo "Backup destination already exists." >&2
      exit 2
    fi
    pending=$(mktemp "${2}.XXXXXX")
    trap 'rm -f -- "$pending"' EXIT
    docker compose exec -T api sh /app/database-admin.sh backup > "$pending"
    mv -n -- "$pending" "$2"
    test ! -e "$pending"
    ;;
  restore)
    test -s "$2"
    running=$(docker compose ps --status running --services)
    if printf '%s\n' "$running" | grep -Eq '^(api|web)$'; then
      echo "Stop both Compose services before restoring the database." >&2
      exit 2
    fi
    docker compose run -T --no-deps --rm --entrypoint sh api /app/database-admin.sh restore < "$2"
    ;;
  *) exit 2 ;;
esac
