# Measure source-based Microsoft code metrics without modifying any project.
[CmdletBinding()]
param(
    [string]$OutputDirectory = 'TestResults/code-metrics'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$output = if ([IO.Path]::IsPathRooted($OutputDirectory)) {
    [IO.Path]::GetFullPath($OutputDirectory)
} else {
    [IO.Path]::GetFullPath((Join-Path $root $OutputDirectory))
}
$tools = Join-Path ([IO.Path]::GetTempPath()) ('RecordSift-Metrics-' + [Guid]::NewGuid().ToString('N'))
$version = '4.14.0'

Push-Location $root
try {
    New-Item -ItemType Directory -Force -Path $output, $tools | Out-Null

    & nuget restore RecordSift.sln -NonInteractive -PackagesDirectory packages -ConfigFile NuGet.Config
    if ($LASTEXITCODE -ne 0) { throw "Solution restore failed: $LASTEXITCODE" }

    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $msbuild = & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
    if (-not $msbuild) { throw 'MSBuild not found.' }
    $warnings = Join-Path $output 'build-warnings.log'
    & $msbuild RecordSift.sln /m /t:Rebuild /p:Configuration=Release '/p:Platform=Any CPU' /verbosity:minimal "/flp:logfile=$warnings;warningsonly"
    if ($LASTEXITCODE -ne 0) { throw "Solution build failed: $LASTEXITCODE" }

    # Tooling is isolated from the solution and its package manifests.
    & nuget install Microsoft.CodeAnalysis.Metrics -Version $version -Source 'https://api.nuget.org/v3/index.json' -OutputDirectory $tools -NonInteractive -DirectDownload
    if ($LASTEXITCODE -ne 0) { throw "Metrics tool installation failed: $LASTEXITCODE" }
    $executables = @(Get-ChildItem -Path $tools -Recurse -Filter Metrics.exe -File)
    if ($executables.Count -ne 1) { throw "Expected one Metrics.exe, found $($executables.Count)." }
    $metrics = $executables[0].FullName

    $projects = @(Get-ChildItem -Path src, tests -Recurse -Filter '*.csproj' -File | Sort-Object FullName)
    if ($projects.Count -eq 0) { throw "No projects found." }
    $solutionReport = Join-Path $output 'solution.metrics.xml'
    & $metrics "/solution:$(Join-Path $root 'RecordSift.sln')" "/out:$solutionReport"
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $solutionReport)) {
        throw "Solution metrics failed: $LASTEXITCODE"
    }
    [xml]$document = Get-Content -LiteralPath $solutionReport -Raw
    $targets = @($document.SelectNodes('/CodeMetricsReport/Targets/Target'))
    $manifest = @()
    foreach ($project in $projects) {
        $report = $solutionReport
        $target = @($targets | Where-Object { [IO.Path]::GetFileName($_.GetAttribute('Name')) -eq $project.Name })
        if ($target.Count -ne 1) { throw "Expected one metrics target for $($project.Name), found $($target.Count)." }
        $sourceMetric = $target[0].SelectSingleNode('./Assembly/Metrics/Metric[@Name="SourceLines"]')
        $sourceLines = if ($sourceMetric) { $sourceMetric.GetAttribute('Value') } else { 'missing' }

        if ($sourceLines -eq 'missing' -or $sourceLines -eq '0') {
            Write-Host "Solution metrics were empty for $($project.Name); retrying with explicit project configuration."
            $report = Join-Path $output ($project.BaseName + '.metrics.xml')
            $previousPlatform = $env:Platform
            $previousConfiguration = $env:Configuration
            try {
                $env:Platform = 'AnyCPU'
                $env:Configuration = 'Release'
                & $metrics "/project:$($project.FullName)" "/out:$report"
                if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $report)) {
                    throw "Project metrics failed for $($project.Name): $LASTEXITCODE"
                }
            } finally {
                $env:Platform = $previousPlatform
                $env:Configuration = $previousConfiguration
            }
            [xml]$fallback = Get-Content -LiteralPath $report -Raw
            $target = @($fallback.SelectNodes('/CodeMetricsReport/Targets/Target'))
            if ($target.Count -ne 1) { throw "Expected one fallback target for $($project.Name)." }
            $sourceMetric = $target[0].SelectSingleNode('./Assembly/Metrics/Metric[@Name="SourceLines"]')
            $sourceLines = if ($sourceMetric) { $sourceMetric.GetAttribute('Value') } else { 'missing' }
        }

        $typeCount = $target[0].SelectNodes('.//NamedType').Count
        $methodCount = $target[0].SelectNodes('.//Method').Count
        Write-Host "Metrics $($project.Name): source=$sourceLines types=$typeCount methods=$methodCount"
        if ($sourceLines -eq 'missing' -or $sourceLines -eq '0' -or $typeCount -eq 0 -or $methodCount -eq 0) {
            $raw = $target[0].OuterXml
            Write-Host $raw.Substring(0, [Math]::Min(3000, $raw.Length))
            throw "Metrics contained no usable source for $($project.Name)."
        }
        $manifest += @{
            project = [IO.Path]::GetRelativePath($root, $project.FullName).Replace('\', '/')
            report = [IO.Path]::GetFileName($report)
            target = $project.Name
        }
    }
    $manifest | ConvertTo-Json -Depth 4 | Set-Content -Path (Join-Path $output 'projects.json') -Encoding utf8
    & python (Join-Path $PSScriptRoot 'render_code_metrics.py') --root $root --input $output
    if ($LASTEXITCODE -ne 0) { throw "Metrics report failed: $LASTEXITCODE" }
    Write-Host "Code metrics report: $output"
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $tools) { Remove-Item -LiteralPath $tools -Recurse -Force }
}
