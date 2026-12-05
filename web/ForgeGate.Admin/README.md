# ForgeGate Admin (operator UI)

Minimal React UI for **tenant policies** and **API keys** via the admin API (`Authorization: Bearer` with the plaintext secret whose SHA-256 digest is in `Admin__ApiKeyDigest`).

## Run (development)

1. Start API + Postgres (e.g. `docker compose up -d --build`) and set `Admin__ApiKeyDigest`.
2. Bootstrap a tenant if needed: `docker compose --profile tools run --rm cli bootstrap`.
3. From this folder:

```bash
npm install
npm run dev
```

Open `http://localhost:5173`. Leave **API base** empty so Vite proxies `/admin` and `/health` to `http://localhost:8080` (override with `VITE_PROXY_TARGET`).

Use **Test** after pasting your admin plaintext secret.

## Build

```bash
npm run build
```

Static output in `dist/`. Serve behind the same origin as the API, or set **API base** to the public API URL (requires CORS on the API for browser calls).