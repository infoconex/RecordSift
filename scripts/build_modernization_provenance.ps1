[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9a-f]{40}$')]
    [string]$SourceCommit,
    [Parameter(Mandatory = $true)]
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$actualCommit = (& git -C $root rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $actualCommit -cne $SourceCommit) {
    throw "Checkout SHA does not match requested source $SourceCommit."
}

$destination = [IO.Path]::GetFullPath($OutputDirectory)
$payload = Join-Path $destination 'payload'
New-Item -ItemType Directory -Force -Path $payload | Out-Null

& nuget restore (Join-Path $root 'RecordSift.sln') -NonInteractive -PackagesDirectory (Join-Path $root 'packages') -ConfigFile (Join-Path $root 'NuGet.Config')
if ($LASTEXITCODE -ne 0) { throw 'NuGet restore failed.' }

$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
if (-not $msbuild) { throw 'MSBuild was not found.' }
& $msbuild (Join-Path $root 'RecordSift.sln') /m /t:Rebuild /p:Configuration=Release '/p:Platform=Any CPU' /verbosity:minimal
if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }

$components = @('Domain', 'Application', 'Infrastructure.Csv', 'Infrastructure.Reporting', 'Infrastructure.Xlsx')
$files = @()
foreach ($component in $components) {
    $name = "RecordSift.$component"
    $buildDirectory = Join-Path $root "src\$name\bin\Release"
    foreach ($extension in @('.dll', '.pdb', '.xml')) {
        $source = Join-Path $buildDirectory "$name$extension"
        if (Test-Path -LiteralPath $source) {
            $target = Join-Path $payload (Split-Path -Leaf $source)
            Copy-Item -LiteralPath $source -Destination $target -Force
            $files += [ordered]@{
                path = "payload/$(Split-Path -Leaf $source)"
                bytes = (Get-Item -LiteralPath $target).Length
                sha256 = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
            }
        }
    }
    if (-not (Test-Path -LiteralPath (Join-Path $payload "$name.dll"))) {
        throw "Expected production assembly is missing: $name.dll"
    }
}

$nugetOutput = @(& nuget help)
if ($LASTEXITCODE -ne 0) { throw 'Cannot determine NuGet version.' }
$nugetVersionLine = $nugetOutput | Where-Object { $_ -match '^NuGet Version:' } | Select-Object -First 1
$msbuildVersion = (& $msbuild -version -nologo | Select-Object -Last 1).Trim()
$csc = Join-Path (Split-Path $msbuild -Parent) 'Roslyn\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'C# compiler was not found beside MSBuild.' }
$cscVersion = (& $csc -version).Trim()
$targetingPack = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8\mscorlib.dll'
if (-not (Test-Path -LiteralPath $targetingPack)) { throw '.NET Framework 4.8 targeting pack was not found.' }

$manifest = [ordered]@{
    sourceCommit = $SourceCommit
    sourceRef = $env:GITHUB_REF
    workflowRun = $env:GITHUB_RUN_ID
    runnerOs = $env:RUNNER_IMAGE_OS
    runnerName = $env:RUNNER_IMAGE_NAME
    imageOs = $env:ImageOS
    imageVersion = $env:ImageVersion
    configuration = 'Release'
    targetFramework = '.NET Framework 4.8'
    msbuildVersion = $msbuildVersion
    csharpCompilerVersion = $cscVersion
    nugetVersion = $nugetVersionLine
    targetingPackPath = $targetingPack
    artifacts = $files
}
$manifestPath = Join-Path $destination 'manifest.json'
$manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manifestPath -Encoding utf8
Copy-Item -LiteralPath $manifestPath -Destination (Join-Path $payload 'manifest.json') -Force

$archive = Join-Path $destination 'RecordSift-modernization-stage.zip'
if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive -Force }
Compress-Archive -Path (Join-Path $payload '*') -DestinationPath $archive -CompressionLevel Optimal
Write-Output "Built and archived $($files.Count) production files for $SourceCommit."
