# Bug Fix — AppImage shows the KDE Nota editor icon

- **Slug** `1436-appimage-icon`
- **Fixed** 2026-12-23
- **Assessment** [assessment.md](assessment.md)
- **Status** Applied

## Changes

The AppImage now ships `io.github.nota_daw.Nota.desktop`, which references the `notadaw` icon. Nota uses the same desktop ID for the Wayland app ID and X11 window class. The existing DAW artwork is used at the root of the image and in hicolor.

| File | Change |
|---|---|
| `scripts/package-linux.sh` | Package the new desktop entry and icon names. Set `StartupWMClass` for desktop launchers. |
| `src/managed/Nota.App/GraphicsStartup.cs` | Set the window identity on Wayland and X11, including automatic X11 fallback. |
| `CHANGELOG.md` | Record the desktop panel fix. |

## Deviation from the Assessment

The integrated-launch test returned the editor icon for `nota-daw` with that exact name in the launcher and icon file. Qt theme lookup can fall back to prefixes at dashes. The single-word icon name `notadaw` avoids Qt's dash fallback and Plasma's extension parsing. [Qt icon lookup](https://woboq.com/blog/qicon-reads-gtk-icon-cache-in-qt57.html)

## Verification

The Plasma task model provides the regression check. It compares the icon selected for the running DAW against the bundled PNG and the Breeze editor icon. Wayland protocol traffic and X11 window properties verify the platform IDs independently. Results are in [test.md](test.md).
