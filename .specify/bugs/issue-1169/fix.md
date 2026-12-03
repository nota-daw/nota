# Bug Fix — VST2 editors open with a black window on Linux

- **Slug** `issue-1169`
- **Fixed** 2026-12-03
- **Assessment** [assessment.md](assessment.md)
- **Status** Applied

## Summary

Set the plugin editor window to always on top before installing the editor content. The X11 desktop peer can be recreated before the embedded native windows are attached.

## Changes

| File | Change |
|---|---|
| `src/native/nota.engine/modules/pluginhost/src/hosting/PluginEditorWindow.cpp` | Apply the window setting before embedding the editor. Rename the local resize flag to avoid shadowing JUCE's member. |
| `src/native/nota.engine/tests/test_pluginhost.cpp` | Check that the X11 parent passed to the native editor exists and is mapped during two open and close cycles. Check for an available X11 display before running the GUI cases. |
| `src/native/nota.engine/tests/CMakeLists.txt` | Link the test to X11 on Linux and FreeBSD. |
| `CHANGELOG.md` | Record restored VST2 editor rendering on Linux. |

## Local verification

The regression reproduced `BadWindow` before the fix and passed afterward on an isolated X11 server. Two real VST2 editors rendered through Nota's C ABI after the fix. All 12 native tests and strict compilation of the two changed C++ files passed. The manual's editor workflow requires no update.
