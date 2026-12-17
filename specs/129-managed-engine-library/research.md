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

## Device edit targets

`DeviceEditTarget` gets its engine and track from the owning rack or Rhythm instrument. It captures the current project generation, chain and slot, and native device identity. Each read or write validates the address through the serialized control path. A positional target rejects a different device at the same slot. Undo can restore the original device at the captured address, while a project reset retires the target even when the new project reuses track IDs. The same target covers audio effects and instruments in a Drum Rack nested in an Instrument Rack.

Top-level insert effects already have the retained `AudioEffect` identity. Top-level MIDI and instrument editors still have their separate paths. The engine uses native routing IDs and Rhythm effect lineage to validate positional edits. Persistence and controller mapping resolve saved addresses on the control thread.

The rack-chain API exposes hosted parameters separately from built-in parameters. `DeviceEditTarget` selects the parameter surface, checks identity before each edit, and returns hosted values in the normalized range. Modular Global and the rack parameter windows use this target. The rack's compact built-in effect controls and hosted editor launcher capture the same target when the card is built. Built-in macro mappings still use the rack's existing parameter range and map to the captured device's slot while the target remains current.

Instrument Rack and MIDI Effect Rack children use the same target for MIDI parameters and bypass. Generic rack instrument editors use it for normalized parameters and native plugin editor launch. Modular Global decodes the rack address when opening the target and checks its identity against the graph snapshot. Factory and user MIDI preset drops use this target for named parameters, including the legacy Chord, Length and Velocity conversion. The drop groups insertion and parameter edits into one undo step. Rack-child MIDI preset application supports named parameters, as before. The binary MIDI state APIs address track inserts.

The built-in effect editors and the generic parameter body use the chain target for interactive edits. `ChainAudioEffect` exposes defaults, flags, scope and waveform reads, text, actions, state capture and sidechain settings for the same identity. EQ-8 and Dynamic EQ-8 share the bound effect for band editing and their sidechain menus. EQ Match writes through the same target. Prism associates its tab state with the rack effect identity. MIDI Learn on these editors supports Instrument Racks, Audio Effect Racks, nested Drum Racks and Rhythm voices. The sidecar records the child position and track index. Legacy chain mappings with no saved child position cannot be resolved.

Strata exports audio from the captured chain effect, including recorded Rhythm voice effects. Its track insert watch follows a retained `AudioEffect` and its chain watch ends if the original device leaves the captured position. The bespoke audio-effect windows share the direct target for editing and preset application.

Rack child audio preset drops and the factory picker apply named or positional parameters through the explicit target. They preserve editor size, reset unnamed eligible parameters and retain the EQ-3 legacy range conversion. The instrument card bodies and structural rack presets use the paths below.

| Consumer | Proxy or encoded address use at the start of the device migration |
| --- | --- |
| `DeviceCards/Rack/RackCardView.cs` | Chain instrument, nested Drum Rack and Sampler editors, instrument and structural presets, and status callbacks. |
| `DeviceCards/Rack/RackCard.Chains.cs`, `RackCard.RightPanel.cs`, `IRackAccess.cs`, `MacroPanel.cs` | Chain preset save/apply, MIDI Learn for chain mute, solo, gain and rack gain, and a proxy type check for nested-rack macros. |
| `DeviceChainView.Clipboard.cs`, `GlobalDeviceAccess.cs`, `ModularGlobalGraph.cs` | Device focus after paste, parameter routing, nested-node construction, and shared rack access decode the rack family from a numeric address. |
| `MidiLearn.cs`, `Controllers/ControlApplier.cs`, `Nota.Application/Controllers/FocusedDevice.cs`, `RoleRouter.cs` | Controller pages and MIDI Learn encode or decode MIDI rack indices for chain parameters, macros and controls. |
| `Nota.Application/Twin/TwinPatterns.cs` | Proxy type checks decide whether a Twin is nested and its pattern can be dropped on a track. |
| `Nota.Mcp/Tools/MosaicTools.cs` | Wraps an instrument rack chain in a proxy before reading or editing its Mosaic instrument. |
| `Nota.Infrastructure/Persistence/PresetService.cs`, `PresetModel.cs` | Nested macro capture stores the legacy rack address. Drum Rack restore checks proxy types and creates a nested proxy before loading the content. |
| `Nota.Application/Engine/RackEngineProxies.cs`, `EngineContracts.cs`, `IAudioEngine.cs` | Translate encoded addresses and route legacy capability calls, including undo gestures and preset state. |

## Persistence and tool migration checkpoint

The project, preset and recovery stores expose application ports. Persistence binds their
operations to individual engine capabilities and maps IDs to the existing document fields.
`SampleProvenance` belongs to the project and clears its maps when the track collection
changes generation. Aurora restore uses scoped wavetable handles. Preset save takes an
explicit surface and slot, with the old numeric MIDI address decoded at the MCP boundary.

MCP dispatches on the existing authoring context and shares service registration with the
Assistant. Export binds its rendering workflow to the live engine at composition. Pending
parameter edits validate the captured device identity after plug-in loading, and stem jobs
carry the owning track and the original clip snapshot across the worker step.

The remaining facade dependencies are listed in
[`EngineDependencyAllowList.txt`](../../tests/Nota.SmokeTest/EngineDependencyAllowList.txt).
The main production consumers include the device chain, Modular view, controller and MIDI
Learn code, device insertion workflows, and desktop composition. Several smoke and Modular
UI fixtures still construct the compatibility adapter.
