$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $repo 'scripts\lib\Verdict.ps1')
. (Join-Path $repo 'scripts\lib\InstallerPayloadSelection.ps1')
trap { Exit-Verdict 'InstallerStageFilter' 1 $_.Exception.Message }

$cases = @(
    @{ Path = 'exchange\fms-exchange-server.exe'; Full = $false; Reduced = $false }
    @{ Path = 'tessdata\eng.traineddata'; Full = $false; Reduced = $false }
    @{ Path = 'tessdata-best\eng.traineddata'; Full = $false; Reduced = $false }
    @{ Path = 'x86\libwebpdecoder.dll'; Full = $true; Reduced = $true }
    @{ Path = 'x86\tesseract50.dll'; Full = $true; Reduced = $false }
    @{ Path = 'libvlc\win-x86\libvlc.dll'; Full = $true; Reduced = $false }
    @{ Path = 'runtimes\win-x86\native\lib.dll'; Full = $true; Reduced = $false }
    @{ Path = 'libvlc\win-x64\libvlc.dll'; Full = $true; Reduced = $true }
    @{ Path = 'libvlc\win-x64\plugins\video_filter\libdeinterlace_plugin.dll'; Full = $true; Reduced = $true }
    @{ Path = 'libvlc\win-x64\plugins\codec\libx26410b_plugin.dll'; Full = $false; Reduced = $false }
    @{ Path = 'libvlc\win-x64\plugins\lua\liblua_plugin.dll'; Full = $false; Reduced = $false }
    @{ Path = 'libvlc\win-x64\lua\playlist\youtube.luac'; Full = $false; Reduced = $false }
    @{ Path = 'libvlc\win-x86\plugins\video_filter\libhqdn3d_plugin.dll'; Full = $false; Reduced = $false }
    @{ Path = 'LibVLCSharp.dll'; Full = $false; Reduced = $false }
    @{ Path = 'lib\net10\LibVLCSharp.dll'; Full = $true; Reduced = $true }
    @{ Path = 'lib\net48\LibVLCSharp.dll'; Full = $true; Reduced = $true }
    @{ Path = 'pdfium.dll'; Full = $true; Reduced = $true }
    @{ Path = 'D3DCompiler_47_cor3.dll'; Full = $false; Reduced = $false }
    @{ Path = 'PenImc_cor3.dll'; Full = $false; Reduced = $false }
    @{ Path = 'PresentationNative_cor3.dll'; Full = $false; Reduced = $false }
    @{ Path = 'vcruntime140_cor3.dll'; Full = $false; Reduced = $false }
    @{ Path = 'wpfgfx_cor3.dll'; Full = $false; Reduced = $false }
)
foreach ($case in $cases) {
    foreach ($mode in @('Full', 'Reduced')) {
        $actual = Test-InstallerStageFile -RelativePath $case.Path -SkipOcr:($mode -eq 'Reduced')
        if ($actual -ne $case[$mode]) { throw "Unexpected $mode staging decision for $($case.Path): $actual" }
    }
}
Exit-Verdict 'InstallerStageFilter' 0 'model and exchange isolation; x86 WebP preservation; reduced runtime selection'
