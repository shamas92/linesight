"""JSON/CSV export for synthetic readings, events and summaries."""

from __future__ import annotations

import csv
import io
import json
from pathlib import Path
from typing import Iterable, Optional, Sequence, Union

from .models import SYNTHETIC_DISCLAIMER, AnomalyEvent, SensorReading, SpcSummary

PathLike = Union[str, Path]

CSV_FIELDS = [
    "sequence",
    "timestamp",
    "received_at",
    "equipment_id",
    "sensor_id",
    "parameter",
    "value",
    "unit",
    "quality",
    "ground_truth",
    "synthetic",
]


def dataset_to_dict(
    readings: Sequence[SensorReading],
    events: Iterable[AnomalyEvent] = (),
    summary: Optional[SpcSummary] = None,
    *,
    seed: Optional[int] = None,
) -> dict:
    """Build the JSON document structure, labelled synthetic at the top."""
    document: dict = {
        "synthetic": True,
        "disclaimer": SYNTHETIC_DISCLAIMER,
        "seed": seed,
        "reading_count": len(readings),
        "readings": [reading.to_dict() for reading in readings],
        "events": [event.to_dict() for event in events],
    }
    if summary is not None:
        document["summary"] = summary.to_dict()
    return document


def dataset_to_json(
    readings: Sequence[SensorReading],
    events: Iterable[AnomalyEvent] = (),
    summary: Optional[SpcSummary] = None,
    *,
    seed: Optional[int] = None,
    indent: int = 2,
) -> str:
    return json.dumps(
        dataset_to_dict(readings, events, summary, seed=seed),
        indent=indent,
        sort_keys=False,
    ) + "\n"


def readings_to_csv(readings: Iterable[SensorReading]) -> str:
    """Serialise readings as CSV; missing values become empty cells."""
    buffer = io.StringIO(newline="")
    writer = csv.DictWriter(buffer, fieldnames=CSV_FIELDS)
    writer.writeheader()
    for reading in readings:
        row = reading.to_dict()
        if row["value"] is None:
            row["value"] = ""
        writer.writerow({field: row[field] for field in CSV_FIELDS})
    return buffer.getvalue()


def write_json(
    path: PathLike,
    readings: Sequence[SensorReading],
    events: Iterable[AnomalyEvent] = (),
    summary: Optional[SpcSummary] = None,
    *,
    seed: Optional[int] = None,
) -> Path:
    target = Path(path)
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(
        dataset_to_json(readings, events, summary, seed=seed),
        encoding="utf-8",
    )
    return target


def write_csv(path: PathLike, readings: Iterable[SensorReading]) -> Path:
    target = Path(path)
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(readings_to_csv(readings), encoding="utf-8", newline="")
    return target
