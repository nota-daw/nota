# Verification

Build with strict settings (`dev`, `dev-cpp`, `dev-asan`, `release`) and run `scripts/build.sh` plus the Sampler smoke tests (`--sampler-slicing`, `--sampler-perf`).

Phase 1 verification covers stereo slicing, Trigger/Gate, Stretch/Sync, tempo step/ramp, MIDI clip generation, project/rack/preset round-trip, and 4-voice callback benchmarks.

Phase 2 verification adds:
- `Thru` playback continuing across internal cuts to active `End`.
- `Fade In` / `Fade Out` ramps and `Slice Loop` (`Fwd` / `Ping`) sustaining until `NoteOff` across `Repitch` and `Stretch`.
- `VoiceLimit` capping polyphonic voices cleanly.
- `ComplexPro` formant preservation vs `Complex`, plus non-uniform `WarpMarkers` beat alignment in `Sync` and clip drop warp import.
- `Slice to Drum Rack` producing matching pad count, isolated slice audio, and ordered MIDI clip.
- LFO, Pitch Envelope, Filter Drive, Stereo Spread, and Pan Random modulation parity and legacy `30`-param preset bit-exact/neutral behavior.
- Design, localization, shortcuts, controller page, and four-theme visual checks.
