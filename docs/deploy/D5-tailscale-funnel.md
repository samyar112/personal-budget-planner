# D5 — Public API via Tailscale Funnel

Runbook and evidence for issue #59. Each step lists what was done, why, and
the output that verified it. No secrets, IPs or keys belong here: this
repository is public.

| # | Criterion | Status |
|---|---|---|
| 1 | Funnel enabled for the API; stable `*.ts.net` HTTPS URL recorded | Done |
| 2 | No inbound ports opened on the home router | Done |
| 3 | Vercel forwards `/api/*` to the Funnel URL; browser only talks to Vercel | Done (middleware, not a rewrite; see step 4) |
| 4 | Forwarded headers correct behind Funnel and Vercel (scheme, client IP) | Done |
| 5 | Login rate limiting keys on the real client IP, not the proxy | Done |
| 6 | `GET /api/auth/me` returns 401 over HTTPS | Done |

## Request path

```
browser → vaultbudgetai.vercel.app/api/*      (same origin, first-party cookies)
        → frontend/middleware.ts on Vercel    (adds X-Edge-Client-Ip + X-Edge-Secret)
        → https://vaultpi.tail213cb5.ts.net   (Tailscale Funnel, TLS ends here)
        → 127.0.0.1:8080 → api container      (Docker publishes on loopback only)
```

The Funnel URL is public and is found by scanners within minutes (TLS
certificates are logged publicly). The API's own auth and rate limiting are
the defence, not the obscurity of the URL.

## 1. Enable Funnel

Funnel must first be allowed for the tailnet: the first run prints an
admin-console link that adds the `funnel` node attribute. Then:

```bash
sudo tailscale funnel --bg 8080
tailscale funnel status
```

```
# Funnel on:
#     - https://vaultpi.tail213cb5.ts.net
https://vaultpi.tail213cb5.ts.net (Funnel on)
|-- / proxy http://127.0.0.1:8080
```

`--bg` stores the config in tailscaled, so it survives a reboot. Funnel is an
outbound connection to Tailscale's relays: no router port forwarding.

The API's host filter must name the Funnel host, or every request is a 400.
In the Pi's `.env`:

```
API_ALLOWED_HOSTS='localhost;vaultpi;vaultpi.tail213cb5.ts.net'
```

## 2. Smoke test over HTTPS

From outside the tailnet path (`--resolve` to Funnel's public relay address):

```
/health       -> 200
/api/auth/me  -> 401
```

## 3. What Funnel forwards

Captured on the Pi with `tcpdump -i lo -A 'tcp dst port 8080'` while a client
sent a forged `X-Forwarded-For: 6.6.6.6` and `X-Forwarded-Proto: http`:

```
Tailscale-Funnel-Request: ?1
X-Forwarded-For: <the caller's real public IP>
X-Forwarded-Host: vaultpi.tail213cb5.ts.net
X-Forwarded-Proto: https
```

Funnel **overwrites** both headers. A direct caller cannot pick its IP or
scheme, so trusting exactly one hop (the Docker gateway, inside the default
`Proxy:KnownNetworks`) is safe.

Rate limit direct through Funnel: 10 bad logins → 401, the 11th → 429; a
request from a different source in the same window → 401.

## 4. Why Vercel uses middleware, not a rewrite

With a plain `vercel.json` rewrite, Funnel's peer is Vercel, so the API saw:

| Header | Value | Trustworthy? |
|---|---|---|
| `X-Forwarded-For` | a Vercel (AWS) address, different per request | Real, but not the user |
| `X-Real-Ip` | the client's forged value, passed through | No |
| `X-Vercel-Forwarded-For` | the real client IP | Only via Vercel; a direct caller can forge it |

Every user would have shared a handful of rate-limit buckets, so one attacker
could lock everyone out. Vercel's outbound IPs cannot be pinned, and a
`vercel.json` rewrite cannot add request headers.

**Fix:** `frontend/middleware.ts` proxies `/api/*` with `fetch` and adds the
client IP Vercel saw plus a shared secret. The API (`UseEdgeClientIp`, right
after `UseForwardedHeaders`) believes `X-Edge-Client-Ip` only when
`X-Edge-Secret` matches `Proxy:EdgeSecret` (constant-time compare), and drops
both headers either way. `Proxy:EdgeSecret` empty = off; otherwise at least
32 characters, checked at startup.

| Where | Name | Value |
|---|---|---|
| Pi `.env` | `PROXY_EDGE_SECRET` | `openssl rand -hex 32`, generated on the Pi |
| Vercel env (Production + Preview) | `EDGE_SECRET` | same value |

Without `EDGE_SECRET` the middleware answers 502 rather than forwarding
unsigned requests. **Rotating:** change both, redeploy Vercel, then
`docker compose up -d api` on the Pi.

Verified on the Pi: a direct Funnel caller sending a guessed secret and a
different `X-Edge-Client-Ip` / `X-Vercel-Forwarded-For` on each attempt →
10 × 401, then 429.

## 5. Through Vercel

`EDGE_SECRET` set with the Vercel CLI, value piped from the Pi's `.env`
(never printed):

```bash
ssh vaultpi 'grep "^PROXY_EDGE_SECRET=" ~/vaultbudget/.env | cut -d= -f2-' | tr -d '\n' \
  | vercel env add EDGE_SECRET production --project vaultbudgetai --sensitive   # and: preview
```

A deployment built before the variable existed answers 502 `The API proxy
is not configured.`: redeploy after changing it.

Captured on the Pi through the preview, while the client also sent forged
`X-Edge-Client-Ip`, `X-Edge-Secret` and `X-Vercel-Forwarded-For`:

```
X-Edge-Client-Ip: <the caller's real public IP>
X-Edge-Secret: <64 chars, redacted>
X-Forwarded-For: <a Vercel edge address>
X-Vercel-Forwarded-For: <the caller's real public IP>
```

Vercel overwrites `X-Vercel-Forwarded-For` and the middleware overwrites the
edge headers, so the forged values never arrive.

Rate limit through Vercel: 10 bad logins → 401, the 11th → 429, although the
edge address changed between requests. The same client calling Funnel
directly in the same window → 429: both paths share the real-IP bucket.
`/api/auth/me` through Vercel → 401.

## Not done here

- Vercel `VITE_API_BASE_URL` for same-origin calls, cookies, CORS and the
  register → login → dashboard round-trip: D3 (#25).
- A Vercel firewall rate-limit rule would drop abuse before it reaches the Pi,
  but cannot replace the API's limit: the Funnel URL bypasses Vercel.
