<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Quickstart: verifying spec 138

## Build and gate

```sh
scripts/build.sh            # macOS/Linux; Windows: scripts/build-win.ps1
```

Must be green: native build with strict warnings, managed build, smoke test (which now
covers per-lane override, per-lane re-enable and lane removal, see
[contracts/c-abi.md](contracts/c-abi.md)), and the device-card binding coverage test.

## Manual scenarios (the app)

1. **Show automation from a knob** (Story 1). New project, add Auto Filter to track 1.
   Automation hidden. Right-click Freq → Show automation. Expect: Arrangement, track 1 shows
   its lane with "Freq"; other tracks stay hidden. Draw two points.
2. **Delete automation**. Right-click Freq → Delete automation. Lane gone; ⌘Z brings the
   points back and the lane is shown.
3. **Touch picks the lane** (Story 2). With track 1 showing automation, drag Resonance, then
   drag Freq on the filter curve. The lane follows each.
4. **Per-track toggle** (Story 3). Track 2 has a Volume lane with points, hidden. Its header
   shows the automation glyph; clicking it shows track 2 only. Global toggle: shows all /
   hides all. Save, reopen: same tracks shown with the same parameters.
5. **Override** (Story 4). Automate Volume and Pan on track 1, play, Record off. Move the
   volume fader: fader shows the overridden marker, Volume lane dims, chip turns accent.
   Move the pan knob too. Right-click the fader → Re-enable automation: Volume follows its
   lane again, Pan stays overridden. Chip → both follow.
6. **Narrow window**. Shrink the window to the minimum width while overridden: the chip
   stays in the transport bar.
7. **Delete while overridden**. Override Pan, then Delete automation on Pan: no marker or
   chip remains for it.

## MCP

`list_automation` on track 1 after step 5 shows `overridden: true` on Pan only;
`reenable_automation {trackId, laneIndex}` clears it.
