[CmdletBinding()]
param([switch] $SelfTest)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Assert-PinnedReference([string] $Reference) {
    if ($Reference.StartsWith('./')) { return }
    if ($Reference -match '^docker://[^@\s]+@sha256:[0-9a-fA-F]{64}$') { return }
    if ($Reference -match '^[^@\s]+@[0-9a-fA-F]{40}$') { return }
    throw "Action reference must use a full commit SHA or image digest: $Reference"
}

$root = Split-Path -Parent $PSScriptRoot
$workflows = @(Get-ChildItem -LiteralPath (Join-Path $root '.github\workflows') -File |
    Where-Object { $_.Extension -in @('.yml', '.yaml') })
if ($workflows.Count -eq 0) { throw 'No workflow files found.' }
foreach ($workflow in $workflows) {
    $lineNumber = 0
    foreach ($line in (Get-Content -LiteralPath $workflow.FullName)) {
        $lineNumber++
        if ($line -match '^\s*(?:-\s*)?uses\s*:') {
            if ($line -notmatch '^\s*(?:-\s*)?uses\s*:\s*(?<reference>[^#]+)') {
                throw "Unsupported action reference at $($workflow.Name):$lineNumber."
            }
            $reference = $Matches.reference.Trim().Trim("'").Trim('"')
            try { Assert-PinnedReference $reference } catch {
                throw "$($workflow.Name):$lineNumber $($_.Exception.Message)"
            }
        }
    }
}
if ($SelfTest) {
    Assert-PinnedReference 'actions/checkout@08c6903cd8c0fde910a37f88322edcfb5dd907a8'
    Assert-PinnedReference './.github/actions/local'
    $rejected = $false
    try { Assert-PinnedReference 'actions/checkout@v5' } catch { $rejected = $true }
    if (-not $rejected) { throw 'Mutable action reference was accepted.' }
}
Write-Host "Verified action references in $($workflows.Count) workflow files."
