# LineSight

[![CI](https://github.com/shamas92/linesight/actions/workflows/ci.yml/badge.svg)](https://github.com/shamas92/linesight/actions/workflows/ci.yml)

LineSight is an equipment-data and statistical process control (SPC) platform with two modes: a live synthetic simulation, and a real-data mode built on the UCI SECOM semiconductor manufacturing dataset. It detects process drift and abnormal sensor behaviour, and presents the evidence in an operator dashboard. (Renamed from ProcessLens in December 2026.)

> Demo mode is synthetic: all equipment, lots, measurements and alerts there are made up. Real-data mode uses the public UCI SECOM dataset (real semiconductor production data, 2008, sensor names anonymized by the donor): McCann, M. & Johnston, A. (2008). SECOM [Dataset]. UCI Machine Learning Repository. DOI 10.24432/C54305, CC BY 4.0.

**Live demo (full stack):** https://linesight-web.onrender.com — real ASP.NET Core API and PostgreSQL on Render free tier (first load may take a minute while the service wakes). Sign in with the synthetic demo account `operator` / `operator-demo`. Fast static demo: https://linesight-zeta.vercel.app

![LineSight dashboard](docs/images/dashboard.png)

**[Watch the 45-second demo video](docs/media/linesight-demo.mp4)** — live drift, alert details, mark as seen, and chart tools, with voiceover and subtitles. Demo data only.

## What I built

A small tool that watches made-up factory data and shows which machine needs
attention. It has a live chart, alerts you can open and mark as seen, filters
for tool, lot, recipe and shift, and downloads for the data. Behind the page
there is a C# API, a PostgreSQL database, and a Python part that makes the
demo data and checks it for problems. The demo data is made up. A second
mode uses real factory data: 1,567 units from a semiconductor line in 2008
(UCI SECOM), each measured by 590 anonymized sensors, 104 of them failed.
That mode shows which sensors warn about failure, how the fail rate drifted
week by week, and a simple model that caught 9 of 26 later failures before
the final test (balanced error rate 41%, ROC AUC 0.61, trained on earlier
production and tested on later production).

## What I learned

- How to keep a chart easy to read when new points keep arriving
- How to make alerts clear: what happened, where, and what to check next
- How roles work in a real app: viewers look, operators act
- How to test the same flow in the API, the database and the browser
- How to write simple words for people who use the tool every day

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
Synthetic equipment simulator        UCI SECOM real data (CC BY 4.0)
            |                                   |
            |                                   v
            |                        Python cleaning + failure model
            |                                   |
            |                                   v
            |                              /api/secom summary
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

When `ConnectionStrings__LineSight` is configured, the API uses EF Core with PostgreSQL, applies the checked-in migrations on startup, seeds synthetic data on first start, and stores idempotent ingestion batches transactionally. Without a connection string it falls back to seeded in-memory data for local demos and tests.

## Repository layout

```text
apps/api/              ASP.NET Core API
apps/web/              React/TypeScript dashboard and Playwright tests
services/analytics/    Python simulator, SPC package and SECOM real-data pipeline
tests/api/             xUnit tests
docs/                  architecture, roadmap and decisions
infra/                 local infrastructure
```

## Current milestone

Real-data mode v0.6, on top of the live operator view v0.5 and production proof v0.4:

- real-data mode: UCI SECOM semiconductor dataset (1,567 units, 590 anonymized sensors, 104 failures) with sensor ranking and a failure-prediction model (9 of 26 later failures caught, balanced error 41%, ROC AUC 0.61)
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
- live updates: new demo points every few seconds, or quiet refresh from the API, with a Live/Paused switch
- alert detail view: what happened, nearby measurements, other alerts for the same tool
- chart tools: Last 30 / Last 60 / All points, hover and keyboard tooltips, alert markers on the chart

See [docs/deployment.md](docs/deployment.md) for run/deploy options,
[docs/case-study.md](docs/case-study.md) for the portfolio case study,
[docs/adr](docs/adr/) for architecture decisions and
[docs/roadmap.md](docs/roadmap.md) for the step-by-step build plan.

## License

MIT — see [LICENSE](LICENSE). The UCI SECOM dataset used in real-data mode
remains under its own CC BY 4.0 licence, as cited at the top of this README.
