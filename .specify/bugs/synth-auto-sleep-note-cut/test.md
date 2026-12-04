<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug Verification: Sustained notes cut after synth auto-sleep

- **Slug:** synth-auto-sleep-note-cut
- **Tested:** 2026-12-04
- **Assessment:** [assessment.md](./assessment.md)
- **Fix:** [fix.md](./fix.md)
- **Result:** partial. The reported playback issue is verified fixed, and broader checks have failures outside the regression tests.

## Checks Performed

| Check | Result | Evidence |
| --- | --- | --- |
| Old-binary engine integration | Regression reproduced | Both added assertions failed one block after note-on. |
| Fixed-binary `--engine-integration` | Passed | `ENGINE INTEGRATION PASSED`, exit 0. Both synths sustained and released the note. |
| demo17 recovery copy, rolling from beat 0 with 64-frame blocks at 44.1 kHz | Passed | Replacing just the device module moved the first audible BASS block from beat 76.0033 to 64.0036 and Pentad from 76.0166 to 32.0135. Both copies loaded without warnings. |
| `scripts/build.sh` | Partial | Universal native and managed builds succeeded. The full smoke suite passed both new tests and failed three render-pool checks for hosted VST3 and overload deadlines. The follow-on scanner checks did not run. |
| `ctest --test-dir src/native/nota.engine/build --output-on-failure` | 11 of 12 passed | The public-header test passed. `nota_devices` expected 19 instrument kinds and also failed with the pre-fix device library. |
| Strict C++ Release build | Failed in existing engine code | The changed Consort and Pentad files compiled. Unchanged `MidiNoteBook.h` and `MidiFanIn.h` triggered signed-conversion errors with warnings treated as errors. |
| Formatting and whitespace | Passed | clang-format applied to both C++ files. `git diff --check` passed. |

## Scope

Playback verification used a device-free renderer on macOS arm64 and a private copy of the demo17 recovery bundle.
