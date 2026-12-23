# Verify #978

Start Nota with default preferences on KDE Plasma Wayland and Plasma X11.
Check the window type in KWin's debug console. Expect native Wayland and X11
respectively. With X11 available, try an invalid WAYLAND_DISPLAY and expect X11.
Check CPU safe mode separately. In both sessions, perform the three cycles in
[the acceptance criteria](spec.md), minimize and reopen, then close via the
title bar. Record desktop version, backend and missing controls, if any.

## Observations on 2026-12-18

Tested under Ubuntu 24.04 ARM64 in Docker, KWin 5.27.11 with Breeze,
nested Wayland and X11 on Xvfb. No physical GPU or full Plasma shell.
The current branch's GraphicsStartup with Avalonia 12.2.2 in an isolated
window reported the following platform implementations.

| Session | Result |
| --- | --- |
| KWin Wayland with DISPLAY also set | Avalonia.Wayland.WindowImpl |
| X11 only | Avalonia.X11.X11Window |
| Missing Wayland socket with working X11 | Avalonia.X11.X11Window |
| Working Wayland and X11, --safe-graphics | Avalonia.X11.X11Window |

For the full UI check, built the v0.63.1 app with this branch's GraphicsStartup.cs
and Nota.App.csproj against the matching release's Linux engine. The development
branch has additional native APIs, so the release engine was used only with the
matching source. Verified Wayland traffic and X11 window properties separately.

- Both main windows completed three restore, maximize, F11 and F11 cycles.
  All three buttons remained visible after each cycle and close worked.
  Minimize also worked on X11 and in the isolated Wayland window.
- On first X11 launch the maximized frame was clipped at 1200 pixels on a
  1600-pixel display. Close was out of view. Restoring and maximizing cleared
  it. The next launch filled the display and showed all buttons. The exact
  minimize-only symptom was not observed. The cause remains unconfirmed.
- Repeat on the target Plasma desktop with a matching development engine
  before drawing conclusions about the intermittent report.
