# ProcessLens

[![CI](https://github.com/shamas92/processlens/actions/workflows/ci.yml/badge.svg)](https://github.com/shamas92/processlens/actions/workflows/ci.yml)

ProcessLens is a synthetic equipment-data and statistical process control (SPC) platform. It simulates manufacturing equipment, detects process drift and abnormal sensor behaviour, and presents the evidence in an operator dashboard.

> All equipment, lots, measurements and alerts in this repository are synthetic. ProcessLens does not contain or claim access to real factory or semiconductor-fab data.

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

Operator workflow v0.3:

- deterministic synthetic sensor scenarios
- SPC control limits and Cp/Cpk
- Western Electric/Nelson-style rule checks
- PostgreSQL persistence with checked-in EF Core migrations
- idempotent measurement ingestion
- alert acknowledgement with operator comments and an audit trail
- equipment and lot drill-down with recipe and shift filters
- CSV, JSON and KNIME-compatible measurement exports
- unit, API, PostgreSQL integration and browser tests
- CI for Python, .NET, web and Docker images

See [docs/roadmap.md](docs/roadmap.md) for the step-by-step build plan and [docs/architecture.md](docs/architecture.md) for system boundaries and data flow.
