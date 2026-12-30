<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug verification for VST3 parameter edits lost while stopped

- Slug — `vst3-state-while-stopped`
- Tested — 2026-12-30
- Assessment — [assessment.md](assessment.md)
- Fix — [fix.md](fix.md)
- Result — verified on Windows x64, Release.

## Render probe

`StoppedStateChecks` in `tests/Nota.SmokeTest/HostedRenderPoolTests.cs` saves the state, loads it back and reads the parameter. The same checks ran against the plug-in host built without and with the fix.

| Edit | Without the fix | With the fix |
| --- | --- | --- |
| Effect, before the first playback | Lost | Kept |
| Effect, while playing | Kept | Kept |
| Effect, 12 s after Stop | Lost | Kept |
| Effect, then the track is copied at once | Lost | Kept |
| Instrument, before the first playback, while playing, 12 s after Stop | Kept | Kept |
| Instrument, then the track is copied at once | Lost | Kept |

## Other checks

| Check | Result | Notes |
| --- | --- | --- |
| `--hosted-render-pool` | Pass, 73 checks | Includes the checks above, sleep on silence, offline render and a callback that does not return. |
| Melodyne 5, 11 s after Stop | Pass | An edit from 0.9 to 0.3 comes back as 0.3. It was 0.9 before the fix. |
| PitchNet | Pass | The same steps. |
| Full build, macOS, Linux | CI | Only the plug-in host and the probe were rebuilt here. |
| Saving and opening a project file | Not run | It reads the state through the same call. |
