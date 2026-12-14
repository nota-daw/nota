<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Editor verification
Open Edit maps from the track inspector. Create or import a map, select an articulation and enter a keyswitch and CC. Move one above the other. Check the labels, values and send order. Collapse the library, resize and reopen it. Check that selection and pending edits survive. Save, reopen, export and revert. Check empty maps, assignment and unsaved-change prompts in light and dark themes.

## Automated checks on Windows
- `dotnet run --project tests/Nota.ModularUiTest -c Release -- --articulation-editor` runs the editor with an isolated project map. Set `NOTA_ART_SHOTS` to a scratch folder to capture all four themes, focused mode, the previous 920 × 640 default and minimum size.
- Run the Release smoke test with `--articulations` for map files, import, message order and playback.
- The editor checks passed for all 13 assertions and the smoke run passed 653 checks. Architecture report mode reported pre-existing size findings for ArrangementView and MainWindow.
