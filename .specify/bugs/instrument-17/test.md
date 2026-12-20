# Mosaic verification
- Slug `instrument-17`, 2026-12-18
- [Assessment](assessment.md) and [fix](fix.md)
- Result **partial**

## Summary
Release on macOS arm64 improved median wall time by 2.2% versus PR head 052440f48. Linux instruction counts remain unverified.

## Checks performed
| Check | Command | Result |
|---|---|---|
| Reproduction | `nota_perf run instrument-17 500`, 20 alternating pairs using the original and rebuilt devices dylibs | Faster in 16 pairs, median 0.2035 → 0.199 ms per second of audio |
| Mosaic | `catch2_test_devices_mosaic_sf2` | 12 cases passed |
| Devices | `catch2_test_devices` and `catch2_test_devices_arp` | 5 and 3 cases passed |
| Formatting | `clang-format -i` and `git diff --check` | Passed |
| Strict build | `NOTA_STRICT_WARNINGS_AS_ERRORS=ON` | Existing sign conversions in CustomDeviceCore.cpp stopped the build. Used OFF for both Release builds. |

## Output excerpts
`All tests passed (230 assertions in 12 test cases)`

## Residual risks and recommendation
Valgrind is unavailable locally. Require the Linux performance gate against develop before merging.
