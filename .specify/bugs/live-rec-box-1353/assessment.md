# Bug Assessment: Live recording box vertical alignment and clip overlap (#1353)

## Symptom
1. While recording audio in Arrangement view, the live red waveform sat vertically higher than the settled audio clip waveform that replaces it on stop, and could collide with the `Rec` label at the top of the box.
2. When recording over an existing audio clip on the same lane, the translucent `RecFill` box drew on top of the old clip's fill, title, and waveform, stacking both waveforms visually instead of showing the new take replacing the covered range.

## Root Cause
- `DrawRecPeaks` in `ArrangementView.LaneControl.cs` centered the live waveform across the full recording box `rr` instead of using the settled clip's content rect (which subtracts `LabelH`/`BandH` in Tint style and `BandH` in Solid style).
- `LaneControl.Render` painted translucent `RecFill` directly over already-drawn clips on the lane without first masking `[rx0, rx1]` with the opaque lane background (unlike `DrawPassSpans`).

## Scope
Pure managed UI fix in `Nota.App` (`StereoWaveforms.cs` and `ArrangementView.LaneControl.cs`). No engine or clip-data changes; underlying clips remain untouched until recording stops.
