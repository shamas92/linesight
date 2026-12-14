import csv
import io
import json
import tempfile
import unittest
from contextlib import redirect_stdout
from pathlib import Path

from processlens_analytics.cli import main
from processlens_analytics.export import (
    dataset_to_dict,
    dataset_to_json,
    readings_to_csv,
    write_csv,
    write_json,
)
from processlens_analytics.rules import evaluate_rules
from processlens_analytics.simulator import generate_demo
from processlens_analytics.spc import extract_values, summarize


class ExportTests(unittest.TestCase):
    def setUp(self):
        self.readings = generate_demo(seed=42, count=120)
        self.events = evaluate_rules(
            self.readings, center_line=180.0, sigma=1.5
        )
        self.summary = summarize(
            extract_values(self.readings),
            lower_spec_limit=172.0,
            upper_spec_limit=188.0,
        )

    def test_json_document_is_labelled_synthetic(self):
        document = json.loads(
            dataset_to_json(
                self.readings, self.events, self.summary, seed=42
            )
        )
        self.assertTrue(document["synthetic"])
        self.assertIn("Synthetic", document["disclaimer"])
        self.assertEqual(document["seed"], 42)
        self.assertEqual(document["reading_count"], 120)
        self.assertEqual(len(document["readings"]), 120)
        self.assertTrue(document["events"])
        self.assertIn("cpk", document["summary"]["capability"])
        missing = [
            r for r in document["readings"] if r["value"] is None
        ]
        self.assertTrue(missing)
        self.assertTrue(all(r["synthetic"] for r in document["readings"]))

    def test_dataset_dict_without_summary(self):
        document = dataset_to_dict(self.readings)
        self.assertNotIn("summary", document)
        self.assertEqual(document["events"], [])

    def test_csv_round_trip(self):
        text = readings_to_csv(self.readings)
        rows = list(csv.DictReader(io.StringIO(text)))
        self.assertEqual(len(rows), 120)
        self.assertEqual(rows[0]["equipment_id"], "ETCH-01")
        self.assertEqual(rows[0]["synthetic"], "True")
        missing_rows = [r for r in rows if r["value"] == ""]
        self.assertTrue(missing_rows)
        self.assertTrue(
            all(r["quality"] == "missing" for r in missing_rows)
        )

    def test_write_files_creates_parent_dirs(self):
        with tempfile.TemporaryDirectory() as tmp:
            json_path = write_json(
                Path(tmp) / "nested" / "sample.json",
                self.readings,
                self.events,
                self.summary,
                seed=42,
            )
            csv_path = write_csv(
                Path(tmp) / "nested" / "sample.csv", self.readings
            )
            self.assertTrue(json_path.is_file())
            self.assertTrue(csv_path.is_file())
            json.loads(json_path.read_text(encoding="utf-8"))


class CliTests(unittest.TestCase):
    def run_cli(self, argv):
        buffer = io.StringIO()
        with redirect_stdout(buffer):
            code = main(argv)
        return code, buffer.getvalue()

    def test_generate_json_to_stdout(self):
        code, output = self.run_cli(
            ["generate", "--seed", "42", "--count", "60"]
        )
        self.assertEqual(code, 0)
        document = json.loads(output)
        self.assertTrue(document["synthetic"])
        self.assertEqual(document["reading_count"], 60)

    def test_generate_csv_to_stdout(self):
        code, output = self.run_cli(
            ["generate", "--format", "csv", "--count", "30"]
        )
        self.assertEqual(code, 0)
        rows = list(csv.DictReader(io.StringIO(output)))
        self.assertEqual(len(rows), 30)

    def test_generate_to_file_reports_summary(self):
        with tempfile.TemporaryDirectory() as tmp:
            target = Path(tmp) / "sample.json"
            code, output = self.run_cli(
                [
                    "generate",
                    "--seed",
                    "42",
                    "--count",
                    "120",
                    "--output",
                    str(target),
                ]
            )
            self.assertEqual(code, 0)
            self.assertTrue(target.is_file())
            report = json.loads(output)
            self.assertTrue(report["synthetic"])
            self.assertEqual(report["readings"], 120)
            self.assertGreater(report["events"], 0)
            self.assertIn("DQ-MISSING", report["event_rule_ids"])

    def test_generate_no_scenarios(self):
        code, output = self.run_cli(
            ["generate", "--count", "40", "--no-scenarios"]
        )
        self.assertEqual(code, 0)
        document = json.loads(output)
        labels = {r["ground_truth"] for r in document["readings"]}
        self.assertEqual(labels, {"normal"})

    def test_generate_rejects_tiny_count(self):
        code, _ = self.run_cli(["generate", "--count", "1"])
        self.assertEqual(code, 2)

    def test_cli_output_is_deterministic(self):
        _, first = self.run_cli(["generate", "--seed", "9", "--count", "50"])
        _, second = self.run_cli(["generate", "--seed", "9", "--count", "50"])
        self.assertEqual(first, second)


if __name__ == "__main__":
    unittest.main()
