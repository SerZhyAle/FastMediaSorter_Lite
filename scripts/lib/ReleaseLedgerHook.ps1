# Release ledger hook helpers for build and release scripts (RELEASE-LEDGER 0.5, paths.releasesDir = dev/releases).
# Dot-source from build.ps1, scripts/Build-*.ps1, publishing/msix/build-msix.ps1, exchange-server/build.ps1,
# scripts/Release.ps1 and scripts/Set-ReleaseManifest.ps1:
#     . (Join-Path $repoRoot 'scripts\lib\ReleaseLedgerHook.ps1')
#
# Non-fatal by contract (RELEASE_AND_DISTRIBUTION section 10): a ledger failure or missing harness is
# reported as a warning and never fails or aborts the caller's build or release step.

if (-not (Get-Command Test-FileDoPath -ErrorAction SilentlyContinue)) {
    $fileDoHelper = Join-Path $PSScriptRoot 'FileDoCli.ps1'
    if (Test-Path -LiteralPath $fileDoHelper -PathType Leaf) { . $fileDoHelper } # native: bootstrap guard before loading FileDoCli.ps1
}

function Invoke-ReleaseLedgerCall {
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [Parameter(Mandatory)][string[]]$Arguments,
        [Parameter(Mandatory)][string]$ActionLabel
    )
    $harness = Join-Path $RepoRoot 'scripts\harness.ps1'
    if (-not (Test-FileDoPath -Path $harness -PathType Leaf)) {
        Write-Warning "release-ledger: $ActionLabel skipped (scripts/harness.ps1 not found)."
        return
    }
    $pwsh = (Get-Process -Id $PID).Path # native: in-memory self-process path for current PID
    if (-not $pwsh -or -not (Test-FileDoPath -Path $pwsh -PathType Leaf)) { $pwsh = 'pwsh' }
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = @(& $pwsh -NoProfile -File $harness @Arguments 2>&1 | ForEach-Object { "$_" })
        $code = $LASTEXITCODE
        $global:LASTEXITCODE = 0
        if ($code -ne 0) {
            $detail = ($output | Where-Object { $_ } | Select-Object -First 3) -join ' | '
            Write-Warning "release-ledger: $ActionLabel exited $code$(if ($detail) { ": $detail" })"
        } else {
            foreach ($line in $output) {
                if ($line) { Write-Host $line -ForegroundColor DarkGray }
            }
        }
    } catch {
        $global:LASTEXITCODE = 0
        Write-Warning "release-ledger: $ActionLabel failed: $($_.Exception.Message)"
    } finally {
        $ErrorActionPreference = $prevEap
    }
}

function Invoke-ReleaseLedgerBuild {
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [Parameter(Mandatory)][string]$Package,
        [Parameter(Mandatory)][ValidateSet('release', 'test', 'debug')][string]$Kind,
        [Parameter(Mandatory)][string]$Version,
        [string]$Flavor = '',
        [string]$Artifact = '',
        [string]$Note = ''
    )
    $a = [System.Collections.Generic.List[string]]::new()
    $a.Add('releases/release-ledger')
    $a.Add('build')
    $a.Add('-Package'); $a.Add($Package)
    $a.Add('-Kind'); $a.Add($Kind)
    $a.Add('-Version'); $a.Add($Version)
    if ($Flavor)   { $a.Add('-Flavor'); $a.Add($Flavor) }
    if ($Artifact) { $a.Add('-Artifact'); $a.Add($Artifact) }
    if ($Note)     { $a.Add('-Note'); $a.Add($Note) }
    Invoke-ReleaseLedgerCall -RepoRoot $RepoRoot -Arguments $a.ToArray() -ActionLabel "build $Package/$Flavor $Kind $Version"
}

function Invoke-ReleaseLedgerPublish {
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [Parameter(Mandatory)][string]$Key,
        [Parameter(Mandatory)][string]$Version,
        [Parameter(Mandatory)][ValidateSet('pending', 'submitted', 'live', 'blocked', 'rejected', 'withdrawn', 'n/a')][string]$State,
        [string]$Ref = '',
        [string]$Url = '',
        [string]$Note = '',
        [string]$Source = ''
    )
    $a = [System.Collections.Generic.List[string]]::new()
    $a.Add('releases/release-ledger')
    $a.Add('publish')
    $a.Add('-Key'); $a.Add($Key)
    $a.Add('-Version'); $a.Add($Version)
    $a.Add('-State'); $a.Add($State)
    if ($Ref)    { $a.Add('-Ref'); $a.Add($Ref) }
    if ($Url)    { $a.Add('-Url'); $a.Add($Url) }
    if ($Note)   { $a.Add('-Note'); $a.Add($Note) }
    if ($Source) { $a.Add('-Source'); $a.Add($Source) }
    Invoke-ReleaseLedgerCall -RepoRoot $RepoRoot -Arguments $a.ToArray() -ActionLabel "publish $Key $Version $State"
}
