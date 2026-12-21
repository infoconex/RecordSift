[CmdletBinding()]
param(
    [string] $OutputDirectory = 'TestResults\supply-chain',
    [switch] $VerifyOnly,
    [switch] $SelfTest
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Get-DeclaredPackages {
    $packages = [System.Collections.Generic.Dictionary[string,object]]::new(
        [StringComparer]::OrdinalIgnoreCase)
    $files = @(Get-ChildItem -Path 'src' -Filter 'packages.config' -File -Recurse |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' })
    if ($files.Count -eq 0) { throw 'No production package manifests found.' }
    foreach ($file in $files) {
        [xml] $document = Get-Content -LiteralPath $file.FullName -Raw
        foreach ($entry in $document.SelectNodes('/packages/package')) {
            $id = $entry.GetAttribute('id')
            $version = $entry.GetAttribute('version')
            if ($id -notmatch '^[A-Za-z0-9_.-]+$' -or $version -notmatch '^[A-Za-z0-9.+-]+$') {
                throw "Invalid package identity in $($file.Name)."
            }
            $key = "$id@$version"
            if (-not $packages.ContainsKey($key)) {
                $packages.Add($key, [pscustomobject]@{ Id = $id; Version = $version })
            }
        }
    }
    if ($packages.Count -eq 0) { throw 'No production packages declared.' }
    return ,$packages
}

function Get-ArchiveEvidence($Package) {
    $directory = Join-Path 'packages' "$($Package.Id).$($Package.Version)"
    $archives = @(Get-ChildItem -LiteralPath $directory -Filter '*.nupkg' -File)
    if ($archives.Count -ne 1) { throw "Expected one restored archive for $($Package.Id) $($Package.Version)." }
    $archive = $archives[0]
    $zip = [System.IO.Compression.ZipFile]::OpenRead($archive.FullName)
    try {
        $specs = @($zip.Entries | Where-Object { $_.FullName -match '^[^/\\]+\.nuspec$' })
        if ($specs.Count -ne 1) { throw "Expected one package manifest in $($archive.Name)." }
        $stream = $specs[0].Open()
        try {
            $settings = [System.Xml.XmlReaderSettings]::new()
            $settings.DtdProcessing = [System.Xml.DtdProcessing]::Prohibit
            $settings.XmlResolver = $null
            $reader = [System.Xml.XmlReader]::Create($stream, $settings)
            try {
                $xml = [System.Xml.XmlDocument]::new()
                $xml.XmlResolver = $null
                $xml.Load($reader)
            } finally { $reader.Dispose() }
        } finally { $stream.Dispose() }
        $actualId = $xml.SelectSingleNode("/*[local-name()='package']/*[local-name()='metadata']/*[local-name()='id']").InnerText
        $actualVersion = $xml.SelectSingleNode("/*[local-name()='package']/*[local-name()='metadata']/*[local-name()='version']").InnerText
        if ($actualId -ine $Package.Id -or $actualVersion -ine $Package.Version) {
            throw "Restored package identity mismatch for $($Package.Id) $($Package.Version)."
        }
    } finally { $zip.Dispose() }
    $purl = 'pkg:nuget/' + $Package.Id.ToLowerInvariant() + '@' + [Uri]::EscapeDataString($Package.Version)
    return [pscustomobject]@{
        type = 'library'
        'bom-ref' = $purl
        name = $Package.Id
        version = $Package.Version
        scope = 'required'
        purl = $purl
        hashes = @(@{ alg = 'SHA-256'; content = (Get-FileHash -LiteralPath $archive.FullName -Algorithm SHA256).Hash.ToLowerInvariant() })
    }
}

function Get-SourceCommit {
    $commit = & git rev-parse HEAD
    if ($LASTEXITCODE -ne 0 -or $commit -notmatch '^[0-9a-f]{40}$') { throw 'Cannot identify source commit.' }
    return $commit
}

function Get-FileSha($Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Test-Evidence($Directory, $Packages) {
    $bomPath = Join-Path $Directory 'sbom.cdx.json'
    $manifestPath = Join-Path $Directory 'provenance.json'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if ($manifest.SourceCommit -ne (Get-SourceCommit)) { throw 'Source commit mismatch.' }
    if ($manifest.SbomSha256 -ne (Get-FileSha $bomPath)) { throw 'SBOM hash mismatch.' }
    $bom = Get-Content -LiteralPath $bomPath -Raw | ConvertFrom-Json
    if ($bom.bomFormat -ne 'CycloneDX' -or $bom.specVersion -ne '1.5') { throw 'Unexpected SBOM format.' }
    if (@($bom.components).Count -ne $Packages.Count) { throw 'Package count mismatch.' }
    $seen = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($component in $bom.components) {
        $key = "$($component.name)@$($component.version)"
        if (-not $Packages.ContainsKey($key) -or -not $seen.Add($key)) { throw "Unexpected or duplicate package $key." }
        $expected = Get-ArchiveEvidence ($Packages[$key])
        if ($component.purl -ne $expected.purl -or $component.'bom-ref' -ne $expected.'bom-ref' -or
            @($component.hashes).Count -ne 1 -or $component.hashes[0].alg -ne 'SHA-256' -or
            $component.hashes[0].content -ne $expected.hashes[0].content) {
            throw "Package evidence mismatch for $key."
        }
    }
}

$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $packages = Get-DeclaredPackages
    if (-not $VerifyOnly) {
        New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
        $commit = Get-SourceCommit
        $components = @(foreach ($key in ($packages.Keys | Sort-Object)) {
            Get-ArchiveEvidence ($packages[$key])
        })
        $bom = [ordered]@{
            bomFormat = 'CycloneDX'
            specVersion = '1.5'
            version = 1
            metadata = @{ properties = @(@{ name = 'recordsift:source:commit'; value = $commit }) }
            components = $components
        }
        $encoding = [System.Text.UTF8Encoding]::new($false)
        $bomPath = Join-Path $OutputDirectory 'sbom.cdx.json'
        [System.IO.File]::WriteAllText([System.IO.Path]::GetFullPath($bomPath),
            ($bom | ConvertTo-Json -Depth 12), $encoding)
        $dirty = @(& git status --porcelain --untracked-files=normal).Count -gt 0
        if ($LASTEXITCODE -ne 0) { throw 'Cannot determine source tree status.' }
        $runUrl = if ($env:GITHUB_RUN_ID -and $env:GITHUB_REPOSITORY -and $env:GITHUB_SERVER_URL) {
            "$env:GITHUB_SERVER_URL/$env:GITHUB_REPOSITORY/actions/runs/$env:GITHUB_RUN_ID"
        } else { $null }
        $manifest = [ordered]@{
            SchemaVersion = 1
            SourceCommit = $commit
            SourceTreeDirty = $dirty
            WorkflowRun = $runUrl
            CreatedUtc = [DateTime]::UtcNow.ToString('o')
            SbomSha256 = Get-FileSha $bomPath
        }
        [System.IO.File]::WriteAllText(
            [System.IO.Path]::GetFullPath((Join-Path $OutputDirectory 'provenance.json')),
            ($manifest | ConvertTo-Json -Depth 6), $encoding)
    }
    Test-Evidence $OutputDirectory $packages
    Write-Host "Verified $($packages.Count) restored runtime package identities and hashes."
    if ($SelfTest) {
        $temporary = Join-Path ([System.IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $temporary | Out-Null
        try {
            Copy-Item -LiteralPath (Join-Path $OutputDirectory 'sbom.cdx.json') -Destination $temporary
            Copy-Item -LiteralPath (Join-Path $OutputDirectory 'provenance.json') -Destination $temporary
            Add-Content -LiteralPath (Join-Path $temporary 'sbom.cdx.json') -Value ' '
            $rejected = $false
            try { Test-Evidence $temporary $packages } catch {
                if ($_.Exception.Message -ne 'SBOM hash mismatch.') { throw }
                $rejected = $true
            }
            if (-not $rejected) { throw 'Tampered SBOM was accepted.' }
            Write-Host 'Tampered SBOM correctly rejected.'
        } finally { Remove-Item -LiteralPath $temporary -Recurse -Force }
    }
} finally { Pop-Location }
