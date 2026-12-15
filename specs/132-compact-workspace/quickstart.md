<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Validation for issue #1273

Run from a Visual Studio developer shell on Windows. Build the native library before the managed checks.

```powershell
pwsh scripts/build-win.ps1
dotnet run --project tests/Nota.ModularUiTest -c Release -- --compact-workspace
dotnet run --project tests/Nota.ModularUiTest -c Release -- --midi-toolbar
dotnet run --project tests/Nota.ModularUiTest -c Release -- --detail-selection
dotnet run --project tests/Nota.SmokeTest -c Release -- --meter
```

## What to verify

- Choose each mode with the arrow after Record and repeat from overflow. The check follows the choice. Opening the menu never arms recording.
- Open two MIDI clips, tab to the clip picker, and choose the second. Try Marquee and Lasso, shrink the window, then detach and reattach the editor. Audio clips retain their usual header.
- Right-click the metronome, set 32 clicks, change the last pad and save the preset. Restore the default and recall the preset. With a running audio device and stopped transport, preview and stop. Verify the position is unchanged.
- Open the DSP meter and inspect a graph point with the arrow keys. Pause, change the range and resume. Check that Reset history clears only the samples. Check the core grouping against the host and verify the audio callback is unavailable when the device is stopped.

Set NOTA_WORKSPACE_SHOTS to an output directory for headless screenshots. The test uses scratch settings and renders the monitor in all four built-in themes.
