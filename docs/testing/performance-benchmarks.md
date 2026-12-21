# Windows performance baselines

[EQ-005 / issue #300](https://github.com/infoconex/RecordSift/issues/300) measures the existing synchronous .NET Framework 4.8 implementation. The benchmark project is an independent executable, outside the production solution and package. It has no new package dependencies. It uses the same public import, mapping, validation and reporting contracts as a consumer.

## Repeat locally

Use Windows with Visual Studio Build Tools, the .NET Framework 4.8 targeting pack, NuGet CLI and Git on PATH. From the repository root run

~~~powershell
./scripts/run_benchmarks.ps1
~~~

Use -Quick for a short smoke run. Use -SkipBuild only after building the Release benchmark executable and restoring its dependencies. Results are written to TestResults/benchmarks/results.json and summary.md. The [Windows performance workflow](../../.github/workflows/performance-baseline.yml) runs the full matrix on relevant pull requests and main changes and supports manual runs. Its artifact contains the raw samples and environment. The job is informational and has no performance threshold.

## Method

Each case runs in a fresh process with one warm-up and three measured iterations in Release. A forced full collection occurs before each measured iteration. Dataset creation, result checking and reporting of measurements are outside the timed region. Import time includes opening the in-memory source, parser and importer construction, parsing, validation and result creation. CSV is already decoded text. XLSX is a deterministic, compressed Open XML workbook containing inline strings. There is no disk or network I/O in the timed region. Each result is checked for the expected status and counts.

The full matrix uses 100, 1,000 and 10,000 records, with 0%, 10% and 50% deliberately invalid records. Invalid rows have an empty required name and an invalid numeric identifier. Required-value validation rejects these rows before mapping. Separate 1,000-row cases measure the shared pipeline, required-value validation, property mapping, typed rules, duplicate tracking, diagnostic construction and JSON/CSV serialization. Duplicate tests use paired identifiers on valid rows. Individual stages are isolated experiments and their times should not be added or subtracted to estimate end-to-end cost.

Elapsed time uses Stopwatch timestamps. Allocation counts use GC.GetAllocatedBytesForCurrentThread and cover managed allocations on the executing thread only. Peak working set is the process lifetime high-water mark, including dataset construction and warm-up, and is not an incremental import allocation. The JSON includes each sample and environment details. The displayed median of three reduces some noise but does not establish a confidence interval. Hosted runner CPU, image updates, background load and GC can vary. Compare the same case, configuration and environment across commits and repeat surprising observations on the same machine before acting.

Cancellation cases signal at the first source read or approximately a quarter of the way through mapping. Latency is measured from signaling until the importer returns. A read-time signal can wait for the synchronous reader to finish. Cancellation throughput is intentionally omitted because processing may stop early.

## Interpretation

This baseline supports investigation and repeatable comparison. It does not establish a service-level objective or guarantee production capacity. No optimization or mandatory threshold is introduced. Review large changes with repeated measurements and representative customer workloads before changing implementation behavior.

## Recorded evidence

The initial full Windows run and source commit will be recorded here after CI verification.
