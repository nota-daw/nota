<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Implementation plan

## Constitution check

Issue #588 is approved. Keep tempo and meter independent on the same quarter-note timeline. Publish immutable meter and click data from the authoring side. The renderer reads the active snapshot without allocations, locks, file access or mutable editing state. Carry engine changes through the C ABI and the managed interop layer.

## Build order

1. Establish the region geometry and cover bar and beat conversions.
2. Integrate project authoring, undo, persistence and the transport. Expose the same region semantics to the editors.
3. Add the Time Signature Track, region-aware ruler and grids, and the native click scheduler.
4. Add pattern presets, per-region grid accents and custom sounds in the metronome popover. Import and decode sounds on the authoring side.
5. Document the controls and verify the supported themes, editing workflows and audio behavior.
