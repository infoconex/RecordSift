# Measure Release builds and optional compiler and packaging variants without publishing.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][ValidatePattern('^[0-9a-f]{40}$')][string]$SourceCommit,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [ValidateSet('baseline', 'deterministic', 'mapped')][string]$CompilerMode = 'baseline',
    [switch]$MeasurePackageVariants
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$compilerArguments = @()
if ($CompilerMode -ne 'baseline') { $compilerArguments += '/p:Deterministic=true' }
if ($CompilerMode -eq 'deterministic') { $compilerArguments += '/p:PathMap=' }
if ($CompilerMode -eq 'mapped') {
    if ($root -match '[;,=]') { throw 'Checkout path contains an MSBuild property separator.' }
    $compilerArguments += "/p:PathMap=$root=/_/recordsift"
}
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Measurement output must not already exist.' }
if (Test-Path -LiteralPath (Join-Path $root 'packages')) { throw 'Use a clean checkout without a packages directory.' }
$temporary = Join-Path ([IO.Path]::GetTempPath()) ("recordsift-repro-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temporary, (Join-Path $output 'files') -Force | Out-Null

try {
    $actualCommit = (& git -C $root rev-parse --verify HEAD).Trim()
    if ($LASTEXITCODE -ne 0 -or $actualCommit -cne $SourceCommit) { throw 'Source commit mismatch.' }
    $status = @(& git -C $root status --porcelain --untracked-files=all)
    if ($LASTEXITCODE -ne 0 -or $status.Count -ne 0) { throw 'Source checkout must be clean.' }

    $vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
    $msbuild = & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
    if (-not $msbuild) { throw 'MSBuild not found.' }
    $compiler = Join-Path (Split-Path $msbuild -Parent) 'Roslyn\csc.exe'
    if (-not (Test-Path -LiteralPath $compiler)) { throw 'MSBuild Roslyn compiler not found.' }
    $msbuildVersion = @(& $msbuild -nologo -version) -join ' '
    if ($LASTEXITCODE -ne 0) { throw 'MSBuild version query failed.' }
    $compilerVersion = @(& $compiler -version) -join ' '
    if ($LASTEXITCODE -ne 0) { throw 'Compiler version query failed.' }
    $nuget = (Get-Command nuget -ErrorAction Stop).Source
    $nugetVersion = (& $nuget help | Select-Object -First 1)
    $targetingPack = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
    $packFiles = @(
        foreach ($relative in @('RedistList\FrameworkList.xml', 'mscorlib.dll', 'System.dll', 'System.Core.dll')) {
            $path = Join-Path $targetingPack $relative
            if (-not (Test-Path -LiteralPath $path)) { throw "Targeting pack file missing: $relative" }
            @{ file = $relative; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
        }
    )

    Push-Location $root
    try {
        & $nuget restore RecordSift.sln -NonInteractive -PackagesDirectory packages -ConfigFile NuGet.Config
        if ($LASTEXITCODE -ne 0) { throw 'NuGet restore failed.' }
        $log = Join-Path $temporary 'msbuild-diagnostic.log'
        $buildArguments = @('RecordSift.sln', '/m', '/t:Rebuild', '/p:Configuration=Release', '/p:Platform=Any CPU', '/verbosity:minimal') + $compilerArguments
        $loggingArgument = "/flp:logfile=$log;verbosity=diagnostic;encoding=UTF-8"
        & $msbuild @buildArguments $loggingArgument
        if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }

        $components = @('Domain', 'Application', 'Infrastructure.Csv', 'Infrastructure.Reporting', 'Infrastructure.Xlsx')
        $properties = @(
            'Deterministic', 'PathMap', 'DebugType', 'DebugSymbols', 'Optimize', 'LangVersion',
            'DefineConstants', 'TargetFrameworkVersion', 'TargetFrameworkRootPath',
            'FrameworkPathOverride', 'MSBuildToolsPath', 'MSBuildVersion', 'MSBuildRuntimeType',
            'CscToolPath', 'CscToolExe', 'UseSharedCompilation', 'ContinuousIntegrationBuild'
        ) -join ','
        $assemblyMetadata = @()
        $projectSettings = @(
            foreach ($component in $components) {
                $name = "RecordSift.$component"
                $project = Join-Path $root "src\$name\$name.csproj"
                $evaluation = @(& $msbuild $project -nologo /p:Configuration=Release /p:Platform=AnyCPU "-getProperty:$properties" @compilerArguments)
                if ($LASTEXITCODE -ne 0) { throw "Project property evaluation failed: $name" }
                $evaluated = ($evaluation -join [Environment]::NewLine) | ConvertFrom-Json
                @{ project = $name; properties = $evaluated.Properties }
                foreach ($extension in @('.dll', '.xml', '.pdb')) {
                    $source = Join-Path $root "src\$name\bin\Release\$name$extension"
                    if (Test-Path -LiteralPath $source) {
                        Copy-Item -LiteralPath $source -Destination (Join-Path $output "files\$name$extension")
                        if ($extension -eq '.dll') {
                            $identity = [Reflection.AssemblyName]::GetAssemblyName($source)
                            $version = [Diagnostics.FileVersionInfo]::GetVersionInfo($source)
                            $assemblyMetadata += @{ name = $name; identity = $identity.FullName; fileVersion = $version.FileVersion; productVersion = $version.ProductVersion }
                        }
                    } elseif ($extension -ne '.pdb') {
                        throw "Required build output missing: $name$extension"
                    }
                }
            }
        )

        # Retain only selected compiler task parameters from the diagnostic log.
        # The full log can contain environment variables and is never uploaded.
        $compilerParameters = @(
            Select-String -LiteralPath $log -Pattern 'Task Parameter:(Deterministic|PathMap|DebugType|EmitDebugInformation|Optimize|LangVersion|DefineConstants|PdbFile|UseSharedCompilation|ChecksumAlgorithm)=' |
                ForEach-Object { if ($_.Line -match '(Task Parameter:.*)$') { $Matches[1].Trim() } } |
                Sort-Object -Unique
        )
        $packages = @(
            $manifests = Get-ChildItem -Path src, tests -Filter packages.config -Recurse -File
            $identities = @{}
            foreach ($manifest in $manifests) {
                [xml]$config = Get-Content -LiteralPath $manifest.FullName -Raw
                foreach ($package in $config.packages.package) {
                    $key = "$($package.id).$($package.version)"
                    $identities[$key] = @{ id = [string]$package.id; version = [string]$package.version }
                }
            }
            foreach ($key in ($identities.Keys | Sort-Object)) {
                $directory = Join-Path $root "packages\$key"
                if (-not (Test-Path -LiteralPath $directory)) { throw "Restored package missing: $key" }
                $archive = Get-ChildItem -LiteralPath $directory -Filter '*.nupkg' -File | Select-Object -First 1
                $nuspec = Get-ChildItem -LiteralPath $directory -Filter '*.nuspec' -File | Select-Object -First 1
                $row = $identities[$key]
                $row.archiveSha256 = if ($archive) { (Get-FileHash -LiteralPath $archive.FullName -Algorithm SHA256).Hash } else { $null }
                $row.nuspecSha256 = if ($nuspec) { (Get-FileHash -LiteralPath $nuspec.FullName -Algorithm SHA256).Hash } else { $null }
                $row
            }
        )

        $packageDirectory = Join-Path $temporary 'package'
        & (Join-Path $root 'scripts\build_release_candidate.ps1') -OutputDirectory $packageDirectory
        $packageFile = Join-Path $packageDirectory 'RecordSift.0.1.0-rc.1.nupkg'
        if (-not (Test-Path -LiteralPath $packageFile)) { throw 'Candidate package missing.' }
        Copy-Item -LiteralPath $packageFile -Destination (Join-Path $output 'files\RecordSift.0.1.0-rc.1.nupkg')

        $sourceEpoch = $null
        if ($MeasurePackageVariants) {
            $sourceEpoch = (& git -C $root show -s '--format=%ct' $SourceCommit).Trim()
            if ($LASTEXITCODE -ne 0 -or $sourceEpoch -notmatch '^\d+$') { throw 'Cannot determine source commit timestamp.' }
            $stage = Join-Path $packageDirectory 'staging'
            $manifest = Join-Path $stage 'RecordSift.nuspec'
            if (-not (Test-Path -LiteralPath $manifest)) { throw 'Staged nuspec missing.' }
            foreach ($variant in @('ordinary', 'clock', 'fixed')) {
                $variantDirectory = if ($variant -eq 'ordinary') {
                    Join-Path $temporary 'nuget-ordinary'
                } else {
                    Join-Path $output "nuget-$variant"
                }
                New-Item -ItemType Directory -Path $variantDirectory | Out-Null
                $packArguments = @('pack', $manifest, '-BasePath', $stage, '-OutputDirectory', $variantDirectory,
                    '-Version', '0.1.0-rc.1', '-NonInteractive')
                if ($variant -ne 'ordinary') { $packArguments += '-Deterministic' }
                if ($variant -eq 'fixed') { $packArguments += @('-DeterministicTimestamp', $sourceEpoch) }
                & $nuget @packArguments
                if ($LASTEXITCODE -ne 0) { throw "NuGet $variant pack failed." }
                $variantPackage = Join-Path $variantDirectory 'RecordSift.0.1.0-rc.1.nupkg'
                if (-not (Test-Path -LiteralPath $variantPackage)) { throw "NuGet $variant package missing." }
                if ($variant -eq 'ordinary') {
                    # Keep the historical non-deterministic packaging control after Release adoption.
                    Copy-Item -LiteralPath $variantPackage -Destination (Join-Path $output 'files') -Force
                }
            }
        }

        $environment = [ordered]@{
            sourceCommit = $actualCommit
            checkoutPath = $root
            runnerOS = $env:RUNNER_OS
            runnerArchitecture = $env:RUNNER_ARCH
            imageOS = $env:ImageOS
            imageVersion = $env:ImageVersion
            windowsVersion = (Get-CimInstance Win32_OperatingSystem).Version
            msbuildPath = $msbuild
            msbuildVersion = $msbuildVersion
            compilerPath = $compiler
            compilerVersion = $compilerVersion
            nugetPath = $nuget
            nugetVersion = [string]$nugetVersion
            targetingPackPath = $targetingPack
            targetingPackFiles = $packFiles
            configuration = 'Release|Any CPU'
            buildCommand = ('msbuild ' + ($buildArguments -join ' '))
            assemblyMetadata = $assemblyMetadata
            projectSettings = $projectSettings
            observedCompilerTaskParameters = $compilerParameters
            restoredPackages = $packages
        }
        if ($CompilerMode -ne 'baseline' -or $MeasurePackageVariants) {
            $environment['experiment'] = @{
                compilerMode = $CompilerMode
                compilerArguments = $compilerArguments
                packageVariantsMeasured = [bool]$MeasurePackageVariants
                sourceDateEpoch = $sourceEpoch
            }
        }
        $json = $environment | ConvertTo-Json -Depth 12
        [IO.File]::WriteAllText((Join-Path $output 'environment.json'), $json, [Text.UTF8Encoding]::new($false))
    } finally {
        Pop-Location
    }
} finally {
    if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Recurse -Force }
}
