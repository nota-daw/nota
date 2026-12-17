# Feature Specification — Native Modular View logic

**Branch** feat/native-modular-view · **Created** 2026-12-16 · **Issue** [#1301](https://github.com/nota-daw/nota/issues/1301)

## Nota Context

The primary area is the audio engine. Modular Track and Global, device cards, and project
persistence are consumers. See [architecture](../../ARCHITECTURE.md) and
[contributing](../../CONTRIBUTING.md).

## User Scenarios & Testing

### US1 — Edit CV cables consistently (P1)

A musician can patch and disconnect CV from Track or Global and undo a successful edit.
When a source, destination, or existing cable changes during an edit, the stale gesture
leaves the current patch intact and creates no history entry. Reapplying an existing
connection is a no-op. Test both views with a Macro, a Math A/B input, a Scope input, and
an effect parameter. Delete and replace an endpoint during an open gesture.

### US2 — Read the engine's signal (P2)

A musician sees the same Scope trace in a node and its floating window. Freeze holds the
same signal in both places while the time window and trigger remain adjustable. A device
card's waveform preview represents the device's waveform without advancing playback.
Test free and rising-edge-triggered Scope, Freeze, and a card with Sample & Hold.

### US3 — Reopen and render existing patches (P1)

A musician opens a saved project and retains its connections and modulation sound.
Test an older project with Master, nested racks, cross-track links, and Math/Scope chains.
Compare deterministic playback and offline renders after reload at several buffer sizes.

### Edge Cases

- A numeric track or modulator identifier is reused after undo or a project replacement.
- An existing Math/Scope cable changes while an inspector is open.
- History wraps or contains fewer samples than the requested Scope interval.
- The active view is hidden, detached, or switched between projects during playback.

## Requirements

- **FR-001** Track and Global MUST agree on valid CV patch operations and report stale edits
  without committing them.
- **FR-002** Topology reads MUST describe the active project consistently. A structural patch
  edit MUST publish as one undoable change.
- **FR-003** Displayed signal traces MUST come from the engine. A hidden view without a
  visible consumer MUST stop polling visual data.
- **FR-004** Project round trips MUST preserve supported links, including depth, mode and base
  values. Existing modulation timing, waveform values and dependency order MUST be preserved.
- **FR-005** The migration MUST use the existing project file format and supported routing
  model. Issue [#962](https://github.com/nota-daw/nota/issues/962) tracks changes to
  Math/Scope cycle policy.

### Key Entities

A patch endpoint identifies a track object and one of its ports. A cable joins two
endpoints. A Scope trace is a time window over a recorded signal. A held trace retains
recorded signal history for later display.

## Success Criteria

- **SC-001** A valid Math/Scope input edit creates one undo step. Every rejected or duplicate
  edit in the placement matrix creates zero undo steps.
- **SC-002** Fixed-input reference projects produce equivalent modulation and routing before
  and after migration, including on reopen and export.
- **SC-003** A Scope reports the same window and trigger state for matching requests from
  both host views, and hidden views add zero visualization reads.

## Assumptions

Delivery is incremental. Checked Math/Scope edits are the first slice, followed by
parameter CV and topology reads, Scope and device previews, and project-round-trip
verification. Playback timing and legacy cycle behavior are part of the compatibility
baseline throughout.

## Nota Compliance Checklist

- [x] Issue verified before repository edits.
- [x] Existing project format, audio-thread restrictions and C ABI boundary accounted for.
- [x] Smoke, C++ and desktop architecture checks included in the verification plan.
- [x] No new dependency required.
