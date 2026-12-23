"""Verify a RecordSift candidate against the required GitHub Actions identity."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

REPOSITORY = "infoconex/RecordSift"
WORKFLOW = REPOSITORY + "/.github/workflows/candidate-provenance.yml"
SOURCE_REF = "refs/heads/main"
PREDICATE_TYPE = "https://slsa.dev/provenance/v1"


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def verify_identity(package: Path, workflow: str, source: str, signer: str) -> bool:
    command = [
        "gh", "attestation", "verify", str(package),
        "--repo", REPOSITORY, "--signer-workflow", workflow,
        "--signer-digest", signer, "--source-ref", SOURCE_REF,
        "--source-digest", source, "--deny-self-hosted-runners",
        "--format", "json",
    ]
    result = subprocess.run(command, capture_output=True, text=True, timeout=120)
    if result.returncode:
        print(result.stderr.strip(), file=sys.stderr)
        return False
    try:
        records = json.loads(result.stdout)
    except json.JSONDecodeError as error:
        raise RuntimeError("GitHub CLI returned invalid verification output.") from error
    if not isinstance(records, list) or not any(
        isinstance(record, dict)
        and isinstance(record.get("verificationResult"), dict)
        and isinstance(record["verificationResult"].get("statement"), dict)
        and record["verificationResult"]["statement"].get("predicateType") == PREDICATE_TYPE
        for record in records
    ):
        raise RuntimeError("GitHub CLI returned no verified attestations.")
    return True


def verify(package: Path, source: str, digest: str, report: Path,
           exercise_rejections: bool = False) -> None:
    if not re.fullmatch(r"[0-9a-f]{40}", source):
        raise ValueError("Expected a lowercase 40-character source SHA.")
    if not re.fullmatch(r"[0-9a-f]{64}", digest):
        raise ValueError("Expected a lowercase SHA-256 digest.")
    if package.suffix != ".nupkg" or sha256(package) != digest:
        raise ValueError("Candidate package or digest does not match.")
    if not verify_identity(package, WORKFLOW, source, source):
        raise RuntimeError("Required candidate provenance verification failed.")

    checks = {"expectedProvenance": True}
    if exercise_rejections:
        other = "0" * 40 if source != "0" * 40 else "1" * 40
        with tempfile.TemporaryDirectory() as directory:
            modified = Path(directory) / "modified.nupkg"
            shutil.copyfile(package, modified)
            with modified.open("ab") as stream:
                stream.write(b"\x00")
            if verify_identity(modified, WORKFLOW, source, source):
                raise RuntimeError("Modified package was accepted.")
        checks["modifiedPackageRejected"] = True
        if verify_identity(package, REPOSITORY + "/.github/workflows/unexpected.yml", source, source):
            raise RuntimeError("Unexpected signer workflow was accepted.")
        checks["unexpectedWorkflowRejected"] = True
        if verify_identity(package, WORKFLOW, other, source):
            raise RuntimeError("Unexpected source commit was accepted.")
        checks["unexpectedSourceRejected"] = True
        if verify_identity(package, WORKFLOW, source, other):
            raise RuntimeError("Unexpected signer commit was accepted.")
        checks["unexpectedSignerCommitRejected"] = True
        if not verify_identity(package, WORKFLOW, source, source):
            raise RuntimeError("Final positive verification failed.")
        checks["finalPositiveVerification"] = True

    if sha256(package) != digest:
        raise RuntimeError("Candidate changed during verification.")
    version = subprocess.run(
        ["gh", "--version"], check=True, capture_output=True, text=True, timeout=30
    ).stdout.splitlines()
    if not version:
        raise RuntimeError("GitHub CLI version is unavailable.")
    evidence = {
        "repository": REPOSITORY,
        "signerWorkflow": WORKFLOW,
        "signerCommit": source,
        "sourceRef": SOURCE_REF,
        "sourceCommit": source,
        "package": package.name,
        "sha256": digest,
        "ghVersion": version[0],
        "checks": checks,
    }
    report.write_text(json.dumps(evidence, indent=2) + "\n", encoding="utf-8")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", type=Path, required=True)
    parser.add_argument("--source", required=True)
    parser.add_argument("--sha256", required=True)
    parser.add_argument("--report", type=Path, required=True)
    parser.add_argument("--exercise-rejections", action="store_true")
    args = parser.parse_args()
    try:
        verify(args.package, args.source, args.sha256, args.report, args.exercise_rejections)
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        print(f"Candidate provenance verification failed: {error}", file=sys.stderr)
        return 1
    print("Required candidate provenance verified.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
