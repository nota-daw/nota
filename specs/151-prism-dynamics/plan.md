# Implementation Plan — Prism dynamics

**Branch** `feat/prism-dynamics` · 2026-12-24 · [Specification](spec.md)

## Summary

Extend kind 21 in place, keep its existing parameter map and use the shared device shell. Put direct dynamics editing and frequency splits on one page. Provide a distinct factory preset and four non-destructive macros.

## Nota references

Follow [architecture](../../ARCHITECTURE.md), [design](../../DESIGN.md), [contribution rules](../../CONTRIBUTING.md) and the [mockup](mockup.html).

## Technical Context

C++20 DSP, .NET 10, Avalonia and the existing C ABI on macOS, Linux and Windows. Reuse device parameters, the factory catalog and project serialization. Bind card gestures through the existing effect editing target. Use themed graph ink, localizable labels and the shared value editor. See [settings](data-model.md) and [gestures](contracts/editor.md).

**Audio-thread impact** Compute macro coefficients per block, glide trim and dynamics, accumulate fixed-size peak readings and publish atomically. No allocation, locks, I/O, graph mutation or added latency. Measure active Prism against the base release build.

## Constitution Check

Issue #70 and mockup precede this design. AR-4 to AR-7 remain intact, with no new dependencies, SDK exposure or ABI functions. Keep DSP files focused and formatted, use strict builds and include checks, run the smoke, desktop architecture and unit gates, and review rendered cards. No exceptions requested.

## Project Structure

- Native device and parameters in `src/native/nota.engine/modules/devices/src/effects/prism`.
- Device body and controls under `src/managed/Nota.App`, UI-independent mappings under `Nota.Presentation`, English in `Nota.Application` and factory settings in `Nota.Infrastructure`.
- Tests under `tests/Nota.SmokeTest` and `tests/Nota.UnitTests`. Extend the benchmark in `scripts/bench`. Update the changelog, feature inventory and manual.
- [Research](research.md) records decisions. [Quickstart](quickstart.md) covers verification.
