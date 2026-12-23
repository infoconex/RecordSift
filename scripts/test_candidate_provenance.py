"""Offline tests for the required candidate provenance verifier."""

import hashlib
import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

import verify_candidate_provenance as gate


class CandidateProvenanceTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.package = Path(self.directory.name) / "RecordSift.0.1.0-rc.1.nupkg"
        self.package.write_bytes(b"tested candidate")
        self.report = Path(self.directory.name) / "report.json"
        self.source = "a" * 40
        self.digest = hashlib.sha256(self.package.read_bytes()).hexdigest()
        self.commands = []

    def fake_gh(self, command, **kwargs):
        self.commands.append(command)
        if command == ["gh", "--version"]:
            return subprocess.CompletedProcess(command, 0, "gh version test\n", "")
        self.assertEqual(command[:3], ["gh", "attestation", "verify"])
        self.assertIn("--deny-self-hosted-runners", command)
        self.assertEqual(command[command.index("--repo") + 1], gate.REPOSITORY)
        self.assertEqual(command[command.index("--source-ref") + 1], gate.SOURCE_REF)
        self.assertEqual(command[command.index("--format") + 1], "json")
        accepted = (
            Path(command[3]).read_bytes() == b"tested candidate"
            and command[command.index("--signer-workflow") + 1] == gate.WORKFLOW
            and command[command.index("--source-digest") + 1] == self.source
            and command[command.index("--signer-digest") + 1] == self.source
        )
        output = json.dumps([{"verificationResult": {"statement": {"predicateType": gate.PREDICATE_TYPE}}}])
        return subprocess.CompletedProcess(command, 0 if accepted else 1, output, "")

    @patch("verify_candidate_provenance.subprocess.run")
    def test_valid_candidate_and_rejections(self, run):
        run.side_effect = self.fake_gh
        gate.verify(self.package, self.source, self.digest, self.report, True)
        evidence = json.loads(self.report.read_text(encoding="utf-8"))
        self.assertEqual(evidence["sha256"], self.digest)
        self.assertEqual(evidence["sourceCommit"], self.source)
        self.assertEqual(evidence["signerCommit"], self.source)
        self.assertTrue(all(evidence["checks"].values()))
        self.assertEqual(len(self.commands), 7)

    @patch("verify_candidate_provenance.subprocess.run")
    def test_invalid_inputs_fail_before_cli(self, run):
        for source, digest in [
            ("invalid", self.digest), (self.source, "invalid"),
            (self.source, "0" * 64), ("A" * 40, self.digest),
        ]:
            with self.subTest(source=source, digest=digest):
                with self.assertRaises(ValueError):
                    gate.verify(self.package, source, digest, self.report)
        run.assert_not_called()
        self.assertFalse(self.report.exists())

    @patch("verify_candidate_provenance.subprocess.run")
    def test_failed_or_malformed_verification_is_fatal(self, run):
        for code, output in [(1, ""), (0, "invalid json"), (0, "[]"), (0, "{}"), (0, "[{}]")]:
            with self.subTest(code=code, output=output):
                run.return_value = subprocess.CompletedProcess([], code, output, "failure")
                with self.assertRaises(RuntimeError):
                    gate.verify(self.package, self.source, self.digest, self.report)
                self.assertFalse(self.report.exists())

    @patch("verify_candidate_provenance.subprocess.run")
    def test_service_timeout_is_fatal(self, run):
        run.side_effect = subprocess.TimeoutExpired("gh", 120)
        with self.assertRaises(subprocess.TimeoutExpired):
            gate.verify(self.package, self.source, self.digest, self.report)
        self.assertFalse(self.report.exists())

    @patch("verify_candidate_provenance.subprocess.run")
    def test_any_accepted_negative_is_fatal(self, run):
        for accepted_call in range(2, 6):
            calls = 0

            def accept_negative(command, **kwargs):
                nonlocal calls
                calls += 1
                if calls == accepted_call:
                    return subprocess.CompletedProcess(command, 0, json.dumps([
                        {"verificationResult": {"statement": {"predicateType": gate.PREDICATE_TYPE}}}
                    ]), "")
                return self.fake_gh(command, **kwargs)

            with self.subTest(accepted_call=accepted_call):
                run.side_effect = accept_negative
                with self.assertRaises(RuntimeError):
                    gate.verify(self.package, self.source, self.digest, self.report, True)
                self.assertFalse(self.report.exists())

    @patch("verify_candidate_provenance.subprocess.run")
    def test_final_positive_failure_is_fatal(self, run):
        calls = 0

        def fail_final(command, **kwargs):
            nonlocal calls
            calls += 1
            if calls == 6:
                return subprocess.CompletedProcess(command, 1, "", "service unavailable")
            return self.fake_gh(command, **kwargs)

        run.side_effect = fail_final
        with self.assertRaisesRegex(RuntimeError, "Final positive"):
            gate.verify(self.package, self.source, self.digest, self.report, True)
        self.assertFalse(self.report.exists())

    @patch("verify_candidate_provenance.subprocess.run")
    def test_package_changed_during_verification_is_fatal(self, run):
        def change_package(command, **kwargs):
            result = self.fake_gh(command, **kwargs)
            self.package.write_bytes(b"changed")
            return result

        run.side_effect = change_package
        with self.assertRaisesRegex(RuntimeError, "changed"):
            gate.verify(self.package, self.source, self.digest, self.report)
        self.assertFalse(self.report.exists())


if __name__ == "__main__":
    unittest.main()
