#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
#
# Local macOS build of Nota with a universal native engine.
# Usage: scripts/build.macos.sh

set -euo pipefail
cd "$(dirname "$0")/.."

export PATH="/opt/homebrew/bin:$PATH"

echo "==> Building native engine (universal arm64+x86_64)"
cmake -G Ninja -S src/native/nota.engine -B src/native/nota.engine/build \
  -DCMAKE_BUILD_TYPE=Release -DNOTA_UNIVERSAL_BINARY=ON
cmake --build src/native/nota.engine/build

echo "==> Scanner self-test"
src/native/nota.engine/build/nota-scanner-selftest
lipo -info src/native/nota.engine/build/libnota_*.dylib

echo "==> Building managed (.NET)"
dotnet build Nota.sln -c Release --nologo

echo "==> Smoke test"
dotnet run --project tests/Nota.SmokeTest -c Release --nologo

echo "==> Plugin scan check (large folders, scratch data dir)"
NOTA_DATA_DIR="$(mktemp -d /tmp/nota-scan-scale-XXXX)" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll \
  --scan-scale "$PWD/src/native/nota.engine/build/nota-scanworker"

echo "==> Plugin scan paths check (OS defaults, scratch data dir)"
NOTA_DATA_DIR="$(mktemp -d /tmp/nota-default-paths-XXXX)" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll \
  --default-scan-paths
NOTA_DATA_DIR="$(mktemp -d /tmp/nota-default-paths-up-XXXX)" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll \
  --default-scan-paths-upgrade "$PWD/src/native/nota.engine/build/nota-scanworker"

echo "==> Done. Launch Nota with ./scripts/run.sh"
