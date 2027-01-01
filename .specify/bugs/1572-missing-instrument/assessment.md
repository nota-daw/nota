# Bug Assessment: A missing plug-in instrument is replaced by Volt

- **Slug**: 1572-missing-instrument
- **Created**: 2027-01-01
- **Source**: https://github.com/nota-daw/nota/issues/1572 (host `github.com`, allowlisted)
- **Verdict**: valid
- **Severity**: high — permanent loss of a saved patch after an ordinary open and save

## Symptom

A project whose instrument plug-in isn't installed opens with an empty Volt on that track. The next save
drops the plug-in's identifier and state, so installing the plug-in later doesn't bring the sound back.
Expected: as for effects, the device keeps its place, identifier and state.

## Reproduction

1. Save a project whose instrument is a hosted plug-in.
2. Open and save it where the plug-in isn't installed.
3. Open that save where it is installed.

## Suspected Code Paths

- `ProjectService.ApplyDocument` — falls back to `AddInstrument(InstrumentKind.VoltSynth)`.
- `PluginHostImpl::createMissingEffect` — the placeholder exists for effects only.
- `PluginInstrument` — its load callback never looks a missing identifier up again.
- `RackCore::setState` (`RackState.cpp`) — a hosted instrument or effect the catalog doesn't have is
  rebuilt as nothing, and the next save of the rack drops it. Same loss, same cause.

## Root Cause Hypothesis

The placeholder of specs/155 was added for insert effects only. Confidence: high (read in the code).

## Proposed Remediation

**Preferred**: `createMissingInstrument` beside `createMissingEffect`, a C ABI entry that adds a track with
it, and the load path using it. `PluginInstrument` already renders silence, keeps `pendingState_` and
reports its identifier while it has no instance, so save, duplicate and undo need no new code. **Try again**
looks the identifier up anew, as for effects. Racks fall back to the same two placeholders.

**Alternative**: keep the identifier and state in managed code beside a Volt. Rejected: undo, duplicate and
track copy would lose them.

**Tests**: native host test (place, state, clone, Try again after a rescan, a rack round trip); smoke test
that opens, saves and compares a manifest naming a plug-in that doesn't exist.

## Risks & Considerations

- New pure virtual on `IPluginHost`: every implementation, test fakes included, must add it.
- The track is silent where it used to hold a playable Volt. The warning says so, and the card says
  that the plug-in isn't installed.
- No project format change: the manifest already has the identifier and state.
- A rack from a preset now shows a card for a plug-in that isn't installed instead of leaving it out.
