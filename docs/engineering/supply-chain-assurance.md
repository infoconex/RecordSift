# Supply-chain assurance

[Issue #302](https://github.com/infoconex/RecordSift/issues/302) adds repeatable evidence for the existing Windows build. The [supply-chain workflow](../../.github/workflows/supply-chain-evidence.yml) restores from the repository's NuGet configuration and records a CycloneDX 1.5 JSON inventory. It runs on relevant pull requests, changes to main and manual dispatch. It has read-only repository permissions and never publishes packages.

## Scope and verification

The inventory covers the exact packages listed in production packages.config files, including installed transitive packages that those files explicitly enumerate. It excludes test/build tools, the runner image and dependencies not listed in those manifests. It does not infer dependency edges or claim to describe the entire build environment. Each entry records the restored archive's identity and SHA-256. The workflow checks the nuspec identity, compares the inventory to the manifests and restored archives, and verifies the SBOM hash recorded in provenance.

The provenance file records the checked-out commit, whether the working tree was dirty, the workflow run when available and the SBOM hash. It is unsigned. These checks detect inconsistent or accidentally altered evidence relative to the local restore and source. A party able to replace the packages and both evidence files could regenerate the hashes. The files do not establish independent publisher identity, source authenticity or a signed build attestation. No package upload or release authorization follows from this job.

Run on Windows with PowerShell 7, Git and NuGet CLI after restoring RecordSift.sln with NuGet.Config

~~~powershell
./scripts/verify_action_pins.ps1 -SelfTest
./scripts/measure_supply_chain.ps1 -SelfTest
./scripts/measure_supply_chain.ps1 -VerifyOnly
~~~

The self-tests reject a mutable action reference and a modified SBOM. Generated evidence is in TestResults/supply-chain and is retained by Actions for 30 days. The action check covers conventional uses declarations in workflow files, permits repository-local actions and requires full commit SHAs for external actions or SHA-256 digests for container actions. It does not inspect nested local action definitions.

## Dependency monitoring and release controls

[Issue #338](https://github.com/infoconex/RecordSift/issues/338) coordinates the CSV adapter's System.Buffers 4.6.1, System.Memory 4.6.3, System.Numerics.Vectors 4.6.1 and System.Runtime.CompilerServices.Unsafe 6.1.2 pins. CsvHelper remains at 33.1.0. The proposed exact NuGet dependency constraints and the package-metadata baseline change for future distributions. The published 0.1.0 package is unaffected. Review the metadata change before release authorization. The Windows audit and clean-consumer checks verify the updated inventory. Version-specific license evidence is recorded in [third-party notices](../../THIRD-PARTY-NOTICES.md).

[Issue #336](https://github.com/infoconex/RecordSift/issues/336) coordinates NUnit 5.0.0 across the five test projects with ConsoleRunner 3.22.0. NUnit and its test-only .NET Framework dependencies are MIT licensed. Version-specific evidence is available for [NUnit](https://github.com/nunit/nunit/blob/v5.0.0/nuget/framework/nunit.nuspec), [Unsafe](https://www.nuget.org/packages/System.Runtime.CompilerServices.Unsafe/6.1.2), [Tasks.Extensions](https://www.nuget.org/packages/System.Threading.Tasks.Extensions/4.6.3) and [ValueTuple](https://www.nuget.org/packages/System.ValueTuple/4.6.2). The Windows NuGet audit covers the restored manifests and remains a point-in-time check. These test packages are excluded from the RecordSift distribution.

[Issue #332](https://github.com/infoconex/RecordSift/issues/332) coordinates artifact upload v7.0.2 and download v8.0.2. The non-publishing compatibility workflow checks synthetic archives from both upload v4 and v7 on Windows with the v8 downloader on Linux, including content, source identifier and SHA-256. Cross-run recovery and publication require separately authorized execution. Existing artifact names, retention, access permissions and non-archived uploads remain unchanged.

[Issue #330](https://github.com/infoconex/RecordSift/issues/330) updates the pinned checkout action to v7.0.1. Workflow permissions, credential persistence and owner-controlled publication remain unchanged. Release workflows require their own authorized execution to verify the full publication path.

[Dependabot configuration](../../.github/dependabot.yml) requests weekly NuGet and GitHub Actions version updates. NuGet version updates are grouped by dependency name across the listed directories. This reduces duplicate proposals when the same package is used by multiple projects. The initial per-directory configuration generated separate NUnit update PRs, including [#308](https://github.com/infoconex/RecordSift/pull/308), [#309](https://github.com/infoconex/RecordSift/pull/309) and [#312](https://github.com/infoconex/RecordSift/pull/312). The revised grouping applies to future version updates when constraints are compatible. Review existing bot PRs for supersession. Actual operation depends on GitHub repository settings and service availability. Security alerts and security updates must be enabled and reviewed by the owner. Legacy packages.config can limit automatic updates of transitive dependencies. Every proposed update requires review of package compatibility, license, advisories, pinned package declarations and the existing independent consumer tests.

The existing Windows NuGet vulnerability audit and [release governance](release-gates.md) remain in force. Audit results are point-in-time evidence. At that stage, signed artifact attestations and stronger reproducibility verification were future assurance work. The later sections record the approved build and provenance work. The existing owner GO and publication controls remain unchanged.

## Clean-build measurement

[Issue #342](https://github.com/infoconex/RecordSift/issues/342) compared two clean Windows builds of the same source in different checkout paths. The [experiment and per-artifact results](build-reproducibility.md) record different DLLs, PDBs and complete packages, with identical XML documentation. All 15 recorded restored package archive hashes matched. ZIP entry timestamps also differed. The [checked-in comparison](evidence/build-reproducibility-2026-12-21.json) preserves the measured hashes and environment details.

The experiment leaves build settings and release governance unchanged. Deterministic compilation, path mapping, fixed package timestamps and signed attestations remain separately reviewable decisions. The [Phase 4 assessment](phase-4-quality-assessment.md) retains the original equal weights and 4.6 score.

## Deterministic build experiment

[Issue #344](https://github.com/infoconex/RecordSift/issues/344) tested deterministic compilation, checkout-root path mapping and NuGet timestamp options on independent Windows jobs. The [experiment](deterministic-build-experiment.md) records matching mapped binaries and fixed-timestamp packages for the tested source and environment. The [comparison JSON](evidence/deterministic-build-experiment-2026-12-21.json) preserves hashes and settings.

At Phase 5, production build and release defaults remained unchanged. The [Phase 5 assessment](phase-5-quality-assessment.md) retains the original equal weights and 4.6 score. Adoption and signed attestations remain separately reviewable.

The [main verification](deterministic-build-experiment.md#main-verification) records the post-merge comparison and CI checks, including the prior metrics run for unchanged source. The [main comparison JSON](evidence/deterministic-build-main-b3857721.json) preserves the measured output.

## Supported Release build

[Issue #348](https://github.com/infoconex/RecordSift/issues/348) adopts deterministic Release compilation, checkout-root mapping and source-commit timestamps for local candidate packages. The [build guidance](deterministic-release-builds.md) describes the independent Windows comparison and its limits. The [Phase 6 assessment](phase-6-quality-assessment.md) retains the original equal weights. Signed attestations remain separately scoped.

## Signed provenance decision

[Issue #350](https://github.com/infoconex/RecordSift/issues/350) records the [signed artifact provenance assessment](artifact-attestation-assessment.md). Verified attestations could add workflow identity and tamper evidence for the exact package, subject to the trust assumptions and verification policy described there. No signing permissions or attestation workflow were added. Implementation needs explicit owner approval. The [Phase 7 assessment](phase-7-quality-assessment.md) retains the original CASE-009 weights and score.

## Signed provenance pilot

[Issue #352](https://github.com/infoconex/RecordSift/issues/352) adds an optional [nonpublishing pilot](signed-provenance-pilot.md) for signed build provenance. The pilot is manually dispatched on main and does not change the release gates. The [verified pilot run](signed-provenance-pilot.md#verified-pilot-run) records the exact source, package digest and verification results. Earlier unsigned evidence remains unchanged.

## Required candidate provenance

[Issue #356](https://github.com/infoconex/RecordSift/issues/356) adds the [nonpublishing candidate gate](candidate-provenance.md). It signs the tested package and produces a verified handoff only after checking the expected workflow, source and digest. Future candidate handoffs must use this gate. Publication remains separately authorized and the existing 0.1.0 publication workflow is unchanged. The pilot evidence remains historical.

[Issue #358](https://github.com/infoconex/RecordSift/issues/358) records the [verified gate run](candidate-provenance.md#verified-gate-run), including its exact source, package digest, attestation and rejection tests. The [Phase 9 assessment](phase-9-quality-assessment.md) retains the original CASE-009 weights and score.
