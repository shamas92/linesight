import unittest
from datetime import datetime, timedelta, timezone

from processlens_analytics.models import SensorReading
from processlens_analytics.rules import RULE_DESCRIPTIONS, evaluate_rules
from processlens_analytics.simulator import generate_demo

START = datetime(2026, 1, 5, 8, 0, tzinfo=timezone.utc)


def make_readings(values, qualities=None, late_indices=()):
    readings = []
    for index, value in enumerate(values):
        timestamp = START + timedelta(minutes=index)
        quality = "ok"
        if value is None:
            quality = "missing"
        if qualities and index in qualities:
            quality = qualities[index]
        received = timestamp
        if index in late_indices:
            quality = "late"
            received = timestamp + timedelta(minutes=15)
        readings.append(
            SensorReading(
                sequence=index,
                timestamp=timestamp,
                received_at=received,
                equipment_id="ETCH-01",
                sensor_id="ETCH-01-TEMP-01",
                parameter="chamber_temperature",
                value=value,
                unit="degC",
                quality=quality,
            )
        )
    return readings


def rule_ids(events):
    return [event.rule_id for event in events]


class RuleTests(unittest.TestCase):
    def evaluate(self, values, **kwargs):
        kwargs.setdefault("center_line", 0.0)
        kwargs.setdefault("sigma", 1.0)
        return evaluate_rules(make_readings(values), **kwargs)

    def test_we1_point_beyond_three_sigma(self):
        events = self.evaluate([0.1, -0.2, 3.5, 0.0])
        we1 = [e for e in events if e.rule_id == "WE-1"]
        self.assertEqual(len(we1), 1)
        self.assertEqual(we1[0].start_index, 2)
        self.assertEqual(we1[0].severity, "critical")
        self.assertEqual(we1[0].event_id, "WE-1-2-2")

    def test_we1_boundary_is_strict(self):
        self.assertNotIn("WE-1", rule_ids(self.evaluate([3.0, -3.0])))

    def test_we2_two_of_three_beyond_two_sigma(self):
        events = self.evaluate([2.5, 0.1, 2.6])
        self.assertIn("WE-2", rule_ids(events))

    def test_we2_needs_same_side(self):
        events = self.evaluate([2.5, 0.1, -2.6])
        self.assertNotIn("WE-2", rule_ids(events))

    def test_window_rules_emit_once_per_cluster(self):
        events = self.evaluate([2.5] * 12)
        self.assertEqual(rule_ids(events).count("WE-2"), 1)
        self.assertEqual(rule_ids(events).count("WE-3"), 1)

    def test_we3_four_of_five_beyond_one_sigma(self):
        events = self.evaluate([1.5, 1.6, 0.2, 1.7, 1.8])
        self.assertIn("WE-3", rule_ids(events))

    def test_we4_eight_same_side(self):
        events = self.evaluate([0.4] * 8)
        we4 = [e for e in events if e.rule_id == "WE-4"]
        self.assertEqual(len(we4), 1)
        self.assertEqual((we4[0].start_index, we4[0].end_index), (0, 7))

    def test_we4_seven_points_do_not_fire(self):
        self.assertNotIn("WE-4", rule_ids(self.evaluate([0.4] * 7)))

    def test_we4_missing_value_breaks_run(self):
        values = [0.4] * 4 + [None] + [0.4] * 4
        self.assertNotIn("WE-4", rule_ids(self.evaluate(values)))

    def test_nelson3_trend(self):
        events = self.evaluate([-0.5, -0.3, -0.1, 0.1, 0.3, 0.5])
        self.assertIn("NELSON-3", rule_ids(events))
        down = self.evaluate([0.5, 0.3, 0.1, -0.1, -0.3, -0.5])
        self.assertIn("NELSON-3", rule_ids(down))

    def test_nelson3_equal_values_break_trend(self):
        events = self.evaluate([0.1, 0.2, 0.3, 0.3, 0.4, 0.5])
        self.assertNotIn("NELSON-3", rule_ids(events))

    def test_nelson4_alternating(self):
        values = [0.5, -0.5] * 7
        self.assertIn("NELSON-4", rule_ids(self.evaluate(values)))

    def test_nelson7_stratification(self):
        values = [0.2, -0.2] * 7 + [0.1]
        self.assertIn("NELSON-7", rule_ids(self.evaluate(values)))

    def test_nelson8_mixture(self):
        values = [1.5, -1.6, 1.7, -1.5, 1.6, -1.7, 1.8, -1.8]
        self.assertIn("NELSON-8", rule_ids(self.evaluate(values)))

    def test_dq_stuck(self):
        events = self.evaluate([0.1, 0.7, 0.7, 0.7, 0.7, 0.7, -0.1])
        stuck = [e for e in events if e.rule_id == "DQ-STUCK"]
        self.assertEqual(len(stuck), 1)
        self.assertEqual((stuck[0].start_index, stuck[0].end_index), (1, 5))

    def test_dq_stuck_below_min_run(self):
        events = self.evaluate([0.7, 0.7, 0.7, 0.7])
        self.assertNotIn("DQ-STUCK", rule_ids(events))

    def test_dq_missing_and_late(self):
        readings = make_readings(
            [0.1, None, None, 0.2, 0.3], late_indices={3, 4}
        )
        events = evaluate_rules(readings, center_line=0.0, sigma=1.0)
        missing = [e for e in events if e.rule_id == "DQ-MISSING"]
        late = [e for e in events if e.rule_id == "DQ-LATE"]
        self.assertEqual(len(missing), 1)
        self.assertEqual((missing[0].start_index, missing[0].end_index), (1, 2))
        self.assertEqual(len(late), 1)
        self.assertEqual((late[0].start_index, late[0].end_index), (3, 4))

    def test_data_quality_can_be_disabled(self):
        events = self.evaluate([None, None], include_data_quality=False)
        self.assertEqual(events, [])

    def test_empty_input(self):
        self.assertEqual(evaluate_rules([]), [])

    def test_sigma_must_be_positive(self):
        with self.assertRaises(ValueError):
            self.evaluate([0.1, 0.2], sigma=0.0)

    def test_centre_and_sigma_estimated_when_omitted(self):
        readings = make_readings([10.0, 10.1, 9.9, 10.2] * 5 + [30.0])
        events = evaluate_rules(readings)
        self.assertTrue(events)  # the 30.0 outlier trips at least one rule
        self.assertTrue(all(e.synthetic for e in events))

    def test_events_sorted_by_end_index(self):
        readings = generate_demo(seed=42, count=120)
        events = evaluate_rules(readings, center_line=180.0, sigma=1.5)
        ends = [e.end_index for e in events]
        self.assertEqual(ends, sorted(ends))

    def test_demo_series_trips_expected_rules(self):
        readings = generate_demo(seed=42, count=120)
        events = evaluate_rules(readings, center_line=180.0, sigma=1.5)
        ids = set(rule_ids(events))
        # Spike/drift should trip a zone rule; labelled faults trip DQ rules.
        self.assertIn("DQ-MISSING", ids)
        self.assertIn("DQ-LATE", ids)
        self.assertIn("DQ-STUCK", ids)
        self.assertTrue(ids & {"WE-1", "WE-2", "WE-3", "WE-4"})

    def test_every_rule_id_is_documented(self):
        readings = generate_demo(seed=42, count=120)
        events = evaluate_rules(readings, center_line=180.0, sigma=1.5)
        for event in events:
            self.assertIn(event.rule_id, RULE_DESCRIPTIONS)
            document = event.to_dict()
            self.assertEqual(document["rule_id"], event.rule_id)
            self.assertTrue(document["synthetic"])


if __name__ == "__main__":
    unittest.main()
