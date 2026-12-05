# Gateway Runtime Options

Opt-in runtime settings of the API host. Every setting is configuration (`appsettings*.json`) or an environment variable (`__` replaces `:`, e.g. `Admin__ApiKeyDigest`). Defaults keep the gateway behaving as before: nothing here is required.

## Database

`ConnectionStrings:ForgeGate` or env `FORGEGATE_DATABASE_URL`. Without a database: no activity events are stored, `/v1/usage` returns zeros, admin policy endpoints return 503, activity cleanup is not started, **tenant API key auth does not work** (keys live in Postgres).

| Setting | Default | Meaning |
|---|---|---|
| `Database:AutoMigrate` | `false` | Apply EF migrations on API startup (dev convenience only). Prefer `dotnet run --project src/ForgeGate.Cli -- migrate`. |

First tenant/key: **`Docs/engineering/first-run.md`** (`ForgeGate.Cli bootstrap`).

## Correction loop (Agent Guard)

| Setting | Default | Meaning |
|---|---|---|
| `AgentGuard:CorrectionBudget` | `0` (disabled) | Correction attempts after a policy Deny. Recommended 1-5; negative fails at startup. See `Docs/decisions/correction-loop-framework.md`. |

## Catalog → logical model mapping

`Catalog:LogicalModelMap` = `{ "<providerId>": { "<native model id>": "<logical model id>" } }`. Explicit only: unmapped models keep no logical id and are not routable.

Optional background discovery (outbound HTTP to the provider catalog):

| Setting | Default | Meaning |
|---|---|---|
| `Catalog:IngestionEnabled` | `false` | When `true` (and DB configured), run periodic ingestion |
| `Catalog:IngestionRunOnStartup` | `true` | First ingest pass when the host starts |
| `Catalog:IngestionIntervalHours` | `24` | Repeat interval, > 0 |
| `Catalog:IngestionProviders` | `["xkiro"]` | Provider ids to ingest (today only `xkiro` is implemented) |

Requires `XKiro:ApiKey` for xKiro calls. Routing still uses `Routing:Routes`; ingestion updates `provider_models` and applies `LogicalModelMap`.

## Tenant policy

Per tenant, all members optional (missing = unrestricted):

| Setting (`Tenants:<tenantId>:`) | Meaning |
|---|---|
| `AllowedModels` | Logical model ids the tenant may use. Exact, case-sensitive match. Empty list = no model. |
| `MaxConcurrentRequests` | In-flight chat requests, >= 1. Held until the response ends (also streaming). |
| `RequestsPerMinute` | Requests started in any sliding 60 s window, >= 1. |

Denials: model → 403 `model_not_allowed`; concurrency → 429 `tenant_concurrency_limited`; rate → 429 `tenant_rate_limited` with `Retry-After`. A denial never consumes concurrency or rate budget. Counters are in-memory (reset on restart, not shared between instances).

Chat responses with a rate limit carry `X-RateLimit-Remaining`; every response carries `X-Request-Id` (= activity event `correlation_id`).

## Admin API (policy overrides)

| Setting | Default | Meaning |
|---|---|---|
| `Admin:ApiKeyDigest` | unset (API disabled, 401) | Lowercase hex SHA-256 of the admin key. The key itself is never stored. |
| `Admin:PolicyCacheSeconds` | `30` | Cache of stored policies. Cleared on write on the same instance; other instances catch up after this time. |

Create a key and digest: `KEY=$(openssl rand -base64 32 | tr -d '=+/'); printf %s "$KEY" | shasum -a 256 | cut -d' ' -f1`. Keep `$KEY`, configure the digest.

Endpoints (`Authorization: Bearer <admin key>`; tenant API keys do not work here and the admin key does not work on `/v1`):

- `GET /admin/v1/tenant-policies`
- `GET /admin/v1/tenants/{id}/policy` (effective policy; `stored` tells whether it comes from the database)
- `PUT /admin/v1/tenants/{id}/policy` body `{"allowed_models":[...]|null,"max_concurrent_requests":n|null,"requests_per_minute":n|null}`
- `DELETE /admin/v1/tenants/{id}/policy` (back to configuration)

- `GET /admin/v1/tenants/{id}/keys` — metadata (no digests)
- `POST /admin/v1/tenants/{id}/keys` body `{"name":"..."}` → `201` with `api_key` **once** (tenant must have an Owner from bootstrap)
- `DELETE /admin/v1/tenants/{id}/keys/{keyId}` — revoke

A stored policy replaces the configuration policy of that tenant as a whole (no member-wise merge). The tenant id is not checked for existence.

## Tenant-facing endpoints

- `GET /v1/models`: enabled logical models, filtered by the tenant allowlist.
- `GET /v1/usage?from=&to=`: own provider attempts by model/provider/failure category and Agent Guard decisions. Default last 24 h, max 90 days. Attempts are provider calls (failover/corrections add attempts), not requests. No token accounting.

## Activity

| Setting | Default | Meaning |
|---|---|---|
| `Retention:ActivityCleanupEnabled` | `true` | Background cleanup (365 days) when a database is configured. |
| `Retention:ActivityCleanupIntervalHours` | `24` | Cleanup interval, > 0. |

Events: `ChatProviderAttempt`, `AgentGuardDecision` (+ `CatalogDiscovery`). `detail` is a short non-sensitive `key=value` summary; never prompts, tool arguments, targets or credentials. `ActivityType` is persisted as int: never reorder or reuse values.

## Observability

| Setting | Default | Meaning |
|---|---|---|
| `Observability:MetricsEnabled` | `false` | Expose Prometheus scrape at `GET /metrics` (no auth; bind internally in production) |

When enabled: ASP.NET Core HTTP metrics plus `forgegate.provider.attempts` and `forgegate.chat.completions` counters.

## Diagnostics

`Diagnostics:LogRequestMetadata=true` logs POST `/v1` header names/values (credentials redacted) and body shape (counts/lengths only). For Session Resolver research (Slice 34); keep off otherwise.
