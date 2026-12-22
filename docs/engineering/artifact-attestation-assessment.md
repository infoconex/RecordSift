# Signed artifact provenance assessment

[Issue #350](https://github.com/infoconex/RecordSift/issues/350) evaluates an optional control. No attestation is generated or verified by RecordSift as part of this assessment.

## Current evidence

The [supply-chain inventory](supply-chain-assurance.md) records restored package hashes, the source commit and an unsigned SBOM hash. The [deterministic build comparison](deterministic-release-builds.md) independently builds and compares the same commit on matched Windows tools. Checksums and matching builds can detect accidental changes and demonstrate equality for the tested inputs. Someone controlling the workflow or evidence can replace both an artifact and its unsigned hashes.

The [preparation workflow](../../.github/workflows/prepare-0.1-release.yml) stages an unpublished package and checksum. The [publication workflow](../../.github/workflows/publish-release.yml) separately prepares a package, checks its hash and source after owner approval, and has an existing OIDC permission for NuGet authentication. That permission does not generate a build attestation. Neither workflow was dispatched for this assessment.

## What an attestation could add

GitHub artifact attestations can bind the SHA-256 of the exact package to a signed build-provenance statement and an authenticated workflow identity. A consumer who verifies the signature, subject digest and expected identity gains evidence of origin and detects substitution after signing. The workflow, its dependencies, the runner and the identity provider remain trust assumptions. A compromised authorized workflow can produce misleading claims. An attestation does not establish safe code, reproducibility, independent review or release authorization.

NuGet author or repository signatures protect package integrity and identify a signing author or repository under NuGet's signing policy. They serve a different purpose from a build-provenance statement. NuGet.org applies repository signatures to uploaded packages. No package signing or upload is proposed here.

## Verification and threat boundaries

A future policy should verify the downloaded package itself, constrain the repository and signer workflow, require the expected source commit and ref, and compare the digest with the approved artifact identity. Check the signer workflow digest where appropriate, and decide whether self-hosted runners are acceptable. Verify against an independently recorded approved source and artifact digest. Reject missing, invalid, mismatched or untrusted evidence when the policy is enforced. A checksum beside a package alone does not establish signer identity.

The [GitHub CLI verification guide](https://cli.github.com/manual/gh_attestation_verify) describes repository, signer-workflow, source-ref and source-digest constraints. It also explains which certificate and timestamp fields are independently verified and why workflow-controlled predicate fields need care. If offline verification is required, plan trusted-root distribution and refresh, bundle retention and repository identity checks. Verification has not been exercised for RecordSift.

## Permissions and operations

[GitHub's binary attestation guidance](https://docs.github.com/en/actions/how-tos/secure-your-work/use-artifact-attestations/use-artifact-attestations) calls for contents read, id-token write and attestations write. Grant write permissions only to the approved attestation job. Do not add package publication permissions or registry upload. Use a commit-pinned action consistent with the existing action policy. GitHub documents public-repository availability on current plans and additional requirements for private or internal repositories in the [attestation action documentation](https://github.com/actions/attest-build-provenance#note). This repository was public when evaluated. Public repositories use the Sigstore public-good instance, with associated transparency considerations. Confirm service availability, current terms, retention and operational ownership before adopting it.

Existing release approval, exact-source checks and publication controls remain in force. A candidate attestation must bind the same package bytes that pass independent consumer checks and would later be approved for publication. Rebuilding after attestation creates a new subject that needs verification. A valid attestation alone is never a release GO.

## Recommendation

Signed provenance has meaningful value if downstream consumers or an independent release verifier will check it. Retain the existing evidence until that need and an owner are identified. If approved, start with a nonpublishing pilot on a protected source ref. Test valid verification and rejection of modified bytes, an unexpected workflow and an unexpected source. Define evidence retention, service outages, revocation or trust-root updates, and who handles failures before making it a release gate. Any integration with publication, signing permissions, package signing or new enforcement requires a separate explicit owner decision.

See the [GitHub attestation action](https://github.com/actions/attest), [NuGet signed packages](https://learn.microsoft.com/en-us/nuget/reference/signed-packages), and [release governance](release-gates.md).
