# Bug Verification: Linux startup crash with a saved audio device

- **Slug**: issue-1143
- **Tested**: 2026-11-30
- **Assessment**: [Bug assessment](assessment.md)
- **Fix**: [Bug fix](fix.md)
- **Result**: partial overall. The reported startup failure is resolved on the affected setup.

## Summary

The GCC 16.2.1 Release build opened the main window using a temporary copy of
the reported audio configuration. The C ABI returned both connected devices'
saved 512-character UIDs.

## Checks Performed

| Check | Command or action | Result | Notes |
|-------|-------------------|--------|-------|
| Desktop reproduction | Run the Release app with the copied audio configuration | Pass | The main window displayed `Nota — Untitled` and the process stayed running. |
| C ABI | Query the effective input and output UIDs using 128-byte and full-size buffers | Pass | Both getters reported the full length and returned the expected UID bytes. |
| Managed smoke tests | `Nota.SmokeTest --linux-desktop` and `--multi-input` with available hardware | Pass | Both selected-device assertions ran and passed. |
| Driver probe | Exercise input and output with selected, default, and unavailable UIDs | Pass | All six cases passed in Release and with ASan/UBSan instrumentation. |
| Native tests | `env -u DISPLAY -u WAYLAND_DISPLAY ctest --test-dir src/native/nota.engine/build --output-on-failure` | Pass | 11 of 11 passed in headless mode, including the public header test. |
| Native plug-in editor test | Run `nota_pluginhost` in the desktop session | Fail | X11 returned `BadWindow` when the test opened its mock plug-in editor. The test binary has no dependency on the changed I/O library. |
| Linux build script | `scripts/build.sh` | Incomplete | Native and managed builds and the scanner self-test passed. The full smoke run reached the render-pool section before the four-minute verification limit expired. The scanner scale and scan-path checks passed separately. |
| Render-pool tests | `Nota.SmokeTest --perf` | Fail | In the 150-track, 64-frame test, 73 of 4,125 blocks missed their deadline and one 50 ms interval had 7 late blocks. The limits are 1% and 4 blocks, respectively. |
| Formatting and diagnostics | `clang-format`, `clangd --check`, and strict compilation of the changed driver | Pass | The driver compiled with the options for each native preset. |

## Output Excerpts

```text
Native getter preserved the selected input UID (512 bytes)
Native getter preserved the selected output UID (512 bytes)
Desktop main window shown and process remained running
LINUX DESKTOP PASSED
MULTI INPUT PASSED
```

## Residual Risks

- Verification covered Linux x86_64 and GCC 16.2.1. The strict preset checks
  covered the changed translation unit.
- The graphical plug-in editor case, render-pool timing assertions, and full
  smoke run remain outstanding.

## Recommendation

The startup fix is verified on the reported Linux configuration.
