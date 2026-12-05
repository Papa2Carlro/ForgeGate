# First run (local)

Minimal path from zero to a working OpenAI-compatible gateway with tenant API key auth.

## 1. Prerequisites

- .NET 10 SDK
- Docker (Postgres)

## 2. Database

### Option A — Docker Compose (API + Postgres)

```bash
cp .env.example .env   # add OpenAI__ApiKey / XKiro__ApiKey / Admin__ApiKeyDigest as needed
docker compose up -d --build
docker compose --profile tools run --rm cli bootstrap --tenant default --email owner@local
```

API: `http://localhost:8080` (override with `FORGEGATE_API_PORT`). Migrations apply on startup when `DATABASE_AUTO_MIGRATE=true` (default in compose).

### Option B — Postgres only, API on the host

```bash
cp .env.example .env
docker compose up -d postgres
export FORGEGATE_DATABASE_URL='Host=localhost;Port=5432;Database=forgegate;Username=forgegate;Password=forgegate_dev'
```

## 3. Schema + first tenant key

```bash
dotnet run --project src/ForgeGate.Cli -- migrate
dotnet run --project src/ForgeGate.Cli -- bootstrap --tenant default --email owner@local
```

The bootstrap command prints a **`fg_...` key once**. Put it in your client as `Authorization: Bearer <key>`.

Re-run bootstrap with another `--key-name` to issue additional keys; tenant/user are not duplicated.

Alternative for dev only: `Database:AutoMigrate=true` (or `Database__AutoMigrate=true`) applies migrations when the API starts — **still run bootstrap once** for the first key.

## 4. Provider credentials (runtime)

Required for real upstream calls (never commit):

| Env | Purpose |
|---|---|
| `OpenAI__ApiKey` | OpenAI-compatible routes (`openai` provider) |
| `OpenAI__Endpoint` | optional, default OpenAI URL |
| `XKiro__ApiKey` | xKiro routes |
| `XKiro__Endpoint` | optional |

Routes are in `src/ForgeGate.Api/appsettings.json` under `Routing:Routes` (`RequestedModelAlias` = client `model` field).

## 5. Run API

```bash
dotnet run --project src/ForgeGate.Api --no-launch-profile
```

`--no-launch-profile` avoids launchSettings port overrides.

Health: `GET /health`. Models: `GET /v1/models` with the tenant key.

## 6. Smoke

```bash
export FG_KEY='<fg_... from bootstrap>'
curl -sS http://localhost:5000/health
curl -sS -H "Authorization: Bearer $FG_KEY" http://localhost:5000/v1/models
curl -sS -H "Authorization: Bearer $FG_KEY" -H 'Content-Type: application/json' \
  -d '{"model":"gpt-4","messages":[{"role":"user","content":"ping"}]}' \
  http://localhost:5000/v1/chat/completions
```

(Use the port Kestrel logs on startup if not 5000.)

## 7. Optional operator setup

| Feature | Config |
|---|---|
| Admin API (policy overrides) | `Admin__ApiKeyDigest` — see `Docs/engineering/config/gateway-runtime-options.md` |
| Tenant limits / allowlist | `Tenants:<id>:*` in config or admin API |
| Usage stats | `GET /v1/usage` (needs DB + traffic) |

## Known gaps (not blocking first chat)

- **Compose** does not run bootstrap automatically — run `cli bootstrap` once after the first `up`.
- **Admin UI** — `cd web/ForgeGate.Admin && npm run dev` (see that folder’s README); needs `Admin__ApiKeyDigest`.
- **Catalog ingestion** is opt-in (`Catalog:IngestionEnabled=true`, needs DB + `XKiro:ApiKey`); static `Routing` remains the source of routable models unless you map ingested models.
- **Tenant limits** are in-process only (single instance).
- **Extra API keys** — CLI `bootstrap --key-name …` or admin `POST /admin/v1/tenants/{id}/keys` (needs `Admin__ApiKeyDigest`).

See also: `Docs/engineering/config/gateway-runtime-options.md`.