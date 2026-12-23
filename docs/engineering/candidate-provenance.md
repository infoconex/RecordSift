# Release candidate provenance gate

[Issue #356](https://github.com/infoconex/RecordSift/issues/356) records the owner-approved candidate control. The [nonpublishing workflow](../../.github/workflows/candidate-provenance.yml) creates a candidate handoff artifact only after the exact tested package passes signed provenance verification. Pull requests run offline verifier tests only. A manual dispatch on `main` is required for a real candidate.

## Procedure

1. Select the full current `main` commit and confirm owner review. Dispatch the workflow on `main` with that exact SHA. The workflow requires the four successful GitHub Actions checks on that commit and rejects a mismatched checkout or a moved main before signing or handoff.
2. The Windows job restores the existing packages, rebuilds the .NET Framework 4.8 solution, packs the local RC and runs the standalone NuGet consumer. The installed package must match the local candidate SHA-256.
3. A separate hosted Linux job checks the staged bytes and generates a GitHub build-provenance attestation. Only this job has `id-token: write` and `attestations: write`. No package registry or release permissions are granted.
4. The verification job downloads the same bytes. GitHub CLI verifies the repository, candidate workflow, signer commit, source ref, source commit and hosted runner. The verifier also checks the build digest and requires a verified SLSA provenance statement. Live rejection checks cover modified bytes, an unexpected workflow, source and signer commit, followed by a positive recheck.
5. Only a successful verification job uploads the `recordsift-verified-candidate-<run>-<attempt>` handoff, containing the package, SHA-256, source commit and verification report. The staging artifact is retained for seven days and the verified handoff for 30 days. A handoff is not a release approval.

For example, after the workflow is on main, substitute the full current SHA:

~~~powershell
gh workflow run candidate-provenance.yml --repo infoconex/RecordSift --ref main -f source_sha=<40-character-main-sha>
~~~

The current packaging scripts support the historical `0.1.0-rc.1` and `0.1.0` versions only. This gate exercises the former without publishing it. A future version needs separately reviewed version and packaging work before it can use this path. The released 0.1.0 package and the existing publication workflows are unchanged.

## Required handoff and limitations

Future release-candidate handoffs must use this gate. Any future publication workflow must consume the exact verified package from the successful run, verify its identity and digest again after download, and obtain separate owner publication authorization. Rebuilding creates a different candidate that must be tested and attested again. The historical 0.1.0 publication workflow is not connected to this gate and has not been authorized for use by this change.

The trusted inputs include protected main, the workflow and its pinned actions, the hosted runners, GitHub identity and the artifact and attestation services. A compromised trusted workflow or runner can still produce misleading provenance. Verification does not establish code safety, independent review or reproducibility. The expected commit and digest must come from a trusted run record or separately approved evidence when verifying outside the workflow.

Missing attestations, a wrong identity, digest mismatch, CLI error, service outage or a moved main stops handoff. Investigate the failed run and retry on the current reviewed commit when the service is available. Do not substitute an unsigned checksum or bypass verification. Attestation records may outlive Actions artifacts. Retain the approved evidence before the handoff expires. GitHub plan and repository visibility can affect attestation availability.

See the [pilot](signed-provenance-pilot.md), [release governance](release-gates.md) and [GitHub CLI verification reference](https://cli.github.com/manual/gh_attestation_verify).

## Verified gate run

[Issue #358](https://github.com/infoconex/RecordSift/issues/358) records the first live gate on main commit [`37974c949bdab97036ea2972ca7ab188dcd60fe2`](https://github.com/infoconex/RecordSift/commit/37974c949bdab97036ea2972ca7ab188dcd60fe2). The [second attempt](https://github.com/infoconex/RecordSift/actions/runs/51250744701/attempts/2) passed all four jobs. The first attempt stopped before signing because the required Windows check was still running. After the four required checks passed, the failed jobs were rerun on the same commit.

The [Windows build](https://github.com/infoconex/RecordSift/actions/runs/51250744701/job/158309988138) tested the local `RecordSift.0.1.0-rc.1.nupkg`. The [attestation job](https://github.com/infoconex/RecordSift/actions/runs/51250744701/job/158310537584) created [attestation 85613710](https://github.com/infoconex/RecordSift/attestations/85613710) for package SHA-256 `dee93cd2a2f52aec86c4ec1c58d3cd94b4b6ddd97cf9c11beb1837310b0306b5`. The [verification job](https://github.com/infoconex/RecordSift/actions/runs/51250744701/job/158310664089) accepted the expected identity and rejected modified bytes, an unexpected workflow, source commit and signer commit. Its final positive check passed with GitHub CLI 2.106.0.

The [checked-in verification report](evidence/candidate-provenance-37974c94.json) matches the independently recomputed package hash in the [verified handoff](https://github.com/infoconex/RecordSift/actions/runs/51250744701/artifacts/17629380048). The handoff is retained for 30 days. Its Actions archive digest is distinct from the package digest. This evidence covers the named commit and package only. The later documentation commit is outside this attestation. No package was published.

Postmerge checks on the tested commit passed for [Windows, NUnit, API and coverage](https://github.com/infoconex/RecordSift/actions/runs/51250652292), [independent consumer](https://github.com/infoconex/RecordSift/actions/runs/51250652366), [documentation](https://github.com/infoconex/RecordSift/actions/runs/51250652367) and [supply-chain evidence](https://github.com/infoconex/RecordSift/actions/runs/51250652380). The Windows run recorded 447 cases, 446 passed, zero failed, one skipped, and 425 compiled API and package metadata entries. These are point-in-time results.
