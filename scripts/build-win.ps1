# SPDX-License-Identifier: AGPL-3.0-only
#
# Local Windows build of Nota: native engine (x64), managed build and regression tests.
# Run from a "Developer PowerShell for VS 2022" so cl/clang-cl + ninja are on PATH.
#
# Usage: pwsh scripts/build-win.ps1

$ErrorActionPreference = 'Stop'
# Stop on a failing native command (cmake, dotnet, the smoke test) too — without this
# a non-zero exit code is ignored and the script, and CI, report success. PowerShell 7.3+.
$PSNativeCommandUseErrorActionPreference = $true
Set-Location (Join-Path $PSScriptRoot '..')

$Native = 'src/native/nota.engine/build'

Write-Host "==> Building native engine (x64/WASAPI)"
cmake -G Ninja -S src/native/nota.engine -B $Native "-DCMAKE_BUILD_TYPE=Release"
cmake --build $Native

Write-Host "==> Scanner self-test"
& "$Native/nota-scanner-selftest.exe"

Write-Host "==> Building managed (.NET)"
dotnet build Nota.sln -c Release --nologo

Write-Host "==> Building the interface checks"
dotnet build tests/Nota.ModularUiTest -c Release --nologo

# CI runs the tests as two jobs, NOTA_TEST_PART=1 and 2, of about equal length. Unset, all of them run.
# --envelope-editing, --synth-views and --effect-views are long and test shared C# code: only
# build-linux.sh runs them.
$Part = $env:NOTA_TEST_PART
if ($Part -notin @($null, '', '1', '2')) { throw "NOTA_TEST_PART is 1, 2 or unset, not '$Part'" }

if ($Part -ne '2') {
  Write-Host "==> Managed unit tests"
  # Developer PowerShell sets Platform=x64. Nota.sln maps the test project to Any CPU.
  dotnet test tests/Nota.UnitTests -c Release --no-build --nologo -p:Platform=AnyCPU

  Write-Host "==> Headless detail selection"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --detail-selection

  Write-Host "==> Headless similar sample search"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --similar-search

  Write-Host "==> Headless Appearance preferences"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --appearance
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --layout

  Write-Host "==> Headless device tabs"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --device-tabs
  Write-Host "==> Headless device patch editor"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --device-patch
  Write-Host "==> Headless saved custom devices"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --saved-devices
  Write-Host "==> Headless ARA2 plug-in card, panel and menus"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --ara
  Write-Host "==> Headless skill downloads and approval"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --skill-downloads
  Write-Host "==> Headless Generate audio panel"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --generate-audio
  Write-Host "==> Headless automation menu, markers and per-track lanes"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --automation-discoverability
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --send-automation
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --tempo-hand
  Write-Host "==> Headless Arrangement clip copy and group move"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --arrangement-clip-copy
  Write-Host "==> Headless Arrangement trim preview"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --arrangement-trim-preview
  Write-Host "==> Headless Arrangement trim waveform alignment"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --arrangement-trim-waveform
  Write-Host "==> Headless Piano Roll note stretch"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --piano-roll-stretch
  Write-Host "==> Headless Piano Roll bend draw"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --piano-roll-bend-draw
  Write-Host "==> Headless MiniFader drag (#1311)"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --minifader-drag
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --track-activity
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --track-solo
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --edit-cursor
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --preset-panel
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --plugin-controls
  Write-Host "==> Headless Mixer Devices section (#478)"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --mixer-devices
  Write-Host "==> Headless Arrangement and clip editor regressions"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --editor-regressions
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --clip-shape

  Write-Host "==> Smoke test"
  dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll   # built with Nota.sln above

  Write-Host "==> Hosted CLAP instrument and effect"
  $env:NOTA_DATA_DIR = Join-Path ([System.IO.Path]::GetTempPath()) ("nota-clap-" + [guid]::NewGuid().ToString('N'))
  dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll --hosted-clap-plugin `
      (Resolve-Path "$Native/nota-clap-probe_artefacts/Release/CLAP").Path (Resolve-Path "$Native/nota-scanworker.exe").Path

  Write-Host "==> Hosted LV2 instrument and effect"
  $env:NOTA_DATA_DIR = Join-Path ([System.IO.Path]::GetTempPath()) ("nota-lv2-" + [guid]::NewGuid().ToString('N'))
  dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll --hosted-lv2-plugin `
      (Resolve-Path "$Native/nota-lv2-probe/Release").Path (Resolve-Path "$Native/nota-scanworker.exe").Path

  Write-Host "==> Plugin scan check (large folders, scratch data dir)"
  $env:NOTA_DATA_DIR = Join-Path ([System.IO.Path]::GetTempPath()) ("nota-scan-scale-" + [guid]::NewGuid().ToString('N'))
  dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll --scan-scale (Resolve-Path "$Native/nota-scanworker.exe").Path
  Remove-Item Env:NOTA_DATA_DIR

  Write-Host "==> Plugin scan paths check (OS defaults, scratch data dir)"
  $env:NOTA_DATA_DIR = Join-Path ([System.IO.Path]::GetTempPath()) ("nota-default-paths-" + [guid]::NewGuid().ToString('N'))
  dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll --default-scan-paths
  Remove-Item Env:NOTA_DATA_DIR
  $env:NOTA_DATA_DIR = Join-Path ([System.IO.Path]::GetTempPath()) ("nota-default-paths-up-" + [guid]::NewGuid().ToString('N'))
  dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll --default-scan-paths-upgrade (Resolve-Path "$Native/nota-scanworker.exe").Path
  Remove-Item Env:NOTA_DATA_DIR
}

if ($Part -ne '1') {
  Write-Host "==> Headless Pattern step edits (#1247)"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --pattern-edits
  Write-Host "==> Headless clip editor tools and clip clipboard (#1247)"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --clip-tools
  Write-Host "==> Headless Session grid launches and drags (#1247)"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --session-grid
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --mixer-hosts
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --modular-gestures
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --modular-timeline
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --controller-holds
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --generic-feedback
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --held-input
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --assistant-turn
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --external-refresh
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --scripts-panel
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --value-controls
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --meters
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --curves
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --midi-views
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --themes
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --skins
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --dialogs
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --primitives
  Write-Host "==> Headless Mute/Solo exclusion (#419)"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --mute-solo
  Write-Host "==> Headless menu and palette commands"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --commands
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --onscreen-controller
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --midi-map
  Write-Host "==> Headless startup and shutdown"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --startup
  Write-Host "==> Headless project open and save"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --project-open
  Write-Host "==> Headless version restore and crash recovery"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --recovery
  Write-Host "==> Headless audio and MIDI imports"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --imports

  Write-Host "==> Piano roll viewport regression"
  dotnet run --project tests/Nota.ModularUiTest -c Release -- --piano-roll-viewport

  Write-Host "==> Piano roll controller redraw regression"
  dotnet run --project tests/Nota.ModularUiTest -c Release -- --controller-redraw
}

Write-Host "==> Done. Launch Nota with pwsh scripts/run.ps1"
