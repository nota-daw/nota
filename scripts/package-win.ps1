# SPDX-License-Identifier: AGPL-3.0-only
#
# Package Nota for Windows: build the native engine, publish the self-contained
# app, then build an Inno Setup installer (scripts/nota.iss). Uses the (default,
# newest-installed) Visual Studio generator so a single x64 host can cross-build both
# x64 and ARM64 via its -A flag — works with VS 2022 or VS 2026.
# Run from a "Developer PowerShell for VS" (native build needs the MSVC env); the
# ARM64 target also needs that VS's "ARM64 build tools" component.
# Requires Inno Setup 6.3+ (iscc / ISCC.exe) for the installer.
#
# Usage: pwsh scripts/package-win.ps1 [x64|arm64]   (default: x64)
# Output: dist/Nota-Setup-<version>-<arch>.exe

param(
    [ValidateSet('x64', 'arm64')][string]$Arch = 'x64'
)

$ErrorActionPreference = 'Stop'
# Stop on a failing native command (cmake, dotnet, iscc) too — without this a broken native
# build still ends in an installer, with files missing (#1404). PowerShell 7.3+.
$PSNativeCommandUseErrorActionPreference = $true
Set-Location (Join-Path $PSScriptRoot '..')

$Version   = (Get-Content VERSION -Raw).Trim()
$Rid       = "win-$Arch"
$CmakeArch = if ($Arch -eq 'arm64') { 'ARM64' } else { 'x64' }
$Native    = "src/native/nota.engine/build-$Arch"
$PubDir    = Join-Path (Get-Location) "dist/publish-$Arch"

Write-Host "==> Building native engine ($Arch / WASAPI)…"
# Let CMake pick the default (newest installed) Visual Studio generator instead of
# hardcoding one — "Visual Studio 17 2022" fails on images that ship only VS 2026.
# -A selects the target architecture; it is valid for any VS generator.
# Only what ships is built: the tests run in CI, and an ARM64 build can't run them on x64.
cmake -A $CmakeArch -S src/native/nota.engine -B $Native -DNOTA_BUILD_TESTS=OFF
cmake --build $Native --config Release --target nota_engine nota-scanworker

# Locate the freshly built engine DLL. The VS (multi-config) generator usually writes
# to build-<arch>/Release, but the exact layout varies across CMake/VS versions and CI
# images — so resolve it from the actual output instead of hardcoding the path.
$dll = Get-ChildItem -Path $Native -Recurse -Filter nota_engine.dll -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $dll) { throw "nota_engine.dll not found under $Native after the native build." }
$NativeOut = $dll.Directory.FullName
Write-Host "    native artifacts: $NativeOut"

Write-Host "==> Publishing managed app ($Rid, self-contained)…"
if (Test-Path $PubDir) { Remove-Item -Recurse -Force $PubDir }
dotnet publish src/managed/Nota.App -c Release -r $Rid --self-contained true `
  "-p:NotaNativeDir=$NativeOut" -p:DebugType=none -p:DebugSymbols=false -o $PubDir

# The csproj copies the native artifacts into the publish output for a win RID;
# copy them explicitly too as a safety net.
Copy-Item (Join-Path $NativeOut 'nota_*.dll') $PubDir -Force
$scanWorker = Join-Path $NativeOut 'nota-scanworker.exe'
if (-not (Test-Path $scanWorker)) { throw "nota-scanworker.exe not found in $NativeOut — without it the app can't scan plug-ins." }
Copy-Item $scanWorker $PubDir -Force
# No debug symbols in the installer (DebugType=none above; this also drops any .pdb a
# package ships alongside its assembly).
Get-ChildItem -Path $PubDir -Recurse -Filter *.pdb | Remove-Item -Force

Write-Host "==> Building installer with Inno Setup…"
function Find-ISCC {
    # PATH first.
    $cmd = (Get-Command iscc -ErrorAction SilentlyContinue)?.Source
    if ($cmd) { return $cmd }
    # Both Program Files roots (Inno Setup 6.4+ installs as 64-bit into %ProgramFiles%).
    $candidates = @(
        (Join-Path ${env:ProgramFiles}       'Inno Setup 6\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)}  'Inno Setup 6\ISCC.exe')
    )
    # Registry install location (per-machine 64/32-bit + per-user).
    $regKeys = @(
        'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1',
        'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1',
        'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1'
    )
    foreach ($k in $regKeys) {
        $loc = (Get-ItemProperty -Path $k -ErrorAction SilentlyContinue).InstallLocation
        if ($loc) { $candidates += (Join-Path $loc 'ISCC.exe') }
    }
    foreach ($c in $candidates) { if ($c -and (Test-Path $c)) { return $c } }
    return $null
}
$iscc = Find-ISCC
if (-not $iscc) { throw "Inno Setup (ISCC.exe) not found — install Inno Setup 6.3+ (winget install JRSoftware.InnoSetup)." }
Write-Host "    using $iscc"
& $iscc "/DAppVersion=$Version" "/DArch=$Arch" "/DPubDir=$PubDir" (Join-Path $PSScriptRoot 'nota.iss')

Write-Host "==> Done: dist/Nota-Setup-$Version-$Arch.exe"
