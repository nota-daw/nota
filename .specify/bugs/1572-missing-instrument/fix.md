# Bug Fix: A missing plug-in instrument is replaced by Volt

- **Slug**: 1572-missing-instrument
- **Fixed**: 2027-01-01
- **Assessment**: ./assessment.md
- **Status**: applied

## Changes

| File | Change |
|------|--------|
| `modules/dsp/.../PluginContracts.h`, `modules/plugins/.../PluginHostImpl.{h,cpp}` | `createMissingInstrument` beside `createMissingEffect`; the name is read from the identifier when none is given |
| `modules/plugins/src/hosting/PluginInstrument.cpp` | Try again looks a missing plug-in up in the catalog, as `PluginEffect` does |
| `modules/devices/src/racks/RackState.cpp` | a rack keeps a hosted instrument or effect that isn't installed |
| `modules/engine` (`DeviceOps`, `TrackCollection`), `modules/c_abi` | `nota_engine_add_missing_plugin_instrument_track` |
| `Nota.Engine/TrackCollection.Editing.cs`, `Interop/NativeMethods.Devices.cs` | `AddMissingPluginInstrument` |
| `Nota.Infrastructure/Persistence/ProjectService.cs` | uses it in place of Volt and restores the state into it |
| `tests/pluginhost/*`, `tests/Nota.SmokeTest/MissingFilesTests.cs` | place, state, copy, Try again after a rescan; project round trip |
