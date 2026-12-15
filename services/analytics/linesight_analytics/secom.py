"""Real-data mode: UCI SECOM semiconductor manufacturing dataset.

SECOM is real production data (McCann & Johnston, 2008; UCI Machine
Learning Repository, DOI 10.24432/C54305, CC BY 4.0): 1,567 production
entities, 590 anonymized sensor measurements each, and a pass/fail
label from in-house line testing (-1 pass, 1 fail). Sensor names and
units were removed by the donor, so sensors are presented honestly as
"Sensor N (anonymized)".

This module is pure standard library, like the rest of the package. It
parses the raw UCI files, cleans them (drop constant and mostly-empty
sensors, median-impute the rest), ranks sensors by how strongly they
differ between passed and failed units, trains a small logistic
regression to flag risky units, and writes a compact JSON summary the
API and dashboard serve. Validation is chronological: train on the
earlier production, test on the later production, because the fail
rate drifts over time and shuffled folds would flatter the model.
"""

from __future__ import annotations

import json
import math
from dataclasses import dataclass
from datetime import datetime
from pathlib import Path
from typing import Optional, Sequence

ATTRIBUTION = (
    "McCann, M. & Johnston, A. (2008). SECOM [Dataset]. "
    "UCI Machine Learning Repository. DOI 10.24432/C54305 (CC BY 4.0)"
)
SOURCE_URL = "https://archive.ics.uci.edu/dataset/179/secom"

MAX_MISSING_FRACTION = 0.5
TOP_SENSORS = 8
MODEL_FEATURES = 40
TRAIN_FRACTION = 0.7


@dataclass
class SecomData:
    values: list[list[Optional[float]]]  # rows x sensors, None = missing
    labels: list[int]  # 1 = fail, -1 = pass
    timestamps: list[datetime]


def parse_secom(data_text: str, labels_text: str) -> SecomData:
    values: list[list[Optional[float]]] = []
    for line in data_text.splitlines():
        line = line.strip()
        if not line:
            continue
        row: list[Optional[float]] = []
        for token in line.split():
            row.append(None if token.lower() == "nan" else float(token))
        values.append(row)
    labels: list[int] = []
    timestamps: list[datetime] = []
    for line in labels_text.splitlines():
        line = line.strip()
        if not line:
            continue
        label, _, stamp = line.partition(" ")
        labels.append(int(label))
        timestamps.append(
            datetime.strptime(stamp.strip().strip('"'), "%d/%m/%Y %H:%M:%S")
        )
    if len(values) != len(labels):
        raise ValueError(
            f"row count mismatch: {len(values)} data rows, {len(labels)} labels"
        )
    return SecomData(values=values, labels=labels, timestamps=timestamps)


def _mean(xs: Sequence[float]) -> float:
    return sum(xs) / len(xs)


def _stdev(xs: Sequence[float], mean: float) -> float:
    if len(xs) < 2:
        return 0.0
    return math.sqrt(sum((x - mean) ** 2 for x in xs) / (len(xs) - 1))


def _median(xs: Sequence[float]) -> float:
    ordered = sorted(xs)
    mid = len(ordered) // 2
    if len(ordered) % 2:
        return ordered[mid]
    return (ordered[mid - 1] + ordered[mid]) / 2


@dataclass
class SensorStats:
    index: int  # 0-based column in the raw file
    missing_fraction: float
    mean: float
    stdev: float
    pass_mean: float
    fail_mean: float
    # Standardized mean difference (Cohen's d): how far apart passed
    # and failed units sit on this sensor, in pooled standard deviations.
    effect_size: float


def sensor_stats(
    data: SecomData, row_subset: Optional[Sequence[int]] = None
) -> list[SensorStats]:
    """Stats for every usable sensor (not constant, not mostly missing).

    ``row_subset`` restricts the rows used, so model feature selection
    can look at training production only and never peek at the test
    period.
    """
    subset = list(row_subset) if row_subset is not None else range(len(data.values))
    rows = len(subset)
    columns = len(data.values[0]) if rows else 0
    stats: list[SensorStats] = []
    for col in range(columns):
        present = [
            (data.values[r][col], data.labels[r])
            for r in subset
            if data.values[r][col] is not None
        ]
        missing = 1 - len(present) / rows if rows else 1.0
        if missing > MAX_MISSING_FRACTION or len(present) < 30:
            continue
        all_values = [v for v, _ in present if v is not None]
        mean = _mean(all_values)
        stdev = _stdev(all_values, mean)
        if stdev == 0:
            continue  # constant sensor carries no signal
        pass_values = [v for v, y in present if y == -1 and v is not None]
        fail_values = [v for v, y in present if y == 1 and v is not None]
        if not pass_values or not fail_values:
            continue
        pass_mean, fail_mean = _mean(pass_values), _mean(fail_values)
        pooled = math.sqrt(
            (
                (len(pass_values) - 1) * _stdev(pass_values, pass_mean) ** 2
                + (len(fail_values) - 1) * _stdev(fail_values, fail_mean) ** 2
            )
            / (len(pass_values) + len(fail_values) - 2)
        )
        effect = (fail_mean - pass_mean) / pooled if pooled else 0.0
        stats.append(
            SensorStats(
                index=col,
                missing_fraction=missing,
                mean=mean,
                stdev=stdev,
                pass_mean=pass_mean,
                fail_mean=fail_mean,
                effect_size=effect,
            )
        )
    return stats


def _prepare_matrix(
    data: SecomData, columns: Sequence[int], train_rows: Sequence[int]
) -> tuple[list[list[float]], list[float], list[float]]:
    """Median-impute (medians from train rows only) and standardize."""
    medians: list[float] = []
    means: list[float] = []
    stdevs: list[float] = []
    for col in columns:
        train_present = [
            data.values[r][col]
            for r in train_rows
            if data.values[r][col] is not None
        ]
        median = _median([v for v in train_present if v is not None])
        filled = [
            data.values[r][col] if data.values[r][col] is not None else median
            for r in train_rows
        ]
        mean = _mean([v for v in filled if v is not None])
        stdev = _stdev([v for v in filled if v is not None], mean) or 1.0
        medians.append(median)
        means.append(mean)
        stdevs.append(stdev)
    matrix: list[list[float]] = []
    for r in range(len(data.values)):
        row = []
        for j, col in enumerate(columns):
            value = data.values[r][col]
            if value is None:
                value = medians[j]
            row.append((value - means[j]) / stdevs[j])
        matrix.append(row)
    return matrix, medians, means


def _sigmoid(z: float) -> float:
    if z >= 0:
        return 1 / (1 + math.exp(-z))
    exp_z = math.exp(z)
    return exp_z / (1 + exp_z)


def train_logistic(
    matrix: Sequence[Sequence[float]],
    labels: Sequence[int],
    rows: Sequence[int],
    *,
    epochs: int = 300,
    learning_rate: float = 0.1,
    l2: float = 0.01,
) -> tuple[list[float], float]:
    """Class-weighted logistic regression by full-batch gradient descent.

    Failures are rare (about 1 in 15), so failed units count more in
    the loss; otherwise the model learns to always say "pass".
    """
    features = len(matrix[0]) if matrix else 0
    weights = [0.0] * features
    bias = 0.0
    positives = sum(1 for r in rows if labels[r] == 1)
    negatives = len(rows) - positives
    pos_weight = negatives / positives if positives else 1.0
    total_weight = negatives + positives * pos_weight
    for _ in range(epochs):
        grad_w = [0.0] * features
        grad_b = 0.0
        for r in rows:
            z = bias + sum(w * x for w, x in zip(weights, matrix[r]))
            p = _sigmoid(z)
            y = 1.0 if labels[r] == 1 else 0.0
            weight = pos_weight if y else 1.0
            error = (p - y) * weight
            for j in range(features):
                grad_w[j] += error * matrix[r][j]
            grad_b += error
        for j in range(features):
            weights[j] -= learning_rate * (
                grad_w[j] / total_weight + l2 * weights[j]
            )
        bias -= learning_rate * grad_b / total_weight
    return weights, bias


def predict_scores(
    matrix: Sequence[Sequence[float]],
    weights: Sequence[float],
    bias: float,
    rows: Sequence[int],
) -> list[float]:
    return [
        _sigmoid(bias + sum(w * x for w, x in zip(weights, matrix[r])))
        for r in rows
    ]


def classification_metrics(
    scores: Sequence[float], labels: Sequence[int], threshold: float = 0.5
) -> dict:
    tp = sum(1 for s, y in zip(scores, labels) if s >= threshold and y == 1)
    fp = sum(1 for s, y in zip(scores, labels) if s >= threshold and y == -1)
    fn = sum(1 for s, y in zip(scores, labels) if s < threshold and y == 1)
    tn = sum(1 for s, y in zip(scores, labels) if s < threshold and y == -1)
    recall = tp / (tp + fn) if tp + fn else 0.0
    specificity = tn / (tn + fp) if tn + fp else 0.0
    precision = tp / (tp + fp) if tp + fp else 0.0
    # ROC AUC by the rank method.
    ranked = sorted(zip(scores, labels), key=lambda pair: pair[0])
    positives = tp + fn
    negatives = tn + fp
    rank_sum = 0.0
    i = 0
    while i < len(ranked):
        j = i
        while j < len(ranked) and ranked[j][0] == ranked[i][0]:
            j += 1
        average_rank = (i + 1 + j) / 2
        rank_sum += average_rank * sum(1 for k in range(i, j) if ranked[k][1] == 1)
        i = j
    auc = (
        (rank_sum - positives * (positives + 1) / 2) / (positives * negatives)
        if positives and negatives
        else 0.0
    )
    return {
        "truePositives": tp,
        "falsePositives": fp,
        "falseNegatives": fn,
        "trueNegatives": tn,
        "recall": round(recall, 4),
        "specificity": round(specificity, 4),
        "precision": round(precision, 4),
        # Balanced error rate: the metric UCI's own baselines report.
        "balancedErrorRate": round(1 - (recall + specificity) / 2, 4),
        "rocAuc": round(auc, 4),
    }


def weekly_fail_rates(data: SecomData) -> list[dict]:
    buckets: dict[str, list[int]] = {}
    for stamp, label in zip(data.timestamps, data.labels):
        iso = stamp.isocalendar()
        key = f"{iso[0]}-W{iso[1]:02d}"
        buckets.setdefault(key, []).append(label)
    return [
        {
            "week": week,
            "units": len(labels),
            "fails": sum(1 for y in labels if y == 1),
            "failRate": round(sum(1 for y in labels if y == 1) / len(labels), 4),
        }
        for week, labels in sorted(buckets.items())
    ]


def build_summary(data: SecomData) -> dict:
    order = sorted(range(len(data.values)), key=lambda r: data.timestamps[r])
    split = int(len(order) * TRAIN_FRACTION)
    train_rows, test_rows = order[:split], order[split:]

    stats = sensor_stats(data)
    ranked = sorted(stats, key=lambda s: abs(s.effect_size), reverse=True)
    top = ranked[:TOP_SENSORS]
    train_ranked = sorted(
        sensor_stats(data, train_rows),
        key=lambda s: abs(s.effect_size),
        reverse=True,
    )
    model_columns = [s.index for s in train_ranked[:MODEL_FEATURES]]

    matrix, _, _ = _prepare_matrix(data, model_columns, train_rows)
    weights, bias = train_logistic(matrix, data.labels, train_rows)
    test_scores = predict_scores(matrix, weights, bias, test_rows)
    test_labels = [data.labels[r] for r in test_rows]
    metrics = classification_metrics(test_scores, test_labels)

    fails = sum(1 for y in data.labels if y == 1)
    sensors = []
    for stat in top:
        # SPC limits from passed units only: the process as it should
        # run. Points beyond mean +/- 3 sigma of passed units flag.
        pass_values = [
            data.values[r][stat.index]
            for r in range(len(data.values))
            if data.labels[r] == -1 and data.values[r][stat.index] is not None
        ]
        pass_stdev = _stdev(
            [v for v in pass_values if v is not None], stat.pass_mean
        )
        series = []
        for r in order[::4]:  # every 4th unit keeps the payload small
            value = data.values[r][stat.index]
            series.append(
                {
                    "t": data.timestamps[r].isoformat(),
                    "v": None if value is None else round(value, 4),
                    "fail": data.labels[r] == 1,
                }
            )
        sensors.append(
            {
                "id": f"Sensor {stat.index + 1}",
                "column": stat.index + 1,
                "missingPercent": round(stat.missing_fraction * 100, 1),
                "passMean": round(stat.pass_mean, 4),
                "failMean": round(stat.fail_mean, 4),
                "effectSize": round(stat.effect_size, 3),
                "controlLow": round(stat.pass_mean - 3 * pass_stdev, 4),
                "controlHigh": round(stat.pass_mean + 3 * pass_stdev, 4),
                "series": series,
            }
        )

    return {
        "synthetic": False,
        "source": "UCI SECOM",
        "attribution": ATTRIBUTION,
        "sourceUrl": SOURCE_URL,
        "units": len(data.values),
        "sensors": len(data.values[0]) if data.values else 0,
        "usableSensors": len(stats),
        "fails": fails,
        "passes": len(data.labels) - fails,
        "failRate": round(fails / len(data.labels), 4),
        "from": min(data.timestamps).date().isoformat(),
        "to": max(data.timestamps).date().isoformat(),
        "weekly": weekly_fail_rates(data),
        "topSensors": sensors,
        "model": {
            "kind": "Logistic regression on the 40 sensors that differ most between passed and failed units",
            "trainUnits": len(train_rows),
            "testUnits": len(test_rows),
            "testFails": sum(1 for y in test_labels if y == 1),
            **metrics,
        },
    }


def summarize_files(data_path: Path, labels_path: Path) -> dict:
    data = parse_secom(
        data_path.read_text(encoding="utf-8"),
        labels_path.read_text(encoding="utf-8"),
    )
    return build_summary(data)


def write_summary(summary: dict, output_path: Path) -> None:
    output_path.parent.mkdir(parents=True, exist_ok=True)
    output_path.write_text(
        json.dumps(summary, indent=2) + "\n", encoding="utf-8"
    )
