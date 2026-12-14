# ADR 0005: Observability — correlation IDs, health and metrics

Status: accepted

## Context

Production proof needs operability evidence: a request should be traceable,
orchestrators need health signals, and basic traffic/error/latency numbers
should be scrapeable without a vendor account.

## Decision

Every request gets a correlation ID (accepted from `X-Correlation-Id` or
generated), echoed in responses and included in structured logs.
`GET /health/live` reports process liveness; `GET /health/ready` also
checks the database when PostgreSQL is configured. `GET /metrics` exposes
Prometheus text-format counters/histograms for HTTP requests. A stdlib
load smoke script checks error rate and p95 latency in CI.

## Consequences

Compose/Render health checks and Prometheus scraping work out of the box.
Metrics are in-process and reset on restart; long-term retention, tracing
backends and alerting remain deployment concerns, not application code.
