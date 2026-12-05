# Implementation Plan: Graphics rendering preferences

**Branch**: `feat/graphics-rendering-prefs` | **Date**: 2026-12-04 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/121-graphics-rendering-prefs/spec.md`

**Issue**: [nota-daw/nota#1172](https://github.com/nota-daw/nota/issues/1172) (approved)

## Summary

A Preferences → Graphics page with three options, all read once in `Program.Main` before Avalonia
starts:
- **Rendering**: one list of Automatic, this OS's GPU methods, then CPU.
- **Graphics card** (Windows).
- **Frame presentation** (Windows).

The choices become Avalonia's per-platform fallback lists (`Win32PlatformOptions`,
`X11PlatformOptions`, `AvaloniaNativePlatformOptions`). Automatic leaves Avalonia untouched, and
CPU drawing (`Software`) is always last.

Safety comes from three pieces:
- A `--safe-graphics` / `NOTA_SAFE_GRAPHICS` switch.
- A start-up marker: a start with custom options that never drew a frame falls back to Automatic
  next time, with a one-time notice.
- A line on the page naming the method actually in use.

The audio engine is untouched. Details in [research.md](research.md).

## Nota: Read Before Planning

- **UI work** → [`DESIGN.md`](../../DESIGN.md) and the `nota-design` skill. The page reuses the
  Preferences form rows and the Language page's restart note.
- **Anything** → [`CONTRIBUTING.md`](../../CONTRIBUTING.md). No new dependency (R3).

## Technical Context

**Language/Version**: C# / .NET 10 (managed app only)

**Primary Dependencies**: Avalonia 12.1.4 (already used; Vulkan backend ships in the core package).
DXGI through a small Windows-only COM interop, OS component. No new package.

**Storage**: Three new string fields in `settings.json` (`Settings`, Nota.Application), plus a marker
file `graphics-start.pending` in `NotaPaths.DataDir`.

**Audio-Thread Impact**: None. This is UI start-up and Preferences only. No engine or C ABI change.

**Testing**: `tests/Nota.SmokeTest` covers the pure parts, as it already does for `Accent` and
`Looks`:
- settings → choice resolution (malformed, foreign-OS and safe-mode cases);
- choice → fallback-list building;
- marker logic, on a temp folder.

Manual checks on Windows, plus macOS and Linux where available, follow [quickstart.md](quickstart.md).

**Target Platform**: Windows 10/11, macOS, Linux (X11)

**Project Type**: desktop app

**Performance Goals**: Start-up time with defaults unchanged, within 5% (SC-002). Reading settings
early costs one small JSON parse.

**Constraints**:
- Nothing in `Main` may touch Avalonia before `BuildAvaloniaApp()`.
- A bad settings file must never stop the app starting (SC-005).

**Scale/Scope**: About 6 new files and 5 edited ones; one Preferences page.

## Constitution Check

| Principle | Status |
|---|---|
| 0. Approved issue | ✅ #1172 carries `approved`; scope held to the issue (SkiaOptions and render-on-UI-thread out) |
| I. Real-time audio safety | ✅ No audio-thread code touched |
| II. Boundary discipline | ✅ No native or C ABI change |
| III. Licensing hygiene | ✅ No new dependency; SPDX headers on new files |
| IV. Verification gate | ✅ `scripts/build-win.ps1` must pass; smoke test extended for the pure resolver, list builder and marker |
| V. One logical change | ✅ One feature, one PR |
| VI. Docs in sync | ✅ CHANGELOG `[Unreleased]`; nota-features and nota-docs (Preferences page, safe-graphics switch) |
| VII. Spec-first | ✅ This spec, plan and tasks |
| VIII. Rules not weakened | ✅ |
| IX. Native gates | n/a (no native code) |

Post-design re-check: still ✅. The DXGI interop is managed P/Invoke to an OS component inside
`Nota.App`, not a native engine change.

## Project Structure

### Documentation (this feature)

```text
specs/121-graphics-rendering-prefs/
├── spec.md
├── plan.md            # this file
├── research.md        # R1–R11
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── settings-and-cli.md   # settings.json fields, --safe-graphics, NOTA_SAFE_GRAPHICS, marker file
│   └── preferences-page.md   # the Graphics page: rows, states, texts
├── checklists/requirements.md
└── tasks.md           # /speckit-tasks
```

### Source Code (repository root)

```text
src/managed/
├── Nota.Application/
│   ├── Settings.cs                         # + GraphicsRendering, GraphicsCard, GraphicsPresentation
│   ├── Graphics/GraphicsChoice.cs          # NEW pure: enums, Resolve(settings, os, safe), IsAutomatic, Reset
│   ├── Graphics/GraphicsStartMarker.cs     # NEW pure-ish: write/read/delete the pending marker in a folder
│   └── Localization/en.json                # + preferences.graphics.* and graphics.fallback.* texts
├── Nota.App/
│   ├── Program.cs                          # read choice before Avalonia; marker; apply options
│   ├── GraphicsStartup.cs                  # NEW: early settings read, safe-mode switch, builds the Avalonia option lists
│   ├── GraphicsAdapters.cs         # NEW: DXGI GPU-preference lookup (Windows-only interop)
│   ├── GraphicsInUse.cs                    # NEW: what this run draws with (compositor GPU interop, safe/fallback flags)
│   ├── PreferencesWindow.cs                # + "Graphics" page in the General group
│   ├── PreferencesWindow.Graphics.cs       # NEW: the page
│   ├── App.axaml.cs                        # splash first frame → delete marker; apply a pending reset
│   └── MainWindow.* (launch dialogs)       # one-time fallback notice
tests/Nota.SmokeTest/                       # + graphics resolver / list builder / marker checks
CHANGELOG.md                                # [Unreleased] Added
```

**Structure Decision**: Pure decisions (what the settings mean, what list to build, the marker)
live in `Nota.Application`, so the smoke test covers them without a UI. Everything that touches
Avalonia or Windows APIs stays in `Nota.App`. This mirrors how `Accent`, `Looks` and the
interface language are split today.

## Complexity Tracking

None.
