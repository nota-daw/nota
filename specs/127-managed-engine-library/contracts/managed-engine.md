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

## Compatibility adapter

Keep project and preset DTOs stable. Preserve ordering, device kinds, undo boundaries, sample provenance, saved/loaded note fields and all existing high-level outcomes at the application port. Keep user-facing policy in the DAW. For example, the library can report a rejected tempo change while the adapter preserves the app's existing no-op during active tempo automation. Tests must exercise adapter and standalone public API against the same native build.
