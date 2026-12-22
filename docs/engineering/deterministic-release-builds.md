# Deterministic Release builds

[Issue #348](https://github.com/infoconex/RecordSift/issues/348) adopts the correction measured in the [controlled experiment](deterministic-build-experiment.md). The [main comparison](evidence/deterministic-build-main-b3857721.json) records the original environment, hashes and path differences.

## Build settings

The five production projects set `Deterministic=true` for Release and map the checkout root to `/_/recordsift`. Each project derives the root from its own project directory, so direct project builds and solution builds use the same mapping. Debug builds retain their existing settings and local source paths. Release debugging may require mapping the synthetic source path back to the checkout in the debugger.

The [candidate script](../../scripts/build_release_candidate.ps1) packs the existing Release output using NuGet deterministic mode and the exact source commit's Unix timestamp. NuGet CLI 7.9 or later is required. The staged repository metadata continues to identify the exact source commit. No previously published package is modified.

## Verification

The [clean Windows workflow](../../.github/workflows/build-reproducibility.yml) builds the same source in two independent checkout paths using the default Release settings and candidate script. It checks all five DLLs, PDBs and XML files and the complete RC package as raw bytes. It also checks the evaluated and observed compiler settings, source-based ZIP timestamps, and matching recorded toolchain and restore evidence. The report retains uncompressed entry and ZIP metadata comparisons for diagnosis.

Run the workflow for changes to the listed build and packaging files. Its comparison fails on a mismatch or insufficient matching evidence. This workflow adds no branch-protection rules or numeric quality thresholds. The ordinary Windows and standalone consumer checks continue to verify compatibility.

## Limits

Equality is evidence for the tested source, Windows image, compiler, NuGet and restored inputs. Hosted images and tools can change. A toolchain mismatch makes the comparison inconclusive until the inputs are aligned. Different source commits have different repository metadata and can have different timestamps, so their package hashes can differ. The experiment provides no signing, provenance or security guarantee. Publication and signed attestations remain separately authorized decisions.

## Adoption evidence

The [clean Windows comparison](https://github.com/infoconex/RecordSift/actions/runs/50933666897) tested [a6d8c0e1384f66a42a448ddef8be83517ca0694d](https://github.com/infoconex/RecordSift/commit/a6d8c0e1384f66a42a448ddef8be83517ca0694d). The [checked-in comparison](evidence/deterministic-release-a6d8c0e1.json) matched a local recomputation from both downloaded outputs. All five DLLs, PDBs and XML files and the full RC package matched. The package SHA-256 was `ee05ac90589ae90c2fb9c136d60460cf5d2b0370789055abd8e4f6269ec61dc8`. Uncompressed entries and ZIP metadata also matched.

Both jobs used Windows image 20261213.394.1, MSBuild 17.14.60.43110, C# 4.14.0-3.26424.7 and NuGet 8.0.1.101. The comparison report SHA-256 was `85aa0326c9c8c8e212b0ae16ec17299aaa6dd3a401ecdbbf64ab299d49e08de2`. This evidence covers that source commit. Later documentation and coverage-path fixes change the source stamp and can change the package hash.

Coverage tooling resolves the mapped Release source prefix to the local checkout for source validation. Coverage data and reporting remain based on the existing collector.

## Main 947e8030 verification

The [clean Windows run](https://github.com/infoconex/RecordSift/actions/runs/50935356734) compared [947e803032f4688d934c5dab7e4960fe8efd6cb0](https://github.com/infoconex/RecordSift/commit/947e803032f4688d934c5dab7e4960fe8efd6cb0) in two independent Windows jobs. The [checked-in report](evidence/deterministic-release-main-947e8030.json) preserves the per-file hashes, PE metadata, compiler settings, targeting-pack hashes and restored archive hashes. The [run comparison artifact](https://github.com/infoconex/RecordSift/actions/runs/50935356734/artifacts/17494418685) expires with Actions retention. The report SHA-256 is `82e0d8b795934480d7d954a2d5b2b50c4c533b8ea49f93019556b48344fe4f59`.

| Output | Raw comparison |
|---|---|
| Domain, Application, CSV, XLSX and Reporting DLLs | 5 of 5 identical |
| Corresponding PDBs | 5 of 5 identical |
| Corresponding XML documentation | 5 of 5 identical |
| Complete `RecordSift.0.1.0-rc.1.nupkg` | Identical, SHA-256 `efe0d7b258ddc44a899a7d75febce8389c6ed066bea3377ed9801739fa5a5105` |

Uncompressed package entries, ZIP metadata, order and comments also matched. The separate OPC-normalized comparison matched. No normalization was needed for raw equality. Recorded PE identifiers and mapped PDB paths matched, with neither checkout path found in the measured binaries or PDBs.

Both jobs used Windows 2022 image 20261213.394.1, Windows 10.0.20348, MSBuild 17.14.60.43110, C# 4.14.0-3.26424.7 (a528c90a), and NuGet 8.0.1.101. The four recorded .NET Framework 4.8 targeting-pack file hashes and all 15 restored archive hashes matched. Release used optimization, TRACE, pdbonly, C# 7.3, deterministic compilation and the mapped checkout root. The recorded assembly and file versions were 0.1.0.0.

The [Windows build and audit](https://github.com/infoconex/RecordSift/actions/runs/50935356802), [standalone consumers](https://github.com/infoconex/RecordSift/actions/runs/50935356689), [documentation](https://github.com/infoconex/RecordSift/actions/runs/50935356675), and [supply-chain inventory](https://github.com/infoconex/RecordSift/actions/runs/50935356704) passed on this exact main SHA. The Windows run recorded 447 cases, 446 passed, zero failed and one intentionally skipped, 425 compiled API and package metadata entries, JSON compatibility and coverage. The audit reported no NU1900–NU1905 warnings. These are point-in-time results.

This comparison covers the stated commit and matched environment. It does not prove equality across other toolchains or establish signed provenance. The [signed provenance assessment](artifact-attestation-assessment.md) records the remaining decision.
