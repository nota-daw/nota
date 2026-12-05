# Bug Assessment — VST2 editors open with a black window on Linux

- **Slug** `issue-1169`
- **Created** 2026-12-03
- **Source** [GitHub issue #1169](https://github.com/nota-daw/nota/issues/1169), fetched from the allowlisted host `github.com` and confirmed `approved`
- **Verdict** Valid
- **Severity** High. The editor window opens, but its controls are invisible.

## Reproduction

1. Launch Nota on Linux and add a VST2 plug-in to a track.
2. Open the plug-in editor.
3. The host window is visible with a black content area.

The same symptom occurs when opening a VST2 editor through Nota's C ABI on an isolated X11 server. The X11 window tree contains the top-level window without the expected embedded children, and the server reports errors for the destroyed window IDs during cleanup.

## Root cause

`PluginEditorWindow` adds `NativeEditorContainer` to an existing desktop peer, so JUCE reparents the XEmbed windows into that peer before the top-level window becomes visible. The subsequent `setAlwaysOnTop(true)` call triggers JUCE's remove-and-add fallback on X11. Removing the first desktop peer destroys its child windows, including the XEmbed windows that the native container still references. The replacement top-level peer can then show only the black background.

## Proposed remediation

- Apply the always-on-top setting in `PluginEditorWindow.cpp` before installing the editor content, so JUCE recreates the peer before it owns the XEmbed windows.
- Extend the native editor test in `test_pluginhost.cpp` to check that the native X11 parent survives and is mapped after opening and reopening. The Linux and FreeBSD test target uses the X11 development library already required by JUCE on those platforms.
- Repeat the VST2 render checks on Linux and run the native and managed smoke tests.
- Record the restored rendering in `CHANGELOG.md`. The process for opening a plug-in editor stays the same.

## Risks

All editor formats share the top-level window. The ordering change must preserve the window's initial size, visibility, and always-on-top behavior.
