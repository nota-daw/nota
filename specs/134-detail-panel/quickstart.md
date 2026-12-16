# Verification

1. With automatic opening off, close Detail and double-click unused space in an Arrangement or Session header. Check the requested track on Devices. Double-click the name to rename.
2. Select a MIDI clip, switch between Clip, Pattern and Devices, then open an audio clip. Check that icons remain consistent. Select Settings → Appearance → Detail panel tabs → Text and repeat.
3. With fresh settings and enough vertical space, Clip starts at 380 design units. Resize it, visit Devices and return, then relaunch. Check the chosen height. Double-click its top edge to reset.
4. Run the headless suites with `dotnet run --project tests/Nota.ModularUiTest -c Release -- --detail-selection` and `--appearance`. The first exercises actual pointer drags and reloads the settings file. The second counts writes and checks that the preferences pane follows external changes.
