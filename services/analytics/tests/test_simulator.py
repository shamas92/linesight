import unittest
from datetime import timedelta

from processlens_analytics.simulator import (
    ScenarioSegment,
    SimulatorConfig,
    default_demo_segments,
    generate_demo,
    simulate,
)


class SimulatorTests(unittest.TestCase):
    def test_same_seed_is_deterministic(self):
        config = SimulatorConfig(seed=7, count=50)
        first = [r.to_dict() for r in simulate(config)]
        second = [r.to_dict() for r in simulate(config)]
        self.assertEqual(first, second)

    def test_different_seed_changes_values(self):
        a = [r.value for r in simulate(SimulatorConfig(seed=1, count=20))]
        b = [r.value for r in simulate(SimulatorConfig(seed=2, count=20))]
        self.assertNotEqual(a, b)

    def test_normal_operation_centres_on_target(self):
        readings = simulate(
            SimulatorConfig(seed=3, count=400, target=50.0, sigma=2.0)
        )
        values = [r.value for r in readings]
        self.assertAlmostEqual(sum(values) / len(values), 50.0, delta=0.5)
        self.assertTrue(all(r.ground_truth == "normal" for r in readings))
        self.assertTrue(all(r.synthetic for r in readings))

    def test_timestamps_advance_by_interval(self):
        config = SimulatorConfig(seed=1, count=3, interval_seconds=90)
        readings = simulate(config)
        self.assertEqual(
            readings[1].timestamp - readings[0].timestamp,
            timedelta(seconds=90),
        )
        self.assertEqual([r.sequence for r in readings], [0, 1, 2])

    def test_zero_sigma_gives_exact_target(self):
        readings = simulate(SimulatorConfig(seed=1, count=5, sigma=0.0))
        self.assertTrue(all(r.value == 180.0 for r in readings))

    def test_drift_moves_mean_by_magnitude(self):
        config = SimulatorConfig(seed=5, count=20, sigma=0.0)
        readings = simulate(config, [ScenarioSegment("drift", 10, 10, 5.0)])
        self.assertEqual(readings[9].value, 180.0)
        self.assertAlmostEqual(readings[10].value, 180.5)
        self.assertAlmostEqual(readings[19].value, 185.0)
        self.assertEqual(readings[19].ground_truth, "drift")

    def test_spike_offsets_only_its_segment(self):
        config = SimulatorConfig(seed=5, count=10, sigma=0.0)
        readings = simulate(config, [ScenarioSegment("spike", 4, 1, 9.0)])
        self.assertEqual(readings[4].value, 189.0)
        self.assertEqual(readings[3].value, 180.0)
        self.assertEqual(readings[5].value, 180.0)

    def test_stuck_freezes_last_value(self):
        config = SimulatorConfig(seed=11, count=12)
        readings = simulate(config, [ScenarioSegment("stuck", 6, 4)])
        frozen = readings[5].value
        for reading in readings[6:10]:
            self.assertEqual(reading.value, frozen)
            self.assertEqual(reading.quality, "stuck")
            self.assertEqual(reading.ground_truth, "stuck")

    def test_stuck_at_start_uses_target(self):
        config = SimulatorConfig(seed=11, count=6)
        readings = simulate(config, [ScenarioSegment("stuck", 0, 3)])
        self.assertTrue(all(r.value == 180.0 for r in readings[:3]))

    def test_missing_values_are_none(self):
        config = SimulatorConfig(seed=5, count=10)
        readings = simulate(config, [ScenarioSegment("missing", 3, 3)])
        for reading in readings[3:6]:
            self.assertIsNone(reading.value)
            self.assertEqual(reading.quality, "missing")
        self.assertIsNotNone(readings[6].value)

    def test_late_readings_delay_received_at(self):
        config = SimulatorConfig(seed=5, count=10)
        readings = simulate(config, [ScenarioSegment("late", 2, 2, 600.0)])
        for reading in readings[2:4]:
            self.assertEqual(
                reading.received_at - reading.timestamp,
                timedelta(seconds=600),
            )
            self.assertEqual(reading.quality, "late")
            self.assertIsNotNone(reading.value)
        self.assertEqual(readings[0].received_at, readings[0].timestamp)

    def test_last_overlapping_segment_wins(self):
        config = SimulatorConfig(seed=5, count=10, sigma=0.0)
        readings = simulate(
            config,
            [
                ScenarioSegment("spike", 4, 3, 9.0),
                ScenarioSegment("missing", 5, 1),
            ],
        )
        self.assertEqual(readings[4].ground_truth, "spike")
        self.assertEqual(readings[5].ground_truth, "missing")
        self.assertIsNone(readings[5].value)
        self.assertEqual(readings[6].ground_truth, "spike")

    def test_invalid_config_rejected(self):
        with self.assertRaises(ValueError):
            simulate(SimulatorConfig(count=0))
        with self.assertRaises(ValueError):
            simulate(SimulatorConfig(sigma=-1.0))
        with self.assertRaises(ValueError):
            simulate(SimulatorConfig(interval_seconds=0))

    def test_invalid_segment_rejected(self):
        config = SimulatorConfig(count=10)
        with self.assertRaises(ValueError):
            simulate(config, [ScenarioSegment("explode", 0, 1)])
        with self.assertRaises(ValueError):
            simulate(config, [ScenarioSegment("spike", 9, 2)])
        with self.assertRaises(ValueError):
            simulate(config, [ScenarioSegment("late", 0, 1, -5.0)])

    def test_demo_series_contains_every_scenario(self):
        readings = generate_demo(seed=42, count=120)
        labels = {r.ground_truth for r in readings}
        self.assertEqual(
            labels, {"normal", "drift", "spike", "stuck", "missing", "late"}
        )
        self.assertEqual(len(readings), 120)

    def test_demo_segments_empty_for_tiny_series(self):
        self.assertEqual(default_demo_segments(10), [])
        self.assertEqual(len(generate_demo(seed=1, count=10)), 10)


if __name__ == "__main__":
    unittest.main()
