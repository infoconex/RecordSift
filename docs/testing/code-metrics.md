# Code metrics baseline

This measurement supports EQ-006 and [issue #278](https://github.com/infoconex/RecordSift/issues/278). It is informational and introduces no quality thresholds or production dependencies.

## Reproduce on Windows

Install Visual Studio Build Tools with .NET Framework 4.8 targeting support, PowerShell 7, NuGet CLI and Python 3. From the repository root run

```powershell
python -m unittest discover -s scripts -p 'test_render_code_metrics.py' -v
.\scripts\measure_code_metrics.ps1
```

The script restores and rebuilds the solution, installs Microsoft.CodeAnalysis.Metrics 4.14.0 into a unique temporary directory, then runs Metrics.exe against the solution and validates each production and test target. If the solution loader returns an empty project, the script retries it with explicit Release and AnyCPU settings. Empty fallback data fails the run. It removes the temporary tool directory when finished. The [Microsoft tool package](https://www.nuget.org/packages/Microsoft.CodeAnalysis.Metrics/4.14.0) is MIT licensed and has no package dependencies. Tool installation is separate from the shipped packages. The script requires network access to NuGet.

Outputs under `TestResults/code-metrics/` include solution XML, a project manifest, build warning log, JSON summary and Markdown summary. The [metrics workflow](../../.github/workflows/code-metrics.yml) runs when measurement tooling changes or on a manually authorized dispatch. It retains artifacts for 14 days. The normal Windows workflow remains the source of required build, test, compatibility and analyzer checks.

## Interpretation

Microsoft's source-based metrics supply source and executable lines, named types, method entries, cyclomatic complexity and maintainability index. The report lists production methods by complexity and then size for review. Tool results can differ from physical line counts, and generated code and compiler-created members can affect results.

Class and interface declaration counts are **lexical estimates** from explicit project Compile items. They may miss multiline declarations or misread unusual formatting. Repeated blocks are **lexical candidates** within a production project, based on exact five trimmed, nonblank, non-comment lines across different files, with at least 100 characters. Overlapping candidates may be counted separately. They do not establish semantic duplication or a duplication percentage. Generated designer files are excluded from the block search.

The warning count is the number of distinct warning lines in the MSBuild warning log. Existing Windows CI separately enforces IDE1006 and the repository's architecture and compatibility checks. Cognitive complexity is not supplied by the Microsoft metrics tool. A dedicated analyzer would require a separate evaluation. No finding count is a substitute for reviewing the code in context.

## Baseline evidence

Record the exact successful workflow run and source commit after reviewing the generated report. Compare like tool versions and build configurations when evaluating changes.
