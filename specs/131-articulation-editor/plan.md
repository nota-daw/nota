<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# Plan for #1266
## Technical context
Avalonia and .NET 10. Keep ArticulationMapManager responsible for working copies, selection and file operations. Extract composition into ArticulationEditorLayout in Nota.App. Use the existing palette, fields, pickers and translated labels.
## Constitution check
Issue #1266 verified. UI thread only, existing dependencies, no engine, ABI, playback or persistence changes. Keep the manager within its existing size ceiling.
## Design
Put library visibility and map metadata in a top strip. At compact widths use the same navigation space for either maps or articulations. Give the remaining space to paired fields, timing and ordered MIDI messages. Keep the footer outside the scroll area.
## Verification
Capture a real headless window with sample data at default and minimum sizes. Run the articulation smoke checks and architecture comparison. Check new strings and changelog.
