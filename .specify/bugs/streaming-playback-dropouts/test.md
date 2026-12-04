# Disk streaming playback verification

- Slug `streaming-playback-dropouts`
- Tested December 4, 2026
- [Assessment](./assessment.md)
- [Fix](./fix.md)
- Result verified for all reported streaming cases

## Checks

| Check | Result |
|---|---|
| Two playback windows against the original media module | Failed as expected. The first window returned silence. |
| Session launch against the original engine | Both slot and scene rendered silence beyond priming. Each logged 72,705 underruns and zero new async pages. |
| Fixed `nota_media` native test | Passed 15 runs, including concurrent replacement and reads against decoded PCM. |
| Media test with ThreadSanitizer | Passed with the streaming implementation and test instrumented. |
| Fixed Session launches in the full smoke test | Each launched from stopped, fetched 22 new async pages and had zero underruns. |
| `scripts/build.sh` | Passed on macOS arm64 with Release, LTO disabled and warnings enabled. Includes the full smoke test and scanner checks. The hosted VST3 deadline check passed in this run after failing in a concurrent `--perf` run. |
| Native CTest | 11 of 12 passed, including media, standalone headers, C++ engine and C ABI. The `nota_devices` assertion `19 instrument kinds registered` also failed on the original engine. |
| Strict native build | Stopped on existing sign-conversion warnings in `MidiNoteBook.h` and `MidiFanIn.h`. The media module compiled with warnings as errors. |
| Formatting and include diagnostics | `clang-format` and `git diff --check` passed. Clangd reported no missing or unused includes on the changed sources. |

The page cache and request capacity are finite. The regression tests exercise two distant playheads and overlapping cache replacement.
