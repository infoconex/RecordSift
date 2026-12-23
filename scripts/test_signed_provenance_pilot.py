"""Offline tests for the pilot verifier. These do not create attestations."""

import hashlib
import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

import verify_signed_provenance_pilot as pilot


class PilotVerifierTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.package = Path(self.directory.name) / "candidate.nupkg"
        self.package.write_bytes(b"candidate")
        self.digest = hashlib.sha256(self.package.read_bytes()).hexdigest()
        self.source = "a" * 40
        self.report = Path(self.directory.name) / "report.json"
        self.commands = []

    def fake_gh(self, command, **kwargs):
        self.commands.append(command)
        if command == ["gh", "--version"]:
            return subprocess.CompletedProcess(command, 0, "gh version test\\n", "")
        self.assertEqual(command[:3], ["gh", "attestation", "verify"])
        self.assertIn("--deny-self-hosted-runners", command)
        self.assertEqual(command[command.index("--repo") + 1], pilot.REPOSITORY)
        self.assertEqual(command[command.index("--source-ref") + 1], pilot.SOURCE_REF)
        path = Path(command[3])
        workflow = command[command.index("--signer-workflow") + 1]
        source = command[command.index("--source-digest") + 1]
        accepted = path.read_bytes() == b"candidate" and workflow == pilot.WORKFLOW and source == self.source
        return subprocess.CompletedProcess(command, 0 if accepted else 1, "", "")

    @patch("verify_signed_provenance_pilot.subprocess.run")
    def test_valid_and_rejected_cases_are_recorded(self, run):
        run.side_effect = self.fake_gh
        pilot.verify(self.package, self.source, self.digest, self.report)
        evidence = json.loads(self.report.read_text(encoding="utf-8"))
        self.assertEqual(evidence["sha256"], self.digest)
        self.assertEqual(evidence["sourceCommit"], self.source)
        self.assertTrue(all(evidence["checks"].values()))
        self.assertEqual(len(self.commands), 6)

    @patch("verify_signed_provenance_pilot.subprocess.run")
    def test_mismatched_digest_and_invalid_source_fail_before_cli(self, run):
        for source, digest in [(self.source, "0" * 64), ("invalid", self.digest), (self.source, "invalid")]:
            with self.subTest(source=source, digest=digest):
                with self.assertRaises(ValueError):
                    pilot.verify(self.package, source, digest, self.report)
        run.assert_not_called()
        self.assertFalse(self.report.exists())

    @patch("verify_signed_provenance_pilot.subprocess.run")
    def test_failed_positive_is_fatal(self, run):
        run.return_value = subprocess.CompletedProcess([], 1, "", "verification failed")
        with self.assertRaisesRegex(RuntimeError, "Expected provenance"):
            pilot.verify(self.package, self.source, self.digest, self.report)
        self.assertFalse(self.report.exists())

    @patch("verify_signed_provenance_pilot.subprocess.run")
    def test_accepting_any_negative_case_is_fatal(self, run):
        for accepted_negative, message in [(1, "Modified package"), (2, "Unexpected signer"), (3, "Unexpected source")]:
            calls = 0

            def accept_negative(command, **kwargs):
                nonlocal calls
                calls += 1
                if calls == accepted_negative + 1:
                    return subprocess.CompletedProcess(command, 0, "", "")
                return self.fake_gh(command, **kwargs)

            run.side_effect = accept_negative
            with self.subTest(accepted_negative=accepted_negative):
                with self.assertRaisesRegex(RuntimeError, message):
                    pilot.verify(self.package, self.source, self.digest, self.report)
            self.assertFalse(self.report.exists())


if __name__ == "__main__":
    unittest.main()
