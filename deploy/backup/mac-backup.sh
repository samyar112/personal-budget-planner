#!/bin/bash
# Encrypted Postgres backup, pulled from the Pi to this Mac. Run by hand:
#
#   BACKUP_AGE_RECIPIENT=age1... deploy/backup/mac-backup.sh
#
# On the Pi:  pg_dump -Fc | age -r <public key>   -> only ciphertext crosses SSH
# On the Mac: saved to $BACKUP_DIR, then pruned to 7 daily + 4 weekly.
#
# The private key is NOT on this Mac; it lives only in the password manager.
# Any failure prints "backup FAILED" and exits non-zero; no partial file is kept.
set -euo pipefail

host=${BACKUP_HOST:-devcraft@vaultpi}
pi_dir=${BACKUP_PI_DIR:-vaultbudget}            # compose project dir on the Pi, relative to ~
dir=${BACKUP_DIR:-$HOME/VaultBudgetBackups}
recipient=${BACKUP_AGE_RECIPIENT:?set BACKUP_AGE_RECIPIENT to the age1... public key}

trap 'echo "backup FAILED (exit $?) at line $LINENO" >&2' ERR

mkdir -p "$dir"
name="vaultbudget-$(date -u +%Y%m%dT%H%M%SZ).dump.age"
partial="$dir/.$name.partial"
trap 'rm -f "$partial"' EXIT

echo "pulling $name from $host"
ssh -o BatchMode=yes -o ConnectTimeout=20 "$host" \
  "set -o pipefail; cd $pi_dir && sudo docker compose exec -T postgres pg_dump -U postgres -d vaultbudget --format=custom | age -r $recipient" \
  > "$partial"

# The Mac cannot decrypt, so check what it can: non-trivial size and an age header.
[ "$(head -c 21 "$partial")" = "age-encryption.org/v1" ]
size=$(stat -f %z "$partial")
[ "$size" -gt 1024 ]
mv "$partial" "$dir/$name"
echo "saved $dir/$name ($size bytes)"

# Retention: everything under 7 days, plus the newest backup of each ISO week under 28 days.
now=$(date +%s); weeks=" "
for f in $(ls -t "$dir"/vaultbudget-*.dump.age); do
  mtime=$(stat -f %m "$f"); days=$(( (now - mtime) / 86400 )); week=$(date -r "$mtime" +%G-%V)
  if [ "$days" -ge 7 ] && { [ "$days" -ge 28 ] || [[ "$weeks" == *" $week "* ]]; }; then
    rm -f "$f"; echo "pruned $(basename "$f")"
  fi
  weeks="$weeks$week "
done
echo "backup OK"
