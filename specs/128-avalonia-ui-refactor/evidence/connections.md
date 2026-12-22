# 022 · Connection choices

Base 4e6ef9e68, implementation 75eb52151. Both device selectors used mutable
window-wide UID lists. The current selector now owns its snapshot and verifies
the selected UID is still connected before staging it. Row zero retains the
system default. Building the combo does not stage a device.

- SC-001 · ConnectionsTests.C1_StageBeforeApplyingOnce records the new UID before
  one apply, suppresses a repeat and permits the default. C2_CancelOrMissingRowKeepsWorkingDevice
  rejects cancellation, invalid rows and a disconnected UID without either callback.
  Tests use a fake device list. No hardware hot-plug was performed.
- SC-002 · AudioDeviceChoice owns the selection. PreferencesWindow still performs
  native staging and the audio restart, updates latency and rebuilds I/O mappings.
  Output pairs and controller mappings keep their immediate control-local handlers.
  The window releases AudioDeviceRestarted, gamepad activity and pad-list listeners
  on close and stops the feedback timers. Remote subscriptions already detach.
  Connection submission, Assistant, MCP and experimental preferences use their
  own service lifetimes and have no audio device selection policy.

No label, persistence schema or dependency changes.

The headless detail-selection process logged a native mutex diagnostic at shutdown
after its assertions. The platform script continued and an isolated repeat exited 0
without the diagnostic. The cause of this intermittent message remains unknown.

## Verification on macOS arm64

~~~text
100% tests passed out of 61
Passed!  - Failed:     0, Passed:   220, Skipped:     0, Total:   220, Duration: 90 ms - Nota.UnitTests.dll (net10.0)
SMOKE TEST PASSED
DEFAULT SCAN PATHS UPGRADE PASSED
Review src/managed/Nota.App/PreferencesWindow.AudioIo.cs
Review src/managed/Nota.App/PreferencesWindow.cs
Review src/managed/Nota.Presentation/Preferences/AudioDeviceChoice.cs
Delta SIZE|Nota.App:Nota.App.PreferencesWindow| 5366 -> 5360
Architecture: 13 keys, 0 above candidate limits
~~~
