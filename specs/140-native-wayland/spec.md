# Native Wayland startup

Issue [#978](https://github.com/nota-daw/nota/issues/978), 2026-12-18. Managed desktop startup.

## User scenarios and acceptance

### US1 (P1) Open Nota on Plasma
Given a compatible Wayland session with XWayland available, launching Nota normally
opens a native Wayland window with no settings change. Check the client type in KWin.

### US2 (P1) Keep X11 and graphics recovery usable
Given X11 alone or an unusable Wayland display with X11 available, the same launch
opens an X11 window. Explicit rendering choices and safe graphics must remain usable.

## Requirements

- FR-001 Prefer native Wayland automatically on compatible Linux desktops.
- FR-002 Fall back to X11 if Wayland is unavailable. Preserve other platforms.
- FR-003 Preserve explicit rendering and CPU recovery. Assume X11 is available
  for modes that require it. No new preferences or command line switches.
- FR-004 Check system decorations on both backends. The cause of disappearing
  buttons is unknown. Record any recurrence separately from backend selection.

## Success criteria

Both session types launch without intervention. In each, repeat maximize, restore,
enter and exit fullscreen three times. Minimize, maximize/restore and close must be
visible outside fullscreen and respond. Record observed results for each session.
No change to project data, audio, or plugin hosting.
