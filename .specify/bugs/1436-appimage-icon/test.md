# Bug Verification — AppImage shows the KDE Nota editor icon

- **Slug** `1436-appimage-icon`
- **Tested** 2026-12-23
- **Assessment** [assessment.md](assessment.md)
- **Fix** [fix.md](fix.md)
- **Result** Verified in the Plasma task manager

## Reproduction and correction

On Fedora 45 with Plasma 6.8.3 and Breeze, the task model selected Breeze's `nota` icon for the previous AppDir. The final AppImage was built with the production AppDir assembly commands, a self-contained Release publish, and the cached AppImage tool and runtime.

A probe read the running task's icon through Plasma's task model and compared its rendered pixels with the DAW PNG and the Breeze editor icon. The installed launcher test used an isolated XDG data directory with the packaged desktop entry and icon. Its `Exec` was set to launch the new AppImage.

| Launch | Backend | Task icon | Window identity |
|---|---|---|---|
| AppImage directly | Native Wayland | DAW artwork | `xdg_toplevel.set_app_id("io.github.nota_daw.Nota")` |
| AppImage directly | XWayland via `--safe-graphics` | DAW artwork | `WM_CLASS` class `io.github.nota_daw.Nota` |
| Desktop entry | Native Wayland | DAW artwork | `xdg_toplevel.set_app_id("io.github.nota_daw.Nota")` |
| Desktop entry | XWayland via `--safe-graphics` | DAW artwork | `WM_CLASS` class `io.github.nota_daw.Nota` |

Installed launches resolved to `applications:io.github.nota_daw.Nota.desktop`. Direct launches resolved to the desktop entry bundled in the image.

## Checks

- `desktop-file-validate` passed. The root and installed desktop entries were identical, and both icon files matched the repository's DAW PNG.
- `bash -n scripts/package-linux.sh` and `git diff --check` passed.
- The architecture check for changes against `origin/develop` reported zero findings above the candidate limits.

## Coverage

The icon comparison covers the Plasma task manager. KWin's separate window decoration and Alt+Tab icon lookup for a direct, unintegrated Wayland launch remains outside this check.
