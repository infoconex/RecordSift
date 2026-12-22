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
