# CI1 — GitHub Actions build, test and image publish; Pi pulls

Runbook and evidence for issue #52. No secrets, IPs or keys belong here: this
repository is public.

| # | Criterion | Status |
|---|---|---|
| 1 | `.github/workflows/ci.yml` runs build + test on push/PR to `main` | Pending first run |
| 2 | Separate job builds linux/arm64 images, pushes to GHCR on merge | Pending first run |
| 3 | Pi pulls new images and applies EF migrations | Pending Pi install |
| 4 | Credentials only as Actions secrets, never committed or echoed | Done (no new secrets) |
| 5 | Workflow verified green end to end | Pending |

## Decision: pull on the Pi

The Pi pulls on a systemd timer, rather than CI pushing to it over SSH via Tailscale.

- Nothing inbound to the Pi, and no SSH key or Tailscale auth key stored in GitHub.
- CI holds only the built-in `GITHUB_TOKEN` (`packages: write`, image job only).
- Cost: up to ~5 minutes from merge to deploy, and a failed deploy shows on the
  Pi (`journalctl -u vaultbudget-pull`), not in the Actions run.

## Pipeline

```
PR / push to main ──> test   (ubuntu-24.04: dotnet build + dotnet test)
push to main only ──> image  (ubuntu-24.04-arm, native arm64, no QEMU)
                        ghcr.io/samyar112/vaultbudget-api:{main,<sha>}
                        ghcr.io/samyar112/vaultbudget-migrate:{main,<sha>}
Pi, every 5 min   ──> deploy/pull/pull.sh
                        compose pull → unchanged? exit
                        changed → compose up -d (migrate exits 0 → api recreated)
```

Third-party actions are pinned to commit SHAs. Images hold no configuration:
every secret arrives at runtime from the Pi's `.env` (see D2).

## One-time setup

1. **Make both packages public** after the first successful `image` run:
   GitHub → profile → Packages → `vaultbudget-api` → Package settings →
   Change visibility → Public. Repeat for `vaultbudget-migrate`. GHCR creates
   packages private by default; public lets the Pi pull without a token.
2. **On the Pi**, update the checkout and install the timer:

```bash
ssh devcraft@vaultpi
cd ~/vaultbudget && git switch main && git pull
sudo cp deploy/pull/vaultbudget-pull.{service,timer} /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl start vaultbudget-pull.service      # first pull + deploy, now
journalctl -u vaultbudget-pull -n 20 --no-pager
sudo systemctl enable --now vaultbudget-pull.timer
systemctl list-timers vaultbudget-pull.timer
```

The timer deploys new **images** only. A change to `compose.yaml`, `.env` or
the scripts under `deploy/` still needs `git pull` on the Pi.

## Rollback

```bash
echo "IMAGE_TAG=<older commit sha>" >> .env     # pin; images are tagged by sha
sudo docker compose up -d                        # (pull happens if not cached)
```

Remove the line to follow `:main` again. Migrations are not rolled back:
a schema change that is not backward-compatible needs a forward fix.

## Evidence

_To fill after the first run: Actions run link, packages listed, Pi journal
output, `/health` via the Funnel host._
