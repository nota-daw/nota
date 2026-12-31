<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Validation guide for #1596

Run on the reference revision and again after each relevant stage. Use separate build trees and fresh temporary `NOTA_DATA_DIR` roots. Keep plug-in fixture paths identical across runs, since legacy IDs can depend on the path. Do not scan a personal collection. Use the [build prerequisites](../../BUILD.md), including CMake, Ninja, a supported C++20 toolchain and .NET 10.

## Native checks

From the repository root in a POSIX shell, run the focused cycle first.

```sh
(
  set -e
  cd src/native/nota.engine
  cmake --preset dev -DNOTA_BUILD_RENDER_PROBE=ON
  cmake --build --preset dev
  cmake --build --preset dev --target test_headers_compile
  ctest --preset dev --no-tests=error -R 'engine_cpp|pluginhost|pluginscanner|headers_compile|c_abi|plugin_boundaries|engine_runtime'
  ./build-dev/nota-scanner-selftest
)
```

Check the CTest listing with `ctest --preset dev -N` for platform-specific fixtures and the new runtime and boundary suites. A skipped fixture is a coverage gap. Run the full native matrix before submission.

```sh
(
  set -e
  cd src/native/nota.engine
  for preset in dev dev-cpp dev-asan release
  do
    cmake --preset "$preset" -DNOTA_STRICT_WARNINGS_AS_ERRORS=ON -DNOTA_BUILD_RENDER_PROBE=ON
    cmake --build --preset "$preset"
    ctest --test-dir "build-$preset" --output-on-failure --no-tests=error
  done
)
```

Before concluding native edits, run root-configured `clang-format -i` on all changed C/C++/ObjC++ files, including new ones. Check changed translation units with clangd against the dev compilation database. Require zero missing or unused includes, standalone public headers, no SDK leakage and clean sanitizers.

## Targeted evidence

| Check | Exercise | Expected result |
|---|---|---|
| US1 | Use separate test processes for scan-first, engine-first, C++ default construction with a seeded catalogue and handle-free calls after engine destruction. | Same products without a repeated scan. No dependency on C ABI in dev-cpp. |
| US1 | Run an explicit-host consumer with just its runtime dependencies. Restore a nested instrument and effect in two engines with different fake hosts, then destroy one, undo, clone and reload on the other. | No cache access or scanner launch. Each host sees only its own calls. No stale factory, dangling handles or lost workgroup. |
| US2 | Run the scanner self-test plus a controlled worker fixture covering launch failure, crash, hang, answer then hang, noise, malformed frame, empty success, stop, retry and subsequent valid scan. | Existing time bounds, retry counts, progress, failure files and catalogue outcomes. No unreaped process. A probe fixture records a child PID different from its parent. |
| US3 | Compare normalized descriptor sets for VST2 shells, VST3, AU on macOS, multi-product CLAP and supported and rejected LV2 bundles. Change roots and test duplicate products. | Stable IDs, channels, ARA flags, XML and path precedence. Preserve removed defaults and retry settings. No differences from the reference beyond incidental timestamps and parallel completion order. |
| US3 | Reopen a copy of an earlier project with saved state, missing devices and racks, play and save a copy. Exercise loading, track off/on, PDC, editor open/close and ARA where available. | Same resolution, state, fallback behaviour and audio as the reference. Record any unavailable fixture. |

## Link and package checks

Inspect the final link graph, object lists and actual imports. On macOS, from `src/native/nota.engine`, use the following as a starting point.

```sh
otool -L build-dev/libnota_engine_core.dylib build-dev/nota-scanworker
nm -gUj build-dev/libnota_engine.dylib | grep '^_nota_' | sort -u
nm -gUj build-dev/libnota_plugin*.dylib build-dev/nota-scanworker | c++filt | grep 'juce::'
```

Compare the sorted public C symbols and header against the reference. The last filter expects zero matches. Verify the input binaries exist and the symbol reader succeeds. Use `readelf -d` and `nm -D --defined-only` on Linux, `dumpbin /DEPENDENTS` and `dumpbin /EXPORTS` on Windows. Verify [each allowed edge](contracts/boundaries.md) and both macOS slices. Exercise the negative graph test so a forbidden static dependency also fails validation.

Run `./scripts/build.sh` on macOS, `./scripts/build-linux.sh` on Linux and `pwsh scripts/build-win.ps1` on Windows. Check the hosted CLAP/LV2, scan-scale and default-path upgrade smoke runs. Verify installed sibling libraries including `nota_plugins`, worker permissions, signing where applicable and a packaged scan followed by load outside the build tree. Require the existing CI performance gate (instructions, elapsed time and idle CPU). Record platform, revision and results before convergence. No pixel comparisons.
