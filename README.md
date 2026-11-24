# ForgeGate

**An open-source LLM gateway and agent policy firewall.**

ForgeGate sits between your applications and LLM providers, providing a unified OpenAI-compatible API with built-in routing, failover, and deterministic policy enforcement for dangerous agent actions.

## Current Status

Gateway core is usable locally: OpenAI-compatible `/v1/chat/completions`, API key auth, routing/failover, Agent Guard on tool calls, tenant limits, `/v1/models`, `/v1/usage`, and admin policy API. See **[First run](Docs/engineering/first-run.md)** for setup.

## Intended Architecture

```
┌─────────────┐     ┌──────────────┐     ┌──────────────────┐
│   Clients    │────▶│  ForgeGate   │────▶│  LLM Providers   │
│  (OpenAI SDK)│     │  API Gateway │     │  (OpenAI, etc.)  │
└─────────────┘     └──────────────┘     └──────────────────┘
                          │
                    ┌─────┴──────┐
                    │  Policies  │
                    │  Routing   │
                    │  Audit Log │
                    └────────────┘
```

- **Domain** — Core types: providers, routes, policies, model aliases.
- **Application** — Use-case orchestration, service interfaces.
- **Infrastructure** — Persistence (EF Core / PostgreSQL), external integrations.
- **API** — ASP.NET Core HTTP layer, OpenAI-compatible endpoints.
- **Admin** — React + TypeScript + Vite management UI.

## Local Prerequisites

| Tool | Version |
|------|---------|
| .NET SDK | 10.0+ |
| Node.js | 22+ |
| Docker | 24+ |
| Docker Compose | v2+ |

## Getting Started

### Start PostgreSQL

```bash
cp .env.example .env   # edit if needed
docker compose up -d
```

### Build & Test

```bash
dotnet build
dotnet test --filter "FullyQualifiedName!~Infrastructure.Tests"
```

### Docker (API + Postgres)

```bash
cp .env.example .env   # provider + admin secrets
docker compose up -d --build
docker compose --profile tools run --rm cli bootstrap
```

### Host API + Docker Postgres

```bash
docker compose up -d postgres
export FORGEGATE_DATABASE_URL='Host=localhost;Port=5432;Database=forgegate;Username=forgegate;Password=forgegate_dev'
dotnet run --project src/ForgeGate.Cli -- migrate
dotnet run --project src/ForgeGate.Cli -- bootstrap
dotnet run --project src/ForgeGate.Api --no-launch-profile
```

Full steps (provider keys, curl smoke): **[Docs/engineering/first-run.md](Docs/engineering/first-run.md)**.

### Admin UI

```bash
cd web/ForgeGate.Admin
npm install
npm run dev
```

## ⚠️ Security

**Never commit provider credentials, API keys, connection strings with passwords, or any secrets.**

Use `.env` (git-ignored) for local development. Production secrets should be managed through environment variables or a secrets manager.

## License

[MIT](LICENSE)
