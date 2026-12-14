# ADR 0002: Modular monolith API with a Python analytics package

Status: accepted

## Context

The project needs to evidence ASP.NET Core/C# backend work, PostgreSQL data
modelling, Python SPC analysis and a React dashboard, without the operational
cost of microservices for a single-developer portfolio system.

## Decision

One ASP.NET Core API owns equipment, measurements, alerts, audit events,
ingestion, auth and exports behind a repository boundary. A separate
dependency-free Python package owns deterministic simulation and SPC
mathematics (control limits, Cp/Cpk, Western Electric/Nelson-style rules).
The React/TypeScript dashboard talks only to the API and falls back to a
labelled built-in synthetic dataset when the API is unreachable.

## Consequences

Deployment is two containers plus PostgreSQL. SPC maths stays unit-testable
in isolation. The API is the only writer, which keeps audit and idempotency
rules in one place; horizontal scaling would need the in-memory fallback and
rate limiting revisited first.
