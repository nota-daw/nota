# Bug Assessment — AppImage shows the KDE Nota editor icon

- **Slug** `1436-appimage-icon`
- **Created** 2026-12-23
- **Source** [nota-daw/nota#1436](https://github.com/nota-daw/nota/issues/1436), fetched with `gh issue view` from the allowlisted host `github.com`.
- **Verdict** Valid
- **Severity** Low. The running DAW is misidentified in the Linux desktop shell.

## Report

The Nota DAW AppImage shows the icon of KDE's Nota text editor after launch. The exact AppImage version in the report is unknown.

## Reproduction

1. Launch the Linux AppImage on KDE Plasma with the Breeze icon theme.
2. Inspect the icon of the running task in the Plasma panel.
3. Check both direct launch and launch from a desktop entry. Repeat with the X11 fallback.

## Suspected Code Paths

- `scripts/package-linux.sh` packages the DAW artwork under `nota.png` and declares `Icon=nota`.
- `src/managed/Nota.App/GraphicsStartup.cs` uses Avalonia's default Wayland app ID and X11 window class. The packaged launcher is named `nota.desktop`.

## Root Cause

Plasma can find the AppImage's bundled launcher using the process's `APPDIR`. Its task manager checks the icon theme before loading artwork beside a bundled launcher. Breeze provides `nota.svg`, so the bundled launcher resolves to the editor icon. The installed launcher also needs a desktop entry ID that matches the window identity. Confidence is high based on the package contents and Plasma's lookup order. [Plasma task icon lookup](https://github.com/KDE/plasma-workspace/blob/Plasma/6.8/libtaskmanager/tasktools.cpp) · [KDE editor metadata](https://metadata.neon.kde.org/appstream/stable_noble/html/noble/main/metainfo/nota.html)

## Proposed Remediation

- Use `io.github.nota_daw.Nota.desktop` in the AppImage and `io.github.nota_daw.Nota` as the Wayland app ID and X11 window class. Declare the class in `StartupWMClass`. The ID is based on the project's `nota-daw.github.io` namespace. [Desktop entry naming](https://specifications.freedesktop.org/desktop-entry/1.4/file-naming.html)
- Use the icon name `nota-daw` in the desktop entry, at the root of the image, and in the hicolor icon directory. Plasma's search beside a bundled launcher treats a suffix after a dot as a filename extension, so the icon name uses a dash.
- Add an Unreleased entry in `CHANGELOG.md`.

## Verification

Validate the packaged desktop entry and icon files. Inspect the actual window identity and Plasma task icon for a direct AppImage launch and a launch through the desktop entry on Wayland and X11. Run the existing managed startup and architecture checks.

## Risks

Existing integrated launchers may retain the prior ID or cached icon until refreshed. Avalonia 12.2.2 cannot send an icon to a Wayland compositor through `Window.Icon`. An unintegrated AppImage relies on the desktop shell finding the bundled entry. KWin's window decoration and task switcher can resolve icons separately from Plasma's task manager.
