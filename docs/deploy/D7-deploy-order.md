# D7 — Deploy order: the API and the web app go live at different times

Issue #168.

## Why it matters

A merge to `main` goes live in two halves:

| Half | How | Roughly live after |
|---|---|---|
| Web (Vercel) | Vercel builds on push | 1–2 minutes |
| API (Pi) | CI builds the image, then the Pi's pull timer picks it up (see [CI1](CI1-ghcr-pull.md)) | 5–10 minutes |

In between, the new web app talks to the old API. A failed pull or a rollback
(`IMAGE_TAG`) makes that window last longer.

## Rule

1. **API changes are additive.** Add endpoints and fields. Do not remove,
   rename or change the meaning of anything the live web app uses.
2. **The web app tolerates the previous API.** A new field may be missing and a
   new endpoint may answer 404. Neither may break the page.
3. **The backend ships first.** When a web change depends on an API change,
   merge the API pull request, confirm it is live, then merge the web one.
4. **Removing something takes two releases.** First stop using it in the web
   app, then remove it from the API in a later merge.

Migrations follow rule 1 too: they are not rolled back.

The Pi timer only deploys new images. A change to `compose.yaml`, `.env` or
`deploy/` also needs a `git pull` on the Pi (see CI1).

## Is the API on the latest commit?

```bash
curl -s https://vaultbudgetai.vercel.app/api/version   # "commit": the API's SHA
git rev-parse origin/main                              # after git fetch
```

`/health` reports the same SHA (`{"status":"ok","commit":"<sha>"}`) when asked
on the API host itself (`curl -s http://localhost:8080/health` on the Pi). A
build made outside CI reports `dev`.

## Decision: no automation for now

#168 listed two more options. Neither is implemented:

- **Gate the Vercel deploy on the API** (option 2). It couples the two
  pipelines, and a Pi that is offline would block every web deploy.
- **Trigger the Pi pull from CI** (option 3). It needs something inbound to the
  Pi, which CI1 deliberately avoids, and it only shortens the window.

Revisit if the rule above is broken in practice.
