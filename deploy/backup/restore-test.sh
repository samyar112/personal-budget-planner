#!/bin/bash
# Restore an encrypted backup into a throwaway postgres:18 container and print row counts.
# Run on the Mac (which holds the age private key), never on the Pi.
#
#   restore-test.sh <dump.age> <age-identity-file> [expected-counts.txt]
#
# The roles come from the same init script production uses, so ownership and grants restore
# exactly. The decrypted dump only exists in a pipe. With expected-counts.txt (output of
# row-counts.sql against the live database), the counts are diffed and a mismatch exits 1.
set -euo pipefail

dump=${1:?usage: restore-test.sh <dump.age> <age-identity-file> [expected-counts.txt]}
identity=${2:?usage: restore-test.sh <dump.age> <age-identity-file> [expected-counts.txt]}
expected=${3:-}
here=$(cd "$(dirname "$0")" && pwd)
container=vaultbudget-restore-test

if docker ps -a --format '{{.Names}}' | grep -qx "$container"; then
  echo "container $container already exists; remove it first" >&2
  exit 1
fi
trap 'docker rm -f "$container" >/dev/null 2>&1 || true' EXIT

# Throwaway passwords: the container is unreachable from outside and deleted on exit.
docker run -d --name "$container" \
  -e POSTGRES_USER=postgres -e POSTGRES_DB=vaultbudget \
  -e POSTGRES_PASSWORD="$(openssl rand -hex 16)" \
  -e VAULTBUDGET_OWNER_PASSWORD="$(openssl rand -hex 16)" \
  -e VAULTBUDGET_APP_PASSWORD="$(openssl rand -hex 16)" \
  -v "$here/../postgres/init:/docker-entrypoint-initdb.d:ro" \
  postgres:18 >/dev/null

# pg_isready passes briefly during initdb's temporary server; wait for the real one.
for _ in $(seq 1 60); do
  if docker logs "$container" 2>&1 | grep -q 'PostgreSQL init process complete' \
     && docker exec "$container" pg_isready -U postgres -d vaultbudget >/dev/null 2>&1; then
    break
  fi
  sleep 1
done
docker exec "$container" pg_isready -U postgres -d vaultbudget >/dev/null

echo "restoring $(basename "$dump")" >&2
age -d -i "$identity" "$dump" \
  | docker exec -i "$container" pg_restore -U postgres -d vaultbudget --exit-on-error

counts=$(docker exec -i "$container" psql -U postgres -d vaultbudget -At -v ON_ERROR_STOP=1 \
  < "$here/row-counts.sql")
echo "$counts"

if [ -n "$expected" ]; then
  if diff <(cat "$expected") <(echo "$counts") >&2; then
    echo "row counts match ($(echo "$counts" | wc -l | tr -d ' ') tables)" >&2
  else
    echo "row counts DIFFER from $expected" >&2
    exit 1
  fi
fi
