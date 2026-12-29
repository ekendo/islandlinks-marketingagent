#!/bin/sh
set -eu
umask 077
database=/data/marketingagent.sqlite

case "$1" in
  backup)
    test -s "$database"
    snapshot=$(mktemp /tmp/marketing-backup.XXXXXX)
    trap 'rm -f -- "$snapshot"' EXIT
    sqlite3 -batch -bail -cmd '.timeout 5000' "$database" ".backup $snapshot"
    test "$(sqlite3 -batch -bail "$snapshot" 'PRAGMA integrity_check;')" = ok
    cat "$snapshot"
    ;;
  restore)
    candidate=$(mktemp /data/.restore.XXXXXX)
    trap 'rm -f -- "$candidate"' EXIT
    cat > "$candidate"
    if [ "$(sqlite3 -batch -bail -readonly "$candidate" 'PRAGMA integrity_check;')" != ok ] ||
       [ -n "$(sqlite3 -batch -bail -readonly "$candidate" 'PRAGMA foreign_key_check;')" ]; then
      echo "The backup failed SQLite integrity checks." >&2
      exit 1
    fi
    tables=$(sqlite3 -batch -bail -readonly "$candidate" "
      SELECT COUNT(*) FROM sqlite_master
      WHERE type = 'table' AND name IN ('Products', 'Ledger', '__EFMigrationsHistory');
    ")
    if [ "$tables" -ne 3 ]; then
      echo "The backup is missing required Marketing Agent tables." >&2
      exit 1
    fi
    if [ -e "$database" ]; then
      previous=$(mktemp /data/marketingagent.previous.XXXXXX)
      sqlite3 -batch -bail -cmd '.timeout 5000' "$database" ".backup $previous"
      sqlite3 -batch -bail "$database" 'PRAGMA journal_mode=DELETE;' | grep -qx delete
      echo "Previous database retained at $previous" >&2
    fi
    mv -f -- "$candidate" "$database"
    ;;
  *) exit 2 ;;
esac
