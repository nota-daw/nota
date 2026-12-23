# Fix: Live recording box alignment and visual clip replacement (#1353)

- Added `StereoWaveforms.ClipContentRect(...)` matching `DrawClipBody` (Tint) and `DrawSolidClipBody` (Solid) and routed `DrawRecPeaks` (both mono and split stereo L/R) into that exact `contentRect` (`mid = cr.Y + cr.Height / 2`, `amp = cr.Height / 2 - 1`), so the live waveform aligns seamlessly with the settled clip on stop and clears the `Rec` header strip.
- Added `StereoWaveforms.DrawRecBoxMask(...)` and called it before drawing `RecFill`/`RecBorder` in `LaneControl.Render`, painting the opaque lane background (plus `SelWash` when the lane is selected) across the covered horizontal span `[rx0, rx1]` so the growing take visually replaces underlying clips in place.
