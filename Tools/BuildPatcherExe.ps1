# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.

param(
    [string]$Version = "1.0.0",
    [switch]$SkipSelfTest
)

$ErrorActionPreference = 'Stop'
$Root       = Split-Path -Parent $PSScriptRoot
$PatcherDir = Join-Path $Root 'Patcher'
$WorkDir    = Join-Path $Root 'Workspace'
$VanDir     = Join-Path $Root 'Data\Vanilla_Files'
$BuildDir   = Join-Path $Root 'Build'
$OutExe     = Join-Path $BuildDir 'Injustice2KorPatcher.exe'
$TempDir    = Join-Path $BuildDir '_patcher_tmp'
$StageDir   = Join-Path $TempDir 'DynamicPayload'
$ZipPath    = Join-Path $TempDir 'PatchPayload.zip'
$MetaPath   = Join-Path $TempDir 'PatchMeta.txt'
$IcoPath    = Join-Path $TempDir 'Injustice2KorPatcher.ico'
$Utf8NoBom  = New-Object System.Text.UTF8Encoding($false)

$BatchDir   = Join-Path $WorkDir 'Translation\Batches'
$FontDir    = Join-Path $WorkDir 'Font'
$ProxyDll   = Join-Path $WorkDir 'Proxy\dinput8.dll'

$v2Gfx  = Join-Path $FontDir 'ui_c_inGameFonts_kor_v2.gfx'
$v2Bc4  = Join-Path $FontDir 'ui_c_inGameFonts_kor_v2.bc4'
$v2Meta = Join-Path $FontDir 'ui_c_inGameFonts_kor_v2_meta.json'

if (-not (Test-Path $v2Gfx) -or -not (Test-Path $v2Bc4) -or -not (Test-Path $v2Meta)) {
    throw "Font v2 artifacts missing in $FontDir. Run Tools\BuildFontV2.ps1 first."
}
if (-not (Test-Path $ProxyDll)) {
    throw "Proxy DLL missing at $ProxyDll. Run Tools\BuildProxyDll.ps1 first."
}

if (Test-Path $TempDir) { Remove-Item $TempDir -Recurse -Force }
[void](New-Item -ItemType Directory -Path (Join-Path $StageDir 'translation') -Force)
[void](New-Item -ItemType Directory -Path (Join-Path $StageDir 'font') -Force)
[void](New-Item -ItemType Directory -Path (Join-Path $StageDir 'proxy') -Force)

function Write-CleanJson($dict, $outPath) {
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine("{")
    $secKeys = @($dict.Keys | Sort-Object)
    for ($si = 0; $si -lt $secKeys.Count; $si++) {
        $sec = $secKeys[$si]
        $escSec = ($sec -replace '\\','\\' -replace '"','\"')
        [void]$sb.AppendLine("  `"$escSec`": {")
        $sub = $dict[$sec]
        $kKeys = @($sub.Keys | Sort-Object)
        for ($ki = 0; $ki -lt $kKeys.Count; $ki++) {
            $k = $kKeys[$ki]
            $v = [string]$sub[$k]
            $escK = ($k -replace '\\','\\' -replace '"','\"')
            $escV = ($v -replace '\\','\\' -replace '"','\"' -replace "`r",'\r' -replace "`n",'\n' -replace "`t",'\t')
            $comma = if ($ki -lt $kKeys.Count - 1) { "," } else { "" }
            [void]$sb.AppendLine("    `"$escK`": `"$escV`"$comma")
        }
        $sComma = if ($si -lt $secKeys.Count - 1) { "," } else { "" }
        [void]$sb.AppendLine("  }$sComma")
    }
    [void]$sb.AppendLine("}")
    [System.IO.File]::WriteAllText($outPath, $sb.ToString(), $Utf8NoBom)
}

try {
    Write-Host "[1/4] Staging ZERO-ORIGINAL-BYTES dynamic payload (JSON overrides + OFL Font v2 + MPL-2.0 proxy)..." -ForegroundColor Cyan

    $locFiles = @('DCF2Billboards', 'DCF2Game', 'Descriptions', 'QLOCStrings', 'UnrealEd')
    $totalEntries = 0
    foreach ($lf in $locFiles) {
        $merged = New-Object 'System.Collections.Hashtable'([System.StringComparer]::OrdinalIgnoreCase)
        foreach ($srcJson in @(
            (Join-Path $BatchDir "01_$lf.json"),
            (Join-Path $BatchDir "99_User_Overrides_$lf.json")
        )) {
            if (Test-Path $srcJson) {
                $j = Get-Content $srcJson -Raw -Encoding UTF8 | ConvertFrom-Json
                foreach ($sp in $j.PSObject.Properties) {
                    if (-not $merged.ContainsKey($sp.Name)) {
                        $merged[$sp.Name] = New-Object 'System.Collections.Hashtable'([System.StringComparer]::OrdinalIgnoreCase)
                    }
                    foreach ($kp in $sp.Value.PSObject.Properties) {
                        $merged[$sp.Name][$kp.Name] = [string]$kp.Value
                    }
                }
            }
        }
        foreach ($sec in $merged.Keys) { $totalEntries += $merged[$sec].Count }
        Write-CleanJson $merged (Join-Path $StageDir "translation\$lf.json")
    }

    Copy-Item $v2Gfx    (Join-Path $StageDir 'font\ui_c_inGameFonts_kor_v2.gfx') -Force
    Copy-Item $v2Bc4    (Join-Path $StageDir 'font\ui_c_inGameFonts_kor_v2.bc4') -Force
    Copy-Item $v2Meta   (Join-Path $StageDir 'font\ui_c_inGameFonts_kor_v2_meta.json') -Force
    Copy-Item $ProxyDll (Join-Path $StageDir 'proxy\dinput8.dll') -Force

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($StageDir, $ZipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)
    $zipInfo = Get-Item $ZipPath
    Write-Host ("  Dynamic PatchPayload.zip created: {0:N0} bytes ({1:N2} MB) | {2:N0} Korean entries | 0% original game bytes" -f $zipInfo.Length, ($zipInfo.Length / 1MB), $totalEntries) -ForegroundColor Green

    $fm = Get-Content $v2Meta -Raw -Encoding UTF8 | ConvertFrom-Json
    $fontSummary = "{0} {1} ({2}x{3} PF_BC4, {4:N0}자)" -f $fm.FontFamily, $fm.FontWeight, $fm.TexWidth, $fm.TexHeight, $fm.GlyphCount
    $buildDate = (Get-Date).ToString("yyyy-MM-dd")
    $metaText = @(
        "Version=$Version",
        "BuildDate=$buildDate",
        "FontSummary=$fontSummary",
        ("TranslationSummary=본편+DLC 통합 ({0:N0}건)" -f $totalEntries)
    ) -join "`r`n"
    [System.IO.File]::WriteAllText($MetaPath, $metaText, $Utf8NoBom)

    Write-Host "[2/4] Generating custom Injustice2KorPatcher.ico..." -ForegroundColor Cyan
    Add-Type -AssemblyName System.Drawing
    $bmp = New-Object System.Drawing.Bitmap(256, 256)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $rect = New-Object System.Drawing.Rectangle(0, 0, 256, 256)
    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(30, 42, 72), [System.Drawing.Color]::FromArgb(14, 18, 28), 45.0)
    $g.FillRectangle($bgBrush, $rect)
    $g.DrawRectangle((New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(232, 185, 78), 10)), 12, 12, 232, 232)
    $font = New-Object System.Drawing.Font("Malgun Gothic", 118, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $sf = New-Object System.Drawing.StringFormat; $sf.Alignment = 'Center'; $sf.LineAlignment = 'Center'
    $g.DrawString("한", $font, (New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(140, 0, 0, 0))), (New-Object System.Drawing.RectangleF(5, 11, 256, 256)), $sf)
    $g.DrawString("한", $font, (New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(240, 198, 92))), (New-Object System.Drawing.RectangleF(0, 6, 256, 256)), $sf)
    $g.Dispose()
    $pngMs = New-Object System.IO.MemoryStream
    $bmp.Save($pngMs, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBytes = $pngMs.ToArray(); $pngMs.Dispose(); $bmp.Dispose()
    $icoFs = [System.IO.File]::Create($IcoPath)
    $bw = New-Object System.IO.BinaryWriter($icoFs)
    $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]1)
    $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$pngBytes.Length); $bw.Write([uint32]22)
    $bw.Write($pngBytes); $bw.Dispose(); $icoFs.Dispose()

    Write-Host "[3/4] Compiling standalone x64 dynamic Build\Injustice2KorPatcher.exe..." -ForegroundColor Cyan
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path $csc)) { throw "64-bit csc.exe not found!" }

    $cscArgs = @(
        '/nologo',
        '/target:winexe',
        '/optimize+',
        '/platform:x64',
        '/utf8output',
        '/codepage:65001',
        "/out:$OutExe",
        "/win32icon:$IcoPath",
        "/resource:$ZipPath,PatchPayload.zip",
        "/resource:$MetaPath,PatchMeta.txt",
        '/r:System.dll',
        '/r:System.Core.dll',
        '/r:System.Drawing.dll',
        '/r:System.Windows.Forms.dll',
        '/r:System.IO.Compression.dll',
        '/r:System.IO.Compression.FileSystem.dll',
        '/r:System.Web.Extensions.dll',
        (Join-Path $Root 'Tools\Injustice2Core.cs'),
        (Join-Path $PatcherDir 'PatcherCore.cs'),
        (Join-Path $PatcherDir 'MainForm.cs'),
        (Join-Path $PatcherDir 'Program.cs'),
        (Join-Path $PatcherDir 'AssemblyInfo.cs')
    )

    $out = & $csc @cscArgs 2>&1
    if ($LASTEXITCODE -ne 0) {
        $out | ForEach-Object { Write-Host $_ -ForegroundColor Red }
        throw "csc.exe compilation failed with exit code $LASTEXITCODE"
    }
    $exeInfo = Get-Item $OutExe
    Write-Host ("  Built Build\Injustice2KorPatcher.exe ({0:N0} bytes / {1:N2} MB, x64 dynamic zero-original-bytes)" -f $exeInfo.Length, ($exeInfo.Length / 1MB)) -ForegroundColor Green

    if (-not $SkipSelfTest) {
        if (-not (Test-Path (Join-Path $VanDir 'Binaries\Retail\Injustice2.exe'))) {
            Write-Host "[4/4] Data\Vanilla_Files not present; running --verify only..." -ForegroundColor Yellow
            & $OutExe --verify
            if ($LASTEXITCODE -ne 0) { throw "--verify failed!" }
        } else {
            Write-Host "[4/4] Running full dynamic end-to-end install/reinstall/uninstall test against real Vanilla files..." -ForegroundColor Cyan
            $mockRoot = Join-Path $TempDir 'MockGame'
            foreach ($sub in @('Binaries\Retail', 'Config', 'Localization', 'Asset')) {
                [void](New-Item -ItemType Directory -Path (Join-Path $mockRoot $sub) -Force)
            }
            foreach ($rel in @(
                'Binaries\Retail\Injustice2.exe',
                'Binaries\Retail\oo2core_4_win64.dll',
                'Config\Coalesced.ini',
                'Localization\Coalesced.ENG',
                'Asset\ui_c_inGameFonts.xxx'
            )) {
                Copy-Item (Join-Path $VanDir $rel) (Join-Path $mockRoot $rel) -Force
            }

            $vanIniHash = (Get-FileHash (Join-Path $mockRoot 'Config\Coalesced.ini') -Algorithm SHA256).Hash
            $vanExeHash = (Get-FileHash (Join-Path $mockRoot 'Binaries\Retail\Injustice2.exe') -Algorithm SHA256).Hash

            function Invoke-ExeSync([string[]]$argList) {
                $p = Start-Process -FilePath $OutExe -ArgumentList $argList -Wait -PassThru -NoNewWindow
                return $p.ExitCode
            }

            if ((Invoke-ExeSync @('--verify')) -ne 0) { throw "--verify failed!" }
            if ((Invoke-ExeSync @('--install', "`"$mockRoot`"")) -ne 0) { throw "--install failed!" }

            foreach ($req in @(
                'Binaries\Retail\dinput8.dll',
                'Config\Coalesced.ini',
                'Config\Coalesced.ini.vanilla_bak',
                'Localization\Coalesced.KOR',
                'Asset\ui_c_inGameFonts_kor.xxx',
                'korean_patch_installed_files.txt'
            )) {
                if (-not (Test-Path (Join-Path $mockRoot $req))) { throw "Dynamic install missing: $req" }
            }

            # Verify Injustice2.exe stayed 100% untouched!
            if ((Get-FileHash (Join-Path $mockRoot 'Binaries\Retail\Injustice2.exe') -Algorithm SHA256).Hash -ne $vanExeHash) {
                throw "Injustice2.exe was unexpectedly modified!"
            }

            # Verify Coalesced.KOR round-trip decryption!
            Add-Type -Path (Join-Path $Root 'Tools\Injustice2Core.cs')
            [Injustice2KorTools.Injustice2Core]::InitAesKeyFromExe((Join-Path $mockRoot 'Binaries\Retail\Injustice2.exe'), (Join-Path $mockRoot 'Config\Coalesced.ini.vanilla_bak'))
            $rtKor = [Injustice2KorTools.Injustice2Core]::UnpackCoalesced((Join-Path $mockRoot 'Localization\Coalesced.KOR'))
            if ($rtKor.Count -ne 5 -or $rtKor[0].Content -notmatch 'OnlineTitle=온라인') {
                throw "Dynamic Coalesced.KOR verification failed!"
            }

            # Verify Re-install keeps vanilla backup intact
            if ((Invoke-ExeSync @('--install', "`"$mockRoot`"")) -ne 0) { throw "Re-install failed!" }
            if ((Get-FileHash (Join-Path $mockRoot 'Config\Coalesced.ini.vanilla_bak') -Algorithm SHA256).Hash -ne $vanIniHash) {
                throw "Vanilla backup corrupted on reinstall!"
            }

            # Verify Uninstall restores exact vanilla state
            if ((Invoke-ExeSync @('--uninstall', "`"$mockRoot`"")) -ne 0) { throw "--uninstall failed!" }
            if ((Get-FileHash (Join-Path $mockRoot 'Config\Coalesced.ini') -Algorithm SHA256).Hash -ne $vanIniHash) {
                throw "Uninstall failed to restore exact vanilla Coalesced.ini!"
            }
            foreach ($rem in @('Binaries\Retail\dinput8.dll', 'Asset\ui_c_inGameFonts_kor.xxx', 'Localization\Coalesced.KOR')) {
                if (Test-Path (Join-Path $mockRoot $rem)) { throw "Leftover file after uninstall: $rem" }
            }

            Write-Host "  ALL 4 DYNAMIC END-TO-END TESTS PASSED! (0% original bytes, untouched Injustice2.exe, dynamic Oodle Font v2, exact vanilla restore)" -ForegroundColor Green
        }
    }

    Write-Host "`nStandalone zero-original-bytes dynamic patcher ready at: $OutExe" -ForegroundColor Green
}
finally {
    if (Test-Path $TempDir) { Remove-Item $TempDir -Recurse -Force -ErrorAction SilentlyContinue }
}
