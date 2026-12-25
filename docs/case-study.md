# LineSight case study

## Problem

Manufacturing and equipment-data teams need software that collects sensor
measurements, detects process drift early, and gives operators evidence they
can act on: control limits, rule violations, acknowledgement and an audit
trail. LineSight has two labelled modes: a synthetic live simulation, and
a real-data mode on the public UCI SECOM semiconductor dataset (1,567
units, 590 anonymized sensors, 104 failures; CC BY 4.0).

## Architecture

- **ASP.NET Core API (C#)** — equipment, sensors, lots, measurements, alerts,
  audit events, idempotent batch ingestion, JWT auth with Viewer/Operator/
  Admin roles, health/metrics endpoints, CSV/JSON/KNIME exports.
- **PostgreSQL + EF Core** — checked-in migrations applied on startup,
  seeded synthetic dataset, transactional ingestion with idempotency keys
  and canonical request fingerprints; in-memory fallback for local demos.
- **Python analytics package** — dependency-free deterministic simulator
  (normal, drift, spike, stuck sensor, missing/late readings), SPC maths
  (Shewhart limits, Cp/Cpk, Western Electric/Nelson-style rule checks) and
  the SECOM real-data pipeline (cleaning, sensor ranking, chronological
  failure-prediction model) behind the checked-in summary JSON.
- **React + TypeScript dashboard** — SPC chart with control limits, equipment
  and lot drill-down, recipe/shift filters, alert acknowledgement with
  comments, audit trail panel, exports, labelled demo-data fallback, and a
  real-data panel showing the SECOM summary with CC BY 4.0 attribution.
- **Delivery** — Docker Compose stack, GHCR image publishing, Render
  blueprint, GitHub Actions CI.

Design decisions are recorded as ADRs in [docs/adr](adr/).

## Testing and CI evidence

Every push runs GitHub Actions with jobs for Python analytics, .NET API,
PostgreSQL Testcontainers integration, web, Compose/image builds and a load
smoke test:

- Python unit tests: 68
- Playwright end-to-end tests: 19
- xUnit API tests plus PostgreSQL Testcontainers integration tests
  (migrations, seeding, idempotent ingestion replay, acknowledgement
  persistence)
- Load smoke: 200 dashboard requests at concurrency 10, failing on
  >1% errors or p95 > 2000 ms

## Honest limitations

- Demo mode is synthetic. Real-data mode uses one public 2008 dataset with anonymized sensors; it validates the analysis approach, not a current production process.
- Auth is config-driven demo identity (PBKDF2 hashes, JWT), not an IdP.
- Metrics are in-process Prometheus counters; no tracing backend or
  long-term retention.
- The deployed demo depends on free-tier hosting behaviour (sleep/expiry);
  the dashboard's labelled demo fallback covers API outages.
- Counts above were verified against the test suites in December 2026
  (68 Python test functions, 19 Playwright tests) and will drift as tests
  are added; CI is the source of truth.


Live full-stack demo: https://linesight-web.onrender.com (API + PostgreSQL on Render free tier; synthetic demo login operator/operator-demo). Static demo: https://linesight-zeta.vercel.app
