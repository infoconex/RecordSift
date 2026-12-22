"""Synthetic tests for the deterministic build experiment report."""

import json
import shutil
import tempfile
import unittest
from pathlib import Path

import compare_deterministic_builds as experiment
from test_build_reproducibility import make_build, SOURCE


def make_experiment(root):
    for mode in experiment.MODES:
        for label in experiment.LABELS:
            build = make_build(root / ("experiment-" + mode + "-" + label))
            path = build / "environment.json"
            environment = json.loads(path.read_text(encoding="utf-8"))
            checkout = r"D:\runner\experiment\alternative" if label == "B" else r"D:\runner\experiment\a"
            environment["checkoutPath"] = checkout
            environment["experiment"] = {
                "compilerMode": mode, "packageVariantsMeasured": True, "sourceDateEpoch": "1797890000",
            }
            environment["observedCompilerTaskParameters"] = ["Task Parameter:Deterministic=True (TaskId:1)"]
            if mode == "mapped":
                environment["observedCompilerTaskParameters"].append(
                    "Task Parameter:PathMap=" + checkout + "=/_/recordsift (TaskId:1)")
            environment["projectSettings"] = [
                {"project": name, "properties": {
                    "Deterministic": "true",
                    "PathMap": checkout + "=/_/recordsift" if mode == "mapped" else "",
                }} for name in experiment.baseline.NAMES
            ]
            path.write_text(json.dumps(environment), encoding="utf-8")
            for variant in ("clock", "fixed"):
                target = build / ("nuget-" + variant)
                target.mkdir()
                shutil.copyfile(build / "files" / experiment.baseline.PACKAGE, target / experiment.baseline.PACKAGE)


class ExperimentTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        make_experiment(self.root)

    def tearDown(self):
        self.temp.cleanup()

    def test_pairs_and_package_modes(self):
        report = experiment.summarize(self.root, SOURCE)
        for mode in experiment.MODES:
            self.assertFalse(report["modes"][mode]["A-B"]["sameCheckoutPath"])
            self.assertTrue(report["modes"][mode]["A-C"]["sameCheckoutPath"])
            self.assertTrue(report["modes"][mode]["A-B"]["packages"]["fixed"]["entryBytesEqual"])
        self.assertIn("A-C", experiment.markdown(report))

    def test_rejects_wrong_mode(self):
        path = self.root / "experiment-mapped-A" / "environment.json"
        data = json.loads(path.read_text(encoding="utf-8"))
        data["experiment"]["compilerMode"] = "baseline"
        path.write_text(json.dumps(data), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "experiment settings"):
            experiment.summarize(self.root, SOURCE)

    def test_rejects_missing_path_mapping(self):
        path = self.root / "experiment-mapped-A" / "environment.json"
        data = json.loads(path.read_text(encoding="utf-8"))
        data["projectSettings"][0]["properties"]["PathMap"] = ""
        path.write_text(json.dumps(data), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "mapping"):
            experiment.summarize(self.root, SOURCE)

    def test_rejects_mapping_in_deterministic_only_control(self):
        path = self.root / "experiment-deterministic-A" / "environment.json"
        data = json.loads(path.read_text(encoding="utf-8"))
        data["projectSettings"][0]["properties"]["PathMap"] = data["checkoutPath"] + "=/_/recordsift"
        path.write_text(json.dumps(data), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "control"):
            experiment.summarize(self.root, SOURCE)

    def test_rejects_inconsistent_commit_timestamps(self):
        path = self.root / "experiment-mapped-A" / "environment.json"
        data = json.loads(path.read_text(encoding="utf-8"))
        data["experiment"]["sourceDateEpoch"] = "1797890001"
        path.write_text(json.dumps(data), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "timestamp"):
            experiment.summarize(self.root, SOURCE)

    def test_rejects_missing_package_variant(self):
        (self.root / "experiment-mapped-A" / "nuget-fixed" / experiment.baseline.PACKAGE).unlink()
        with self.assertRaises(FileNotFoundError):
            experiment.summarize(self.root, SOURCE)

    def test_rejects_modified_package_payload(self):
        build = self.root / "experiment-mapped-A"
        path = build / "files" / (experiment.baseline.NAMES[0] + ".dll")
        path.write_bytes(b"changed")
        with self.assertRaisesRegex(ValueError, "payload"):
            experiment.compare_packages(build, build, "fixed")


if __name__ == "__main__":
    unittest.main()
