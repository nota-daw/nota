# Offline streamed reads verification

- Slug `streaming-offline-read-silence`
- Tested December 4, 2026
- [Assessment](./assessment.md)
- [Fix](./fix.md)
- Result verified for the reported case

## Checks

| Check | Result |
|---|---|
| New test against the original code | Failed in 5 of 5 runs: 209 to 1,133 of 20,000 offline reads were silent. |
| New test with the fix | Passed in 10 of 10 runs, 0 of 20,000 wrong; the rest of `test_media` passed in each run. |
| Native build and CTest (Windows x64, MSVC 14.44) | 11 of 12 passed. `nota_devices` fails its existing `19 instrument kinds registered` assertion, as it did before this change. |
| Formatting | `clang-format` 19.1.5 left the changed files as they were; `git diff --check` passed. |
