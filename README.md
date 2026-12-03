# VaultBudget AI

A privacy-first personal finance app. Bank transactions (via Plaid) and uploaded
PDF statements go into one ledger. The ledger feeds the dashboard, spending
charts, budgets, recurring-payment detection, a financial health score and AI
budgeting tips. Names, account numbers and other identifying data are stripped
before anything is sent to the AI, and you can review the exact payload first.

**Live:** https://vaultbudgetai.vercel.app

## Stack

| Layer | Tech |
|---|---|
| API | .NET 10, ASP.NET Core controllers, EF Core 10 + Npgsql |
| Web | React 19, TypeScript, Vite, Bootstrap 5 |
| Database | PostgreSQL 18 |
| Auth | JWT in HttpOnly cookies, Google sign-in, email codes |
| Services | Plaid, Stripe, OpenRouter (AI), SMTP |
| Hosting | API + Postgres in Docker on a Raspberry Pi behind Tailscale Funnel; web on Vercel |

```
backend/          API: Controllers, Services, DTOs, Models, Data, Migrations
backend.Tests/    xUnit integration tests
frontend/         React app
deploy/, docs/    Production setup and deploy notes
```

## Run locally

**Prerequisites:** .NET SDK 10, Node 22+, PostgreSQL 18, and `dotnet-ef`
(`dotnet tool install --global dotnet-ef`).

1. **Configure the API.** Copy `backend/appsettings.Development.json.example`
   to `backend/appsettings.Development.json` (git-ignored) and fill in:
   - `ConnectionStrings:DefaultConnection`: your local Postgres
   - `Jwt:Key`: output of `openssl rand -base64 48`
   - `Plaid:TokenEncryptionKey`: output of `openssl rand -base64 32`
   - Plaid sandbox, Google client ID, SMTP and Stripe test keys from each
     provider's dashboard. `AiAdvisor:ApiKey` can stay empty, which falls back
     to template tips.

2. **Configure the web app.** Copy `frontend/.env.example` to `frontend/.env`
   and set `VITE_GOOGLE_CLIENT_ID`.

3. **Create the database and start the API** (http://localhost:5211):
   ```bash
   dotnet ef database update --project backend
   dotnet run --project backend
   ```

4. **Start the web app** (http://localhost:5173):
   ```bash
   cd frontend
   npm install
   npm run dev
   ```

API docs are served in Development at http://localhost:5211/scalar.

## Tests and checks

```bash
dotnet test VaultBudget.slnx
cd frontend && npm run lint && npm run build
```

## Deployment

Production runs from `compose.yaml` with secrets in a git-ignored `.env`
(see `.env.example`). CI publishes images to GHCR on merge to `main`, and the
Pi pulls them on a timer. Step-by-step notes are in [`docs/deploy/`](docs/deploy/).
