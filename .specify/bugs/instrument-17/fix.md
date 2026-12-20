# Mosaic orphan buffer publication
- Slug `instrument-17`, 2026-12-18, [assessment](assessment.md)
- Status **applied**

## Summary and changes
Mosaic::render sets an audio-thread flag when a program switch leaves a voice playing an old sample. Only then does it refresh the atomic buffer slots. The last pass clears them before publishing the epoch, preserving the ordering used by reap().
## Tests added and local verification
The SF2 suite now checks two switches with allNotesOff and voice reuse. Release passed all 11 cases (224 assertions). The existing instrument-17 gate measures the affected path.
## Deviations and follow-ups
No change to the render pool or performance thresholds. Check Linux instruction counts in CI.

The flag alone increased local median wall time from 0.206 to 0.2505 ms per second of audio. Reusing telemetry for sleep detection also failed to recover that time, so the original sleep logic stays. Independent stereo peak reductions in Mosaic.cpp shorten the dependency chain while preserving the peak across both channels. An additional test checks each channel and reset on read.
