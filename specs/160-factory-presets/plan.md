# Implementation Plan: factory presets

**Branch**: `feat/160-factory-presets` | **Spec**: [spec.md](spec.md)

## Summary

Presets stay in code. `FactoryPresetCatalog` becomes a partial class; the new ones live in
`FactoryPresetCatalog.<Device>.cs` files, one compact line each, added after the existing ones
so nothing that exists moves or changes. A line is a name and a string of `param value` pairs
parsed at start-up by one helper, which refuses a duplicate name.

## Technical context

- Managed only (`Nota.Infrastructure`), no engine, ABI or audio-thread change.
- Effects with unit helpers (`Fl`, `Ph`, `Ch`, `Vo`, `Eq8`, `Forge`, `Lv`, `Pat`, ...) use them.
- Mosaic gets more rendered multisamples (`MosaicSources`), rendered on first use as today.
- `PresetDescriptors` gets an entry for any folder name outside its vocabulary.

## Verification

- Smoke test: parameters exist and are in range, names unique, counts per instrument; each
  applied preset is removed again (#1194).
- A render of every new preset through `PresetAudition` (the Browser's preview): level, peak and
  a spectral-temporal fingerprint compared within the device.

## Constitution check

No new dependency, AGPL headers on new files, audio thread and C ABI untouched.
