<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Quickstart: checking advanced envelope editing

Every gate: `pwsh scripts/build-win.ps1` (or `scripts/build.sh`). Focused runs:

```powershell
dotnet test tests/Nota.UnitTests -c Release --filter "FullyQualifiedName~Envelope"
dotnet run --project tests/Nota.ModularUiTest -c Release -- --envelope-editing
dotnet run --project tests/Nota.SmokeTest -c Release -- --envelope-editing
```

`NOTA_EDITOR_SHOTS=<folder>` saves a picture of each state in the UI run.

By hand, on an audio clip (Volume, Pan) and a MIDI clip (Velocity, Volume):

1. **Select and move**: frame four points, drag one. All move, a dashed line shows the old place,
   and at a limit the group stops with its shape. One undo.
2. **Keys**: Ctrl A, arrows, Shift + arrows, Delete, Esc. No clip or note changes.
3. **Reset**: Reset, then Reset pan envelope. Volume is untouched. One undo.
4. Later stories: the independent test of each in [`spec.md`](spec.md).
