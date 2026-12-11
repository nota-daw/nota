<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Managed engine API contract

## Entry point and capability groups

`Nota.Engine.Engine` is an `IDisposable` owning instance. `Engine.Transport`, `Engine.Tracks`, `Engine.Mixer`, `Engine.Session`, `Engine.Recorder`, `Engine.Preview`, `Engine.Audio`, `Engine.Midi`, `Engine.History` and `Engine.Diagnostics` group operations around the corresponding C++ capabilities. Tracks expose clip and device operations through their collections; mixer and track operations expose the available routing, automation and modulation. Smaller capability types can share a source file when they have one responsibility. Keep process-level configuration, host pumping, catalog/scanner and device enumeration available without creating an engine instance. Use engine-owned types for import and audition jobs, and a separate media API for native codec and analysis operations.

The first usable slice has `new Engine()`, `Tracks.AddAudio()`, `Tracks.AddInstrument()` for the default synth, track clip creation and note editing, `Transport.Play()`, `Transport.Seek(beat)`, `Transport.TryGetSnapshot(out snapshot)` and an offline render operation taking a caller-owned interleaved buffer. A console process supplies the native runtime and can use this slice with no open audio device. Additional instrument creation operations migrate with the device capabilities. Use idiomatic C# naming and preserve the units and native capabilities understood by a C++ consumer.

## Identity, errors and lifetime

- Root capability objects operate on the owning engine. Retained instance addresses capture the project generation. See [the ownership model](../data-model.md) for positional operations and audio effect identity.
- `Try…` methods return `false` for expected absence. Provide explicit results for expected workflow outcomes such as unavailable or cancelled jobs. Unexpected native result-code failures use an engine-owned exception with operation and code. Use `ObjectDisposedException` after disposal and `InvalidOperationException` for expired retained references during mutation. The DAW adapter maps these results back to existing `IAudioEngine` conventions where they differ.
- Pin owned native resources for each complete operation, including worker operations. Use `SafeHandle` where release is thread-agnostic. Where native release has affinity, perform deterministic disposal on the required thread and prevent an automatic release on the wrong thread. Shutdown rejects new operations and cancels or drains in-flight owned work before releasing resources. Child capability wrappers never free the engine handle.
- Preserve the native authoring-thread requirements and document them on mutating capabilities. Run plugin hosting/pumping on its required thread, use serial access for an import job, and preserve concurrent cancellation for audition. Keep the existing render/poll modes and do not route hot reads or render buffers through a managed dispatcher. Resolve tracked device identity and mutate on the same serialized authoring path.
- Copy borrowed native strings before a subsequent call can invalidate them. Keep C ABI layouts, packing, sentinels and raw result codes in internal interop. Marshal buffers in batches and test field/size mapping before using layout-equivalent fast paths. The public C# surface exposes no native pointer or raw wire struct.

## Extraction compatibility adapter

Keep project and preset DTOs stable. Preserve ordering, device kinds, undo boundaries, sample provenance, saved/loaded note fields and all existing high-level outcomes at the application port. Keep user-facing policy in the DAW. For example, the library can report a rejected tempo change while the adapter preserves the app's existing no-op during active tempo automation. Tests must exercise adapter and standalone public API against the same native build.

## Direct application integration

| Boundary | Contract after Delivery B |
| --- | --- |
| Composition | The desktop composition root creates and owns one live `Engine`, after setting the process data directory. Windows and view models borrow it. Detached jobs retain their documented ownership and disposal path. |
| Engine capabilities | A consumer accepts the capability or entity it operates on. Larger workflows can accept `Engine` where they coordinate multiple capabilities. Library failures use `EngineException` and documented result values. The workflow at the application boundary decides how to present or recover from a failure. |
| Targets and snapshots | Bind to a retained engine object where identity is supported. A positional target carries its owning collection and position. Resolve it on the serialized control path. A queued edit carries enough project and target context to reject work after reset or after a reorder changes the selected object. Clear stale selections and reacquire current snapshots at refresh boundaries. |
| File storage | Project and preset DTOs keep their existing schemas, IDs, numeric values and defaults. Filesystem paths, bundle copies, recovery and display names belong to project and media workflows. Convert at serialization or input/output boundaries. |
| Application and protocol boundaries | Application services may expose workflow ports with independent responsibilities. MCP and Remote retain their existing tool and message contracts and scheduling. Layout state, localization, persistence and protocol representations remain with their consumers. |
| Removal checks | Source checks cover managed source, project references and test support. Assembly checks cover production dependency direction and absence of retired types. A compatibility-only re-export, forwarding class, dynamic proxy, test shim or DI alias counts as a remaining adapter. |

## Dependency and target discipline

- The composition root owns `Engine`. DAW feature code accepts the engine capability, entity or value it needs. `Engine` is allowed only in the composition root and named workflows that coordinate several capabilities; a dependency check enforces the list. Standalone library callers use `Engine` as their entry point.
- One explicit device-edit target carries the engine owner, project generation and track/chain/device address. Cards, controllers, MCP and persistence use it instead of reflection proxies, proxy type checks, synthetic-address arithmetic or `(trackId, chain, index)` tuples passed through UI code. Resolve the target on the serialized authoring thread before each mutation.
- Persistence owns a narrow capture/restore boundary. Project and preset DTOs are mapped to engine capabilities inside the workflow; the `Engine` root is not a parameter of serialization code.
- Migration allowlists for `IAudioEngine`, `Nota.Infrastructure.NotaEngine` and `Engine` shrink with every slice. Dual dependencies are transitional only; final code has none.
- Move the behavioral documentation with the declaration: thread affinity, control-thread serialization, UI-safe reads, tempo-automation no-ops, count-in, gesture and undo boundaries, and absence/failure results.
