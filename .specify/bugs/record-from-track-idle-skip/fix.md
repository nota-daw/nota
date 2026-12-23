<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug fix for track-input recording losing idle blocks

- Slug — `record-from-track-idle-skip`
- Source — issue #1325

## Change

`modules/engine/src/render/RenderGraphExecutor.cpp`, `classifyLeaves`:

- New `recSource = (ctx.recSrc > 0 && t.id() == ctx.recSrc)` alongside `capturing`, with a comment stating the tap needs every block.
- The early inaudible skip (`!audible && !capturing && !feeding && !keying && !cueing && !keepEditorAlive`) now also requires `!recSource`, so a muted or solo-muted source track still renders into the record tap.
- `instrumentLeafCanSkip(ctx, t, li, capturing || recSource)` keeps an idle instrument leaf rendering while it is the record source.
- `w.tapRec = recSource` reuses the flag.

No other leaf classification changes: hybrid eligibility already excludes `recSrc`, and the tap itself is unchanged (panned post-fader scan into `internalQueue_`).

## Why

A skipped leaf never reaches the tap scan, so `internalQueue_` receives no frames for those blocks. `EngineRecording` drains what arrives and materialises the clip from those frames, so the take shortens by the skipped time and every later note lands early. Keeping the record-source leaf rendering (silence is just zeros) makes the take match the transport one-to-one.
