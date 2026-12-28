# Research: Unwarped audio keeps its place in time

Read in the code at `ffe01463`. Paths are under `src/native/nota.engine/modules/engine/src/`
unless they start with `src/` or `tests/`.

## R1. Where the shift comes from

`mixAudioClip` (`render/RenderAudioClips.cpp`) starts a clip at `startBeat * samplesPerBeat` and
plays it at the sample's own rate. `EngineRuntime::setBpm` (`core/EngineTransport.cpp`) changes the
tempo and leaves `startBeat` alone. The playhead of a flat tempo is counted in samples and does not
move on a BPM change, so a clip that keeps its seconds also plays on without a jump.

## R2. How to keep the time

- **Decision**: keep beats as the stored position, and on a flat BPM change multiply it by
  `newBpm / oldBpm` for every arrangement clip with Warp off.
- **Rationale**: `deriveTempoMap` (`core/EngineHistory.cpp`) already does this for the Tempo lane.
  Editing, drawing, indexing and saving all read beats, so none of them changes.
- **Rejected**: a stored start in seconds (a second position to keep in step in every edit);
  `retainedTiming` on every clip (it also freezes warped clips, and any edit of the clip drops it).

## R3. Which BPM a set of positions belongs to

- **Problem**: undo restores positions written at another BPM. The BPM is not in the undo history,
  so nothing says how to convert them.
- **Decision**: the graph carries `flatBpm`, the BPM its positions are for. A publish stamps it. A
  restored graph whose `flatBpm` differs from the current BPM is copied and converted.
- **Rationale**: one number covers undo, redo and take retry. Undo at an unchanged BPM does one
  comparison and copies nothing, which the edit performance gate relies on.
- **Rejected**: putting BPM changes into undo. It is a visible behaviour change and out of scope.

## R4. Tempo and positions reaching the audio thread together

- **Problem**: today the BPM goes through the command queue and the graph through its own swap. A
  block could play new positions at the old tempo, or the reverse: a click on every step of a drag.
- **Decision**: while no Tempo lane leads or is held, the transport takes its BPM from the graph's
  `flatBpm` at the start of the block. `setBpm` then publishes the graph and sends no command.
- **Rationale**: the graph is one snapshot (AR-5), and specs/146 passes the held BPM at the same
  point. The audio thread gains one comparison.
- **Rejected**: keeping the command and publishing right after it: the gap stays.

## R5. Repeated changes

- **Decision**: convert from the current position each time; keep no separate anchor.
- **Rationale**: each step adds a relative error near 1e-16. After 100 changes that is far below one
  audio sample in an hour-long project (SC-002). The value after a return may differ from the first
  in its last digits, so tests and comparisons use a tolerance, as the existing ones do.

## R6. What else on a clip is counted in beats

- The clip's volume and pan envelopes and its ADSR are in clip-local beats, so after a BPM change
  they slide against the sound (FR-004). **Decision**: scale them with the start.
- Edge fades and the source range are in samples. Nothing to do.
- An edit of the Tempo lane does not scale envelopes today. Under a curved tempo that is not one
  factor; it is a separate defect and stays out of this change.

## R7. Takes

`placeTakesForTempo` keeps a take's origin on its beat and lays its sections out from there.
**Decision**: scale the take's origin and its beats per frame in the same step. Sections still on
their take, and sections moved by hand, then move by the same factor, and that function finds
nothing left to do.

## R8. Recording across a BPM change

A linear take lands at `audioRecordStartBeat_`, a beat of the old tempo. **Decision**: scale it in
`setBpm` as well, but only while a linear audio take is recorded into the arrangement. Session
takes read the same value as an elapsed count and must not see it move. A loop recording stays on
the loop, which is musical, and MIDI recording keeps its own beats.

## R9. Freeze

A frozen track is read by beat, so a BPM change plays it faster or slower, with its pitch. The
time-mapping edit already has a way to hold it in seconds (`FrozenTiming::playbackBpm`).
**Decision**: use it for audio tracks whose clips all have Warp off. Mixed tracks stay as they are.
The saved frozen audio already includes this value, so the project format does not change.

## R10. The take-over of specs/146

While a hand leads over the Tempo lane, `Graph::tempoHeld` is set. **Decision**: `setBpm` skips the
conversion then, and `flatBpm` is ignored (FR-011).

## R11. Who changes the BPM

The BPM field, tap tempo, MIDI Learn, Remote, the assistant, scripts and scenes
(`SessionOps::applySceneTempo`) all end in `EngineRuntime::setBpm`: one place to change. A project
load sets the BPM before it adds any clip (`ProjectService`), so nothing moves on open.

## R12. Redraw

`MainWindow` already refreshes the timeline on every BPM change, so FR-009 needs a check, not code.
