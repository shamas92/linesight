# ADR 0001: Synthetic data only

Status: superseded by ADR 0006 (SECOM real-data mode, Dec 2026)

## Context

LineSight demonstrates equipment-data and SPC software inspired by real
manufacturing experience, but it has no access to any real factory, fab or
customer data, and must never imply that it does.

## Decision

Every equipment item, lot, measurement, alert and user in the repository,
seed data, demo deployment and documentation is synthetic. The UI, API
health response, exports and container labels state the synthetic data mode.
Demo credentials are published deliberately and protect nothing real.

## Consequences

The project can be public, deployed and shared without data-protection risk.
It cannot claim production process results; case-study wording must describe
software behaviour, not manufacturing outcomes.
