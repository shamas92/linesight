# ProcessLens roadmap

## Milestone 0.1 — Foundation

- [x] Product scope and architecture
- [x] Deterministic synthetic equipment simulator
- [x] SPC control limits, Cp/Cpk and rule checks
- [x] ASP.NET Core equipment/measurement/alert API
- [x] React operator dashboard
- [x] Python, xUnit and Playwright tests
- [x] GitHub Actions CI

## Milestone 0.2 — Persistence and ingestion

- PostgreSQL schema and EF Core persistence (initial migration generation still pending .NET SDK/CI)
- idempotent measurement ingestion
- duplicate, late and out-of-order handling
- seeded demo dataset
- Testcontainers integration tests
- Docker Compose for API, web and PostgreSQL

## Milestone 0.3 — Operator workflow

- alert acknowledgement and comments
- audit trail
- equipment and lot drill-down
- recipe and shift filters
- CSV/JSON export
- KNIME-compatible analysis export

## Milestone 0.4 — Production proof

- authentication and roles
- deployed demo with synthetic data
- observability: health, logs, metrics and traces
- load smoke test
- architecture decision records
- demo video and portfolio case study

## Definition of done for each step

A step is complete only when the code, tests, documentation and a reproducible run command are present. Screenshots alone do not count as proof.
