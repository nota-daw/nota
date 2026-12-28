<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Articulation keyboard fixes

- Slug 1270
- Fixed 2026-12-15
- Assessment [assessment.md](assessment.md)
- Status applied

## Summary and changes

| File | Change | Notes |
|---|---|---|
| ArticulationEditorLayout.cs | Make MapLibrary focusable and a tab stop | Only this toggle overrides the theme |
| ArticulationEditorLayout.cs | Close help without consuming Escape | Numeric handlers restore the displayed value before blur |
| ArticulationEditorChecks.cs | Exercise both keyboard paths | Uses the headless editor |

## Tests added and local verification

Running `dotnet run --project tests/Nota.ModularUiTest -c Release --no-restore -- --articulation-editor` produced five failing assertions before the fix. All 20 passed afterward, including Space in both directions and Escape in both field types.

## Deviations and follow-ups

None.
