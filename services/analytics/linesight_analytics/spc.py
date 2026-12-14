"""Statistical process control calculations (pure standard library).

Definitions used here, stated once so tests and docs agree:

- ``sample_stdev`` is the Bessel-corrected standard deviation (denominator
  ``n - 1``), matching ``statistics.stdev``.
- Control limits are ``mean +/- k * sigma`` with ``k = 3`` by default.
  When sigma is estimated from the same sample, the limits describe that
  sample; they are not a substitute for limits from a stable Phase-I study.
- ``Cp = (USL - LSL) / (6 * sigma)``, ``Cpu = (USL - mean) / (3 * sigma)``,
  ``Cpl = (mean - LSL) / (3 * sigma)``, ``Cpk = min(Cpu, Cpl)``.
"""

from __future__ import annotations

import math
from typing import Iterable, Optional, Sequence

from .models import Capability, ControlLimits, SensorReading, SpcSummary


def _clean(values: Iterable[Optional[float]]) -> list[float]:
    cleaned: list[float] = []
    for value in values:
        if value is None:
            continue
        number = float(value)
        if not math.isfinite(number):
            raise ValueError("values must be finite numbers")
        cleaned.append(number)
    return cleaned


def extract_values(readings: Iterable[SensorReading]) -> list[float]:
    """Return the non-missing values from readings, in order."""
    return _clean(reading.value for reading in readings)


def mean(values: Iterable[Optional[float]]) -> float:
    cleaned = _clean(values)
    if not cleaned:
        raise ValueError("mean needs at least one value")
    return math.fsum(cleaned) / len(cleaned)


def sample_stdev(values: Iterable[Optional[float]]) -> float:
    cleaned = _clean(values)
    if len(cleaned) < 2:
        raise ValueError("sample_stdev needs at least two values")
    centre = math.fsum(cleaned) / len(cleaned)
    variance = math.fsum((value - centre) ** 2 for value in cleaned) / (
        len(cleaned) - 1
    )
    return math.sqrt(variance)


def control_limits(
    values: Optional[Iterable[Optional[float]]] = None,
    *,
    center_line: Optional[float] = None,
    sigma: Optional[float] = None,
    k: float = 3.0,
) -> ControlLimits:
    """Build control limits from a sample or from explicit centre/sigma.

    Exactly one route must be usable: pass ``values`` to estimate centre and
    sigma from the sample, or pass both ``center_line`` and ``sigma``.
    Explicit values win when both are supplied.
    """
    if k <= 0:
        raise ValueError("k must be positive")
    if center_line is None or sigma is None:
        if values is None:
            raise ValueError(
                "pass values, or both center_line and sigma"
            )
        cleaned = _clean(values)
        if center_line is None:
            center_line = mean(cleaned)
        if sigma is None:
            sigma = sample_stdev(cleaned)
    if sigma < 0:
        raise ValueError("sigma must not be negative")
    return ControlLimits(
        center_line=float(center_line),
        sigma=float(sigma),
        k=float(k),
        upper_control_limit=float(center_line) + k * float(sigma),
        lower_control_limit=float(center_line) - k * float(sigma),
    )


def process_capability(
    values: Iterable[Optional[float]],
    *,
    lower_spec_limit: Optional[float] = None,
    upper_spec_limit: Optional[float] = None,
) -> Capability:
    """Compute Cp/Cpu/Cpl/Cpk against one or both specification limits."""
    if lower_spec_limit is None and upper_spec_limit is None:
        raise ValueError("at least one specification limit is required")
    if (
        lower_spec_limit is not None
        and upper_spec_limit is not None
        and upper_spec_limit <= lower_spec_limit
    ):
        raise ValueError("upper_spec_limit must exceed lower_spec_limit")
    cleaned = _clean(values)
    centre = mean(cleaned)
    sigma = sample_stdev(cleaned)
    if sigma == 0:
        raise ValueError("capability is undefined when sigma is zero")

    cpu = (
        (upper_spec_limit - centre) / (3.0 * sigma)
        if upper_spec_limit is not None
        else None
    )
    cpl = (
        (centre - lower_spec_limit) / (3.0 * sigma)
        if lower_spec_limit is not None
        else None
    )
    cp = (
        (upper_spec_limit - lower_spec_limit) / (6.0 * sigma)
        if lower_spec_limit is not None and upper_spec_limit is not None
        else None
    )
    one_sided = [index for index in (cpu, cpl) if index is not None]
    return Capability(
        lower_spec_limit=lower_spec_limit,
        upper_spec_limit=upper_spec_limit,
        cp=cp,
        cpu=cpu,
        cpl=cpl,
        cpk=min(one_sided) if one_sided else None,
    )


def summarize(
    values: Sequence[Optional[float]],
    *,
    lower_spec_limit: Optional[float] = None,
    upper_spec_limit: Optional[float] = None,
    k: float = 3.0,
) -> SpcSummary:
    """Summarise a value series; capability only when specs are given."""
    cleaned = _clean(values)
    if len(cleaned) < 2:
        raise ValueError("summarize needs at least two values")
    capability = None
    if lower_spec_limit is not None or upper_spec_limit is not None:
        capability = process_capability(
            cleaned,
            lower_spec_limit=lower_spec_limit,
            upper_spec_limit=upper_spec_limit,
        )
    return SpcSummary(
        count=len(cleaned),
        mean=mean(cleaned),
        sample_stdev=sample_stdev(cleaned),
        minimum=min(cleaned),
        maximum=max(cleaned),
        control_limits=control_limits(cleaned, k=k),
        capability=capability,
    )
