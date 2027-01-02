#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-only
#
# Local Linux build of Nota: native engine (miniaudio PulseAudio/ALSA + RtMidi/ALSA
# + VST3) + managed + smoke test. Mirrors scripts/build-win.ps1.
#
# Build host needs: cmake, ninja, a C++20 compiler, .NET SDK 10, and the dev
# packages JUCE + the engine link against — on Debian/Ubuntu:
#   sudo apt install build-essential cmake ninja-build libasound2-dev \
#     libx11-dev libxext-dev libxrandr-dev libxinerama-dev libxcursor-dev \
#     libfreetype6-dev libfontconfig1-dev
# on EL8 (e.g. the manylinux_2_28 container the release builds in):
#   dnf install gcc-toolset-14-gcc-c++ ninja-build alsa-lib-devel libX11-devel \
#     libXext-devel libXrandr-devel libXinerama-devel libXcursor-devel \
#     freetype-devel fontconfig-devel
# (miniaudio runtime-links PulseAudio/ALSA via dlopen, so libpulse/libasound are
# not needed at link time — only libasound2-dev for RtMidi.)
#
# Usage: scripts/build-linux.sh

set -euo pipefail
cd "$(dirname "$0")/.."

# The native engine (libnota_engine.so) can't be cross-compiled from macOS/Windows;
# refuse early with a clear message + a container command instead of a confusing
# compiler/link failure.
if [ "$(uname -s)" != "Linux" ]; then
  cat >&2 <<'MSG'
error: build-linux.sh builds a native Linux engine and must run on Linux.
       From macOS/Windows, run it inside a Linux container (single line — safe to paste):

  docker run --rm -v "$PWD":/src -w /src mcr.microsoft.com/dotnet/sdk:10.0 bash -c 'apt-get update -qq && apt-get install -y --no-install-recommends curl ca-certificates gnupg && curl -fsSL https://deb.nodesource.com/setup_22.x | bash - && apt-get install -y --no-install-recommends nodejs cmake ninja-build build-essential libasound2-dev libx11-dev libxext-dev libxrandr-dev libxinerama-dev libxcursor-dev libfreetype6-dev libfontconfig1-dev && scripts/build-linux.sh'
MSG
  exit 1
fi

NATIVE="src/native/nota.engine/build"

echo "==> Building native engine (PulseAudio/ALSA + RtMidi/ALSA)"
cmake -G Ninja -S src/native/nota.engine -B "${NATIVE}" \
  -DCMAKE_BUILD_TYPE=Release
cmake --build "${NATIVE}"

echo "==> Scanner self-test"
"${NATIVE}/nota-scanner-selftest"

echo "==> Building managed (.NET)"
dotnet build Nota.sln -c Release --nologo

echo "==> Building the interface checks"
dotnet build tests/Nota.ModularUiTest -c Release --nologo

# CI runs the tests as two jobs, NOTA_TEST_PART=1 and 2, of about equal length. Unset, all of them run.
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
  echo "==> Headless device patch editor"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --device-patch
  echo "==> Headless saved custom devices"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --saved-devices
  echo "==> Headless ARA2 plug-in card, panel and menus"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --ara
  echo "==> Headless skill downloads and approval"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --skill-downloads
  echo "==> Headless Generate audio panel"
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --generate-audio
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
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --envelope-editing
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --clip-shape

  echo "==> Smoke test"
  dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll   # built with Nota.sln above

  echo "==> Hosted CLAP instrument and effect"
  NOTA_DATA_DIR="$(mktemp -d /tmp/nota-clap-XXXX)" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll \
    --hosted-clap-plugin "$PWD/${NATIVE}/nota-clap-probe_artefacts/Release/CLAP" "$PWD/${NATIVE}/nota-scanworker"

  echo "==> Hosted LV2 instrument and effect"
  NOTA_DATA_DIR="$(mktemp -d /tmp/nota-lv2-XXXX)" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll \
    --hosted-lv2-plugin "$PWD/${NATIVE}/nota-lv2-probe/Release" "$PWD/${NATIVE}/nota-scanworker"

  echo "==> Plugin scan check (large folders, scratch data dir)"
  NOTA_DATA_DIR="$(mktemp -d /tmp/nota-scan-scale-XXXX)" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll \
    --scan-scale "$PWD/${NATIVE}/nota-scanworker"

  echo "==> Plugin scan paths check (OS defaults, scratch data dir)"
  NOTA_DATA_DIR="$(mktemp -d /tmp/nota-default-paths-XXXX)" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll \
    --default-scan-paths
  NOTA_DATA_DIR="$(mktemp -d /tmp/nota-default-paths-up-XXXX)" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll \
    --default-scan-paths-upgrade "$PWD/${NATIVE}/nota-scanworker"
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
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --synth-views
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --midi-views
  dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --effect-views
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
