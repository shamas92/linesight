# LineSight roadmap

## Milestone 0.1 — Foundation

- [x] Product scope and architecture
- [x] Deterministic synthetic equipment simulator
- [x] SPC control limits, Cp/Cpk and rule checks
- [x] ASP.NET Core equipment/measurement/alert API
- [x] React operator dashboard
- [x] Python, xUnit and Playwright tests
- [x] GitHub Actions CI

## Milestone 0.2 — Persistence and ingestion

- [x] PostgreSQL schema, EF Core persistence and checked-in initial migration
- [x] idempotent measurement ingestion
- [x] duplicate, late and out-of-order handling
- [x] seeded demo dataset
- [x] Testcontainers integration tests
- [x] Docker Compose for API, web and PostgreSQL

## Milestone 0.3 — Operator workflow

- [x] alert acknowledgement and comments
- [x] audit trail
- [x] equipment and lot drill-down
- [x] recipe and shift filters
- [x] CSV/JSON export
- [x] KNIME-compatible analysis export

## Milestone 0.4 — Production proof

- [x] authentication and roles
- [x] deployed web demo with synthetic data (Vercel; API via Docker Compose/Render blueprint)
- [x] observability: correlation IDs, health endpoints, structured logs and Prometheus metrics
- [x] load smoke test
- [x] architecture decision records
- [x] demo video
- [x] portfolio case study

## Milestone 0.5 — Live operator view

- [x] live updates with a Live/Paused switch (demo points, or quiet API refresh)
- [x] alert detail view with nearby measurements and other alerts for the tool
- [x] chart tools: Last 30 / Last 60 / All, tooltips, alert markers
- [x] share polish: social preview image, favicon, simple README sections

## Milestone 0.6 — Real-data mode (UCI SECOM)

- [x] Python SECOM pipeline: cleaning, sensor ranking, weekly fail-rate
      summary written to a checked-in summary JSON
- [x] failure-prediction model validated chronologically (train on earlier
      production, test on later production), honest metrics reported
- [x] `/api/secom` summary endpoint and dashboard real-data panel with
      CC BY 4.0 attribution beside the labelled synthetic demo
- [x] ADR 0006 recording the real-data decision (supersedes ADR 0001)
- [x] MIT licence for the code; SECOM data stays CC BY 4.0

## Definition of done for each step

A step is complete only when the code, tests, documentation and a reproducible run command are present. Screenshots alone do not count as proof.
