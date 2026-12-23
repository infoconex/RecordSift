"""Verify the nonpublishing RecordSift provenance pilot with GitHub CLI."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys
import tempfile

REPOSITORY = "infoconex/RecordSift"
WORKFLOW = REPOSITORY + "/.github/workflows/signed-provenance-pilot.yml"
SOURCE_REF = "refs/heads/main"


def verify(package: Path, source: str, digest: str, report: Path) -> None:
    if not re.fullmatch(r"[0-9a-f]{40}", source):
        raise ValueError("Expected a lowercase 40-character source SHA.")
    if not re.fullmatch(r"[0-9a-f]{64}", digest):
        raise ValueError("Expected a lowercase SHA-256 digest.")
    data = package.read_bytes()
    if hashlib.sha256(data).hexdigest() != digest:
        raise ValueError("Package digest differs from the build output.")

    def run_verification(path: Path, workflow: str, commit: str) -> int:
        command = [
            "gh", "attestation", "verify", str(path),
            "--repo", REPOSITORY, "--signer-workflow", workflow,
            "--source-ref", SOURCE_REF, "--source-digest", commit,
            "--deny-self-hosted-runners",
        ]
        result = subprocess.run(command, capture_output=True, text=True, timeout=120)
        if result.returncode:
            print(result.stderr.strip(), file=sys.stderr)
        return result.returncode

    if run_verification(package, WORKFLOW, source) != 0:
        raise RuntimeError("Expected provenance verification failed.")

    with tempfile.TemporaryDirectory() as directory:
        modified = Path(directory) / "modified.nupkg"
        modified.write_bytes(data + b"\x00")
        if run_verification(modified, WORKFLOW, source) == 0:
            raise RuntimeError("Modified package was accepted.")
    if run_verification(package, REPOSITORY + "/.github/workflows/unexpected.yml", source) == 0:
        raise RuntimeError("Unexpected signer workflow was accepted.")
    wrong_source = "0" * 40 if source != "0" * 40 else "1" * 40
    if run_verification(package, WORKFLOW, wrong_source) == 0:
        raise RuntimeError("Unexpected source commit was accepted.")
    # Confirm service availability after the rejection checks.
    if run_verification(package, WORKFLOW, source) != 0:
        raise RuntimeError("Final positive verification failed.")

    version = subprocess.run(
        ["gh", "--version"], check=True, capture_output=True, text=True, timeout=30
    ).stdout.splitlines()[0]
    evidence = {
        "repository": REPOSITORY,
        "signerWorkflow": WORKFLOW,
        "sourceRef": SOURCE_REF,
        "sourceCommit": source,
        "package": package.name,
        "sha256": digest,
        "ghVersion": version,
        "checks": {
            "expectedProvenance": True,
            "modifiedPackageRejected": True,
            "unexpectedWorkflowRejected": True,
            "unexpectedSourceRejected": True,
            "finalPositiveVerification": True,
        },
    }
    report.write_text(json.dumps(evidence, indent=2) + "\n", encoding="utf-8")
    print("Verified expected provenance and all rejection cases.")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", type=Path, required=True)
    parser.add_argument("--source", required=True)
    parser.add_argument("--sha256", required=True)
    parser.add_argument("--report", type=Path, required=True)
    args = parser.parse_args()
    try:
        verify(args.package, args.source, args.sha256, args.report)
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        print(f"Provenance verification failed: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
