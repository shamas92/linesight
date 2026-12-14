"""Deterministic synthetic equipment-sensor simulator.

The same seed and configuration always produce byte-identical readings, which
makes the generated data safe to use in tests, demos and screenshots. All
values are invented by a seeded pseudo-random generator; nothing here is
measured from real equipment.

Scenarios are declared as segments over the reading index:

- ``normal``  -- Gaussian noise around the target.
- ``drift``   -- the mean moves linearly by ``magnitude`` across the segment.
- ``spike``   -- every point in the segment is offset by ``magnitude``
  (use a short segment, typically one point, for a single spike).
- ``stuck``   -- the value freezes at the last normal value (or the target
  if the segment starts the series).
- ``missing`` -- ``value`` is ``None`` and quality is ``missing``.
- ``late``    -- the value is normal but ``received_at`` is delayed by
  ``magnitude`` seconds and quality is ``late``.

If segments overlap, the segment listed last wins for the overlapping
indices. That rule is deliberate and documented so demo scenarios stay
predictable.
"""

from __future__ import annotations

import random
from dataclasses import dataclass
from datetime import datetime, timedelta, timezone
from typing import Iterable, Optional, Sequence

from .models import SensorReading

SCENARIOS = ("normal", "drift", "spike", "stuck", "missing", "late")

DEFAULT_START = datetime(2026, 1, 5, 8, 0, 0, tzinfo=timezone.utc)


@dataclass(frozen=True)
class SimulatorConfig:
    """Configuration for one synthetic sensor stream."""

    seed: int = 42
    count: int = 120
    start_time: datetime = DEFAULT_START
    interval_seconds: int = 60
    equipment_id: str = "ETCH-01"
    sensor_id: str = "ETCH-01-TEMP-01"
    parameter: str = "chamber_temperature"
    unit: str = "degC"
    target: float = 180.0
    sigma: float = 1.5

    def validate(self) -> None:
        if self.count < 1:
            raise ValueError("count must be at least 1")
        if self.interval_seconds < 1:
            raise ValueError("interval_seconds must be at least 1")
        if self.sigma < 0:
            raise ValueError("sigma must not be negative")
        if self.start_time.tzinfo is None:
            raise ValueError("start_time must be timezone-aware")


@dataclass(frozen=True)
class ScenarioSegment:
    """A scenario applied to ``length`` readings starting at ``start_index``.

    ``magnitude`` is in parameter units for ``drift``/``spike`` and in
    seconds of delay for ``late``. It is ignored for the other scenarios.
    """

    kind: str
    start_index: int
    length: int
    magnitude: float = 0.0

    def validate(self, count: int) -> None:
        if self.kind not in SCENARIOS:
            raise ValueError(
                f"unknown scenario {self.kind!r}; expected one of {SCENARIOS}"
            )
        if self.start_index < 0:
            raise ValueError("start_index must not be negative")
        if self.length < 1:
            raise ValueError("length must be at least 1")
        if self.start_index + self.length > count:
            raise ValueError(
                f"segment {self.kind} at {self.start_index} with length "
                f"{self.length} exceeds count {count}"
            )
        if self.kind == "late" and self.magnitude < 0:
            raise ValueError("late magnitude (delay seconds) must not be negative")

    def covers(self, index: int) -> bool:
        return self.start_index <= index < self.start_index + self.length

    def progress(self, index: int) -> float:
        """Position inside the segment as a fraction in (0, 1]."""
        return (index - self.start_index + 1) / self.length


def _segment_for(
    index: int, segments: Sequence[ScenarioSegment]
) -> Optional[ScenarioSegment]:
    chosen: Optional[ScenarioSegment] = None
    for segment in segments:
        if segment.covers(index):
            chosen = segment  # last matching segment wins
    return chosen


def simulate(
    config: SimulatorConfig,
    segments: Iterable[ScenarioSegment] = (),
) -> list[SensorReading]:
    """Generate ``config.count`` deterministic synthetic readings."""
    config.validate()
    segment_list = list(segments)
    for segment in segment_list:
        segment.validate(config.count)

    rng = random.Random(config.seed)
    readings: list[SensorReading] = []
    last_value: Optional[float] = None

    for index in range(config.count):
        timestamp = config.start_time + timedelta(
            seconds=index * config.interval_seconds
        )
        segment = _segment_for(index, segment_list)
        kind = segment.kind if segment else "normal"

        # Draw noise for every index, including missing/stuck points, so the
        # stream stays aligned when segments are added or removed.
        noise = rng.gauss(0.0, config.sigma) if config.sigma else 0.0
        value: Optional[float] = config.target + noise
        quality = "ok"
        received_at = timestamp

        if kind == "drift" and segment is not None:
            value = config.target + segment.magnitude * segment.progress(index) + noise
        elif kind == "spike" and segment is not None:
            value = config.target + segment.magnitude + noise
        elif kind == "stuck":
            value = last_value if last_value is not None else config.target
            quality = "stuck"
        elif kind == "missing":
            value = None
            quality = "missing"
        elif kind == "late" and segment is not None:
            received_at = timestamp + timedelta(seconds=segment.magnitude)
            quality = "late"

        if value is not None and kind != "stuck":
            last_value = value
        elif value is not None and last_value is None:
            last_value = value

        readings.append(
            SensorReading(
                sequence=index,
                timestamp=timestamp,
                received_at=received_at,
                equipment_id=config.equipment_id,
                sensor_id=config.sensor_id,
                parameter=config.parameter,
                value=value,
                unit=config.unit,
                quality=quality,
                ground_truth=kind,
            )
        )
    return readings


def default_demo_segments(count: int = 120) -> list[ScenarioSegment]:
    """A readable demo scenario scaled to ``count`` readings.

    Layout (fractions of the series): normal baseline, a slow drift, a
    single spike, a stuck sensor, a short missing gap, then late readings.
    Segments that would fall outside a very small series are dropped.
    """
    if count < 20:
        return []
    raw = [
        ScenarioSegment("drift", int(count * 0.35), max(4, int(count * 0.20)), 6.0),
        ScenarioSegment("spike", int(count * 0.62), 1, 9.0),
        ScenarioSegment("stuck", int(count * 0.70), max(3, int(count * 0.07))),
        ScenarioSegment("missing", int(count * 0.82), max(2, int(count * 0.04))),
        ScenarioSegment("late", int(count * 0.90), max(2, int(count * 0.05)), 900.0),
    ]
    return [s for s in raw if s.start_index + s.length <= count]


def generate_demo(seed: int = 42, count: int = 120) -> list[SensorReading]:
    """Generate the standard labelled demo series."""
    config = SimulatorConfig(seed=seed, count=count)
    return simulate(config, default_demo_segments(count))
