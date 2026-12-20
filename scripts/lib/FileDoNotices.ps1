# The carried FileDO links third-party Go modules, so a package that holds filedo\filedo.exe carries the
# licence and the notices of that same FileDO release, and its own THIRD-PARTY-NOTICES.txt includes them
# (FMSWIN-0966, canon RELEASE_AND_DISTRIBUTION section 5).

# Appends the notices staged under <PackageRoot>\filedo to <PackageRoot>\THIRD-PARTY-NOTICES.txt. A folder
# without that file is not a package (a bare payload target) and is left alone; a second run replaces the section.
function Add-FileDoNotices {
    param([Parameter(Mandatory)][string]$PackageRoot)
    $product = Join-Path $PackageRoot 'THIRD-PARTY-NOTICES.txt'
    if (-not (Test-Path -LiteralPath $product -PathType Leaf)) { return }
    $carried = Join-Path $PackageRoot 'filedo\THIRD-PARTY-NOTICES.txt'
    if (-not (Test-Path -LiteralPath $carried -PathType Leaf)) { throw "The carried FileDO has no notices: $carried" }

    $product = (Resolve-Path -LiteralPath $product).Path
    $header = 'Third-party modules linked into the carried FileDO (filedo\filedo.exe)'
    $text = [IO.File]::ReadAllText($product)
    $rule = '=' * 80
    $old = $text.IndexOf("`n$rule`n$header", [StringComparison]::Ordinal)
    if ($old -ge 0) { $text = $text.Substring(0, $old) }
    $section = "`n$rule`n$header`n$rule`n`n" + [IO.File]::ReadAllText((Resolve-Path -LiteralPath $carried).Path)
    [IO.File]::WriteAllText($product, $text + $section, [Text.UTF8Encoding]::new($false))
}
