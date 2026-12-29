# Plan · Take the phone host contract out of MainWindow

**Prerequisite**: [package 064](../064-tool-contracts/spec.md).

## Approach

| Part | From | To |
|---|---|---|
| IRemoteHost, the phone controls, focus, selection and theme records | Nota.Remote | `Nota.Application/Remote`, namespace `Nota.Application.Remote` |
| What a phone sees and does | MainWindow | `PhoneHost` in App. The window passes the view model, the arrangement and functions for views that open and close |
| The phone's colours and corners, with their cache | MainWindow | `PhoneLook` in App |
| Whether a script is running | `App.Services` in the window | `IScriptRuns`, implemented by ScriptHost, on MainWindowViewModel |

The view model gets IScriptRuns as a function. The scripting service is then still built when it was before, after the audio starts.

The window keeps the Remote button, its dot, the popup and the ticks. These read RemoteHub, which package 066 puts behind a port.

## Checks

The phone part of the smoke test, ExternalRefreshChecks on a real window with new checks for the host, the MIDI map, startup, window close, Assistant and Session grid checks, unit tests and the architecture check. No native, audio-thread or ABI edits.
