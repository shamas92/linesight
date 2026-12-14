"""ProcessLens analytics: synthetic sensor simulation and SPC checks.

All data produced by this package is synthetic and labelled as such.
"""

from .export import (
    dataset_to_dict,
    dataset_to_json,
    readings_to_csv,
    write_csv,
    write_json,
)
from .models import (
    SYNTHETIC_DISCLAIMER,
    AnomalyEvent,
    Capability,
    ControlLimits,
    SensorReading,
    SpcSummary,
)
from .rules import RULE_DESCRIPTIONS, evaluate_rules
from .simulator import (
    ScenarioSegment,
    SimulatorConfig,
    default_demo_segments,
    generate_demo,
    simulate,
)
from .spc import (
    control_limits,
    extract_values,
    mean,
    process_capability,
    sample_stdev,
    summarize,
)

__all__ = [
    "SYNTHETIC_DISCLAIMER",
    "AnomalyEvent",
    "Capability",
    "ControlLimits",
    "RULE_DESCRIPTIONS",
    "ScenarioSegment",
    "SensorReading",
    "SimulatorConfig",
    "SpcSummary",
    "control_limits",
    "dataset_to_dict",
    "dataset_to_json",
    "default_demo_segments",
    "evaluate_rules",
    "extract_values",
    "generate_demo",
    "mean",
    "process_capability",
    "readings_to_csv",
    "sample_stdev",
    "simulate",
    "summarize",
    "write_csv",
    "write_json",
]

__version__ = "0.1.0"
