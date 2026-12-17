# Implementation Plan — Native Modular View logic

**Branch** feat/native-modular-view · **Date** 2026-12-16 · [Specification](spec.md)

## Summary

Move signal and patch authority behind the existing engine capabilities in reviewable
increments. The first implementation adds one checked operation for Math/Scope inputs
and migrates both canvas editors to it. Later increments cover device-parameter CV,
coherent topology reads, Scope trace preparation, device previews and project capture.

## Technical Context

C++20 engine, pure C ABI, .NET 10 `Nota.Engine` and Avalonia. Existing .nota bundles
and the existing routing graph provide storage and model. The first edit validates on
the message thread before cloning a track and publishing a graph. Scope presentation
reads run off the audio thread, with caller-owned buffers. Playback timing stays under
Transport. Verification uses CTest, the C ABI smoke suite, the headless Modular UI
suite and the architecture and performance gates on the supported desktop platforms.

## Constitution Check

Issue #1301 is open. Retain the immutable snapshot publication path, existing lock-free
audio transport, isolated native modules and internal managed interop. Use the existing
`ModulatorCollection` focused capability and `DeviceEditTarget` for device previews.
All new source files use standard headers. Run strict native builds, the header target,
ASan, clang-format, desktop architecture checks and applicable smoke tests. The
design adds no dependency, callback, audio-thread work or file-format field.

## Project Structure

- `modules/engine/src/automation/` owns CV and Scope rules.
- `modules/engine/include/nota/engine/` and `modules/c_abi/` expose checked operations.
- `Nota.Engine/Interop` owns native layout and imports. `ModulatorCollection` maps results.
- `Nota.App/ModularView*.cs` and `ModularGlobalGraph.cs` capture and render editor state.
- `Nota.Infrastructure/Persistence/ProjectService.cs` maps project records.
- `Nota.SmokeTest` verifies the same managed engine interface used by the desktop.

See [research](research.md), [data model](data-model.md), [contract](contracts/modular-engine.md),
and [verification](quickstart.md) for per-increment decisions.
