# The carried FileDO links third-party Go modules, so a package that holds filedo\filedo.exe carries the
# licence and the notices of that same FileDO release, and its own THIRD-PARTY-NOTICES.txt includes them
# (FMSWIN-0966, canon RELEASE_AND_DISTRIBUTION section 5).

# Appends the notices staged under <PackageRoot>\filedo to <PackageRoot>\THIRD-PARTY-NOTICES.txt. A folder
# without that file is not a package (a bare payload target) and is left alone; a second run replaces the section.
if (-not (Get-Command -Name 'Test-FileDoPath' -CommandType Function -ErrorAction SilentlyContinue)) {
    . (Join-Path $PSScriptRoot 'FileDoCli.ps1')
}

function Add-FileDoNotices {
    param([Parameter(Mandatory)][string]$PackageRoot)
    $product = Join-Path $PackageRoot 'THIRD-PARTY-NOTICES.txt'
    if (-not (Test-FileDoPath -Path $product -PathType Leaf)) { return }
    $carried = Join-Path $PackageRoot 'filedo\THIRD-PARTY-NOTICES.txt'
    if (-not (Test-FileDoPath -Path $carried -PathType Leaf)) { throw "The carried FileDO has no notices: $carried" }

    $product = Resolve-FileDoPath -Path $product
    $header = 'Third-party modules linked into the carried FileDO (filedo\filedo.exe)'
    $text = Read-FileDoText -Path $product -MaxBytes '8MB'
    $rule = '=' * 80
    $old = $text.IndexOf("`n$rule`n$header", [StringComparison]::Ordinal)
    if ($old -ge 0) { $text = $text.Substring(0, $old) }
    $section = "`n$rule`n$header`n$rule`n`n" + (Read-FileDoText -Path (Resolve-FileDoPath -Path $carried) -MaxBytes '8MB')
    [void](Write-FileDoText -Path $product -Text ($text + $section) -Replace)
}
