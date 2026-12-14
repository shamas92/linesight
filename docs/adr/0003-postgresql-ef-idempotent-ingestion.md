# ADR 0003: PostgreSQL, EF Core migrations and idempotent ingestion

Status: accepted

## Context

Equipment measurements arrive late, duplicated and out of order in real
systems. The demo needs credible persistence behaviour, not just CRUD.

## Decision

PostgreSQL via EF Core with checked-in migrations applied on startup
(`Database.MigrateAsync()`), seeded synthetic data on first start, and a
batch ingestion endpoint requiring an `Idempotency-Key`. Batches are
fingerprinted canonically; replaying a batch returns the stored response
without duplicating measurements, and reusing a key with different content
is a conflict. Without a connection string the API uses a seeded in-memory
repository for local demos and tests.

## Consequences

Schema changes are reviewable migration files. Ingestion retries are safe.
Integration tests run against real PostgreSQL via Testcontainers. The
in-memory mode is a demo convenience, not a production store.
