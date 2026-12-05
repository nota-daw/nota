# Bug Assessment: free-running and S&H LFOs sound different in the export than in playback

- **Slug**: issue-1187
- **Created**: 2026-12-05
- **Source**: https://github.com/nota-daw/nota/issues/1187 (host github.com, allowlisted; filed this session from the user's report)
- **Verdict**: valid
- **Severity**: high

## Report (verbatim or summarized)

Issue #1187, a follow-up to #676 (0.60.3 / 0.60.4: synced LFOs in Aurora and Volt follow the song
position). The user hears Nota Auto Filter differently in the exported file than while playing in the
app, and asked to check the other devices with LFOs.

## Symptom

A free-rate LFO (Auto Filter's default) sweeps from a different place on every play, and from phase 0
in every export, so the exported filter/pan/chorus movement doesn't match what was heard. S&H draws
new random values on every play and export. Expected: playback from a point and an export from that
point sound the same.

## Reproduction

Measured with a probe on the 0.62.1 engine (Volt holding C3 → Auto Filter, LFO sine at 2 Hz = one cycle
per beat at 120 BPM, where in the beat the filter closes most, beats 4–8):

| Auto Filter LFO | play (fresh) | play again | play after 1.37 s elsewhere | export 44.1 / 48 kHz |
|---|---|---|---|---|
| Sync, sine | 0.750 | 0.750 | 0.750 | 0.750 |
| Free, sine | 0.750 | 0.703 | 0.000 / 0.969 | 0.750 |
| Free + Retrig | 0.750 | 0.719 | 0.000 / 0.969 | 0.750 |
| Sync, S&H | 0.781 | 0.984 | 0.031 / 0.938 | 0.672 / 0.984 / 0.719 / 0.688 |

1. MIDI track, held note, Auto Filter with LFO on, full depth, Free rate.
2. Play from bar 1, stop off the beat, play from bar 1 again: the sweep is elsewhere.
3. Export: elsewhere again (phase 0 at the export start).

## Suspected Code Paths

- `modules/devices/src/effects/auto_filter/AutoFilter.cpp` — `lfoPhase_` free-runs across plays and is
  reset only in `setSampleRate` (which the export calls); `setTransport` restarts a Retrig LFO only on
  a stopped → playing edge (a seek or a Stop → Play with no block between is missed); S&H takes
  `whiteNoise()` on each cycle.
- `effects/auto_pan`, `effects/chorus`, `effects/phaser`, `effects/flanger` — `cycle_` / `frac_` free-run,
  reset only in `setSampleRate`.
- `effects/forge` (`lfoPhase_`), `effects/vintage` (`wowPh_`, `flutPh_`), `effects/shutter` (`patPhase_`,
  Free) — free-run, not reset even for an export, so two exports differ.
- `instruments/volt/VoltSynth.cpp`, `instruments/wavetable/WavetableSynth.cpp` — the global LFOs: a free
  rate carries on from earlier plays (#676 fixed only the synced rate); S&H takes the shared noise
  generator.
- `engine/src/render/RenderGraphExecutor.cpp` — a quiet track's chain is skipped (`chainRest` Settled);
  a device's idle flag flips on a block boundary, so the skipped stretch, during which a free phase
  stands still, differs between 512-frame live blocks and 8192-frame export blocks.
- Reference: Consort, Pentad, Twin and Keys already restart / reseed on a play start or a jump.

## Root Cause Hypothesis

Free-rate LFOs keep their phase from whatever ran before and stand still while the engine skips the
chain, while an export re-prepares the devices (phase 0 or, for Forge/Vintage/Shutter, whatever the
last run left). Nothing ties a free LFO to the song, so its phase at a given bar depends on history and
block size. S&H values come from a free-running random generator. Confidence: high (measured).

## Proposed Remediation

**Preferred**: a small private helper, `common/SongLfoClock.h`, that a device feeds from
`setTransport` and `process`. It reports when the transport starts playing or a block doesn't start
where the last one ended (a seek, a loop wrap, a stretch the engine skipped). At that moment a
free-rate LFO re-anchors its phase to the song: `cycles = rate · songSamples`, phase = the fraction,
cycle index = the whole part — the phase it would have had had it run from the song start at that
rate. In between it integrates as now, so rate automation stays smooth. A free LFO therefore sounds
the same from any start point, after any history, after a skipped stretch, and in an export. With the
transport stopped it free-runs as now. S&H values become a hash of the cycle index, so the same
cycle gives the same value every time. Auto Filter's Retrig restarts on any play start or jump.

Applied to Auto Filter, Auto Pan, Chorus, Phaser, Flanger, Forge, Vintage (wow; flutter too), Shutter
(Free), and the global LFOs of Volt and Aurora (free rate and S&H).

**Alternatives**:
- Restart free LFOs from phase 0 on a play start or jump (the Consort/Pentad way). Matches an export
  only from the same start point, and restarts the LFO each time a quiet track wakes mid-song.
- Derive the free phase from the song time every block. Rate automation would then jump the phase.

**Files likely to change**:
- `modules/devices/src/common/SongLfoClock.h` (new)
- the devices above (`.h` / `.cpp`)
- `tests/Nota.SmokeTest/EffectLfoExportTests.cs` (new), `tests/Nota.SmokeTest/Program.cs`
- `CHANGELOG.md`

**Tests to add or update**:
- Per device, a free LFO (and S&H where it has one): the output over a few beats is the same on a
  fresh play, a play after playing elsewhere, a play after stopping off the beat, and an export at
  8192-frame blocks — from bar 1, and from a later bar.
- Auto Filter Retrig: restarts on a Stop → Play with no block between.
- Existing `--synth-lfo-sync` stays green.

## Risks & Considerations

- Sound change: projects relying on a free LFO's random start will now start where the song puts it.
  Intended; matches the effects' synced LFOs.
- A loop wrap re-anchors, so a free LFO's phase can jump at the loop seam (as a synced one already
  does); the devices' existing smoothing (Auto Filter Mod Smooth, Auto Pan slew) softens it. Chorus,
  Flanger and Vintage steer a delay read pointer: a seam jump moves the pointer — check for clicks.
- Under a tempo map the song-sample position is `beat · local spb`, exact at a steady tempo.
- Audio-thread rules: no allocation, a few doubles per device.
- Factory presets with free LFOs render at a different phase; golden renders, if any, may shift.

## Open Questions

- None blocking.
