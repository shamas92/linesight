# LineSight case study

## Problem

Manufacturing and equipment-data teams need software that collects sensor
measurements, detects process drift early, and gives operators evidence they
can act on: control limits, rule violations, acknowledgement and an audit
trail. LineSight is a synthetic-data platform built to demonstrate that
software end to end. It contains no real factory data and claims none.

## Architecture

- **ASP.NET Core API (C#)** — equipment, sensors, lots, measurements, alerts,
  audit events, idempotent batch ingestion, JWT auth with Viewer/Operator/
  Admin roles, health/metrics endpoints, CSV/JSON/KNIME exports.
- **PostgreSQL + EF Core** — checked-in migrations applied on startup,
  seeded synthetic dataset, transactional ingestion with idempotency keys
  and canonical request fingerprints; in-memory fallback for local demos.
- **Python analytics package** — dependency-free deterministic simulator
  (normal, drift, spike, stuck sensor, missing/late readings) and SPC maths:
  Shewhart limits, Cp/Cpk, Western Electric/Nelson-style rule checks.
- **React + TypeScript dashboard** — SPC chart with control limits, equipment
  and lot drill-down, recipe/shift filters, alert acknowledgement with
  comments, audit trail panel, exports, labelled demo-data fallback.
- **Delivery** — Docker Compose stack, GHCR image publishing, Render
  blueprint, GitHub Actions CI.

Design decisions are recorded as ADRs in [docs/adr](adr/).

## Testing and CI evidence

Every push runs GitHub Actions with jobs for Python analytics, .NET API,
PostgreSQL Testcontainers integration, web, Compose/image builds and a load
smoke test:

- Python unit tests: 64
- Playwright end-to-end tests: 8
- xUnit API tests plus PostgreSQL Testcontainers integration tests
  (migrations, seeding, idempotent ingestion replay, acknowledgement
  persistence)
- Load smoke: 200 dashboard requests at concurrency 10, failing on
  >1% errors or p95 > 2000 ms

## Honest limitations

- All data is synthetic; nothing here validates a real process.
- Auth is config-driven demo identity (PBKDF2 hashes, JWT), not an IdP.
- Metrics are in-process Prometheus counters; no tracing backend or
  long-term retention.
- The deployed demo depends on free-tier hosting behaviour (sleep/expiry);
  the dashboard's labelled demo fallback covers API outages.
- Counts above are current at the v0.4 milestone and will drift as tests
  are added; CI is the source of truth.


Live full-stack demo: https://linesight-web.onrender.com (API + PostgreSQL on Render free tier; synthetic demo login operator/operator-demo). Static demo: https://linesight-zeta.vercel.app
