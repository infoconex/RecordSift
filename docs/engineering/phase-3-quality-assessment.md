# Phase 3 engineering quality assessment

## Conclusion

The approved Phase 3 work establishes repeatable Windows performance measurements, strengthens runtime dependency evidence and tests cancellation during actual source reads. The reporting review retains the current lossless CSV contract. No production source, public API, package version or release was changed in this phase.

The CASE-009 assessment remains **4.6/5, Grade A**, with moderate confidence. The work increases evidence and operational visibility. It does not eliminate the synchronous parser boundary or the XLSX vendor exception fallback. This is a maintainer assessment using the original rubric, without an independent review.

## Work and evidence

| Improvement | Disposition | Evidence |
|---|---|---|
| EQ-005 / RS-001 | Implemented measurement capability | [#300 / PR #301](https://github.com/infoconex/RecordSift/pull/301), [Windows main run](https://github.com/infoconex/RecordSift/actions/runs/50714364357), [benchmark method and baseline](../testing/performance-benchmarks.md) |
| EQ-008 / RS-001 | Confirmed cooperative read limitation, retained contract | [#304 / PR #320](https://github.com/infoconex/RecordSift/pull/320), [resource review](cancellation-resource-review.md), [postmerge Windows run](https://github.com/infoconex/RecordSift/actions/runs/50715236148) |
| EQ-009 / RS-005 | Accepted interchange risk, optional mode deferred | [#318 / PR #322](https://github.com/infoconex/RecordSift/pull/322), [reporting review](spreadsheet-reporting-review.md), [original decision #200](https://github.com/infoconex/RecordSift/issues/200) |
| EQ-010 / RS-009 | Added inventory and pinning evidence, retained release controls | [#302 / PR #303](https://github.com/infoconex/RecordSift/pull/303), [grouping follow-up #319 / PR #321](https://github.com/infoconex/RecordSift/pull/321), [main supply-chain run](https://github.com/infoconex/RecordSift/actions/runs/50715271234), [assurance guide](supply-chain-assurance.md) |

The performance run on main commit `a3e9c388f5337030ff72b82af70a892fa1e126b5` measured 10,000 rows at 10% invalid. CSV took 45.04 ms and XLSX 77.15 ms. Managed allocations were 2,773 and 3,476 bytes per record. The process lifetime peaks were 30.8 and 33.5 MiB. Read-cancellation latency was 3.93 and 42.15 ms. Earlier PR runs varied substantially, including 29.72 and 43.88 ms for the same import cases. The synthetic in-memory data, shared runners, warm-up and three measured iterations limit generalization. Peak working set includes setup and warm-up. No optimization or mandatory performance threshold was introduced.

The [Windows run for PR #320](https://github.com/infoconex/RecordSift/actions/runs/50714977864) discovered 447 NUnit cases with 446 passed, zero failed and one intentionally skipped. It verified 425 public API and package metadata entries, JSON compatibility, the dependency audit and coverage. The [standalone consumer](https://github.com/infoconex/RecordSift/actions/runs/50714977832) and [documentation](https://github.com/infoconex/RecordSift/actions/runs/50714977840) checks passed. The first postmerge Windows run was canceled when a later main commit started. Its successful retry is linked above. [PR #321 main Windows](https://github.com/infoconex/RecordSift/actions/runs/50715271269) and [consumer](https://github.com/infoconex/RecordSift/actions/runs/50715271328) checks passed.

| Production measure | Phase 2 | Phase 3 evidence |
|---|---:|---:|
| Line coverage | 94.10% | 94.10% |
| Branch coverage | 87.28% | 87.46% |
| Newly added source-read cancellation tests | 0 | 2 |

Coverage values use the [Windows coverage job](https://github.com/infoconex/RecordSift/actions/runs/50714977864). The production code was unchanged during Phase 3. The small branch change is execution evidence, not a demonstrated change in production behavior. Coverage does not establish the correctness of unexecuted paths.

## Supply-chain assessment

The Windows evidence job verified 11 restored runtime package identities and hashes, checked full commit pins on workflow action references and rejected a modified SBOM. The CycloneDX inventory covers packages explicitly enumerated in production packages.config files. It omits build tools, runner components and inferred dependency edges. The provenance manifest records the checked-out commit, dirty-tree status, run reference and SBOM hash. It is unsigned and cannot independently authenticate the publisher or protect against replacement of both the archives and the manifest.

The existing release process stamps the source commit into package metadata and records the package SHA-256. The independent consumer and owner authorization gates remain in place. No signed artifact attestation was added. No explicit deterministic compiler setting was found in the five traditional production project files. Effective compiler defaults and byte-for-byte reproducibility across clean builds were not measured. A future reproducibility experiment should pin the toolchain and paths, build twice in clean environments and compare assemblies, symbols and packages before making a reproducibility claim. Evaluate attestation availability, permissions and owner approval separately.

The first Dependabot configuration generated separate NUnit updates for several test projects. [PR #321](https://github.com/infoconex/RecordSift/pull/321) groups future NuGet version updates by dependency name across directories when constraints permit. Exact duplicate bot PRs [#323](https://github.com/infoconex/RecordSift/pull/323), [#324](https://github.com/infoconex/RecordSift/pull/324) and [#325](https://github.com/infoconex/RecordSift/pull/325) were closed after comparing their patches with [#314](https://github.com/infoconex/RecordSift/pull/314), [#316](https://github.com/infoconex/RecordSift/pull/316) and [#317](https://github.com/infoconex/RecordSift/pull/317). Other bot proposals remain open. No dependency update was merged. Review major versions, package references, packaging metadata and consumer compatibility together before selecting updates.

## CASE-009 reassessment

| Dimension | Weight | Previous | Current | Basis |
|---|---:|---:|---:|---|
| Modularity | 20% | 5 | 5 | Five production assemblies and inward dependency boundaries remain intact. |
| Analyzability | 20% | 4 | 4 | Existing phase 2 refactoring improved the pipeline. Mapping and vendor parsing remain substantial hotspots. |
| Testability | 20% | 5 | 5 | Windows CI exercises isolated core tests, real adapters, compatibility checks and the new cancellation cases. |
| Error handling | 20% | 4 | 4 | Sanitized failures, limits and cancellation have repeatable evidence. The vendor fallback and eager reads remain material boundaries. |
| Implementation fit | 20% | 5 | 5 | The supported Windows/net48 build, independent package consumer and API/JSON checks remain green. |

The equally weighted mean is (5 + 4 + 5 + 4 + 5) / 5 = **4.6**. A score of 4.8 would require one of the remaining dimensions to reach 5 with evidence. A 5.0 would require both. Neither documentation volume nor tool installation justifies an increase.

## Remaining decisions

| Priority | Decision | Effort and dependency |
|---|---|---|
| High | Review open dependency updates individually, including major parser and test-runner versions. Keep exact package, license, audit and consumer verification aligned. | Medium per coordinated update. No update is approved by the monitoring configuration. |
| Medium | Decide whether signed attestations or a clean-build reproducibility experiment justify additional workflow and toolchain work. | Medium for a scoped experiment. Requires toolchain and permissions review. |
| Medium | Decide whether actual users need spreadsheet-oriented diagnostic output. Define supported applications and transformed values before authorizing a separate requirement. | Medium if approved. Preserve FR-038 and #200. |
| Strategic | Revisit incremental processing, asynchronous APIs and modern .NET only through separately approved requirements and architecture decisions. | Large to very large. Existing [FR-034 / #35](https://github.com/infoconex/RecordSift/issues/35), [FR-033 / #34](https://github.com/infoconex/RecordSift/issues/34) and [modernization #267](https://github.com/infoconex/RecordSift/issues/267) remain separate. |

Keep the current supported net48 contract and measure representative customer workloads before optimizing. Phase 4 and package publication require separate owner decisions.
