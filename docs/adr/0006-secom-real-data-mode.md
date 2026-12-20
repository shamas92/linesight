# ADR 0006: Real-data mode on the public UCI SECOM dataset

Status: accepted (supersedes ADR 0001)

## Context

ADR 0001 kept LineSight synthetic-only because it had no access to real
factory data and must never imply that it does. The UCI SECOM dataset
(McCann & Johnston, 2008; DOI 10.24432/C54305) is real semiconductor
production data published under CC BY 4.0: 1,567 units, 590 anonymized
sensor measurements each, pass/fail labels, timestamps.

## Decision

Add a clearly labelled real-data mode beside the synthetic simulation:

- Public CC BY 4.0 data only; no private or customer factory data.
- Sensor names and units were removed by the donor and stay anonymous
  in the UI ("Sensor 60, anonymized, unit unknown").
- Attribution is shown in the app, README and data folder.
- Demo mode stays synthetic and labelled as such.
- Model results are reported with honest metrics (balanced error rate,
  ROC AUC, false alarms), validated chronologically: train on earlier
  production, test on later production.

## Consequences

The platform can now demonstrate the analysis approach on real
equipment data, not only on a simulator. It still makes no claim about
any current production process, and SECOM's anonymization limits what
the sensors can be said to measure.
