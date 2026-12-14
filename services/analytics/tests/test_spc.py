import math
import statistics
import unittest

from processlens_analytics.simulator import generate_demo
from processlens_analytics.spc import (
    control_limits,
    extract_values,
    mean,
    process_capability,
    sample_stdev,
    summarize,
)


class SpcTests(unittest.TestCase):
    def test_mean(self):
        self.assertEqual(mean([1, 2, 3, 4]), 2.5)
        self.assertEqual(mean([2.0, None, 4.0]), 3.0)

    def test_mean_rejects_empty(self):
        with self.assertRaises(ValueError):
            mean([])
        with self.assertRaises(ValueError):
            mean([None, None])

    def test_sample_stdev_matches_statistics_module(self):
        values = [2.0, 4.0, 4.0, 4.0, 5.0, 5.0, 7.0, 9.0]
        self.assertAlmostEqual(
            sample_stdev(values), statistics.stdev(values), places=12
        )

    def test_sample_stdev_needs_two_values(self):
        with self.assertRaises(ValueError):
            sample_stdev([1.0])
        with self.assertRaises(ValueError):
            sample_stdev([1.0, None])

    def test_non_finite_values_rejected(self):
        with self.assertRaises(ValueError):
            mean([1.0, math.inf])
        with self.assertRaises(ValueError):
            sample_stdev([1.0, math.nan])

    def test_control_limits_from_sample(self):
        values = [10.0, 12.0, 14.0]  # mean 12, sample stdev 2
        limits = control_limits(values)
        self.assertEqual(limits.center_line, 12.0)
        self.assertEqual(limits.sigma, 2.0)
        self.assertEqual(limits.upper_control_limit, 18.0)
        self.assertEqual(limits.lower_control_limit, 6.0)

    def test_control_limits_explicit_centre_and_sigma(self):
        limits = control_limits(center_line=180.0, sigma=1.5, k=3.0)
        self.assertEqual(limits.upper_control_limit, 184.5)
        self.assertEqual(limits.lower_control_limit, 175.5)
        self.assertEqual(limits.zone_limit(2, 1), 183.0)
        self.assertEqual(limits.zone_limit(1, -1), 178.5)
        with self.assertRaises(ValueError):
            limits.zone_limit(1, 0)

    def test_control_limits_requires_inputs(self):
        with self.assertRaises(ValueError):
            control_limits()
        with self.assertRaises(ValueError):
            control_limits(center_line=1.0, sigma=-1.0)
        with self.assertRaises(ValueError):
            control_limits([1.0, 2.0], k=0)

    def test_capability_centred_process(self):
        # mean 100, sample stdev 2 -> Cp = 24/12 = 2, Cpk = 2.
        values = [98.0, 100.0, 102.0]
        capability = process_capability(
            values, lower_spec_limit=88.0, upper_spec_limit=112.0
        )
        self.assertAlmostEqual(capability.cp, 2.0)
        self.assertAlmostEqual(capability.cpu, 2.0)
        self.assertAlmostEqual(capability.cpl, 2.0)
        self.assertAlmostEqual(capability.cpk, 2.0)

    def test_capability_off_centre_penalises_cpk_not_cp(self):
        values = [104.0, 106.0, 108.0]  # mean 106, stdev 2
        capability = process_capability(
            values, lower_spec_limit=88.0, upper_spec_limit=112.0
        )
        self.assertAlmostEqual(capability.cp, 2.0)
        self.assertAlmostEqual(capability.cpu, 1.0)
        self.assertAlmostEqual(capability.cpk, 1.0)

    def test_capability_one_sided(self):
        values = [98.0, 100.0, 102.0]
        capability = process_capability(values, upper_spec_limit=112.0)
        self.assertIsNone(capability.cp)
        self.assertIsNone(capability.cpl)
        self.assertAlmostEqual(capability.cpk, capability.cpu)

    def test_capability_validation(self):
        with self.assertRaises(ValueError):
            process_capability([1.0, 2.0])
        with self.assertRaises(ValueError):
            process_capability(
                [1.0, 2.0], lower_spec_limit=5.0, upper_spec_limit=5.0
            )
        with self.assertRaises(ValueError):
            process_capability(
                [3.0, 3.0, 3.0], lower_spec_limit=0.0, upper_spec_limit=6.0
            )

    def test_summarize_with_and_without_specs(self):
        plain = summarize([10.0, 12.0, 14.0])
        self.assertEqual(plain.count, 3)
        self.assertEqual(plain.minimum, 10.0)
        self.assertEqual(plain.maximum, 14.0)
        self.assertIsNone(plain.capability)
        self.assertTrue(plain.synthetic)

        with_specs = summarize(
            [10.0, 12.0, 14.0], lower_spec_limit=0.0, upper_spec_limit=24.0
        )
        self.assertIsNotNone(with_specs.capability)
        document = with_specs.to_dict()
        self.assertEqual(document["control_limits"]["center_line"], 12.0)
        self.assertIn("cpk", document["capability"])

    def test_extract_values_skips_missing(self):
        readings = generate_demo(seed=42, count=120)
        values = extract_values(readings)
        missing = sum(1 for r in readings if r.value is None)
        self.assertGreater(missing, 0)
        self.assertEqual(len(values), len(readings) - missing)


if __name__ == "__main__":
    unittest.main()
