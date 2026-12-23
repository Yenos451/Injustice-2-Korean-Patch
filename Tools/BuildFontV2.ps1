# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.

param(
    [string]$FontFamily = "Noto Sans KR",
    [string]$FontWeight = "SemiBold",
    [int]$TexWidth = 4096,
    [int]$TexHeight = 2048,
    [int]$NominalSize = 72,
    [int]$PadPixels = 3,
    [string]$SwfFontName = "Injustice2Kor"
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$WorkDir = Join-Path $Root 'Workspace'
$FontDir = Join-Path $WorkDir 'Font'
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
New-Item -ItemType Directory -Force -Path $FontDir | Out-Null

Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName WindowsBase
Add-Type -Path (Join-Path $PSScriptRoot 'Injustice2Core.cs')
Add-Type -Path (Join-Path $PSScriptRoot 'FontAtlasBuilder.cs') -ReferencedAssemblies @('PresentationCore', 'WindowsBase', 'System.Xaml')

Write-Host "[Font v2] Collecting character set (KS X 1001 + ASCII + symbols + all Korean localization files)..." -ForegroundColor Cyan
$extraChars = New-Object 'System.Collections.Generic.HashSet[char]'

$batchDir = Join-Path $WorkDir 'Translation\Batches'
if (Test-Path $batchDir) {
    Get-ChildItem -File $batchDir -Filter '*.json' | ForEach-Object {
        $txt = [IO.File]::ReadAllText($_.FullName, $Utf8NoBom)
        foreach ($ch in $txt.ToCharArray()) {
            if ([int]$ch -ge 0x20 -and [int]$ch -ne 0xFFFD) { [void]$extraChars.Add($ch) }
        }
    }
}

$charset = [Injustice2KorTools.FontAtlasBuilder]::BuildStandardKoreanCharset($extraChars)
Write-Host ("  Target charset: {0} unique sorted glyphs" -f $charset.Length) -ForegroundColor Green

Write-Host ("[Font v2] Rasterizing '{0}' ({1}) -> {2}x{3} PF_BC4 GPU atlas (NomSz={4}, Pad={5})..." -f $FontFamily, $FontWeight, $TexWidth, $TexHeight, $NominalSize, $PadPixels) -ForegroundColor Cyan
$sw = [Diagnostics.Stopwatch]::StartNew()
$res = [Injustice2KorTools.FontAtlasBuilder]::Build(
    $FontFamily,
    $FontWeight,
    $SwfFontName,
    "ui_c_inGameFonts_kor",
    "ui_c_inGameFonts_kor_F0.tga",
    $TexWidth,
    $TexHeight,
    $NominalSize,
    $PadPixels,
    $charset
)
$sw.Stop()

Write-Host ("  Built in {0:F2}s: GFX={1:N0} bytes, BC4={2:N0} bytes, UsedHeight={3}/{4} px ({5:F1}%)" -f `
    $sw.Elapsed.TotalSeconds, $res.GfxBlob.Length, $res.Bc4Pixels.Length, $res.UsedHeight, $res.TexHeight, ($res.UsedHeight * 100.0 / $res.TexHeight)) -ForegroundColor Green

[IO.File]::WriteAllBytes((Join-Path $FontDir 'ui_c_inGameFonts_kor_v2.gfx'), $res.GfxBlob)
[IO.File]::WriteAllBytes((Join-Path $FontDir 'ui_c_inGameFonts_kor_v2.bc4'), $res.Bc4Pixels)

$meta = [ordered]@{
    Version = 2
    FontFamily = $FontFamily
    FontWeight = $FontWeight
    SwfFontName = $SwfFontName
    TexFileName = "ui_c_inGameFonts_kor_F0.tga"
    TexWidth = $res.TexWidth
    TexHeight = $res.TexHeight
    NominalSize = $NominalSize
    PadPixels = $PadPixels
    GlyphCount = $res.GlyphCount
    UsedHeight = $res.UsedHeight
    GfxBytes = $res.GfxBlob.Length
    Bc4Bytes = $res.Bc4Pixels.Length
}
[IO.File]::WriteAllText((Join-Path $FontDir 'ui_c_inGameFonts_kor_v2_meta.json'), ($meta | ConvertTo-Json -Depth 3), $Utf8NoBom)

$rtGlyphs = [Injustice2KorTools.Injustice2Core]::ExtractGfxGlyphs($res.GfxBlob)
if ($rtGlyphs.Count -ne $res.GlyphCount) {
    throw "v2 GFX glyph extraction mismatch: expected $($res.GlyphCount), got $($rtGlyphs.Count)"
}
Write-Host ("  Verified v2 stripped DefineFont3 glyph table: {0} glyphs" -f $rtGlyphs.Count) -ForegroundColor Green
