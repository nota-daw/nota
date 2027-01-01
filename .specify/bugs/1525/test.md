<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug verification for bypass and track delay compensation

- Slug 1525
- Tested 2027-01-01 on Windows x64
- [Assessment](./assessment.md)
- [Fix](./fix.md)
- Result verified

## Summary

The renderer and the delay calculation now agree on which inserts are
active. At 44.1 kHz, bypassing a compressor with 10 ms of look-ahead
moved the first nonzero sample on the other track from 442 to 1.
Re-enabling it moved the onset back to 442.

## Checks performed

| Check | Command or action | Result | Notes |
| --- | --- | --- | --- |
| Reproduction | Run the new onset and routing checks on `6ed7ef9` | Reproduced | Six device checks and two routing checks failed. Bypass left the other track at sample 442. |
| Device state | `Nota.SmokeTest --device-undo` | Pass | Includes undo and redo of removal, duplication, reopening, the instrument rack and a chain effect. |
| Routing | `Nota.SmokeTest --global-routing` | Pass | With one of two 5 ms compressors bypassed at 48 kHz, latency fell from 480 to 240 samples. The inverted tracks cancelled. |
| Read-ahead | `Nota.SmokeTest --main-hybrid` | Pass | Includes cached audio after a nested rack edit. |
| Windows build | `scripts/build-win.ps1` | Pass | 171 native tests, scanner self-test, 892 managed tests, smoke suite, CLAP, LV2, scans and headless UI checks. |
| Formatting | `clang-format --dry-run --Werror` | Pass | Changed C++ headers and sources. |

For a separate local check, feed a 337 Hz tone and its inverse into two
tracks at 48 kHz. Set the compressor to unity gain with 5 ms look-ahead.
Render 200 blocks of 128 frames through `Diagnostics.RenderDeviceBlock`
and toggle bypass every 20 blocks. Repeat with a 50% wet rack around the
compressor, with and without a receiving track and with read-ahead off
and automatic. All eight cases had zero residual peak and zero drop ticks.
Automatic mode recorded 285 or 380 cache hits per case.

## Output excerpts

```text
Before: compressor bypass realigns the other track (onsets 442, 442, 442, bypass latency 441)
After:  compressor bypass realigns the other track (onsets 442, 1, 442, bypass latency 0)
Before: bypassing the last compressor leaves only the first delay (480 samples, null peak 0.134)
After:  bypassing the last compressor leaves only the first delay (240 samples, null peak 0)
```

## Residual risks

The block check simulates playback. It does not measure a hardware
deadline or guarantee a click-free switch. Other devices can retain their
own internal history. No physical listening test, macOS or Linux run.
The first run lacked the release notes in its sparse checkout. After
restoring those files, the full Windows script passed. The test copy bound the remote service and its test listener to
loopback only. The proposed change leaves the network code untouched.

## Recommendation

Review the latency and read-ahead changes together. Check a live bypass
with hardware and third-party plug-ins when those are available.
