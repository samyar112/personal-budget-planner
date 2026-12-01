# D6 — Encrypted Postgres backups and tested restore

Runbook and evidence for issue #60. No secrets, IPs or keys belong here: this
repository is public.

| # | Criterion | Status |
|---|---|---|
| 1 | `pg_dump` of the database, encrypted before it leaves the Pi | Verified on a test stack; prod pending. Run by hand, not nightly (decision below) |
| 2 | Encrypted dumps stored off the Pi | The Mac, `~/VaultBudgetBackups` |
| 3 | Retention policy defined | 7 daily + 4 weekly, pruned by the script |
| 4 | Restore into a fresh Postgres container, row counts verified | Verified on a test stack; prod pending |
| 5 | Backup failure is visible | `backup FAILED`, non-zero exit, no partial file kept |

## How it works

```
Pi:  pg_dump -Fc | age -r <public key>     plaintext exists only in this pipe
       → SSH →
Mac: ~/VaultBudgetBackups/vaultbudget-<UTC>.dump.age   ciphertext only
```

The private key is only in the password manager: not on the Pi, not on the
Mac, not in the repo. Neither machine can read the backups on its own.

```
deploy/backup/mac-backup.sh     run on the Mac: pull, check, save, prune
deploy/backup/restore-test.sh   run on the Mac: decrypt, restore into a throwaway container, count, diff
deploy/backup/row-counts.sql    exact row count per table, for the live and restored copies
```

## One-time setup

```bash
# Pi
sudo apt install age

# Mac (brew install age)
age-keygen        # prints the public key and the private key to the terminal
```

Save the whole `age-keygen` output in the password manager. The public key
(`age1…`) is what the backup script needs; it is not secret.

## Taking a backup (Mac)

```bash
BACKUP_AGE_RECIPIENT=age1… deploy/backup/mac-backup.sh
```

It checks what it can without the private key: the file starts with the age
header and is over 1 KB. Then it prunes: everything under 7 days stays, plus
the newest backup of each ISO week under 28 days.

## Restore test (Mac)

Copy the private key from the password manager, then:

```bash
ssh devcraft@vaultpi 'cd ~/vaultbudget && sudo docker compose exec -T postgres psql -U postgres -d vaultbudget -At' \
  < deploy/backup/row-counts.sql > /tmp/live-counts.txt
deploy/backup/restore-test.sh "$(ls -t ~/VaultBudgetBackups/*.age | head -1)" <(pbpaste) /tmp/live-counts.txt
rm /tmp/live-counts.txt; pbcopy < /dev/null
```

`<(pbpaste)` hands the key to `age` through a pipe, so it never lands on
disk. Run it right after a backup; if a user acted in between, counts can
differ by a row, so take a new backup and repeat.

## Evidence: rehearsal on the Mac

A throwaway Compose project with the real `compose.yaml`, all 24 migrations,
and 25 users inserted as `vaultbudget_app`. `ssh` and `sudo` were stubbed to
run the remote command locally; everything else was real.

```
mac-backup.sh       saved vaultbudget-20261201T053432Z.dump.age (37936 bytes)   backup OK, exit 0
file header         age-encryption.org/v1
seeded emails in ciphertext   0
restore-test.sh     row counts match (13 tables)   Users 25, __EFMigrationsHistory 24
```

Retention: 40 fake backups dated 1–40 days back plus today's 2 → 31 pruned,
11 kept: today's 2, days 1–6, then days 8, 15, 22 (one per older ISO week).

| Failure | Output | Exit |
|---|---|---|
| Postgres container stopped | `service "postgres" is not running` / `backup FAILED (exit 1) at line 28` | 1, no partial file |
| Pi path wrong | `cd: … No such file or directory` / `backup FAILED` | 1 |
| Public key not set | `BACKUP_AGE_RECIPIENT: set BACKUP_AGE_RECIPIENT to the age1... public key` | 1 |
| Wrong private key | `pg_restore: error: input file is too short` | 1 |
| Expected counts differ | diff shown, `row counts DIFFER` | 1 |

## Decisions an interviewer would push on

- **Manual runs, not a schedule.** The owner chose simplicity over automation.
  The cost is the recovery point: data since the last manual run is lost
  with the SD card. A launchd job would remove that gap.
- **The Mac pulls; the Pi does not push.** The Pi can't reach a sleeping
  laptop, and this way the Pi holds no credentials for anything.
- **age with a public key, not a passphrase.** Encryption happens on the Pi
  without the Pi ever being able to decrypt.
- **Private key only in the password manager.** It keeps the key away from
  the backups, as the issue requires. Lose the password manager entry and every
  backup is unreadable.
- **One copy, at home.** A fire or burglary can take the Pi and the Mac
  together. Time Machine, or copying the ciphertext to any cloud drive,
  adds an off-site copy at no risk, since it is encrypted.
- **Logical `pg_dump`, roles not included.** Portable and consistent without
  stopping Postgres; `01-roles.sh` recreates the roles on an empty volume.
