"""Tests for the versioned coverage comparison."""

import json
from pathlib import Path
import tempfile
import unittest

from compare_coverage import counts, read_baseline, read_coverage, render_comparison


class CoverageComparisonTests(unittest.TestCase):
    def test_unchanged_increased_and_decreased_rates(self):
        baseline = {"lines": (5, 10), "branches": (5, 10)}
        unchanged = render_comparison(baseline, baseline)
        self.assertEqual(unchanged.count("+0.00 pp"), 2)
        changed = render_comparison({"lines": (8, 10), "branches": (4, 10)}, baseline)
        self.assertIn("+30.00 pp", changed)
        self.assertIn("-10.00 pp", changed)

    def test_changed_denominators_are_visible(self):
        baseline = {"lines": (5, 10), "branches": (5, 10)}
        report = render_comparison({"lines": (6, 12), "branches": (6, 12)}, baseline)
        self.assertIn("5/10 (50.00%)", report)
        self.assertIn("6/12 (50.00%)", report)
        self.assertEqual(report.count("+0.00 pp"), 2)

    def test_invalid_counts_are_rejected(self):
        for covered, valid in ((1, 0), (-1, 2), (3, 2), (True, 2)):
            with self.subTest(covered=covered, valid=valid):
                with self.assertRaises(ValueError):
                    counts(covered, valid)

    def test_reads_cobertura_and_baseline_and_rejects_unknown_schema(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)
            coverage = path / "coverage.xml"
            coverage.write_text(
                '<coverage lines-covered="3" lines-valid="4" branches-covered="1" branches-valid="2"/>',
                encoding="utf-8",
            )
            self.assertEqual(read_coverage(coverage), {"lines": (3, 4), "branches": (1, 2)})
            baseline = path / "baseline.json"
            baseline.write_text(json.dumps({"schema_version": 2}), encoding="utf-8")
            with self.assertRaises(ValueError):
                read_baseline(baseline)
            baseline.write_text(json.dumps({
                "schema_version": 1,
                "lines": {"covered": 3, "valid": 4},
                "branches": {"covered": 1, "valid": 2},
            }), encoding="utf-8")
            self.assertEqual(read_baseline(baseline), read_coverage(coverage))


if __name__ == "__main__":
    unittest.main()
