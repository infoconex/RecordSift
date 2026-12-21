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

The first full [Windows run](https://github.com/infoconex/RecordSift/actions/runs/50713756534) passed on the PR merge candidate `05fe29f05c7505e956eb72ea966dd7b493603371` (branch head `e178d238b53238ac333d5913662d7af3db042a5f`). The runner reported Windows Server 2022 image 20261213.394.1. Each value below is the median of three measured iterations except peak memory, which is the maximum process high-water mark. The full raw samples and machine details are in the run artifact while retained.

| Mode | Format | Records | Invalid % | Median ms | Records/s | Bytes/record | Peak MiB | Cancel ms |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| import | csv | 100 | 0 | 0.28 | 362582 | 3091 | 17.5 | 0.00 |
| import | csv | 100 | 10 | 0.20 | 509165 | 2984 | 17.3 | 0.00 |
| import | csv | 100 | 50 | 0.17 | 578704 | 2538 | 17.2 | 0.00 |
| import | csv | 1000 | 0 | 1.75 | 570386 | 2858 | 19.8 | 0.00 |
| import | csv | 1000 | 10 | 3.06 | 326637 | 2750 | 19.8 | 0.00 |
| import | csv | 1000 | 50 | 1.37 | 731582 | 2302 | 19.2 | 0.00 |
| import | csv | 10000 | 0 | 40.57 | 246500 | 2883 | 30.9 | 0.00 |
| import | csv | 10000 | 10 | 43.67 | 229004 | 2773 | 30.9 | 0.00 |
| import | csv | 10000 | 50 | 26.32 | 379873 | 2326 | 30.7 | 0.00 |
| cancel-read | csv | 10000 | 10 | 2.75 | — | — | 24.2 | 2.74 |
| cancel-record | csv | 10000 | 10 | 18.48 | — | — | 30.7 | 5.46 |
| import | xlsx | 100 | 0 | 0.66 | 152091 | 6677 | 22.9 | 0.00 |
| import | xlsx | 100 | 10 | 0.65 | 154226 | 6566 | 22.9 | 0.00 |
| import | xlsx | 100 | 50 | 0.61 | 163854 | 6099 | 22.8 | 0.00 |
| import | xlsx | 1000 | 0 | 4.63 | 216127 | 3793 | 26.6 | 0.00 |
| import | xlsx | 1000 | 10 | 4.47 | 223679 | 3681 | 26.5 | 0.00 |
| import | xlsx | 1000 | 50 | 4.08 | 245290 | 3213 | 25.9 | 0.00 |
| import | xlsx | 10000 | 0 | 70.71 | 141413 | 3591 | 33.7 | 0.00 |
| import | xlsx | 10000 | 10 | 75.42 | 132598 | 3476 | 33.5 | 0.00 |
| import | xlsx | 10000 | 50 | 51.02 | 196004 | 2981 | 32.9 | 0.00 |
| cancel-read | xlsx | 10000 | 10 | 30.08 | — | — | 29.4 | 30.07 |
| cancel-record | xlsx | 10000 | 10 | 41.72 | — | — | 32.4 | 0.01 |
| pipeline | none | 1000 | 10 | 1.24 | 806647 | 1962 | 18.0 | 0.00 |
| validate | none | 1000 | 10 | 0.16 | 6064281 | 398 | 15.9 | 0.00 |
| mapping | none | 1000 | 10 | 1.90 | 526288 | 530 | 16.4 | 0.00 |
| rules | none | 1000 | 10 | 0.02 | 43103448 | 8 | 15.7 | 0.00 |
| duplicates | none | 1000 | 10 | 0.07 | 14836795 | 81 | 15.8 | 0.00 |
| diagnostics | none | 1000 | 10 | 0.03 | 29585799 | 19 | 15.6 | 0.00 |
| json | none | 1000 | 10 | 0.13 | 7418398 | 87 | 21.8 | 0.00 |
| csv-report | none | 1000 | 10 | 0.07 | 15267176 | 61 | 15.9 | 0.00 |

These are observations from one shared runner, not a capacity guarantee. The source and machine can be reproduced with the commands above. The initial read-cancellation case demonstrates the cost of completing the synchronous read before cancellation is observed.
