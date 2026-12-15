import unittest

from linesight_analytics.secom import (
    build_summary,
    classification_metrics,
    parse_secom,
    sensor_stats,
)

DATA = "\n".join(
    f"{i} {10 + (5 if i % 7 == 0 else 0)} 3 NaN" for i in range(70)
)
LABELS = "\n".join(
    f"{1 if i % 7 == 0 else -1} \"{1 + i % 28:02d}/08/2008 10:00:00\""
    for i in range(70)
)


class SecomTests(unittest.TestCase):
    def test_parse(self):
        data = parse_secom(DATA, LABELS)
        self.assertEqual(len(data.values), 70)
        self.assertEqual(sum(1 for y in data.labels if y == 1), 10)
        self.assertIsNone(data.values[0][3])

    def test_constant_and_empty_sensors_dropped(self):
        data = parse_secom(DATA, LABELS)
        columns = [s.index for s in sensor_stats(data)]
        self.assertNotIn(2, columns)  # constant
        self.assertNotIn(3, columns)  # all missing

    def test_summary_is_real_and_complete(self):
        summary = build_summary(parse_secom(DATA, LABELS))
        self.assertFalse(summary["synthetic"])
        self.assertEqual(summary["units"], 70)
        self.assertIn("10.24432/C54305", summary["attribution"])
        self.assertIn("balancedErrorRate", summary["model"])

    def test_metrics(self):
        metrics = classification_metrics([0.9, 0.8, 0.1, 0.2], [1, -1, -1, 1])
        self.assertEqual(metrics["truePositives"], 1)
        self.assertEqual(metrics["falsePositives"], 1)
        self.assertAlmostEqual(metrics["recall"], 0.5)


if __name__ == "__main__":
    unittest.main()
