# ProcessLens API

ASP.NET Core 8 minimal API for ProcessLens, a synthetic equipment-data and statistical process control (SPC) flagship project.

> **Data notice:** every equipment item, sensor, lot, measurement, alert, and simulation in this API is synthetic. The project does not contain or imply real factory, fab, customer, or production data.

## Current foundation

- Domain models for equipment, sensors, measurements, lots, alerts, audit events, and simulation runs
- Seeded in-memory repository behind `IProcessLensRepository`
- Deterministic synthetic simulation scenarios:
  - `Normal`
  - `Drift`
  - `Shift`
  - `Spike`
  - `MissingData`
- SPC evaluation for:
  - values outside specification limits
  - points beyond three-sigma control limits
  - eight consecutive points on one side of the mean
  - six consecutive increasing or decreasing points
  - Cp/Cpk process-capability calculation
- OpenAPI/Swagger UI
- CORS for local frontend development on ports 3000 and 5173
- ProblemDetails-style validation and not-found responses
- xUnit unit and endpoint tests in `../../tests/api`

PostgreSQL and EF Core are intentionally **not** included yet. The repository interface is the persistence boundary for that next step; the current implementation does not pretend to be a database.

## Run locally

Prerequisite: .NET 8 SDK.

```bash
cd apps/api
dotnet restore
dotnet run
```

By default, ASP.NET Core prints the local URL when the API starts. Open:

```text
/swagger
```

To choose a predictable local port:

```bash
dotnet run --urls http://localhost:5080
```

Then visit `http://localhost:5080/swagger`.

## Endpoints

| Method | Route | Purpose |
|---|---|---|
| `GET` | `/health` | Service health and synthetic-data mode |
| `GET` | `/health/live` / `/health/ready` | Liveness and readiness (repository/PostgreSQL) |
| `GET` | `/metrics` | Prometheus text metrics |
| `POST` | `/api/auth/login` | Log in and receive a Bearer JWT |
| `GET` | `/api/auth/me` | Current user and whether auth is enabled |
| `GET` | `/api/equipment` | List synthetic equipment with sensors and summary counts |
| `GET` | `/api/equipment/{id}` | Get one equipment item |
| `GET` | `/api/measurements` | Query measurements by equipment, sensor, lot, time range, and `take` |
| `GET` | `/api/alerts` | Query alerts by equipment, severity, acknowledged state, and `take` |
| `POST` | `/api/simulations/run` | Generate deterministic synthetic measurements and SPC alerts |
| `GET` | `/api/dashboard` | Dashboard data with equipment, lot, recipe, shift and scenario filters |
| `GET` | `/api/lots` / `/api/lots/{id}` | Lot summaries and lot drill-down |
| `GET` | `/api/equipment/{id}/detail` | Equipment drill-down with recent measurements, alerts and audit events |
| `POST` | `/api/alerts/{id}/acknowledge` | Acknowledge an alert with operator name and optional comment |
| `GET` | `/api/audit-events` | Query the audit trail |
| `GET` | `/api/exports/measurements` | Export measurements as CSV, JSON or KNIME-compatible CSV |
| `POST` | `/api/measurements/batch` | Idempotent synthetic measurement ingestion |

### Measurement query example

```http
GET /api/measurements?take=50
```

Optional filters:

- `equipmentId`
- `sensorId`
- `lotId`
- `from`
- `to`
- `take` from 1 to 500

### Alert query example

```http
GET /api/alerts?severity=Warning&acknowledged=false&take=50
```

### Simulation example

```http
POST /api/simulations/run
Content-Type: application/json

{
  "scenario": "Drift",
  "points": 60,
  "seed": 42
}
```

`equipmentId`, `sensorId`, and `startTime` are optional. If no sensor is supplied, the API uses the first sensor for the selected equipment, or the first seeded sensor overall. `points` must be between 1 and 500.

The response contains the generated measurements and any SPC alerts. The run is also recorded in the in-memory audit log.

## Tests

From the repository root:

```bash
dotnet test tests/api/ProcessLens.Api.Tests.csproj
```

The tests cover SPC calculations and rules, seeded repository filtering, deterministic simulation behavior, validation, alert generation, audit recording, and HTTP endpoint behavior through `WebApplicationFactory`.

## Architecture

```text
apps/api/
├── Contracts/       HTTP request and response DTOs
├── Data/            Repository interface and seeded in-memory implementation
├── Domain/          Equipment/SPC domain models and evaluator
├── Services/        Synthetic simulation use case
└── Program.cs       Minimal API composition and endpoints

tests/api/           xUnit unit and endpoint tests
```

## Planned next steps

1. Add authentication and role-based authorization.
2. Deploy the synthetic demo with health, logs, metrics and traces.
3. Add a load smoke test and architecture decision records.
4. Add coverage reporting.


## Authentication and roles

Auth is disabled by default for the local synthetic demo. In that mode
`POST /api/auth/login` issues a `demo-operator` (Operator) token and
`GET /api/auth/me` returns `{ "authEnabled": false, ... }` so the UI flow is
uniform; it is not a security boundary.

For a shared deployment set:

```json
"Auth": {
  "Enabled": true,
  "SigningKey": "at-least-32-characters-from-a-secret-store",
  "Users": [
    { "Username": "viewer", "PasswordHash": "pbkdf2-sha256$210000$<saltBase64>$<hashBase64>", "Role": "Viewer" },
    { "Username": "operator", "PasswordHash": "pbkdf2-sha256$210000$<saltBase64>$<hashBase64>", "Role": "Operator" },
    { "Username": "admin", "PasswordHash": "pbkdf2-sha256$210000$<saltBase64>$<hashBase64>", "Role": "Admin" }
  ]
}
```

Environment-variable form: `Auth__Enabled=true`, `Auth__SigningKey=...`,
`Auth__Users__0__Username=...`, `Auth__Users__0__PasswordHash=...`,
`Auth__Users__0__Role=Operator`. Startup fails if auth is enabled without a
signing key of at least 32 characters. Password hashes are
PBKDF2-HMAC-SHA256 (`PasswordHasher.Hash` generates the stored format); never
put plaintext passwords in configuration.

Roles: Viewer can read (`GET /api/*`); Operator can also acknowledge alerts
(the actor is taken from the token) and ingest measurement batches; Admin can
also run simulations. `/health*`, `/metrics`, Swagger and login are public.
401/403 responses are ProblemDetails JSON.

## Observability

Every response carries `X-Correlation-ID` (a sanitized client value is echoed,
otherwise a GUID is generated) and each request is logged with method, path,
status, duration and correlation ID. `GET /metrics` returns Prometheus text
(`processlens_http_requests_total`, duration histogram,
`processlens_alerts_open`, `processlens_measurements_total`,
`processlens_uptime_seconds`); repository-derived gauges use the existing
500-item query cap.
