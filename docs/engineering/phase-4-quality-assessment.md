# Phase 4 build assurance assessment

## Result

[Issue #342](https://github.com/infoconex/RecordSift/issues/342) measured two clean Windows builds of the same source. The [experiment](build-reproducibility.md) found identical XML documentation and matching package/toolchain inventories. All five DLLs, five PDBs and the complete NuGet package differed. The [comparison evidence](evidence/build-reproducibility-2026-12-21.json) records the hashes and metadata.

The measurement improves visibility into the build. It provides no evidence that application behavior, public contracts or release readiness improved. Production projects, dependencies and release settings were unchanged.

## CASE-009 reassessment

| Dimension | Weight | Phase 3 | Current | Basis |
|---|---:|---:|---:|---|
| Modularity | 20% | 5 | 5 | Five production assemblies and existing dependency boundaries remain unchanged. |
| Analyzability | 20% | 4 | 4 | PE and package differences are now inspectable. Mapping and vendor parsing hotspots remain. |
| Testability | 20% | 5 | 5 | Existing isolated tests and CI remain in place. The comparison has synthetic regression tests. |
| Error handling | 20% | 4 | 4 | Existing bounded processing and cancellation evidence remains. Vendor fallback and eager reads remain limitations. |
| Implementation fit | 20% | 5 | 5 | Windows/net48 and independent package consumers pass. Byte reproducibility remains unproven. |

The equally weighted mean remains **4.6/5, Grade A**, with moderate confidence. This is a maintainer assessment using the [Phase 3 rubric and evidence](phase-3-quality-assessment.md). The experiment does not justify a score increase or an independent security assessment.

## Next decision

Evaluate deterministic compilation and stable path mapping in a separately reviewed build-settings issue. Measure NuGet timestamp control separately once payloads match. Consider signed attestations only after confirming repository plan, verification needs and permissions. See the [experiment limits and recommendations](build-reproducibility.md). Deferred dependency, reporting, modern .NET, streaming, asynchronous and cross-platform work remain separate.
