<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Research and decisions

## Move ownership of interop as well as the files

`Infrastructure/Interop` has 36 files with both bindings and DAW adapters. `NotaEngine.Tempo.cs` mixes raw declarations and wrapper logic. `Infrastructure/Audio/NativeEncoder.cs` and `Infrastructure/SampleStore/SampleLibraryIndex.cs` also call `NativeMethods` directly. Move those native operations behind engine APIs. `DeviceServices.cs` and `PluginCatalog.cs` implement app ports. Keep those responsibilities in infrastructure and delegate their engine calls to the library. Move the engine-specific `[DisableRuntimeMarshalling]` requirement to the library and audit the remaining infrastructure platform imports before deciding whether its copy can be removed.

The merged Domain cleanup `533e2b39` is the code baseline and contains 1,197 unique managed `nota_*` entry points across 18 sources. `git grep -n -E 'EntryPoint *= *"nota_' 533e2b39 -- src/managed` recovers the declaration inventory, including legacy imports outside `NativeMethods` partials. The full macOS build and smoke suites passed in CI mode for the Domain cleanup. The first extraction slice transfers 27 entry points covering creation/destruction, version/data-directory setup, transport, basic track and clip operations, note transfers and offline rendering. Both the new and legacy declarations now pin one shared `SafeHandle` per call. The owner drains active calls and destroys the engine on its authoring thread.

The final adapter uses public capability APIs and maps results to the existing application contract. Batch operations use caller-owned buffers and pooled or stack-allocated scratch space. The 1,197 baseline declarations, current imports, and native macOS exports were compared with `nm` and a source inventory. The architecture smoke test validates the dependency direction and keeps the interop types private.

`RememberSampleSource` and related maps in `NotaEngine.Tracks.cs` mingle engine asset IDs with `.nota/samples` and temp-file rules. Standard engine media operations and source information belong in `Nota.Engine`. Bundle provenance, visible names and recovery rules belong with the DAW adapter/persistence. Apply the same distinction to preset restore, plugin availability/logging and application scan policy.

## Use the existing ABI and expose C# capability objects

`Engine.h` already groups transport, tracks, mixer, session, preview and I/O in C++. Keep that vocabulary. Existing ABI imports cover the capabilities already used by the DAW. Map them to discoverable C# operations grouped by ownership. Where the current ABI only guarantees positional access, make position explicit in the managed API. This allows complete coverage with the current ABI and defers new native identity methods until a consumer has a verified requirement for them.

The engine resets numeric track IDs in `EngineLifecycle.cpp`. Audio effects expose a stable instance ID through `nota_track_device_id`. The routing ABI also exposes some instrument, MIDI effect and nested object IDs, but queries them by address and does not provide by-ID mutations. The clip `source_id` represents the source and can be shared. Use project generation for retained addresses and preserve position semantics where identity cannot be resolved safely.

## Preserve explicit runtime and portability semantics

`Nota.App` and `Nota.SmokeTest` copy RID/host-specific native libraries, siblings, and the scanner worker as required, using existing build properties. Retain their staging behavior until the replacement paths are verified. Test the managed library with an independent project and staged runtime of the same version. NuGet distribution and binding against arbitrary native versions are out of scope.

The ABI defines process-global data-directory setup before engine creation. Plugin pumps have platform thread requirements. Import job calls are serial, while audition exposes concurrent cancellation. These lifetimes and threading contracts remain explicit in the binding and are covered by adapter tests. Control-side application scheduling remains in its host.

## Keep one way to edit during migration

`IAudioEngine` serves App, Presentation, Infrastructure, Application, MCP and Remote. Replacing the contract everywhere together would couple the library extraction to feature redesign. Keep app contracts and a thin capability-sliced adapter, then remove `Infrastructure/Interop` after its implementation is fully routed through the library. Preserve app-layer serialization contracts where they exist, such as project `MeterMarker` and extended note fields. See [the ownership model](data-model.md).

## Delivery B call-site audit and decisions

An `rg -l '\bIAudioEngine\b' src/managed tests -g '*.cs'` audit found 230 production files and 11 test files with the symbol at planning time. The production files span App (134), Application (37), Infrastructure (18), MCP (32), Presentation (6) and Remote (3). The inventory must also cover concrete/static `NotaEngine` use. The main smoke suite has many concrete callers even when the file never mentions the interface.

| Evidence | Decision | Alternative considered |
| --- | --- | --- |
| `App.axaml.cs` registers both legacy types, and `MainWindowViewModel.Dispose()` currently disposes the engine. | Install one lifetime owner in the composition root and share its managed `Engine` during the migration. Keep the current dispatcher and pump semantics. | Letting each consumer construct or dispose its own live engine would split project state and conflict with plugin and audio lifetimes. |
| `RackEngineProxies.cs`, `CardSizeEngineProxy.cs` and rack/card access helpers encode nested addressing and view-specific size. | Move nested edits onto explicit targets and keep size overrides in Modular view state. | Recreating these effects with a universal proxy or replacement facade would continue to hide the real engine target and preserve the coupling being removed. |
| `ProjectService` and `PresetService` use saved document keys, sample bundle rules, and stable plugin/device identifiers. `NotaEngine.Aurora.cs` also keeps an opaque-token registry for the old port. | Keep document mapping and sample provenance with the project/media feature and pass `AuroraWavetable` objects with scoped ownership. | Serializing engine snapshots directly would bind the saved format to the managed API. |
| `EngineTools` and `ToolExecutor` dispatch edits, and `RemoteHub` drains a command queue on its UI tick. | Use the public capabilities inside those existing boundaries and retain external schema mapping and app orchestration there. | Direct engine calls from network or assistant workers would violate the serialized authoring contract. |

| Legacy call family | Destination |
| --- | --- |
| Bootstrap, plugin pumping and process version | Desktop composition root with `Engine` and `PluginHost`. |
| Play/stop, position, tempo, time signatures, count-in, loop and metronome | `Transport` and its owning view model. |
| Recording control, held notes, capture peaks and take recovery | `Recorder`, `Session`, and track take operations. |
| Master/cue gain, track faders, gestures and metering | `Mixer`, `Track` and `EditHistory`. |
| Tracks, clips, Arrangement, automation and modulation | `TrackCollection`, `ClipCollection`, `AutomationLanes`, `Session` and `ModulatorCollection`. |
| Instruments, effects, nested rack controls and parameters | `DeviceChain`, retained effects where supported, explicit rack/rhythm targets and app card state. |
| Audio/MIDI and gamepad enumeration, port events | `AudioIo`, `MidiIo`, `GamepadInput` with settings and UI notification policy at the owning feature. |
| Preview, import, audition, stream jobs, encoding and export | `Preview`, `AudioImport`, `AuditionRig`, `AudioMedia`, render/encoder capabilities and application workflows. |
| Plugin catalog, scan settings and editor queues | `PluginHost`, instance capabilities and application discovery policy. |
| Save/open, presets, undo policy, source paths and frozen state | Persistence boundaries map DTOs to engine capabilities. The project owns source provenance. |
| Tests | Owned standalone `Engine` for capability/ABI parity and workflow-specific doubles for app policy. |

The extraction's warmed `--mixundo` gesture measured zero allocated bytes over 1,000 values. The shared-engine adoption test also runs the existing count-in, tempo-follow and meter view-model cases against a real engine. Keep these tests runnable throughout #1246.
