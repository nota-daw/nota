# Quickstart: check that unwarped audio keeps its time

Build as in [`BUILD.md`](../../BUILD.md), then run the new checks alone:

```powershell
dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll --tempo-audio-time
```

`--tempo-audio-time` is the switch this feature adds; the checks also run in the full smoke test.

| Check | Expected | Covers |
|---|---|---|
| The steps of #1450, rendered at 120, 121 and 125 BPM | Tracks at most 1 ms further apart than before | SC-001, FR-001 |
| A recording, an imported file and a one-shot, all with Warp off | Each keeps its start in seconds | FR-002 |
| One clip cut into three, BPM changed | Renders as the uncut clip does | Story 1.3 |
| 100 BPM changes, back to the first | Every start within one sample | SC-002, FR-005 |
| Clip moved at 120, BPM 125, undo, redo | Clips aligned after each step | FR-006 |
| MIDI, a warped clip, track automation | Beats unchanged | SC-003, FR-003 |
| Clip volume envelope, BPM changed | The dip is at the same place in the sound | FR-004 |
| Take sections, moved and unmoved | Same distance in seconds | FR-007 |
| BPM changed while recording | The take lands where it was played | Edge case |
| Frozen audio track, Warp off | Same sound at the same time | Edge case |
| BPM changed over a Tempo lane, then given back | Clips on their beats throughout | FR-011 |
| BPM changed on every block during playback | No jump in an unwarped steady tone | FR-008, R4 |
| BPM drag over 200 audio clips, compared with a build of `develop` | No more late blocks than before | SC-004 |
| Save at 125, open | Same render | FR-010 |

By hand in the app: repeat the steps of #1450 and drag the BPM during playback. The clips move on
the grid as the BPM moves, and the two tracks stay together by ear.
