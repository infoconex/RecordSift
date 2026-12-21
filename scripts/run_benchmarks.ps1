[CmdletBinding()]
param(
    [switch] $SkipBuild,
    [switch] $Quick,
    [string] $OutputDirectory = 'TestResults\benchmarks'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        & nuget restore RecordSift.sln -NonInteractive -PackagesDirectory packages -ConfigFile NuGet.Config
        if ($LASTEXITCODE -ne 0) { throw "NuGet restore failed: $LASTEXITCODE" }
        $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
        $msbuild = & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        if (-not $msbuild) { throw 'MSBuild not found.' }
        & $msbuild 'benchmarks\RecordSift.Benchmarks\RecordSift.Benchmarks.csproj' /t:Rebuild /p:Configuration=Release /p:Platform=AnyCPU /verbosity:minimal
        if ($LASTEXITCODE -ne 0) { throw "Benchmark build failed: $LASTEXITCODE" }
    }

    $executable = Join-Path $root 'benchmarks\RecordSift.Benchmarks\bin\Release\RecordSift.Benchmarks.exe'
    if (-not (Test-Path $executable)) { throw "Missing benchmark executable: $executable" }
    $cases = [System.Collections.Generic.List[object]]::new()
    $sizes = if ($Quick) { @(100) } else { @(100, 1000, 10000) }
    $percentages = if ($Quick) { @(10) } else { @(0, 10, 50) }
    foreach ($format in @('csv', 'xlsx')) {
        foreach ($size in $sizes) {
            foreach ($percentage in $percentages) {
                $cases.Add(@{ Mode = 'import'; Format = $format; Records = $size; InvalidPercent = $percentage })
            }
        }
        foreach ($mode in @('cancel-read', 'cancel-record')) {
            $cases.Add(@{ Mode = $mode; Format = $format; Records = $sizes[-1]; InvalidPercent = 10 })
        }
    }
    foreach ($mode in @('pipeline', 'validate', 'mapping', 'rules', 'duplicates', 'diagnostics', 'json', 'csv-report')) {
        $cases.Add(@{ Mode = $mode; Format = 'none'; Records = $(if ($Quick) { 100 } else { 1000 }); InvalidPercent = 10 })
    }

    $culture = [System.Globalization.CultureInfo]::InvariantCulture
    $results = [System.Collections.Generic.List[object]]::new()
    foreach ($case in $cases) {
        Write-Host "Measuring $($case.Mode) $($case.Format) $($case.Records) records $($case.InvalidPercent)% invalid"
        $lines = @(& $executable $case.Mode $case.Format $case.Records $case.InvalidPercent 3)
        if ($LASTEXITCODE -ne 0 -or $lines.Count -ne 3) { throw "Benchmark failed for $($case.Mode) $($case.Format)." }
        $samples = @(
            foreach ($line in $lines) {
                $fields = $line.Split([char]9)
                if ($fields.Length -ne 7) { throw "Unexpected benchmark output: $line" }
                $elapsed = [double]::Parse($fields[1], $culture)
                if ($elapsed -le 0) { throw 'Elapsed time must be positive.' }
                [pscustomobject]@{
                    Iteration = [int]::Parse($fields[0], $culture)
                    ElapsedMs = $elapsed
                    AllocatedBytes = [long]::Parse($fields[2], $culture)
                    PeakWorkingSetBytes = [long]::Parse($fields[3], $culture)
                    CancellationMs = [double]::Parse($fields[4], $culture)
                    ProcessArchitecture = $fields[5]
                    ClrVersion = $fields[6]
                }
            }
        )
        $median = @($samples.ElapsedMs | Sort-Object)[1]
        $medianAllocation = @($samples.AllocatedBytes | Sort-Object)[1]
        $medianCancellation = @($samples.CancellationMs | Sort-Object)[1]
        $results.Add([pscustomobject]@{
            Mode = $case.Mode
            Format = $case.Format
            Records = $case.Records
            InvalidPercent = $case.InvalidPercent
            MedianMs = $median
            RecordsPerSecond = $(if ($case.Mode -like 'cancel-*') { $null } else { $case.Records * 1000.0 / $median })
            MedianAllocatedBytes = $medianAllocation
            AllocatedBytesPerRecord = $(if ($case.Mode -like 'cancel-*') { $null } else { $medianAllocation / $case.Records })
            PeakWorkingSetBytes = ($samples.PeakWorkingSetBytes | Measure-Object -Maximum).Maximum
            MedianCancellationMs = $medianCancellation
            Samples = $samples
        })
    }

    $sha = & git rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot identify source commit.' }
    $cpu = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name
    $report = [pscustomobject]@{
        SchemaVersion = 1
        Commit = $sha
        Utc = [DateTime]::UtcNow.ToString('o', $culture)
        OS = [Environment]::OSVersion.VersionString
        Processor = $cpu
        LogicalProcessors = [Environment]::ProcessorCount
        RunnerImage = $env:ImageOS
        RunnerImageVersion = $env:ImageVersion
        Configuration = 'Release / net48 / AnyCPU (Prefer32Bit=false)'
        Warmups = 1
        MeasuredIterations = 3
        Quick = [bool]$Quick
        Results = $results
    }
    New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
    $report | ConvertTo-Json -Depth 8 | Set-Content -Encoding utf8 (Join-Path $OutputDirectory 'results.json')
    $summary = [System.Collections.Generic.List[string]]::new()
    $summary.Add('# RecordSift performance baseline')
    $summary.Add('')
    $summary.Add("Commit: $sha")
    $summary.Add("OS: $($report.OS) | CPU: $cpu | Image: $($report.RunnerImage) $($report.RunnerImageVersion)")
    $summary.Add('')
    $summary.Add('| Mode | Format | Records | Invalid % | Median ms | Records/s | Bytes/record | Peak MiB | Cancel ms |')
    $summary.Add('|---|---|---:|---:|---:|---:|---:|---:|---:|')
    foreach ($result in $results) {
        $rate = if ($null -eq $result.RecordsPerSecond) { '—' } else { $result.RecordsPerSecond.ToString('F0', $culture) }
        $allocation = if ($null -eq $result.AllocatedBytesPerRecord) { '—' } else { $result.AllocatedBytesPerRecord.ToString('F0', $culture) }
        $summary.Add(('| {0} | {1} | {2} | {3} | {4:F2} | {5} | {6} | {7:F1} | {8:F2} |' -f
            $result.Mode, $result.Format, $result.Records, $result.InvalidPercent,
            $result.MedianMs, $rate, $allocation, ($result.PeakWorkingSetBytes / 1MB), $result.MedianCancellationMs))
    }
    $summary | Set-Content -Encoding utf8 (Join-Path $OutputDirectory 'summary.md')
    $summary | ForEach-Object { Write-Host $_ }
    if ($env:GITHUB_STEP_SUMMARY) {
        $summary | Add-Content -Encoding utf8 $env:GITHUB_STEP_SUMMARY
    }
}
finally {
    Pop-Location
}
