"""Western Electric / Nelson-style run rules plus data-quality checks.

Rule IDs are stable strings so the API, dashboard and tests can refer to the
same rule without copying message text:

===========  ================================================================
ID           Trigger
===========  ================================================================
WE-1         One point beyond 3 sigma from the centre line.
WE-2         Two of three consecutive points beyond 2 sigma, same side.
WE-3         Four of five consecutive points beyond 1 sigma, same side.
WE-4         Eight consecutive points on the same side of the centre line.
NELSON-3     Six consecutive points steadily increasing or decreasing.
NELSON-4     Fourteen consecutive points alternating up and down.
NELSON-7     Fifteen consecutive points within 1 sigma (stratification).
NELSON-8     Eight consecutive points beyond 1 sigma, on both sides.
DQ-STUCK     Five or more identical consecutive values (stuck sensor).
DQ-MISSING   One or more consecutive missing values.
DQ-LATE      One or more consecutive late readings.
===========  ================================================================

Nelson rules 1, 2, 5 and 6 overlap WE-1/WE-4/WE-2/WE-3, so they are not
duplicated under a second ID. Missing values break runs and windows: a rule
never fires across a gap it cannot see. Overlapping window rules (WE-2,
WE-3, NELSON-8) emit one event per cluster instead of one per endpoint.
"""

from __future__ import annotations

from typing import Optional, Sequence

from .models import AnomalyEvent, SensorReading
from .spc import extract_values, mean, sample_stdev

RULE_DESCRIPTIONS = {
    "WE-1": "One point beyond 3 sigma",
    "WE-2": "Two of three points beyond 2 sigma on the same side",
    "WE-3": "Four of five points beyond 1 sigma on the same side",
    "WE-4": "Eight consecutive points on the same side of the centre line",
    "NELSON-3": "Six consecutive points steadily increasing or decreasing",
    "NELSON-4": "Fourteen consecutive points alternating up and down",
    "NELSON-7": "Fifteen consecutive points within 1 sigma",
    "NELSON-8": "Eight consecutive points beyond 1 sigma on both sides",
    "DQ-STUCK": "Identical consecutive values (stuck sensor)",
    "DQ-MISSING": "Missing sensor values",
    "DQ-LATE": "Late sensor readings",
}


def _event(
    readings: Sequence[SensorReading],
    rule_id: str,
    severity: str,
    start: int,
    end: int,
    message: str,
) -> AnomalyEvent:
    first = readings[start]
    last = readings[end]
    return AnomalyEvent(
        event_id=f"{rule_id}-{start}-{end}",
        rule_id=rule_id,
        severity=severity,
        equipment_id=first.equipment_id,
        sensor_id=first.sensor_id,
        parameter=first.parameter,
        start_index=start,
        end_index=end,
        start_timestamp=first.timestamp,
        end_timestamp=last.timestamp,
        observed_values=tuple(r.value for r in readings[start : end + 1]),
        message=message,
    )


def _side(z: float) -> int:
    if z > 0:
        return 1
    if z < 0:
        return -1
    return 0


def _data_quality_events(
    readings: Sequence[SensorReading], stuck_min_run: int
) -> list[AnomalyEvent]:
    events: list[AnomalyEvent] = []
    count = len(readings)

    def maximal_runs(predicate) -> list[tuple[int, int]]:
        runs: list[tuple[int, int]] = []
        start: Optional[int] = None
        for index in range(count + 1):
            active = index < count and predicate(index)
            if active and start is None:
                start = index
            if not active and start is not None:
                runs.append((start, index - 1))
                start = None
        return runs

    for start, end in maximal_runs(lambda i: readings[i].value is None):
        events.append(
            _event(
                readings,
                "DQ-MISSING",
                "warning",
                start,
                end,
                f"{end - start + 1} missing reading(s) "
                f"at indices {start}-{end}.",
            )
        )

    for start, end in maximal_runs(
        lambda i: readings[i].quality == "late"
        or readings[i].received_at > readings[i].timestamp
    ):
        events.append(
            _event(
                readings,
                "DQ-LATE",
                "info",
                start,
                end,
                f"{end - start + 1} late reading(s) at indices {start}-{end}.",
            )
        )

    index = 0
    while index < count:
        value = readings[index].value
        if value is None:
            index += 1
            continue
        end = index
        while end + 1 < count and readings[end + 1].value == value:
            end += 1
        if end - index + 1 >= stuck_min_run:
            events.append(
                _event(
                    readings,
                    "DQ-STUCK",
                    "warning",
                    index,
                    end,
                    f"Sensor value stuck at {value} for "
                    f"{end - index + 1} consecutive readings.",
                )
            )
        index = end + 1
    return events


def evaluate_rules(
    readings: Sequence[SensorReading],
    *,
    center_line: Optional[float] = None,
    sigma: Optional[float] = None,
    include_data_quality: bool = True,
    stuck_min_run: int = 5,
) -> list[AnomalyEvent]:
    """Evaluate all rules over ``readings`` and return sorted events.

    Centre and sigma default to the sample mean and sample standard
    deviation of the non-missing values. Pass them explicitly when limits
    come from a baseline period, which is the correct SPC practice.
    """
    if not readings:
        return []
    if stuck_min_run < 2:
        raise ValueError("stuck_min_run must be at least 2")

    values = [reading.value for reading in readings]
    if center_line is None or sigma is None:
        present = extract_values(readings)
        if center_line is None:
            center_line = mean(present)
        if sigma is None:
            sigma = sample_stdev(present)
    if sigma <= 0:
        raise ValueError("sigma must be positive to evaluate SPC rules")

    z_scores: list[Optional[float]] = [
        None if value is None else (value - center_line) / sigma
        for value in values
    ]
    events: list[AnomalyEvent] = []

    # WE-1: single point beyond 3 sigma.
    for index, z in enumerate(z_scores):
        if z is not None and abs(z) > 3.0:
            events.append(
                _event(
                    readings,
                    "WE-1",
                    "critical",
                    index,
                    index,
                    f"Point {values[index]} is {abs(z):.2f} sigma from the "
                    f"centre line {center_line}.",
                )
            )

    # WE-2 / WE-3: window rules with cluster suppression.
    for rule_id, window, needed, threshold in (
        ("WE-2", 3, 2, 2.0),
        ("WE-3", 5, 4, 1.0),
    ):
        active: dict[int, bool] = {1: False, -1: False}
        for end in range(window - 1, len(z_scores)):
            start = end - window + 1
            window_z = z_scores[start : end + 1]
            if any(z is None for z in window_z):
                active = {1: False, -1: False}
                continue
            for side in (1, -1):
                hits = sum(
                    1
                    for z in window_z
                    if z is not None and side * z > threshold
                )
                if hits < needed:
                    active[side] = False
                elif not active[side]:
                    active[side] = True
                    events.append(
                        _event(
                            readings,
                            rule_id,
                            "warning",
                            start,
                            end,
                            f"{hits} of {window} points beyond "
                            f"{threshold:g} sigma on the "
                            f"{'upper' if side > 0 else 'lower'} side.",
                        )
                    )

    # WE-4: run on one side of the centre line.
    run_side = 0
    run_length = 0
    for index, z in enumerate(z_scores):
        side = _side(z) if z is not None else 0
        if side == 0:
            run_side, run_length = 0, 0
        elif side == run_side:
            run_length += 1
        else:
            run_side, run_length = side, 1
        if run_length == 8:
            events.append(
                _event(
                    readings,
                    "WE-4",
                    "warning",
                    index - 7,
                    index,
                    "Eight consecutive points on the "
                    f"{'upper' if run_side > 0 else 'lower'} side of the "
                    "centre line.",
                )
            )
            run_side, run_length = 0, 0

    # NELSON-3: steady trend of six points.
    trend_direction = 0
    trend_length = 1
    for index in range(1, len(values)):
        previous, current = values[index - 1], values[index]
        if previous is None or current is None or current == previous:
            trend_direction, trend_length = 0, 1
            continue
        direction = 1 if current > previous else -1
        if direction == trend_direction:
            trend_length += 1
        else:
            trend_direction, trend_length = direction, 2
        if trend_length == 6:
            events.append(
                _event(
                    readings,
                    "NELSON-3",
                    "warning",
                    index - 5,
                    index,
                    "Six consecutive points steadily "
                    f"{'increasing' if trend_direction > 0 else 'decreasing'}.",
                )
            )
            trend_direction, trend_length = 0, 1

    # NELSON-4: fourteen points alternating direction.
    alternate_length = 1
    last_direction = 0
    for index in range(1, len(values)):
        previous, current = values[index - 1], values[index]
        if previous is None or current is None or current == previous:
            alternate_length, last_direction = 1, 0
            continue
        direction = 1 if current > previous else -1
        if last_direction and direction == -last_direction:
            alternate_length += 1
        else:
            alternate_length = 2
        last_direction = direction
        if alternate_length == 14:
            events.append(
                _event(
                    readings,
                    "NELSON-4",
                    "warning",
                    index - 13,
                    index,
                    "Fourteen consecutive points alternating up and down.",
                )
            )
            alternate_length, last_direction = 1, 0

    # NELSON-7: fifteen points within 1 sigma.
    within_length = 0
    for index, z in enumerate(z_scores):
        if z is not None and abs(z) <= 1.0:
            within_length += 1
        else:
            within_length = 0
        if within_length == 15:
            events.append(
                _event(
                    readings,
                    "NELSON-7",
                    "info",
                    index - 14,
                    index,
                    "Fifteen consecutive points within 1 sigma of the "
                    "centre line (stratification).",
                )
            )
            within_length = 0

    # NELSON-8: eight points beyond 1 sigma, both sides represented.
    mixture_active = False
    for end in range(7, len(z_scores)):
        start = end - 7
        window_z = z_scores[start : end + 1]
        if any(z is None or abs(z) <= 1.0 for z in window_z):
            mixture_active = False
            continue
        sides = {_side(z) for z in window_z if z is not None}
        if sides != {1, -1}:
            mixture_active = False
        elif not mixture_active:
            mixture_active = True
            events.append(
                _event(
                    readings,
                    "NELSON-8",
                    "warning",
                    start,
                    end,
                    "Eight consecutive points beyond 1 sigma on both sides "
                    "of the centre line (mixture).",
                )
            )

    if include_data_quality:
        events.extend(_data_quality_events(readings, stuck_min_run))

    events.sort(key=lambda event: (event.end_index, event.rule_id, event.start_index))
    return events
