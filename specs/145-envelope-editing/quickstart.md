<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Quickstart: checking envelope editing

Build and run every gate: `pwsh scripts/build-win.ps1` (or `scripts/build.sh`). Focused runs:

```powershell
dotnet test tests/Nota.UnitTests -c Release --filter "FullyQualifiedName~Editing"
dotnet run --project tests/Nota.ModularUiTest -c Release -- --envelope-editing
dotnet run --project tests/Nota.SmokeTest -c Release -- --envelope-editing
```

By hand:

1. **Range**: show a track's automation, Shift-drag a range, drag inside it. It turns orange, stops
   at the limit, and is heard while playing. Undo once. Repeat and press Esc.
2. **Live envelope**: loop an audio clip, open Envelope, drag a point; the level follows before
   release. Repeat on a MIDI clip with Volume and Velocity.
3. **ADSR**: give a clip a release, Alt-drag its line in the Arrangement, open the ADSR tab and see
   the same curve and its Curve value. Double-click the line. Save, reopen and export.
