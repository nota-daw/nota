# Contract: C ABI

## New

```c
/* Adds an instrument track with a SoundFont instrument (kind 21, specs/134). The instrument
 * starts empty (silent) until a state naming a file is set with
 * nota_track_instrument_set_state_undoable or the plugin-state setter. Returns the new
 * track id, or <= 0 on failure. Message thread. */
NOTA_API int32_t nota_engine_add_soundfont_track(NotaEngine* engine);
```

- Declared in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` next to
  `nota_engine_add_twin_track`; implemented in `c_abi/src/nota_engine_track.cpp` as
  `return addInstrumentOrZero(e, "soundfont");` — the registry creates the instrument by slug,
  so no engine-side `DeviceOps` method is needed.
- Managed: `NativeMethods.AddSoundFontTrack` in `Nota.Engine/Interop` only;
  `InstrumentKind.SoundFont => NativeMethods.AddSoundFontTrack(handle)` in
  `TrackCollection.Editing.cs`.
- Covered by the smoke test (constitution: new ABI surface is smoke-tested).

## Existing calls this feature relies on (no change)

| Purpose | Call |
|---|---|
| Set file / preset / params with undo | `nota_track_instrument_set_state_undoable` |
| Save / load the instrument | the plugin-state getter/setter used by `ProjectService` for built-ins (`GetPluginState(-1)` / `SetPluginState(-1, …)`) |
| Params (card, automation, controllers) | plugin param count / id / name / get / set |
| Status, progress, envelope for the card | `nota_track_instrument_scope` (telemetry layout: [data-model.md](../data-model.md#telemetry-scoperead-read-by-the-card-at-60-hz)) |
| Kind check | `nota_track_instrument_kind` → 21 |
| Swap a track's instrument to SoundFont | `TrySetBuiltinInstrument(21)` then state set (the existing "drop on an instrument track" path) |

## Not added (by design)

No SoundFont-specific status struct, preset-list call or load call: the preset list is read by
the managed `Sf2Header` from the file itself; status comes from telemetry; loading is a state
change ([research.md](../research.md) R2, R3).
