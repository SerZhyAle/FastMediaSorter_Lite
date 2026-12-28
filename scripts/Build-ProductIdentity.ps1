<#
.SYNOPSIS
    Writes every rendition of the product's picture from its one master, and the identity manifest that lists them
    (PRODUCT-IDENTITY section 3.3).

.DESCRIPTION
    Composes the Windows signifier and edition badges with the vendored family artwork. The write is offline;
    -Check also compares the vendored family manifest with the shared contracts catalog.

    Every file in the $Renditions table below is a render target of the master: written here, never edited by hand
    (rule 2). One file may serve several surfaces (the program icon is also the installer icon and the site favicon), so
    the manifest lists it once per surface. The social card and the repository preview are composed by
    scripts/New-SocialCard.ps1 from the same picture, the product's name and the words of scripts/site-facts.json (rule 6);
    this script runs it only when that script's own stamp says the card is stale, and records the two files' hashes.

    Writes assets/identity/identity-manifest.json (section 5). A rerun on an unchanged master changes no byte
    (section 6 rung 3): every PNG is encoded by the same GDI+ call, the ICO is assembled byte by byte here.

    The contract's reference checker reads the manifest:
        pwsh -NoProfile -File <catalog>/product-identity/reference/Test-ProductIdentity.ps1 -RepoRoot .

.PARAMETER Check
    Write nothing. Render every rendition in memory and compare it byte for byte with the committed file, compare the
    manifest with a fresh one, and ask scripts/New-SocialCard.ps1 -Check about the card. Reports through
    scripts/lib/Verdict.ps1: exit 0 PASS (everything equals a fresh generation), 1 FAIL (a file or the manifest differs,
    or is missing), 2 COULD NOT VERIFY (the shared catalog is unavailable).

.PARAMETER CatalogRoot
    Shared contracts catalog for the master comparison. Defaults to SZA_CONTRACTS_ROOT or the local catalog.

.EXAMPLE
    pwsh -NoProfile -File .\scripts\Build-ProductIdentity.ps1
    pwsh -NoProfile -File .\scripts\Build-ProductIdentity.ps1 -Check
#>
[CmdletBinding()]
param([switch]$Check, [string]$CatalogRoot = $env:SZA_CONTRACTS_ROOT)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib/Verdict.ps1')
. (Join-Path $PSScriptRoot 'lib/ProductIdentityArt.ps1')
. (Join-Path $PSScriptRoot 'lib/FileDoCli.ps1')
Add-Type -AssemblyName System.Drawing

$CheckName = 'Build-ProductIdentity'
$Root = Split-Path $PSScriptRoot -Parent
$MasterRel = 'assets/identity/master/mark.svg'
$FamilyRel = 'assets/identity/family/fastmediasorter'
$ManifestRel = 'assets/identity/identity-manifest.json'
$Product = 'Fast Media Sorter & Sharing for Windows'
$Generator = 'pwsh -NoProfile -File scripts/Build-ProductIdentity.ps1'
$IconSizes = @(16, 20, 24, 32, 40, 48, 64, 96, 256)
$TargetSizes = @(16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256)

# One row per file. One file can serve several surfaces (PRODUCT-IDENTITY rule 2).
$Renditions = @(
    @{ Path = 'assets/icons/Fast_Media_Sorter.ico'; Kind = 'ico'; Sizes = $IconSizes; Surfaces = @('app.exe-ico', 'app.installer-ico', 'app.shell-entry', 'web.favicon-ico') }
    @{ Path = 'assets/identity/out/debug.ico'; Kind = 'ico'; Sizes = $IconSizes; Variant = 'debug'; Surfaces = @('app.exe-ico', 'app.titlebar') }
    @{ Path = 'assets/identity/out/share.ico'; Kind = 'ico'; Sizes = $IconSizes; Variant = 'share'; Surfaces = @('app.exe-ico', 'app.titlebar') }
    @{ Path = 'assets/identity/out/server.ico'; Kind = 'ico'; Sizes = $IconSizes; Variant = 'server'; Surfaces = @('app.installer-ico', 'app.shell-entry') }
    @{ Path = 'assets/identity/out/share-tray-light.ico'; Kind = 'ico'; Sizes = @(16, 20, 24, 32, 40, 48, 64); Variant = 'share'; Tone = 'mono-light'; Surfaces = @('app.tray') }
    @{ Path = 'assets/identity/out/share-tray-dark.ico'; Kind = 'ico'; Sizes = @(16, 20, 24, 32, 40, 48, 64); Variant = 'share'; Tone = 'mono-dark'; Surfaces = @('app.tray') }
    @{ Path = 'assets/icons/store-icon-256.png'; Kind = 'png'; Size = 256; Surfaces = @('hub.card', 'winget.icon') }
    @{ Path = 'assets/icons/apple-touch-180.png'; Kind = 'png'; Size = 180; Plate = $true; Surfaces = @('web.apple-touch') }
    # A size under 48 selects the small form, which is what a tab shows (PRODUCT-IDENTITY rules 25 and 37).
    @{ Path = 'assets/icons/favicon.svg'; Kind = 'svg'; Size = 40; Surfaces = @('web.favicon-svg') }
    @{ Path = 'assets/icons/server-icon-256.png'; Kind = 'png'; Size = 256; Variant = 'server'; Surfaces = @('winget.icon') }
    @{ Path = 'assets/icons/product-icon.svg'; Kind = 'svg'; Size = 104; Surfaces = @('site.identity', 'readme.head') }
    @{ Path = 'docs/help/product-icon.svg'; Kind = 'svg'; Size = 64; Surfaces = @('help.head') }
    @{ Path = 'docs/help/favicon.ico'; Kind = 'ico'; Sizes = $IconSizes; Surfaces = @('web.favicon-ico') }
    @{ Path = 'assets/store/logo-300x300.png'; Kind = 'png'; Size = 300; Plate = $true; Surfaces = @('store.ms.logo') }
    @{ Path = 'assets/store/logo-150x150.png'; Kind = 'png'; Size = 150; Plate = $true; Surfaces = @('store.ms.logo') }
    @{ Path = 'assets/store/logo-71x71.png'; Kind = 'png'; Size = 71; Plate = $true; Surfaces = @('store.ms.logo') }
    @{ Path = 'assets/social-card-1200x630.png'; Kind = 'composed'; Surfaces = @('web.og-image') }
    @{ Path = 'assets/social-preview-1280x640.png'; Kind = 'composed'; Surfaces = @('github.social-preview') }
)

foreach ($variant in 'viewer', 'share') {
    $prefix = if ($variant -eq 'share') { 'Share' } else { '' }
    $logos = [ordered]@{ Square44x44Logo = @(44, 'msix.square44'); Square71x71Logo = @(71, 'msix.square71')
        Square150x150Logo = @(150, 'msix.square150') }
    if ($variant -eq 'viewer') { $logos['StoreLogo'] = @(50, 'msix.storelogo') }
    foreach ($logo in $logos.GetEnumerator()) {
        foreach ($scale in 100, 125, 150, 200, 250, 300, 400) {
            $suffix = if ($scale -eq 100) { '' } else { ".scale-$scale" }
            $size = [int][Math]::Round($logo.Value[0] * $scale / 100, [MidpointRounding]::AwayFromZero)
            $Renditions += @{ Path = "assets/identity/out/msix/$prefix$($logo.Key)$suffix.png"; Kind = 'png'; Size = $size
                Variant = $variant; Plate = $true; Surfaces = @($logo.Value[1]) }
        }
    }
    foreach ($size in $TargetSizes) {
        foreach ($form in @(@('', 'light', $true), @('_altform-unplated', 'dark', $false), @('_altform-lightunplated', 'light', $false))) {
            $Renditions += @{ Path = "assets/identity/out/msix/${prefix}Square44x44Logo.targetsize-$size$($form[0]).png"; Kind = 'png'
                Size = $size; Variant = $variant; Tone = $form[1]; Plate = $form[2]; Surfaces = @('msix.square44') }
        }
    }
}

# The viewer Designer stores the release title-bar icon as base64.
$Embedded = @(
    @{ Path = 'src/Main_Form.resx'; Data = '$this.Icon'; Source = 'assets/icons/Fast_Media_Sorter.ico' }
)
$EmbeddedSurfaces = @(
    @{ Source = 'assets/icons/Fast_Media_Sorter.ico'; Surfaces = @('app.titlebar') }
)

# PRODUCT-IDENTITY rule 16: an image the documentation or the program shows that is neither the product's picture nor
# from the shared library carries its origin and licence here.
$OtherImages = @(
    @{ Path = 'assets/icons/doc-html-translate.png'; Surface = 'other.doc-html-translate-icon'
        Source = 'the program icon of doc-html-translate, a product of the same author, shown on the viewer button that hands a document to it'
        Licence = 'the author''s own work, used by the author' }
)

function Get-Sha256Hex([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() } finally { $sha.Dispose() }
}

$script:OnDiskHashCache = $null
function Initialize-OnDiskHashCache {
    if ($null -ne $script:OnDiskHashCache) { return }
    $script:OnDiskHashCache = @{}
    foreach ($dirRel in @('assets', 'docs/help')) {
        $dirFull = Get-FullPath $dirRel
        if (Test-FileDoPath -Path $dirFull -PathType Container) {
            $dirMap = Get-FileDoDirSha256Map -Path $dirFull
            foreach ($k in $dirMap.Keys) {
                if ([IO.Path]::IsPathRooted($k)) { $script:OnDiskHashCache[$k] = $dirMap[$k] }
            }
        }
    }
}
function Test-IdentityFileExists([string]$FullPath) {
    Initialize-OnDiskHashCache
    $norm = [IO.Path]::GetFullPath($FullPath)
    if ($script:OnDiskHashCache.ContainsKey($norm)) { return $true }
    return (Test-FileDoPath -Path $norm -PathType Leaf)
}
function Get-OnDiskSha256([string]$FullPath) {
    Initialize-OnDiskHashCache
    $norm = [IO.Path]::GetFullPath($FullPath)
    if ($script:OnDiskHashCache.ContainsKey($norm)) { return $script:OnDiskHashCache[$norm] }
    $hex = Get-FileDoSha256 -Path $norm
    $script:OnDiskHashCache[$norm] = $hex
    return $hex
}

function Get-FullPath([string]$Rel) { Join-Path $Root ($Rel -replace '/', [IO.Path]::DirectorySeparatorChar) }

function Get-DibBytes([Drawing.Bitmap]$Bitmap) {
    # One ICO frame: BITMAPINFOHEADER, 32-bit BGRA rows bottom-up, then the 1-bit AND mask (set where fully transparent).
    $size = $Bitmap.Width
    $rect = [Drawing.Rectangle]::new(0, 0, $Size, $Size)
    $data = $Bitmap.LockBits($rect, [Drawing.Imaging.ImageLockMode]::ReadOnly, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $stride = $data.Stride
        $raw = [byte[]]::new($stride * $Size)
        [Runtime.InteropServices.Marshal]::Copy($data.Scan0, $raw, 0, $raw.Length)
    } finally { $Bitmap.UnlockBits($data) }
    $maskStride = [int]([Math]::Ceiling($Size / 32.0) * 4)
    $pixelBytes = $Size * $Size * 4
    $maskBytes = $maskStride * $Size
    $out = [IO.MemoryStream]::new()
    $w = [IO.BinaryWriter]::new($out)
    try {
        $w.Write([int]40); $w.Write([int]$Size); $w.Write([int]($Size * 2)); $w.Write([int16]1); $w.Write([int16]32)
        $w.Write([int]0); $w.Write([int]($pixelBytes + $maskBytes)); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0)
        for ($y = $Size - 1; $y -ge 0; $y--) { $w.Write($raw, $y * $stride, $Size * 4) }
        for ($y = $Size - 1; $y -ge 0; $y--) {
            $row = [byte[]]::new($maskStride)
            for ($x = 0; $x -lt $Size; $x++) {
                if ($raw[$y * $stride + $x * 4 + 3] -eq 0) { $row[[int][Math]::Floor($x / 8)] = $row[[int][Math]::Floor($x / 8)] -bor [byte](0x80 -shr ($x % 8)) }
            }
            $w.Write($row)
        }
        $w.Flush()
        return , $out.ToArray()
    } finally { $w.Dispose(); $out.Dispose() }
}

function Get-IcoBytes([int[]]$Sizes, [string]$Variant, [string]$Tone, [bool]$Tray = $false) {
    $frames = @(foreach ($s in $Sizes) {
        $bitmap = New-IdentityBitmap $s $Variant $Tone $false $Tray
        try {
            if ($s -eq 256) { , (Convert-IdentityPng $bitmap) } else { , (Get-DibBytes $bitmap) }
        } finally { $bitmap.Dispose() }
    })
    $out = [IO.MemoryStream]::new()
    $w = [IO.BinaryWriter]::new($out)
    try {
        $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$Sizes.Count)
        $offset = 6 + 16 * $Sizes.Count
        for ($i = 0; $i -lt $Sizes.Count; $i++) {
            $s = $Sizes[$i]; $len = $frames[$i].Length
            $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s }))); $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
            $w.Write([byte]0); $w.Write([byte]0); $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$len); $w.Write([int]$offset)
            $offset += $len
        }
        foreach ($f in $frames) { $w.Write($f) }
        $w.Flush()
        return , $out.ToArray()
    } finally { $w.Dispose(); $out.Dispose() }
}

function Get-PictureSize([string]$Full) {
    $img = [Drawing.Image]::FromFile($Full)
    try { return @($img.Width, $img.Height) } finally { $img.Dispose() }
}

# The value of a bytearray.base64 <data> element of a .resx, the way the Designer writes it: each 80-character line
# indented by eight spaces, the closing tag at the start of its line, the file's own line ending.
function Get-ResxDataMatch([string]$Text, [string]$Name) {
    $pattern = '(?s)(<data name="' + [regex]::Escape($Name) + '"[^>]*mimetype="application/x-microsoft\.net\.object\.bytearray\.base64"[^>]*>\s*<value>)(.*?)(</value>)'
    return [regex]::Match($Text, $pattern)
}
function Format-ResxBase64([byte[]]$Bytes, [string]$NewLine) {
    $b64 = [Convert]::ToBase64String($Bytes)
    $sb = [Text.StringBuilder]::new()
    for ($i = 0; $i -lt $b64.Length; $i += 80) {
        [void]$sb.Append($NewLine).Append('        ').Append($b64.Substring($i, [Math]::Min(80, $b64.Length - $i)))
    }
    [void]$sb.Append($NewLine)
    return $sb.ToString()
}

function Invoke-SocialCardCheck {
    $null = & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'New-SocialCard.ps1') -Check 2>&1
    return $LASTEXITCODE
}

function Sync-IdentityFile([string]$Path, [byte[]]$Bytes) {
    $full = Get-FullPath $Path
    $wantHex = Get-Sha256Hex $Bytes
    $same = (Test-IdentityFileExists $full) -and (Get-OnDiskSha256 $full) -eq $wantHex
    if ($same) { return }
    if ($Check) { $findings.Add("$Path differs from a fresh generation"); return }
    New-FileDoDirectory -Path (Split-Path -Parent $full) | Out-Null
    # native: binary byte array write (.ico/.png/.svg/manifest)
    [IO.File]::WriteAllBytes($full, $Bytes)
    if ($null -ne $script:OnDiskHashCache) { $script:OnDiskHashCache[[IO.Path]::GetFullPath($full)] = $wantHex }
}

function Sync-WingetIcon([string]$Path, [string]$IconPath, [string]$Hash) {
    $text = Read-FileDoText -Path (Get-FullPath $Path) -Encoding 'utf-8'
    $newline = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
    $anchor = [regex]::new('(?m)^ManifestType: defaultLocale\r?$')
    if ($anchor.Matches($text).Count -ne 1) { throw "Missing defaultLocale anchor in $Path." }
    $block = @(
        'Icons:'
        "- IconUrl: https://serzhyale.github.io/FastMediaSorter_Lite/$IconPath"
        '  IconFileType: png'
        '  IconResolution: 256x256'
        "  IconSha256: $($Hash.ToUpperInvariant())"
    ) -join $newline
    $icons = [regex]::new('(?m)^Icons:\r?\n(?:- IconUrl:[^\r\n]*\r?\n(?: +[^\r\n]+\r?\n)*)+')
    if ($icons.IsMatch($text)) { $text = $icons.Replace($text, $block + $newline, 1) }
    else { $text = $anchor.Replace($text, { param($match) $block + $newline + $match.Value }, 1) }
    Sync-IdentityFile $Path ([Text.Encoding]::UTF8.GetBytes($text))
}

$findings = [Collections.Generic.List[string]]::new()
$inspected = 4
$rows = [Collections.Generic.List[object]]::new()
$renditionOut = @{}
$Shapes = @{}
if ($Check) { Write-Subject $CheckName "Windows identity assets against the vendored family master and shared catalog" }
$familyFile = Get-FullPath "$FamilyRel/family-mark.json"
$FamilySha = Get-OnDiskSha256 $familyFile
$family = (Read-FileDoText -Path $familyFile -Encoding 'utf-8') | ConvertFrom-Json -AsHashtable
if ($family.schemaVersion -ne 1 -or $family.family -cne 'fastmediasorter') { throw 'Unexpected family manifest schema or key.' }
if (-not $CatalogRoot) { $CatalogRoot = $env:FMS_CONTRACTS_ROOT }
if (-not $CatalogRoot) { $CatalogRoot = [Environment]::GetEnvironmentVariable('FMS_CONTRACTS_ROOT', 'User') }
$catalogFile = if ($CatalogRoot) { Join-Path $CatalogRoot 'product-identity/family/fastmediasorter/family-mark.json' }
$catalogAvailable = $catalogFile -and (Test-FileDoPath -Path $catalogFile -PathType Leaf)
if ($Check -and $catalogAvailable -and (Get-FileDoSha256 -Path $catalogFile) -ne $FamilySha) {
    $findings.Add('The vendored family manifest SHA-256 differs from the shared catalog.')
}

$masterSmall = 'assets/identity/master/mark-small.svg'
$masterMono = "$FamilyRel/masters/mark-mono.svg"
$masterDark = 'assets/identity/master/mark-dark.svg'

try {
    foreach ($entry in $family.files.GetEnumerator()) {
        $path = Get-FullPath "$FamilyRel/$($entry.Key)"
        if (-not (Test-IdentityFileExists $path) -or (Get-OnDiskSha256 $path) -ne $entry.Value) {
            throw "The vendored family file '$($entry.Key)' does not match family-mark.json."
        }
        if ($entry.Key -match '^(masters/|signifiers/win\.svg$|badges/)') { $Shapes[$entry.Key] = Import-IdentityShape $path }
    }
    $Tokens = ((Read-FileDoText -Path (Get-FullPath "$FamilyRel/tokens.json") -Encoding 'utf-8') | ConvertFrom-Json -AsHashtable).tokens
    $DarkColors = @{}
    foreach ($token in 'family.blue.lit', 'family.blue.base', 'family.blue.shade') {
        $DarkColors[$Tokens[$token].light] = $Tokens[$token].dark
    }
    $masterBytes = Get-IdentitySvg 256 'viewer'
    $masterSha = Get-Sha256Hex $masterBytes
    Sync-IdentityFile $MasterRel $masterBytes
    Sync-IdentityFile $masterSmall (Get-IdentitySvg 40 'viewer')
    Sync-IdentityFile $masterDark (Get-IdentitySvg 256 'viewer' -Tone dark)

    foreach ($r in $Renditions) {
        $full = Get-FullPath $r.Path
        $format = [IO.Path]::GetExtension($r.Path).TrimStart('.').ToLowerInvariant()
        $variant = if ($r.Variant) { $r.Variant } else { 'viewer' }
        $tone = if ($r.Tone) { $r.Tone } else { 'light' }
        switch ($r.Kind) {
            'svg' { $bytes = Get-IdentitySvg $r.Size $variant -Adaptive; $w = $r.Size; $h = $r.Size }
            'png' {
                $image = New-IdentityBitmap $r.Size $variant $tone ([bool]$r.Plate)
                try { $bytes = Convert-IdentityPng $image } finally { $image.Dispose() }
                $w = $r.Size; $h = $r.Size
            }
            'ico' { $bytes = Get-IcoBytes $r.Sizes $variant $tone ($r.Surfaces -contains 'app.tray'); $w = $r.Sizes[-1]; $h = $w }
            'composed' {
                if ($r.Path -eq 'assets/social-card-1200x630.png' -and (Invoke-SocialCardCheck) -ne 0) {
                    if ($Check) { $findings.Add('The social cards differ from their current inputs.') }
                    else {
                        & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'New-SocialCard.ps1')
                        if ($LASTEXITCODE -ne 0) { throw "New-SocialCard.ps1 exited $LASTEXITCODE" }
                    }
                }
                if (-not (Test-IdentityFileExists $full)) { $findings.Add("$($r.Path) does not exist - run scripts\New-SocialCard.ps1"); continue }
                # native: binary PNG byte read
                $bytes = [IO.File]::ReadAllBytes($full); $size = Get-PictureSize $full; $w = $size[0]; $h = $size[1]
            }
        }
        if ($r.Kind -ne 'composed') { Sync-IdentityFile $r.Path $bytes }
        $inspected++
        $sha = if ($r.Kind -eq 'composed') { Get-OnDiskSha256 $full } else { Get-Sha256Hex $bytes }
        $renditionOut[$r.Path] = @{ Bytes = $bytes; Format = $format; Width = [int]$w; Height = [int]$h; Sha = $sha }
        foreach ($surface in $r.Surfaces) {
            $rows.Add([ordered]@{ surface = $surface; path = $r.Path; format = $format; width = [int]$w; height = [int]$h; sha256 = $sha })
        }
    }

    # --- copies inside build inputs (app.titlebar, app.tray) -------------------------------------------------------------
    foreach ($e in $Embedded) {
        $want = $renditionOut[$e.Source]
        if (-not $want) { throw "embedded copy in $($e.Path) names $($e.Source), which is no rendition of this generator" }
        $full = Get-FullPath $e.Path
        if (-not (Test-FileDoPath -Path $full -PathType Leaf)) { $findings.Add("$($e.Path) does not exist"); continue }
        $resxObj = Read-FileDoText -Path $full -Encoding 'utf-8' -MaxBytes '8MB' -AsObject
        $hasBom = [bool]$resxObj.bom
        $text = [string]$resxObj.text
        $m = Get-ResxDataMatch $text $e.Data
        if (-not $m.Success) { $findings.Add("$($e.Path) has no bytearray.base64 resource '$($e.Data)'"); continue }
        $current = $null
        try { $current = [Convert]::FromBase64String(($m.Groups[2].Value -replace '\s', '')) } catch { $current = $null }
        $same = ($null -ne $current) -and ((Get-Sha256Hex $current) -eq $want.Sha)
        if ($Check) {
            $inspected++
            if (-not $same) { $findings.Add("$($e.Path) resource '$($e.Data)' is not a copy of $($e.Source) (edited in the Designer, or the master changed - rerun the generator)") }
        } elseif (-not $same) {
            $newLine = "`n"; if ($text.Contains("`r`n")) { $newLine = "`r`n" }
            $value = $m.Groups[2]
            $newText = $text.Substring(0, $value.Index) + (Format-ResxBase64 $want.Bytes $newLine) + $text.Substring($value.Index + $value.Length)
            [void](Write-FileDoText -Path $full -Text $newText -Replace -Encoding 'utf-8' -Bom:$hasBom)
            Write-Host "Wrote $($e.Data) of $($e.Path) from $($e.Source)."
        }
    }
    foreach ($s in $EmbeddedSurfaces) {
        $src = $renditionOut[$s.Source]
        if (-not $src) { throw "embedded surfaces name $($s.Source), which is no rendition of this generator" }
        foreach ($surface in $s.Surfaces) {
            $rows.Add([ordered]@{ surface = $surface; path = $s.Source; format = $src.Format; width = $src.Width; height = $src.Height; sha256 = $src.Sha })
        }
    }

    $winget = [ordered]@{
        'publishing/winget/SerZhyAle.FastMediaSorter.locale.en-US.yaml' = 'assets/icons/store-icon-256.png'
        'publishing/winget/server/SerZhyAle.FastMediaSorter.Server.locale.en-US.yaml' = 'assets/icons/server-icon-256.png'
    }
    foreach ($entry in $winget.GetEnumerator()) {
        Sync-WingetIcon $entry.Key $entry.Value $renditionOut[$entry.Value].Sha
        $inspected++
    }

    foreach ($o in $OtherImages) {
        $full = Get-FullPath $o.Path
        if (-not (Test-IdentityFileExists $full)) { $findings.Add("$($o.Path) (rule 16 record) does not exist"); continue }
        $size = Get-PictureSize $full
        if ($Check) { $inspected++ }
        $rows.Add([ordered]@{ surface = $o.Surface; path = $o.Path; format = [IO.Path]::GetExtension($o.Path).TrimStart('.').ToLowerInvariant()
                width = [int]$size[0]; height = [int]$size[1]; sha256 = (Get-OnDiskSha256 $full); source = $o.Source; licence = $o.Licence })
    }
} finally {
    foreach ($shapeSet in $Shapes.Values) {
        foreach ($shape in $shapeSet) { $shape.Geometry.Dispose() }
    }
}

if ($findings.Count -and -not $Check) { throw ($findings -join "`n") }

$manifest = [ordered]@{
    schemaVersion = 1
    product = $Product
    family = 'fastmediasorter'
    'family.sha256' = $FamilySha
    master = [ordered]@{ svg = $MasterRel; small = $masterSmall; mono = $masterMono
        background = $Tokens['family.background'].light; sha256 = $masterSha }
    generator = $Generator
    renditions = @($rows)
}
$json = (($manifest | ConvertTo-Json -Depth 6) -replace "`r`n", "`n") + "`n"
$jsonBytes = [Text.UTF8Encoding]::new($false).GetBytes($json)
Sync-IdentityFile $ManifestRel $jsonBytes

if ($Check) {
    foreach ($f in $findings) { Write-Host "  - $f" }
    if ($findings.Count -gt 0) { Exit-Verdict $CheckName 1 "$($findings.Count) finding(s), $inspected file(s) inspected" }
    if (-not $catalogAvailable) { Exit-Verdict $CheckName 2 'local renditions agree; shared catalog family hash unavailable' }
    Exit-Verdict $CheckName 0 "$inspected file(s) equal a fresh generation; catalog family SHA-256 matches"
}

Write-Host "Wrote $($Renditions.Count) renditions and $ManifestRel ($($rows.Count) rows) from $MasterRel (sha256 $masterSha)."
