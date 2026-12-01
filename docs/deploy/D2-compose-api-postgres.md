# D2 — API and Postgres in Docker Compose on the Pi

Runbook and evidence for issue #24. Each step lists what was done, why, and
the output that verified it. No secrets, IPs or keys belong here: this
repository is public.

| # | Criterion | Status |
|---|---|---|
| 1 | `backend/Dockerfile` builds a linux/arm64 image of the API | Done (Mac, arm64) |
| 2 | `compose.yaml`: `api` + `postgres:18`, named volume, Postgres not exposed | Done |
| 3 | Log rotation (`max-size`, `max-file`) on every service | Done |
| 4 | Secrets only from a git-ignored `.env` on the Pi | Done locally; Pi pending |
| 5 | EF migrations applied against the containerised database | Done locally; Pi pending |
| 6 | Containers restart after a Pi reboot | Pi pending |
| 7 | `GET /health` from the Pi; register + login round-trip | Pi pending |

## Layout

```
compose.yaml                         postgres, migrate (one-shot), api
.env.example                         every variable compose reads; copy to .env
backend/Dockerfile                   targets: final (API), migrate (EF bundle)
deploy/postgres/init/01-roles.sh     creates the owner and app roles on first boot
```

Start order: `postgres` (healthy via `pg_isready`) → `migrate` (exits 0) →
`api`. After a reboot Docker's restart policy brings back `postgres` and
`api` directly; `migrate` is `restart: "no"` and only runs on
`docker compose up` or `docker compose run --rm migrate`.

## Database roles (least privilege)

| Role | Used by | Can |
|---|---|---|
| `postgres` | nobody at runtime; admin `psql` only | everything |
| `vaultbudget_owner` | `migrate` | owns schema `public`; DDL |
| `vaultbudget_app` | `api` | `SELECT/INSERT/UPDATE/DELETE` on tables, sequences; no DDL |

The init script runs **only when the data volume is empty**. Changing a role
password later is a manual step:

```bash
docker compose exec postgres psql -U postgres -d vaultbudget \
  -c "\password vaultbudget_app"     # then update .env and: docker compose up -d api
```

Each service gets only the variables it needs (explicit `environment:`, no
`env_file`), so the API container never holds the superuser or owner password.

## 1. Build and smoke-test on the Mac (arm64)

**Done.** Built both targets, then ran the stack under a throwaway project
name with generated, non-real values:

```
vaultbudget-migrate 450MB
vaultbudget-api     417MB

migrate   Exited (0)        Applying migration '20261130235921_AddAccountSource' ... Done.
postgres  Up (healthy)
api       Up                Hosting environment: Production

GET http://localhost:8080/health          {"status":"ok"} 200
GET http://localhost:8080/api/auth/me     401
GET /health with Host: evil.example       400 (host filtering)
```

Privilege checks:

```
__EFMigrationsHistory rows        24
public tables owned by            vaultbudget_owner (13)
vaultbudget_owner / _app          rolsuper=f rolcreaterole=f rolcreatedb=f
app INSERT on "Users"             t
app CREATE on schema public       f
app: create table x(i int)        ERROR: permission denied for schema public
second migrate run                No migrations were applied. The database is already up to date.
```

Secret checks: every password/key value from the test `.env` grepped against
`docker compose logs` (0 hits); `docker image inspect` env holds no secret;
`docker history` has no secret in any layer; both images run as `uid=1654(app)`;
`appsettings.Development.json` is excluded by `.dockerignore`.

## 2. Code onto the Pi

```bash
ssh devcraft@vaultpi
git clone https://github.com/<owner>/personal-budget-planner.git ~/vaultbudget
cd ~/vaultbudget && git switch <branch-or-main>
```

## 3. `.env` on the Pi

```bash
cp .env.example .env && chmod 600 .env && nano .env
openssl rand -base64 32   # POSTGRES_PASSWORD, PLAID_TOKEN_ENCRYPTION_KEY
openssl rand -hex 32      # VAULTBUDGET_OWNER_PASSWORD, VAULTBUDGET_APP_PASSWORD
openssl rand -base64 48   # JWT_KEY
```

Role passwords are hex because they sit inside a `;`-separated connection
string. A Gmail app password contains spaces: wrap it in single quotes.

## 4. Build and start

The user is not in the `docker` group (D1), so Compose runs under `sudo`.

```bash
sudo docker compose up -d --build
sudo docker compose ps -a
sudo docker compose logs migrate | tail -3
curl -s http://localhost:8080/health
```

## 5. Reboot test

```bash
sudo reboot
# reconnect
sudo docker compose ps          # postgres + api Up, migrate not restarted
curl -s http://localhost:8080/health
```

## 6. Register + login round-trip

Through an SSH tunnel from the Mac, so the API stays on the Pi's loopback:

```bash
ssh -L 8080:localhost:8080 devcraft@vaultpi
# then register, verify the emailed code, and log in against http://localhost:8080
```

## Problems and fixes

| Problem | Fix |
|---|---|
| `curl http://127.0.0.1:8080/health` returned 400 "Invalid Hostname" | Working as designed: production host filtering. Use `localhost`, or add the host to `API_ALLOWED_HOSTS` |
| `AccountPurgeWorker` threw `API key cannot be the empty string` with Stripe blank | Pre-existing: billing validation allows "unconfigured", but the purge job always builds a `StripeClient`. Stripe vars made required in compose; code fix is a separate issue |
| `appsettings.json` CORS array has two localhost entries; env vars override by index | Set `Cors__AllowedOrigins__0` and `__1` to the frontend URL. Reviewed properly in D3 |
| Stale Azure-era `backend/Dockerfile` ran as root with no migration path | Rewritten: non-root, `final` + `migrate` targets |

## Decisions an interviewer would push on

- **Migrations as a one-shot bundle job, not `Database.Migrate()` on start.**
  The API would need DDL rights, and two instances starting together would race
  (EF 10 takes a lock, but the privilege point stands). Cost: one more service.
- **Two application roles, not one.** A SQL injection or compromised API
  can read and change data but cannot drop or alter tables.
- **Secrets as environment variables, not Docker secrets files.** Visible
  through `docker inspect` to anyone with Docker access, which on this host
  is root only (user not in the `docker` group). Files under `/run/secrets`
  would need code changes to read; not worth it for one host.
- **Build on the Pi, no registry.** No credentials to manage; slower first build.
- **API bound to `127.0.0.1:8080`.** Docker's published ports bypass `ufw`;
  binding to loopback keeps it private until Funnel (D5) proxies it.
