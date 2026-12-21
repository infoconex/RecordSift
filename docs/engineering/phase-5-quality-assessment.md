# Phase 5 deterministic build assessment

## Result

[Issue #344](https://github.com/infoconex/RecordSift/issues/344) tested compiler and NuGet options in [six clean Windows jobs](https://github.com/infoconex/RecordSift/actions/runs/50928138072). The [experiment](deterministic-build-experiment.md) found matching DLLs, PDBs, XML and fixed-timestamp packages with path mapping across different checkout paths. The [comparison evidence](evidence/deterministic-build-experiment-2026-12-21.json) records the measured hashes and settings.

## CASE-009 reassessment

| Dimension | Weight | Phase 4 | Current | Basis |
|---|---:|---:|---:|---|
| Modularity | 20% | 5 | 5 | Production assemblies and dependency boundaries are unchanged. |
| Analyzability | 20% | 4 | 4 | Build differences are measured. Mapping and vendor parsing hotspots remain. |
| Testability | 20% | 5 | 5 | Controlled build comparisons and synthetic tests complement existing CI. |
| Error handling | 20% | 4 | 4 | Existing bounded processing and cancellation evidence remains. Vendor fallback and eager reads remain limitations. |
| Implementation fit | 20% | 5 | 5 | The tested net48 configuration produced matching outputs with experimental flags. Production defaults and consumer contracts remain unchanged. |

The equally weighted mean remains **4.6/5, Grade A**, with moderate confidence. This is a maintainer assessment using the [Phase 4 evidence](phase-4-quality-assessment.md). The experiment does not improve the remaining analyzability or error-handling scores.

## Remaining decisions

Review adoption of deterministic compilation, stable path mapping and fixed NuGet timestamps in a separate change. Verify the supported release path and consumer before changing defaults. Signed attestations require a separate permissions and verification decision. Deferred dependency and feature work remain separate.

The [post-merge experiment](deterministic-build-experiment.md#main-verification) repeated the comparison on b3857721f3aecf6de3bf9fefd55c3858cf501119. The matching mapped outputs and passing compatibility checks support the same scores. Production defaults remain unchanged.
