# LineSight architecture

## Product boundary

LineSight demonstrates how equipment data can be collected, checked and explained before a process problem becomes scrap or downtime. It is a portfolio and learning system built on a synthetic live simulation plus a real-data mode using the public UCI SECOM dataset (CC BY 4.0, anonymized sensors).

## Domain concepts

- **Equipment**: a simulated machine or process tool.
- **Sensor**: a named measurement channel belonging to equipment, with unit and specification limits.
- **Measurement**: one timestamped sensor value, optionally linked to a production lot and recipe.
- **Lot**: a synthetic batch moving through equipment.
- **Alert**: a rule violation or anomaly with severity, evidence and acknowledgement state.
- **Audit event**: an immutable record of simulation, alert and acknowledgement actions.

## Components

### Python analytics service

Owns deterministic simulation and SPC mathematics. It generates repeatable scenarios, calculates control limits and process capability, and emits explainable rule violations. Keeping the mathematics in a small tested package makes the calculations easy to audit.

### ASP.NET Core API

Owns the public contract, validation, equipment/measurement/alert queries and simulation commands. The foundation uses seeded in-memory repositories behind interfaces. The next milestone replaces those repositories with EF Core and PostgreSQL without changing endpoint contracts.

### React dashboard

Owns operator presentation: equipment health, SPC trend, specification/control limits, alerts and scenario controls. It must label synthetic data clearly and remain useful when the API is offline by showing an explicit demo fallback state.

## Data-quality rules

Measurements are not trusted merely because they arrive. The system checks for:

- missing values and gaps
- duplicated timestamps
- late or out-of-order readings
- stuck sensors
- values outside specification limits
- process drift and sustained shifts
- sudden spikes

Each alert should identify the rule, observed evidence, threshold and affected equipment/sensor.

## Testing strategy

- Python `unittest` for simulator determinism, SPC formulas and rule behaviour.
- xUnit for C# domain, repository and API behaviour.
- Playwright for dashboard loading, filtering, alert visibility and synthetic-data labelling.
- GitHub Actions runs all three suites on every push and pull request once the repository is published.

## Security and honesty constraints

- No real factory data.
- No production credentials in the repository.
- No claim of semiconductor process expertise from synthetic examples.
- Demo accounts and seeded data must be labelled as demo-only.
- Authentication and role-based access are planned before any public multi-user deployment.
