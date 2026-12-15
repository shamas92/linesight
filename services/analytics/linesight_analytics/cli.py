"""Command-line interface: generate a labelled synthetic dataset.

Examples (from ``services/analytics``)::

    python -m linesight_analytics generate --seed 42 --count 120 \
        --format json --output sample.json
    python -m linesight_analytics generate --format csv --output sample.csv
    python -m linesight_analytics generate --format json   # to stdout
"""

from __future__ import annotations

import argparse
import json
from pathlib import Path
import sys
from typing import Optional, Sequence

from .export import dataset_to_json, readings_to_csv, write_csv, write_json
from .rules import evaluate_rules
from .simulator import SimulatorConfig, default_demo_segments, simulate
from .secom import summarize_files, write_summary
from .spc import extract_values, summarize

# Specification limits for the demo parameter (chamber temperature, degC).
# They exist so Cp/Cpk can be demonstrated; they are invented, like the data.
DEMO_LOWER_SPEC = 172.0
DEMO_UPPER_SPEC = 188.0
# Baseline limits from the simulator target/sigma, used for rule checks so a
# drift in the demo data is judged against the intended process, not itself.
DEMO_CENTER_LINE = 180.0
DEMO_SIGMA = 1.5


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="linesight-analytics",
        description=(
            "Generate deterministic synthetic equipment-sensor data with "
            "SPC summary and rule events. All output is synthetic."
        ),
    )
    subparsers = parser.add_subparsers(dest="command", required=True)

    generate = subparsers.add_parser(
        "generate", help="Generate the demo dataset as JSON or CSV."
    )
    generate.add_argument("--seed", type=int, default=42)
    generate.add_argument("--count", type=int, default=120)
    generate.add_argument(
        "--format", choices=("json", "csv"), default="json"
    )
    generate.add_argument(
        "--output",
        default=None,
        help="Output file path. Omit to write to stdout.",
    )
    secom = subparsers.add_parser(
        "secom",
        help="Summarize the real UCI SECOM dataset into dashboard JSON.",
    )
    secom.add_argument("--data", required=True, help="Path to secom.data")
    secom.add_argument(
        "--labels", required=True, help="Path to secom_labels.data"
    )
    secom.add_argument("--output", required=True, help="Summary JSON path")

    generate.add_argument(
        "--no-scenarios",
        action="store_true",
        help="Generate plain normal-operation data without fault segments.",
    )
    return parser


def _generate(args: argparse.Namespace) -> int:
    if args.count < 2:
        print("error: --count must be at least 2", file=sys.stderr)
        return 2
    config = SimulatorConfig(seed=args.seed, count=args.count)
    segments = [] if args.no_scenarios else default_demo_segments(args.count)
    readings = simulate(config, segments)
    events = evaluate_rules(
        readings, center_line=DEMO_CENTER_LINE, sigma=DEMO_SIGMA
    )
    summary = summarize(
        extract_values(readings),
        lower_spec_limit=DEMO_LOWER_SPEC,
        upper_spec_limit=DEMO_UPPER_SPEC,
    )

    if args.format == "csv":
        if args.output:
            write_csv(args.output, readings)
        else:
            sys.stdout.write(readings_to_csv(readings))
    else:
        if args.output:
            write_json(args.output, readings, events, summary, seed=args.seed)
        else:
            sys.stdout.write(
                dataset_to_json(readings, events, summary, seed=args.seed)
            )

    if args.output:
        report = {
            "synthetic": True,
            "output": args.output,
            "format": args.format,
            "seed": args.seed,
            "readings": len(readings),
            "events": len(events),
            "event_rule_ids": sorted({event.rule_id for event in events}),
            "mean": summary.mean,
            "sample_stdev": summary.sample_stdev,
            "cpk": summary.capability.cpk if summary.capability else None,
        }
        print(json.dumps(report, indent=2))
    return 0


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = build_parser()
    args = parser.parse_args(argv)
    if args.command == "generate":
        return _generate(args)
    if args.command == "secom":
        summary = summarize_files(Path(args.data), Path(args.labels))
        write_summary(summary, Path(args.output))
        print(json.dumps({"synthetic": False, "output": args.output,
                          "units": summary["units"],
                          "fails": summary["fails"]}, indent=2))
        return 0
    parser.error(f"unknown command {args.command!r}")
    return 2


if __name__ == "__main__":
    raise SystemExit(main())
