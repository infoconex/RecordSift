# Signed provenance pilot

[Issue #352](https://github.com/infoconex/RecordSift/issues/352) authorizes a nonpublishing pilot following the [assessment](artifact-attestation-assessment.md). The [pilot workflow](../../.github/workflows/signed-provenance-pilot.yml) is optional and does not change release gates or publish packages.

## Scope and trust

Pull requests run the verifier's offline tests with read-only repository access. Only a manual dispatch on `main` can build or attest. The requested source must equal the dispatch SHA and the current remote main. The Windows job restores the existing net48 projects, builds a local RC and tests it in a clean consumer. It records the exact package digest and retains the package as a short-lived Actions artifact.

A separate hosted Linux job downloads those bytes, checks the digest and rechecks main before requesting a build-provenance attestation. Only that job has `id-token: write` and `attestations: write`. No registry storage record is requested. The attestation can expose source and workflow metadata through GitHub and the public Sigstore service. The signing job trusts the protected workflow, its pinned actions, the build job and the artifact service. A compromised trusted workflow or runner can still produce misleading evidence.

A separate verification job downloads the package and uses GitHub CLI to verify the repository, signer workflow, source ref, source commit and hosted runner identity. It checks rejection of modified bytes, an unexpected workflow and an unexpected source, then repeats the positive check. The report records the digest, source, CLI version and results. These checks do not establish that the source is safe or independently reproducible. A failed negative check can also reflect service availability, so the final positive check is required.

## Run and inspect

After the workflow is merged, select the exact current main SHA and dispatch **Signed provenance pilot** on main. The CLI equivalent is shown below. Substitute the full current SHA.

```powershell
gh workflow run signed-provenance-pilot.yml --repo infoconex/RecordSift --ref main -f source_sha=<40-character-main-sha>
```

The run fails if the requested SHA differs from the dispatch SHA or main moves before signing. Inspect the build and verification jobs and download the package and verification report from that same run. Artifacts are retained for seven days. GitHub and Sigstore may retain attestation records independently of the Actions artifact retention period.

The verifier is `scripts/verify_signed_provenance_pilot.py`. Its digest is anchored to the build job's output within the same workflow. For independent consumer use, obtain the expected source, workflow and digest through a separately trusted channel. The [GitHub CLI guide](https://cli.github.com/manual/gh_attestation_verify) describes verification constraints and trust assumptions.

## Failure and limits

Stop if the build, signing or verification fails. Inspect the run and confirm GitHub and Sigstore availability before retrying on the current main SHA. Do not replace a failing check with an unsigned checksum. No NuGet upload, tag, release, production package signing or release enforcement is performed. Any production integration requires a separate owner decision.
