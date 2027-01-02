#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
#
# Local macOS build of Nota with a universal native engine.
# Usage: scripts/build.macos.sh
# Env:   NOTA_UNIVERSAL_BINARY=OFF builds the engine for the host arch only (CI does,
#        to halve the native build; the release packages each arch separately).

set -euo pipefail
cd "$(dirname "$0")/.."

export PATH="/opt/homebrew/bin:$PATH"

universal="${NOTA_UNIVERSAL_BINARY:-ON}"
if [ "$universal" = "OFF" ]; then
  echo "==> Building native engine (host arch $(uname -m))"
  # An empty list clears the arch list a previous universal configure cached.
  arch_args=(-DCMAKE_OSX_ARCHITECTURES=)
else
  echo "==> Building native engine (universal arm64+x86_64)"
  arch_args=()
fi
cmake -G Ninja -S src/native/nota.engine -B src/native/nota.engine/build \
  -DCMAKE_BUILD_TYPE=Release -DNOTA_UNIVERSAL_BINARY="$universal" ${arch_args[@]+"${arch_args[@]}"}
cmake --build src/native/nota.engine/build

echo "==> Scanner self-test"
src/native/nota.engine/build/nota-scanner-selftest
lipo -info src/native/nota.engine/build/libnota_*.dylib

echo "==> Building managed (.NET)"
dotnet build Nota.sln -c Release --nologo

echo "==> Building the interface checks"
dotnet build tests/Nota.ModularUiTest -c Release --nologo

# CI runs the tests as two jobs, NOTA_TEST_PART=1 and 2, of about equal length. Unset, all of them run.
# --envelope-editing, --synth-views and --effect-views are long and test shared C# code: only
# build-linux.sh runs them.
part="${NOTA_TEST_PART:-}"
case "$part" in ""|1|2) ;; *) echo "error: NOTA_TEST_PART is 1, 2 or unset, not '$part'" >&2; exit 1 ;; esac

if [ "$part" != 2 ]; then
  echo "==> Managed unit tests"
  dotnet test tests/Nota.UnitTests -c Release --no-build --nologo

  echo "==> Headless detail selection"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --detail-selection

  echo "==> Headless similar sample search"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --similar-search

  echo "==> Headless Appearance preferences"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --appearance
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --layout

  echo "==> Headless device tabs"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --device-tabs
  echo "==> Headless ARA2 plug-in card, panel and menus"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --ara
  echo "==> Headless automation menu, markers and per-track lanes"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --automation-discoverability
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --send-automation
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --tempo-hand
  echo "==> Headless Arrangement clip copy and group move"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --arrangement-clip-copy
  echo "==> Headless Arrangement trim preview"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --arrangement-trim-preview
  echo "==> Headless Arrangement trim waveform alignment"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --arrangement-trim-waveform
  echo "==> Headless Piano Roll note stretch"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --piano-roll-stretch
  echo "==> Headless Piano Roll bend draw"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --piano-roll-bend-draw
  echo "==> Headless MiniFader drag (#1311)"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --minifader-drag
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --track-activity
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --track-solo
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --edit-cursor
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --preset-panel
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --plugin-controls
  echo "==> Headless Mixer Devices section (#478)"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --mixer-devices
  echo "==> Headless Arrangement and clip editor regressions"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --editor-regressions
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --clip-shape

  echo "==> Smoke test"
  dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll   # built with Nota.sln above

  echo "==> Hosted CLAP instrument and effect"
  NOTA_DATA_DIR="$(mktemp -d /tmp/nota-clap-XXXX)" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll \
    --hosted-clap-plugin "$PWD/src/native/nota.engine/build/nota-clap-probe_artefacts/Release/CLAP" "$PWD/src/native/nota.engine/build/nota-scanworker"

  echo "==> Hosted LV2 instrument and effect"
  NOTA_DATA_DIR="$(mktemp -d /tmp/nota-lv2-XXXX)" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll \
    --hosted-lv2-plugin "$PWD/src/native/nota.engine/build/nota-lv2-probe/Release" "$PWD/src/native/nota.engine/build/nota-scanworker"

  echo "==> Plugin scan check (large folders, scratch data dir)"
  NOTA_DATA_DIR="$(mktemp -d /tmp/nota-scan-scale-XXXX)" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll \
    --scan-scale "$PWD/src/native/nota.engine/build/nota-scanworker"

  echo "==> Plugin scan paths check (OS defaults, scratch data dir)"
  NOTA_DATA_DIR="$(mktemp -d /tmp/nota-default-paths-XXXX)" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll \
    --default-scan-paths
  NOTA_DATA_DIR="$(mktemp -d /tmp/nota-default-paths-up-XXXX)" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll \
    --default-scan-paths-upgrade "$PWD/src/native/nota.engine/build/nota-scanworker"
fi

if [ "$part" != 1 ]; then
  echo "==> Headless Pattern step edits (#1247)"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --pattern-edits
  echo "==> Headless clip editor tools and clip clipboard (#1247)"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --clip-tools
  echo "==> Headless Session grid launches and drags (#1247)"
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
  echo "==> Headless Mute/Solo exclusion (#419)"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --mute-solo
  echo "==> Headless menu and palette commands"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --commands
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --onscreen-controller
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --midi-map
  echo "==> Headless startup and shutdown"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --startup
  echo "==> Headless project open and save"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --project-open
  echo "==> Headless version restore and crash recovery"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --recovery
  echo "==> Headless audio and MIDI imports"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --imports
fi

echo "==> Done. Launch Nota with ./scripts/run.sh"
