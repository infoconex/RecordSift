# Deterministic build experiment

## Result

[Issue #344](https://github.com/infoconex/RecordSift/issues/344) extends the [clean-build baseline](build-reproducibility.md). The [Windows experiment](https://github.com/infoconex/RecordSift/actions/runs/50928138072) built source [6cd3578ecee6d0408b236bc40c8856b040a1e1ad](https://github.com/infoconex/RecordSift/commit/6cd3578ecee6d0408b236bc40c8856b040a1e1ad) in six independent clean jobs. The [comparison evidence](evidence/deterministic-build-experiment-2026-12-21.json) records artifact hashes, PE and CodeView metadata, effective settings, dependency hashes and ZIP differences. The [run artifacts](https://github.com/infoconex/RecordSift/actions/runs/50928138072#artifacts) expire after 30 days.

Deterministic compilation with a checkout-root path map and fixed NuGet timestamp produced identical DLLs, PDBs, XML and complete packages across the tested paths. This is evidence for this source and these Windows environments. Production settings and release packaging were unchanged.

## Design

The [workflow](../../.github/workflows/deterministic-build-experiment.yml) runs two compiler modes on separate windows-2022 hosts. A and B use different checkout paths. C uses the same absolute path as A in an independent job. Each job restores the existing solution and rebuilds Release/Any CPU. The compiler flags are passed only to the experiment.

- Deterministic mode sets `Deterministic=true`.
- Mapped mode also sets `PathMap=<checkout-root>=/_/recordsift`.
- Each job runs the existing package script, then packs the same staging directory with NuGet `-Deterministic` using the current clock and a fixed timestamp from `git show -s --format=%ct <source-sha>`.
- The comparison verifies source identity, evaluated properties, observed compiler task parameters, and each package's DLL/XML payload. It compares raw bytes and separately inspects uncompressed entries and ZIP metadata.

All six jobs reported Windows image 20261213.394.1, MSBuild 17.14.60.43110, C# 4.14.0-3.26424.7 and NuGet 8.0.1.101. The recorded targeting-pack and restored archive hashes matched within the compared pairs. The source timestamp was 2026-12-21 23:44:36 UTC.

## Compiler results

| Compiler mode | Pair | DLLs equal | PDBs equal | XML equal |
|---|---|---:|---:|---:|
| Deterministic | A/B, different paths | 0/5 | 0/5 | 5/5 |
| Deterministic | A/C, same path | 5/5 | 5/5 | 5/5 |
| Deterministic and mapped | A/B, different paths | 5/5 | 5/5 | 5/5 |
| Deterministic and mapped | A/C, same path | 5/5 | 5/5 | 5/5 |

The deterministic-only DLLs retained absolute CodeView paths. Mapping replaced them with `/_/recordsift` paths. The results support checkout-path dependence in the first mode and show that the selected mapping removed the observed byte differences in the second mode.

## Package results

| Compiler mode | Pair | Ordinary raw | Deterministic clock raw | Deterministic fixed raw |
|---|---|---|---|---|
| Deterministic | A/B | Different | Different | Different |
| Deterministic | A/C | Different | Different | Identical |
| Mapped | A/B | Different | Different | Identical |
| Mapped | A/C | Different | Different | Identical |

For mapped builds, the uncompressed entries matched for all three package modes. Ordinary and clock-based packages differed in ZIP timestamps. Fixed timestamp packages matched in raw bytes and ZIP metadata. The mapped A/B fixed package SHA-256 was `60561d57317783e24d64d7f9ef1e7056fb4640d2297c0e640472a3f79268c1d7` for both builds. Deterministic-only A/B packages still differed in their five DLL entries even with fixed timestamps.

The [NuGet CLI documentation](https://learn.microsoft.com/en-us/nuget/reference/cli-reference/cli-ref-pack) describes the deterministic options available from NuGet 7.9. The [C# compiler documentation](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-options/deterministic-compiler-option) and [path mapping reference](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-options/advanced) describe the compiler inputs.

## Limits and next decision

The jobs used one source commit, one hosted image version and one toolchain. This experiment did not establish equality across different toolchains, operating systems, dependency sources, signed packages or source commits. The package includes its source commit, so packages from different commits are expected to differ. The fixed timestamp is derived from that commit.

A separate reviewed change can adopt the measured options in the supported build and packaging paths. Verify the normal release candidate and independent consumer again after any adoption. Signed attestations remain a separate decision. No publication or signing permissions were added.

## Repeating the experiment

Use the workflow on a PR that changes its tooling, or run the measurement script on independently clean Windows checkouts of the same SHA with `-CompilerMode deterministic` or `-CompilerMode mapped` and `-MeasurePackageVariants`. Supply a new output directory outside the checkout. The comparison expects the six artifact directories named by the workflow.

~~~powershell
./scripts/measure_build_reproducibility.ps1 -SourceCommit <40-character-sha> -OutputDirectory <new-directory> -CompilerMode mapped -MeasurePackageVariants
~~~

~~~text
python scripts/compare_deterministic_builds.py <inputs-directory> --expected-source <40-character-sha> --output <report-directory>
~~~
