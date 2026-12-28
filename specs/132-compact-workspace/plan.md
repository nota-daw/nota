<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# Compact workspace implementation plan

## Summary and technical context
Keep recording commands in the Avalonia shell, reuse clip command sources and implement the click audition inside the existing audio path. Read diagnostics through focused Nota.Engine capabilities. Sample system counters in Nota.Infrastructure with a bounded UI history. Follow DESIGN.md and the issue previews.

## Constitution check
Issue #1273 confirmed. No dependencies, migrations or native types cross the managed boundary. C++20 callback work must remain bounded, allocation-free and lock-free. All UI strings use localization. Format changed native code and run the Windows build and focused regressions before delivery.

## Project structure
Nota.App hosts the controls, Nota.Infrastructure the OS counters, Nota.Engine and modules/c_abi the two diagnostics and audition contracts. Tests live in the existing managed test projects. Independent surfaces can proceed in parallel after the contracts are defined.
