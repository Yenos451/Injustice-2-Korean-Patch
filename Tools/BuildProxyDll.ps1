# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.

$ErrorActionPreference = 'Stop'
$Root     = Split-Path -Parent $PSScriptRoot
$ProxyDir = Join-Path $Root 'Proxy'
$BuildDir = Join-Path $Root 'Build'
$WorkDir  = Join-Path $Root 'Workspace\Proxy'
New-Item -ItemType Directory -Force -Path $BuildDir, $WorkDir | Out-Null

# Locate vcvars64.bat from Visual Studio
$vcvars = Get-ChildItem 'C:\Program Files\Microsoft Visual Studio', 'C:\Program Files (x86)\Microsoft Visual Studio' `
    -Filter 'vcvars64.bat' -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName

if (-not $vcvars) {
    throw "Visual Studio vcvars64.bat not found. Please install Desktop development with C++."
}

$srcCpp = Join-Path $ProxyDir 'dinput8_proxy.cpp'
$defFile = Join-Path $ProxyDir 'dinput8.def'
$outDll = Join-Path $BuildDir 'dinput8.dll'
$objDir = Join-Path $BuildDir '_proxy_tmp'
New-Item -ItemType Directory -Force -Path $objDir | Out-Null

Write-Host "[Proxy] Compiling x64 dinput8.dll (zero CRT dependency, pure Win32)..." -ForegroundColor Cyan
$cmd = "`"$vcvars`" >nul && cl.exe /nologo /utf-8 /O2 /GS- /LD /W4 /WX /Fo`"$objDir\\`" /Fe`"$outDll`" `"$srcCpp`" /link /DEF:`"$defFile`" /NODEFAULTLIB /ENTRY:DllMain kernel32.lib /OUT:`"$outDll`" /IMPLIB:`"$objDir\dinput8.lib`""
$out = cmd.exe /c $cmd 2>&1
if ($LASTEXITCODE -ne 0) {
    Write-Host ($out -join "`n") -ForegroundColor Red
    throw "MSVC build failed with exit code $LASTEXITCODE"
}

Copy-Item $outDll (Join-Path $WorkDir 'dinput8.dll') -Force
Remove-Item $objDir -Recurse -Force -ErrorAction SilentlyContinue

$fi = Get-Item $outDll
Write-Host ("  Built: {0} ({1:N0} bytes)" -f $outDll, $fi.Length) -ForegroundColor Green
