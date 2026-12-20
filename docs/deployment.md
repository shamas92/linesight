# LineSight deployment

Deployments serve the synthetic demo plus the public UCI SECOM real-data summary (CC BY 4.0). Demo credentials are published on
purpose and must never be reused for anything real.

## Option 1: Docker Compose (local, full stack)

```bash
docker compose -f infra/docker-compose.yml up --build
```

- Dashboard: http://localhost:5173
- API: http://localhost:5080 (`/swagger`, `/health/live`, `/health/ready`, `/metrics`)
- PostgreSQL: localhost:5432 (local-only placeholder password; override it)

The web container's nginx proxies same-origin `/api` to the API service, so
the browser never needs a cross-origin API URL.

## Option 2: Published GHCR images

Pushes to `main` and `v*` tags publish:

- `ghcr.io/shamas92/linesight-api` (`latest`, `sha-<commit>`, version tags)
- `ghcr.io/shamas92/linesight-web` (`latest`, `sha-<commit>`, version tags)

Run them anywhere Docker runs, with PostgreSQL alongside and the environment
variables below. The web image listens on `$PORT` (default 80) and proxies
`/api` to `$API_UPSTREAM` (default `http://api:8080`).

## Option 3: Render blueprint

`render.yaml` defines a Docker API service, a Docker web service and a
PostgreSQL database, with auth enabled for the synthetic demo users and a
Render-generated signing key. Before relying on it, confirm in the Render
dashboard: free-plan availability and expiry/sleep behaviour, the API
service's internal hostname/port for `API_UPSTREAM`, and the generated
signing key. If the API is unreachable, the dashboard falls back to its
built-in synthetic dataset and labels itself "Demo fallback".

## Option 4: Static web demo (Vercel or similar)

Build `apps/web` as a static site. Without a reachable API the dashboard
runs entirely on its built-in synthetic demo data, clearly labelled. Set
`VITE_API_BASE_URL` at build time only if a public API origin exists.

## Environment variables

| Variable | Purpose |
|---|---|
| `ConnectionStrings__LineSight` | PostgreSQL connection string; unset = in-memory synthetic data |
| `ASPNETCORE_URLS` | API bind address, e.g. `http://+:10000` on Render |
| `Auth__Enabled` | `true` to require JWT login and role checks |
| `Auth__SigningKey` | JWT signing secret; generate per deployment, never commit |
| `Auth__Users__N__Username` / `__PasswordHash` / `__Role` | Config users; hash format `pbkdf2-sha256$iterations$saltB64$hashB64`; roles Viewer/Operator/Admin |
| `PORT` | Web container listen port (default 80) |
| `API_UPSTREAM` | Web nginx `/api` proxy target including scheme (default `http://api:8080`) |
| `LINESIGHT_DATA_MODE` / `LINESIGHT_SYNTHETIC_DATA` | Synthetic-data labelling |

## Demo credentials (synthetic deployment only)

| Username | Password | Role |
|---|---|---|
| `viewer` | `viewer-demo` | Viewer |
| `operator` | `operator-demo` | Operator |
| `admin` | `admin-demo` | Admin |

These are public by design and protect invented data. Do not reuse them.

## Health, metrics and load smoke

- `GET /health/live` — process liveness
- `GET /health/ready` — readiness, including database check when configured
- `GET /metrics` — Prometheus text metrics
- Responses carry `X-Correlation-Id` for log tracing

```bash
python scripts/load_smoke.py --base-url http://127.0.0.1:5080 \
  --requests 200 --concurrency 10
```

The script fails if the error rate exceeds 1% or p95 latency exceeds
2000 ms (both configurable). CI runs it against the in-memory API on every
push.
