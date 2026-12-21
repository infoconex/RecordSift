# Code metrics baseline

This measurement supports EQ-006 and [issue #278](https://github.com/infoconex/RecordSift/issues/278). It is informational and introduces no quality thresholds or production dependencies.

## Reproduce on Windows

Install Visual Studio Build Tools with .NET Framework 4.8 targeting support, PowerShell 7, NuGet CLI and .NET SDK 8 or newer. From the repository root run

```powershell
.\scripts\measure_code_metrics.ps1
```

The script restores and rebuilds the solution, then builds a temporary metrics executable using the Roslyn assemblies included with the installed .NET SDK. It runs a self-test and parses the explicit C# Compile items in every production and test project. The temporary tool is removed after execution. Its SDK-style project is temporary and has no effect on the shipped projects.

Outputs under `TestResults/code-metrics/` include JSON and Markdown summaries and the MSBuild warning log. The [metrics workflow](../../.github/workflows/code-metrics.yml) runs when production or test C# files, project files, the solution, editor configuration or measurement tooling change, and on a manual dispatch. Artifacts are retained for 14 days. The normal Windows workflow remains the source of required build, test, compatibility and analyzer checks.

## Measurement definitions

Roslyn parses C# 7.3 with the Release TRACE symbol. Physical lines include comments and blank lines. Class and interface counts are syntax declarations, so partial declarations count separately. Named types also include structures, enums and delegates. Methods include constructors, destructors and operators. Local functions and accessors are counted separately.

Complexity starts at one per executable method or local function. The tool adds one for each if, loop, non-default switch case, catch, conditional expression, logical AND, logical OR and null-coalescing expression. Lambda decisions are attributed to the enclosing callable. Local function decisions are counted separately. Abstract declarations have zero complexity. The report ranks production callables by this measure and size.

Duplicate candidates are exact matches of at least 20 Roslyn tokens in method bodies after removing trivia. Token text, including identifiers and literals, remains significant. Generated designer files are excluded from this comparison. Candidates can overlap and do not measure semantic duplication. The JSON lists their locations for review.

The build warning count uses distinct MSBuild warning lines. Existing Windows CI also enforces IDE1006 and other repository checks. Cognitive complexity and maintainability index are not measured by this tool. The metrics do not establish correctness or replace code review.

## Tool evaluation

Microsoft.CodeAnalysis.Metrics 4.14.0 was evaluated in [run 50694359680](https://github.com/infoconex/RecordSift/actions/runs/50694359680) and [run 50694795914](https://github.com/infoconex/RecordSift/actions/runs/50694795914). The project loader returned zero source lines for some legacy projects despite a successful tool exit. The SDK Roslyn syntax approach avoids that project-loading dependency. Its complexity definition differs from Microsoft's metrics and should be compared only with the same definition and parser version.

## Baseline evidence

[Windows metrics run 50695597049](https://github.com/infoconex/RecordSift/actions/runs/50695597049) measured [commit 021be884](https://github.com/infoconex/RecordSift/commit/021be88471d16b0ce1a502d2af3524f2914d8e31) using SDK 11.0.101. The workflow checks out the exact PR head. The self-test passed and all ten projects produced nonempty metrics. The tool version is recorded in the JSON.

| Group | Physical lines | Classes | Interfaces | Named types | Methods | Accessors | Complexity |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Production | 4,309 | 50 | 4 | 57 | 139 | 180 | 726 |
| Tests | 9,778 | 96 | 0 | 96 | 466 | 148 | 550 |

The run reported zero unique build warning lines and two repeated method-body token groups. These are candidates for inspection, not confirmed defects.

The largest production callable by the documented complexity measure was [RecordValidationPipeline.Process](https://github.com/infoconex/RecordSift/blob/021be88471d16b0ce1a502d2af3524f2914d8e31/src/RecordSift.Application/Importing/RecordValidationPipeline.cs#L93), at 56 and 201 lines. Other review candidates include [XlsxWorksheetReaderAdapter.Read](https://github.com/infoconex/RecordSift/blob/021be88471d16b0ce1a502d2af3524f2914d8e31/src/RecordSift.Infrastructure.Xlsx/XlsxWorksheetReaderAdapter.cs#L32), at 31 and 100 lines, and [XlsxWorksheetReaderAdapter.CheckPackage](https://github.com/infoconex/RecordSift/blob/021be88471d16b0ce1a502d2af3524f2914d8e31/src/RecordSift.Infrastructure.Xlsx/XlsxWorksheetReaderAdapter.cs#L142), at 14 and 61 lines. Review behavior and security boundaries before refactoring.

Compare like parser versions and build configurations when evaluating changes. The recorded snapshot remains fixed for comparison. The workflow measures relevant source and project changes and supports manual dispatch. It reports informational results without enforcing thresholds.

## Validation pipeline refactoring comparison

[Windows metrics run 50702649457](https://github.com/infoconex/RecordSift/actions/runs/50702649457) measured [commit c6ad82c0](https://github.com/infoconex/RecordSift/commit/c6ad82c0668e69a7c78957c2f33ef7ed4a15135e). The principal `RecordValidationPipeline.Process` fell from 201 lines and complexity 56 to 67 lines and complexity 23. The extracted `ValidateTypedRecord` measured 42 lines and complexity 13. Extraction redistributes decisions, so the method-level change does not imply an equivalent reduction in total decisions. The build reported zero unique warning lines. The same run used the definitions above.
