# Clean Windows build reproducibility

## Scope and result

[Issue #342](https://github.com/infoconex/RecordSift/issues/342) measured the existing .NET Framework 4.8 Release build and unpublished 0.1.0-rc.1 package. [Issue #183](https://github.com/infoconex/RecordSift/issues/183) and [PR #187](https://github.com/infoconex/RecordSift/pull/187) established repeatable staging, package contents and assembly version alignment. That work explicitly left binary and ZIP byte equality unproven.

The [two-job Windows experiment](https://github.com/infoconex/RecordSift/actions/runs/50923694597) built exact source commit [4a7a345870950805c84def82f14cf9e260feca60](https://github.com/infoconex/RecordSift/commit/4a7a345870950805c84def82f14cf9e260feca60). Both jobs succeeded. The five DLLs, five PDBs and complete NuGet package differed. All five XML documentation files matched byte for byte. This result applies to the tested commit and these two hosted environments.

## Design and evidence

The read-only [workflow](../../.github/workflows/build-reproducibility.yml) uses separate windows-2022 jobs, clean checkouts and distinct checkout paths. Each job restores the existing packages.config solution with NuGet.Config, rebuilds Release/Any CPU with MSBuild and invokes the existing local package script. No package is published. A separate comparison job checks the source identity and package payload against each build, compares raw hashes, examines PE/CodeView metadata and compares uncompressed ZIP entries and container metadata.

The [comparison JSON](evidence/build-reproducibility-2026-12-21.json) preserves per-file hashes, PE timestamps, MVIDs, CodeView paths and identifiers, package differences, evaluated project settings, selected compiler task parameters, targeting-pack hashes and restored package hashes. The [run artifacts](https://github.com/infoconex/RecordSift/actions/runs/50923694597#artifacts) include both build outputs and the report. Actions artifacts expire after 30 days. The checked-in JSON preserves the measured values.

| Environment | A | B |
|---|---|---|
| Runner image | win22 20261213.394.1 | win22 20261213.394.1 |
| Windows | 10.0.20348 | 10.0.20348 |
| MSBuild | 17.14.60.43110 | 17.14.60.43110 |
| C# compiler | 4.14.0-3.26424.7 (a528c90a) | 4.14.0-3.26424.7 (a528c90a) |
| NuGet | 8.0.1.101 | 8.0.1.101 |
| Target | net48, C# 7.3 | net48, C# 7.3 |
| Checkout suffix | experiment/a | experiment/nested/b |

The standard PR checks tested GitHub's merge commit [44e0e241d62851eb7b90dfb620a9370e20ef1fa2](https://github.com/infoconex/RecordSift/commit/44e0e241d62851eb7b90dfb620a9370e20ef1fa2). The [Windows run](https://github.com/infoconex/RecordSift/actions/runs/50923694453) passed 447 discovered cases, 446 passed, zero failed and one intentionally skipped. It verified 425 public API and package metadata entries, JSON compatibility and coverage. The [dependency audit](https://github.com/infoconex/RecordSift/actions/runs/50923694453/job/157198448095) reported no NU1900–NU1905 warnings. The [independent net48 consumers](https://github.com/infoconex/RecordSift/actions/runs/50923694412), [documentation checks](https://github.com/infoconex/RecordSift/actions/runs/50923694385) and [supply-chain checks](https://github.com/infoconex/RecordSift/actions/runs/50923694337) passed. These are point-in-time checks.

The four recorded targeting-pack file hashes and all 15 restored package archive hashes matched. Assembly and file versions were 0.1.0.0 in both jobs. The evaluated Deterministic and PathMap properties were empty for all five production projects. Release used optimization, TRACE and pdbonly debug information. The selected compiler task parameters showed shared compilation enabled. Property evaluation is recorded separately from observed task parameters.

## Artifact comparison

| Production assembly | DLL | PDB | XML |
|---|---|---|---|
| Domain | Different | Different | Identical |
| Application | Different | Different | Identical |
| Infrastructure.Csv | Different | Different | Identical |
| Infrastructure.Reporting | Different | Different | Identical |
| Infrastructure.Xlsx | Different | Different | Identical |

All five DLLs had different PE timestamps, MVIDs and CodeView identifiers. Each CodeView path named the corresponding absolute checkout path, and the checkout path was found in both DLL and PDB bytes. These observations support path dependence and non-deterministic compiler output as likely contributors. They do not isolate each cause or establish that every differing byte has been explained. Microsoft describes the timestamp, module identifier and path inputs in its [compiler options](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-options/deterministic-compiler-option) and [path mapping documentation](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-options/advanced).

| Package measure | Result |
|---|---|
| A SHA-256 | `1e78facd02caa2b1de8c558a6a1de9ed17d38c16162f43370fce0aa70bb5c84d` |
| B SHA-256 | `b0830a5d67f7d3cd8aea3d4d83caec6c95fd38e15fd572f7c729dab1a62ae58c` |
| Raw package bytes | Different |
| Uncompressed entry bytes | Five DLL entries differ, 12 other entries match |
| ZIP metadata | 15 entry timestamps differ; entry order and archive comment match |
| ZIP metadata excluded | Contents still differ because of the five DLLs |
| OPC core-properties name normalization | No generated GUID part required normalization in this run |

The comparison preserves content differences when ignoring ZIP metadata. It only normalizes a generated core-properties part name and its typed relationship target when the name matches the supported pattern. It does not discard package contents or claim equality of different packages.

## Reproduction and limits

On each clean Windows checkout of the same SHA, use PowerShell 7 with Git, the .NET Framework 4.8 targeting pack, Visual Studio MSBuild, NuGet CLI and Python 3 available. Supply a new output directory outside the checkout.

~~~powershell
./scripts/measure_build_reproducibility.ps1 -SourceCommit <40-character-sha> -OutputDirectory <new-directory>
~~~

Compare the two output directories with Python

~~~text
python scripts/compare_build_reproducibility.py <build-a> <build-b> --expected-source <40-character-sha> --output <report-directory>
~~~

The script checks required artifacts and the package-to-build payload. Differences are reported without introducing a mandatory equality threshold. The experiment used two GitHub-hosted jobs on the same image version. Checkout path and build time both varied. It did not test a different image, compiler, dependency source, signing process or released package. The diagnostic log is kept locally during the build and only selected compiler parameters are retained. The existing package script stamps the exact commit and the literal branch name main in its temporary nuspec, including for a PR checkout. The branch label alone does not establish source ancestry.

## Recommended follow-up

A separate issue can test `Deterministic=true` with a stable checkout-root `PathMap` for the five production projects, using the same comparison and a same-path control. Confirm the effective compiler options and repeat the independent builds before adopting settings. If DLL and XML equality is achieved, separately test NuGet CLI `pack -Deterministic` with a fixed `-DeterministicTimestamp` derived from the commit. The [NuGet CLI documentation](https://learn.microsoft.com/en-us/nuget/reference/cli-reference/cli-ref-pack) describes these options for 7.9 and later. Validate complete package hashes and consumer compatibility before changing release packaging.

[Signed artifact attestations](https://docs.github.com/en/actions/how-tos/secure-your-work/use-artifact-attestations/use-artifact-attestations) could bind a package digest to a workflow and source identity. They do not demonstrate reproducibility or eliminate compromised-build risk. GitHub documents GitHub Enterprise Cloud as a prerequisite for private repositories. Confirm plan availability, consumer verification, identity policy and permissions before a separately approved experiment. No signing permissions or attestations were added here.

The later [main Release verification](deterministic-release-builds.md#main-947e8030-verification) records raw equality after the measured correction was adopted. The original differences above remain historical evidence.
