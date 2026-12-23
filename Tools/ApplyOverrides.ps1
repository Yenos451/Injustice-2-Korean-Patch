# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.

param(
    [switch]$RebuildPatcher
)

$ErrorActionPreference = 'Stop'
$Root      = Split-Path -Parent $PSScriptRoot
$WorkDir   = Join-Path $Root 'Workspace'
$BatchDir  = Join-Path $WorkDir 'Translation\Batches'
$EngDir    = Join-Path $WorkDir 'Localization\eng'
$KorDir    = Join-Path $WorkDir 'Localization\kor'
$GfxPath   = Join-Path $WorkDir 'Font\ui_c_inGameFonts_kor_v2.gfx'
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)

Add-Type -Path (Join-Path $PSScriptRoot 'Injustice2Core.cs')
Add-Type -AssemblyName System.Web.Extensions

$ser = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$ser.MaxJsonLength = [int]::MaxValue

$glyphs = [Injustice2KorTools.Injustice2Core]::ExtractGfxGlyphs([System.IO.File]::ReadAllBytes($GfxPath))
Write-Host ("Loaded Font v2 glyph table: {0:N0} glyphs" -f $glyphs.Count) -ForegroundColor Cyan

$locFiles = @('DCF2Billboards', 'DCF2Game', 'Descriptions', 'QLOCStrings', 'UnrealEd')
$totalApplied = 0
$totalErrors = 0
$totalWarns = 0

foreach ($lf in $locFiles) {
    $ov = New-Object 'System.Collections.Generic.Dictionary[string, System.Collections.Generic.Dictionary[string, string]]'([StringComparer]::OrdinalIgnoreCase)

    foreach ($jsonName in @("01_$lf.json", "99_User_Overrides_$lf.json")) {
        $jp = Join-Path $BatchDir $jsonName
        if (-not (Test-Path $jp)) { continue }
        $raw = [System.IO.File]::ReadAllText($jp, $Utf8NoBom)
        if ([string]::IsNullOrWhiteSpace($raw)) { continue }
        $parsed = $ser.DeserializeObject($raw)
        foreach ($sec in $parsed.Keys) {
            if (-not $ov.ContainsKey($sec)) {
                $ov[$sec] = New-Object 'System.Collections.Generic.Dictionary[string, string]'([StringComparer]::OrdinalIgnoreCase)
            }
            $sub = $parsed[$sec]
            foreach ($k in $sub.Keys) {
                $ov[$sec][$k] = [string]$sub[$k]
            }
        }
        Write-Host ("  Loaded batch: {0}" -f $jsonName) -ForegroundColor Gray
    }

    $engPath = Join-Path $EngDir "$lf.eng"
    $korPath = Join-Path $KorDir "$lf.kor"
    $engTxt = [System.IO.File]::ReadAllText($engPath, $Utf8NoBom)
    $applied = 0
    $setAgora = ($lf -eq 'DCF2Game')
    $korTxt = [Injustice2KorTools.Injustice2Core]::ApplyIniOverridesToString($engTxt, $ov, [ref]$applied, $setAgora)
    [System.IO.File]::WriteAllText($korPath, $korTxt, $Utf8NoBom)
    $totalApplied += $applied

    $issues = [Injustice2KorTools.Injustice2Core]::ValidatePair($lf, $engTxt, $korTxt, $glyphs)
    $errs = @($issues | Where-Object { $_.Severity -eq 'ERROR' })
    $warns = @($issues | Where-Object { $_.Severity -eq 'WARN' })
    $totalErrors += $errs.Count
    $totalWarns += $warns.Count

    Write-Host ("  {0,-16} applied={1,6:N0} | ERROR={2}, WARN={3}" -f $lf, $applied, $errs.Count, $warns.Count) -ForegroundColor Green
    foreach ($e in $errs) {
        Write-Host ("    [ERROR] [{0}] {1}: {2}" -f $e.Section, $e.Key, $e.Message) -ForegroundColor Red
    }
}

Write-Host ("Summary: {0:N0} entries applied across 5 files | ERROR={1}, WARN={2}" -f $totalApplied, $totalErrors, $totalWarns) -ForegroundColor Cyan
if ($totalErrors -gt 0) {
    throw "QA validation failed with $totalErrors font/encoding error(s)."
}

if ($RebuildPatcher) {
    & (Join-Path $PSScriptRoot 'BuildPatcherExe.ps1')
}
