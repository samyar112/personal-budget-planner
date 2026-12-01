# D3 — Vercel hosting, CORS and cookie policy

Runbook and evidence for issue #25. No secrets, cookie values or account
details belong here: this repository is public.

| # | Criterion | Status |
|---|---|---|
| 1 | Frontend deployed to Vercel, SPA rewrite via `frontend/vercel.json` | Done |
| 2 | Frontend calls `/api/*` on its own origin; Vercel forwards to the Funnel URL | Done in D5 (middleware, not a rewrite) |
| 3 | Auth cookies first-party, `HttpOnly`, `Secure`, `SameSite` chosen and justified | Done (section 2) |
| 4 | CORS reviewed; no wildcard origin | Done (section 3) |
| 5 | Register → login → dashboard verified in production | Done (browser, by the user) |
| 6 | Refresh token rotation verified through the proxy | Done (section 4) |

## 1. Request path

```
browser → vaultbudgetai.vercel.app/api/*      (same origin as the page)
        → frontend/middleware.ts on Vercel    (server-side fetch, adds edge headers)
        → https://vaultpi.tail213cb5.ts.net   (Tailscale Funnel)
        → api container
```

The browser never talks to `*.ts.net`. Every cookie the API sets comes back
through the middleware as a `Set-Cookie` on `vaultbudgetai.vercel.app`, so the
browser stores it as a **first-party, host-only** cookie for that host. The
issue's flag is avoided this way. Pointing the browser at the Funnel URL
directly would make the cookies third-party, and Safari and Chrome block those.

The issue says "rewrite". D5 replaced the rewrite with Vercel Routing
Middleware, because a rewrite cannot add the edge secret and client IP headers.
For cookies the effect is the same: the browser only ever sees one origin.

## 2. Cookie policy

Set in `backend/Services/AuthCookie.cs`, checked by
`ProxyAndCookieTests.AuthCookies_InProduction_AreLaxHttpOnlyAndSecure`:

| Cookie | Path | HttpOnly | Secure | SameSite |
|---|---|---|---|---|
| `vb_access_token` | `/` | yes | yes (not in Development) | Lax |
| `vb_refresh_token` | `/api/auth` | yes | yes (not in Development) | Lax |

**Why Lax**

- **Not None.** None is only needed for cross-site cookies, and there are
  none here. It would also mean third-party cookie handling plus a separate
  CSRF token.
- **Not Strict.** Strict drops cookies whenever the user arrives from another
  site: the email verification link, the return from Stripe Checkout, a
  bookmark opened from a mail client. The first page load would look signed
  out even though the user has a valid session.
- **What Lax still blocks.** Cookies are left off cross-site `POST`, `PUT`,
  `DELETE` and `fetch`/`XHR` requests. Those are the requests a CSRF attack
  needs.
- **The trade-off.** Lax still sends cookies on a cross-site top-level `GET`
  navigation. That is only safe while **no `GET` endpoint changes state**. The
  API keeps this rule: verification and password reset links open a frontend
  page, which then `POST`s the token. The one write on a `GET` is the session's
  last-seen time, used for idle sign-out. A cross-site navigation can only keep
  a session alive, never change user data.

The refresh cookie is scoped to `/api/auth`, so it travels only to the refresh
and logout endpoints and never on ordinary data requests.

## 3. CORS review

Policy in `backend/Program.cs`: `WithOrigins(Cors:AllowedOrigins)` plus
`AllowCredentials()`. In production `compose.yaml` sets both origin slots to
`FRONTEND_BASE_URL`, so the only allowed origin is
`https://vaultbudgetai.vercel.app`.

- **CORS does not affect normal traffic.** The browser's requests are
  same-origin (section 1), and the middleware's call to the Funnel is made on
  the server, where CORS does not apply. The policy only decides whether some
  *other* origin's page may read API responses.
- **No wildcard is possible.** ASP.NET Core does not allow a `*` origin
  together with `AllowCredentials()`. `CorsTests` also checks that an unlisted
  origin, a look-alike suffix (`vaultbudgetai.vercel.app.attacker.example`) and
  the dev origin `http://localhost:5173` all get no `Access-Control-Allow-*`
  headers in a production-shaped configuration. The tests failed when the
  policy was temporarily changed to `SetIsOriginAllowed(_ => true)`, so they
  do catch a loosened policy.
- **The allowed origin was kept, not removed.** Allowing no origins at all
  would be slightly stricter. It was not done: the config binder cannot express
  an empty list through env vars without a code change, and allowing our own
  origin gives nothing a same-origin request doesn't already have.
- **Vercel previews** use their own `*.vercel.app` hosts. Each preview runs its
  own middleware, so it is also same-origin, and its preview origin does not
  need to be on the list.

## 4. Refresh rotation through the proxy

Access tokens last 15 minutes. On a 401 the frontend makes one
`POST /api/auth/refresh` (`frontend/src/api/auth.ts`). Each refresh rotates the
token: the old one is revoked, with a 20-second grace window for concurrent
tabs. Replaying a rotated token after that window revokes the whole token
family (reuse detection), which signs out the session.

Steps (production, in the browser):

1. Sign in. In DevTools, open Application → Cookies and note the first and last
   few characters of `vb_refresh_token`.
2. Delete `vb_access_token` and reload the dashboard.
   - Expected: the Network tab shows `/api/auth/me` 401, then
     `/api/auth/refresh` 200, then a retry with 200. The dashboard loads, and
     `vb_refresh_token` has a **new** value with `HttpOnly`, `Secure`,
     `SameSite=Lax` and path `/api/auth`.
3. After more than 20 seconds, replay the old refresh token against the
   production origin:
   ```bash
   curl -s -o /dev/null -w '%{http_code}\n' -X POST \
     -H 'Cookie: vb_refresh_token=<old value>' \
     https://vaultbudgetai.vercel.app/api/auth/refresh
   ```
   - Expected: `401`.
4. Reload the dashboard.
   - Expected: signed out. The replay revoked the family, including the
     rotated token from step 2.

Result (2026-11-30, production, checked by the user in the browser): the
refresh token rotated to a new value, the replay of the old token returned
`401`, and the reload after it was signed out. Rotation and reuse detection
both work through the Vercel middleware.

Network tab for step 2: `me` 401 → `refresh` 200 → `me` 200, then `summary`,
`coverage` and `me` all 200. There was one refresh call, so the in-tab
single-flight guard held.
