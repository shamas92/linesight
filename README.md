# ProcessLens

[![CI](https://github.com/shamas92/processlens/actions/workflows/ci.yml/badge.svg)](https://github.com/shamas92/processlens/actions/workflows/ci.yml)

ProcessLens is a synthetic equipment-data and statistical process control (SPC) platform. It simulates manufacturing equipment, detects process drift and abnormal sensor behaviour, and presents the evidence in an operator dashboard.

> All equipment, lots, measurements and alerts in this repository are synthetic. ProcessLens does not contain or claim access to real factory or semiconductor-fab data.

**Live synthetic demo:** https://processlens-plum.vercel.app (dashboard with built-in synthetic demo data; sign in locally in demo mode, or run the API with Docker Compose for the full authenticated workflow).

![ProcessLens dashboard](docs/images/dashboard.png)

## Why this project exists

The project turns hands-on manufacturing and equipment-data experience into current, inspectable software evidence:

- ASP.NET Core and C# API design
- PostgreSQL-oriented data modelling
- Python simulation and SPC analysis
- React and TypeScript dashboard development
- xUnit, Python unit tests and Playwright end-to-end tests
- GitHub Actions CI, Docker and documented architecture decisions

## Planned architecture

```text
Synthetic equipment simulator
            |
            v
Python SPC analytics -----> alerts and process-capability results
            |
            v
ASP.NET Core API ---------> PostgreSQL
            |
            v
React/TypeScript dashboard
```

When `ConnectionStrings__ProcessLens` is configured, the API uses EF Core with PostgreSQL, applies the checked-in migrations on startup, seeds synthetic data on first start, and stores idempotent ingestion batches transactionally. Without a connection string it falls back to seeded in-memory data for local demos and tests.

## Repository layout

```text
apps/api/              ASP.NET Core API
apps/web/              React/TypeScript dashboard and Playwright tests
services/analytics/    Python simulator and SPC package
tests/api/             xUnit tests
docs/                  architecture, roadmap and decisions
infra/                 local infrastructure
```

## Current milestone

Production proof v0.4:

- deterministic synthetic sensor scenarios
- SPC control limits and Cp/Cpk
- Western Electric/Nelson-style rule checks
- PostgreSQL persistence with checked-in EF Core migrations
- idempotent measurement ingestion
- alert acknowledgement with operator comments and an audit trail
- equipment and lot drill-down with recipe and shift filters
- CSV, JSON and KNIME-compatible measurement exports
- JWT auth with Viewer/Operator/Admin roles (synthetic demo users)
- correlation IDs, `/health/live`, `/health/ready` and Prometheus `/metrics`
- Docker Compose stack, GHCR image publishing and a Render blueprint
- unit, API, PostgreSQL integration, browser and load-smoke tests in CI

See [docs/deployment.md](docs/deployment.md) for run/deploy options,
[docs/case-study.md](docs/case-study.md) for the portfolio case study,
[docs/adr](docs/adr/) for architecture decisions and
[docs/roadmap.md](docs/roadmap.md) for the step-by-step build plan.
