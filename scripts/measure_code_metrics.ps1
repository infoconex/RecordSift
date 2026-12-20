# Measure C# syntax using the Roslyn compiler shipped with the installed .NET SDK.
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

    $sdk = (& dotnet --version).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Unable to identify the .NET SDK.' }
    $major = [int]($sdk.Split('.')[0])
    if ($major -lt 8) { throw '.NET SDK 8 or newer is required for the isolated metrics tool.' }
    Write-Host "Building isolated Roslyn metrics tool with SDK $sdk"
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'SourceMetrics.cs') -Destination $tools
    $project = @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>__TFM__</TargetFramework>
    <ImplicitUsings>disable</ImplicitUsings>
    <Nullable>disable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="Microsoft.CodeAnalysis" HintPath="$(MSBuildSDKsPath)/../Roslyn/bincore/Microsoft.CodeAnalysis.dll" />
    <Reference Include="Microsoft.CodeAnalysis.CSharp" HintPath="$(MSBuildSDKsPath)/../Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll" />
  </ItemGroup>
</Project>
'@
    $project.Replace('__TFM__', "net$major.0") | Set-Content -LiteralPath (Join-Path $tools 'SourceMetrics.csproj') -Encoding utf8
    $toolOutput = Join-Path $tools 'out'
    & dotnet build (Join-Path $tools 'SourceMetrics.csproj') -c Release -o $toolOutput --nologo '-p:NuGetAudit=false'
    if ($LASTEXITCODE -ne 0) { throw "Metrics tool build failed: $LASTEXITCODE" }
    $tool = Join-Path $toolOutput 'SourceMetrics.dll'
    & dotnet $tool --self-test
    if ($LASTEXITCODE -ne 0) { throw "Metrics self-test failed: $LASTEXITCODE" }
    & dotnet $tool --root $root --output $output
    if ($LASTEXITCODE -ne 0) { throw "Metrics measurement failed: $LASTEXITCODE" }
    Write-Host "Code metrics report: $output"
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $tools) { Remove-Item -LiteralPath $tools -Recurse -Force }
}
