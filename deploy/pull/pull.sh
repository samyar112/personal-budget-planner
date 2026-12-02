#!/bin/bash
# Pull-based deploy (CI1, #52). Run by vaultbudget-pull.timer on the Pi, as root.
#
# Pulls the api and migrate images from GHCR. If either changed, `compose up` re-runs the
# one-shot migrate job and, only if it exits 0, recreates the api. If nothing changed it
# exits quietly. Output goes to the journal:  journalctl -u vaultbudget-pull
#
# Rollback: set IMAGE_TAG=<older sha> in .env, then run this script (or `docker compose up -d`).
set -euo pipefail

cd "${VAULTBUDGET_DIR:-/home/devcraft/vaultbudget}"

# Local image IDs for every service (postgres is never pulled here, so only ours can change).
ids() {
  docker compose config --images | sort -u | while read -r img; do
    id=$(docker image inspect --format '{{.Id}}' "$img" 2>/dev/null) || id=none
    echo "$img $id"
  done
}

before=$(ids)
docker compose pull --quiet migrate api
after=$(ids)

if [ "$before" = "$after" ]; then
  exit 0
fi

echo "new image(s); migrating and restarting the api"
docker compose up -d --no-build
docker image prune -f >/dev/null
echo "deployed:"
echo "$after"
