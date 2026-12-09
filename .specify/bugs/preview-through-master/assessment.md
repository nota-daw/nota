# Bug Assessment: Browser preview plays through the master track's effects, volume and pan

- **Slug**: preview-through-master
- **Created**: 2026-12-09
- **Source**: https://github.com/nota-daw/nota/issues/1226 (host: github.com, allowlisted)
- **Verdict**: valid
- **Severity**: medium

## Report (verbatim or summarized)

Issue #1226: previewing an audio file from the Browser plays it through the master track's
effect chain, master volume and master pan. With a +12 dB Utility on the master every
preview is 12 dB louder; a master EQ, reverb or limiter colours it the same way. Expected:
auditioning a file is independent of the project's master processing.

## Symptom

The audition voice is coloured and scaled by the master devices, master pan and master
fader. It should sound at the preview level only, whatever is on the master.

## Reproduction

1. New project.
2. Add a Utility with +12 dB gain to the master track.
3. In the Browser, click an audio sample to preview it.
4. The preview is 12 dB louder; bypassing the Utility brings it back to normal.

## Suspected Code Paths

- `src/native/nota.engine/modules/engine/src/render/RenderBlockLoop.cpp` `EngineRuntime::processBlock()` —
  `io_.renderPreview(out, numFrames)` runs before the master stage (`processMasterPiece` /
  `processMasterChain`), and the master fader `mv` is applied to the same buffer in the
  output loop.
- `src/native/nota.engine/modules/engine/src/io/AudioSessionManager.cpp` `IoOps::renderPreview()` —
  adds the voice into `out`; also ticks the preview epoch on every call, so it must keep
  running once per block.

## Root Cause Hypothesis

The preview is mixed into the main bus before the master section, so the master devices,
pan stage and fader process it together with the mix. Confidence: high (direct from code).

## Proposed Remediation

**Preferred**: in `processBlock`, move `io_.renderPreview` after the master chain. Because
the master fader is applied inside the output loop (together with the NaN guard, clamp and
meters), when a preview is playing first fold the fader into the buffer, add the preview,
and run the output loop at unity. With no preview playing the output loop is unchanged (perf
gate). The preview still passes through the output safety net and shows on the output meter
— it is part of what reaches the speakers.

**Alternatives**:
- Render the preview into a scratch buffer and add it inside the output loop: an extra
  buffer and a branch in the hot loop for every block.

**Files likely to change**:
- `src/native/nota.engine/modules/engine/src/render/RenderBlockLoop.cpp`
- `tests/Nota.SmokeTest/` (preview level with a master gain device)

**Tests to add or update**:
- Preview a constant buffer with a gain device and a non-unity master volume on the
  master; the output level equals the preview level.

## Risks & Considerations

- Offline render stops the preview, so bounces are unaffected.
- The Cue bus never carried the preview; unchanged.
- If a preview starts between the active check and `renderPreview`, one block of it is
  scaled by the fader — inaudible, self-correcting.

## Open Questions

- None.
