<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Quickstart: Building & Verifying VST2 Support and Universal Plugin Host

## 1. Strict C++20 Build & Native Tests (`dev-cpp`)

```bash
cmake -S src/native/nota.engine -B src/native/nota.engine/build-dev-cpp -G Ninja \
  -DNOTA_STRICT_WARNINGS_AS_ERRORS=ON -DNOTA_BUILD_TESTS=ON
cmake --build src/native/nota.engine/build-dev-cpp
ctest --test-dir src/native/nota.engine/build-dev-cpp --output-on-failure
```

## 2. ASan + UBSan Verification (`dev-asan`)

```bash
cmake -S src/native/nota.engine -B src/native/nota.engine/build-dev-asan -G Ninja \
  -DNOTA_STRICT_WARNINGS_AS_ERRORS=ON -DNOTA_ENABLE_SANITIZERS=ON -DNOTA_BUILD_TESTS=ON
cmake --build src/native/nota.engine/build-dev-asan
ctest --test-dir src/native/nota.engine/build-dev-asan --output-on-failure
```

## 3. Symbol Leak & Formatting Gates

```bash
find src/native/nota.engine/modules/core src/native/nota.engine/modules/dsp \
     src/native/nota.engine/modules/pluginscanner src/native/nota.engine/modules/pluginhost \
     src/native/nota.engine/modules/c_abi src/native/nota.engine/tests \
     \( -name '*.h' -o -name '*.cpp' -o -name '*.mm' \) -print0 \
  | xargs -0 clang-format --dry-run --Werror

nm -gU src/native/nota.engine/build-dev-cpp/libnota_pluginhost.dylib | grep -i -E 'juce|vst2|vst_effect' || true
nm -gU src/native/nota.engine/build-dev-cpp/libnota_pluginscanner.dylib | grep -i -E 'juce|vst2|vst_effect' || true
```

## 4. Full App Build, Smoke Test & Scan-Path Suite

```bash
./scripts/build.sh

SCRATCH=$(mktemp -d /tmp/nota-vst2-test.XXXXXX)
NOTA_DATA_DIR="$SCRATCH" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll --default-scan-paths
NOTA_DATA_DIR="$SCRATCH" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll --default-scan-paths-upgrade
NOTA_DATA_DIR="$SCRATCH" dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll --default-scan-paths-identity src/native/nota.engine/build/nota-scanworker
rm -rf "$SCRATCH"
```
