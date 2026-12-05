# Research: Graphics rendering preferences

**Feature**: [spec.md](spec.md) · **Plan**: [plan.md](plan.md)

Checked against the Avalonia 12.1.4 assemblies in the NuGet cache (XML docs and reflection).

## R1 — What Avalonia lets Nota choose

- **Decision**: Use the per-platform options objects only:
  - Windows: `Win32PlatformOptions.RenderingMode` (`AngleEgl`, `Wgl`, `Vulkan`, `Software`),
    `CompositionMode` (`WinUIComposition`, `DirectComposition`, `LowLatencyDxgiSwapChain`,
    `RedirectionSurface`) and `GraphicsAdapterSelectionCallback`
    (`Func<IReadOnlyList<PlatformGraphicsDeviceAdapterDescription>, int>`).
  - Linux: `X11PlatformOptions.RenderingMode` (`Glx`, `Egl`, `Vulkan`, `Software`).
  - macOS: `AvaloniaNativePlatformOptions.RenderingMode` (`OpenGl`, `Metal`, `Software`).
- **Rationale**: These are the public, supported switches. All are lists Avalonia walks in order
  until one starts, which gives the fallback (FR-007) for free.
- **Alternatives considered**: `CustomPlatformGraphics` (own device creation): far more code and
  risk for no user gain. `SkiaOptions` and `ShouldRenderOnUIThread`: out of scope (issue #1172).

## R2 — Keeping Automatic identical to today (FR-002)

- **Decision**: With Automatic, Nota does not touch an option at all: no `.With<…PlatformOptions>()`
  value changes, so `UsePlatformDetect()` behaves exactly as now. For a specific choice, the list is
  built at start-up as *[choice] + the default list of a freshly constructed options object, without
  the choice + `Software`*, de-duplicated, with `Software` moved last.
- **Rationale**: Reading the defaults from a new options object at run time keeps working when a
  later Avalonia version changes its defaults. Nota hard-codes no default order.
- **Alternatives considered**: Hard-coding today's default lists. That breaks silently on an
  Avalonia update.

## R3 — Vulkan

- **Decision**: Offer Vulkan on Windows and Linux, labelled experimental.
- **Rationale**: `Avalonia.Vulkan.dll` ships inside the core `Avalonia` 12.1.4 package and the
  enum values exist in `Win32RenderingMode` and `X11RenderingMode`. No new dependency is needed, so
  no licence row. If the driver lacks Vulkan, the list falls through to the next method (R2).
- **Verify during implementation**: Nota starts with Vulkan chosen on a machine that has it. If
  Avalonia needs `VulkanOptions` registered to use it, add `.With(new VulkanOptions())` only when
  Vulkan is chosen. If it can't start at all on 12.1.4, drop Vulkan from the list and note it in
  the PR. The spec allows this (Assumptions).

## R4 — Picking the graphics card (Windows)

- **Decision**: `GraphicsAdapterSelectionCallback` receives only `Description` and `DeviceLuid`.
  To tell power-saving from high-performance, Nota asks DXGI:
  `CreateDXGIFactory2` → `IDXGIFactory6.EnumAdapterByGpuPreference(MINIMUM_POWER | HIGH_PERFORMANCE)`
  → the first adapter's LUID, then returns the index of the adapter with that LUID. If DXGI 1.6 is
  missing (old Windows 10), no adapter matches or anything throws, it returns the index Avalonia
  would have picked (0). This is a small, Windows-only, read-only COM interop file.
- **Rationale**: The DXGI GPU preference is the system's own definition of power-saving and
  high-performance, the same one Windows uses in Settings → Display → Graphics.
- **Constraint**: The callback is called only for `AngleEgl` with Direct3D 11. The Graphics card
  option is therefore enabled only when Rendering is Automatic or ANGLE (Direct3D) (spec FR-011,
  updated).
- **Alternatives considered**:
  - Guessing from the adapter name ("Intel", "Radeon Graphics"): fragile.
  - Writing the per-app preference to `HKCU\Software\Microsoft\DirectX\UserGpuPreferences`: that
    changes a system setting outside Nota and affects plug-in windows too.

## R5 — Frame presentation (Windows)

- **Decision**: Low latency puts `LowLatencyDxgiSwapChain` in front of the default
  `CompositionMode` list. Compatibility puts `RedirectionSurface` in front. Automatic leaves the
  list alone.
- **Rationale**: `CompositionMode` is a fallback list too. A mode the current setup can't use
  (for example low latency outside ANGLE) falls through to the default.

## R6 — Reading the choice before Avalonia starts (FR-008)

- **Decision**: In `Program.Main`, before `BuildAvaloniaApp()`, read settings.json from
  `NotaPaths.DataDir` with `System.Text.Json` (`JsonDocument`, only the three graphics fields).
  Hand the values to a pure resolver in `Nota.Application` (`GraphicsChoice.Resolve`), in the same
  style as `Accent.Resolve` and `Looks.Resolve`: unknown, malformed or foreign-OS values read as
  Automatic, and nothing is written.
- **Rationale**: This needs no Avalonia or DI, and avoids `SettingsService`'s constructor side
  effects (sample-folder repair and log lines). `NotaPaths` already holds the data folder,
  including `NOTA_DATA_DIR` for tests.
- **Alternatives considered**: Constructing `SettingsService` in `Main`. That works, but it
  duplicates the repair pass and its logging on every start.

## R7 — Safe graphics mode (FR-009)

- **Decision**: `--safe-graphics` in `args`, or `NOTA_SAFE_GRAPHICS` set to a non-empty value
  other than `0`, makes the start use the `Software` mode only on every platform. Saved settings
  are not read or written. The restart helper relaunches without arguments, so the next start is
  normal again.

## R8 — Detecting a start-up that never reached its window (FR-015)

- **Decision**: A marker file `DataDir/graphics-start.pending`:
  1. In `Main`, when the resolved choice is not all-Automatic and not safe mode, write the marker
     with the choice before Avalonia starts.
  2. Delete it when the splash window has rendered its first frame: on `Opened`, request one
     animation frame and delete in its callback. The splash is the first thing drawn, so a frame
     there proves the backend works.
  3. On the next start, if the marker exists: ignore the saved choice, reset the three fields to
     Automatic in settings.json (written once the settings service is up), delete the marker and
     queue a one-time notice naming the failed choice.
- **Rationale**: This catches crashes, hangs the user kills and driver failures alike, needs no
  watchdog process, and is a no-op on Automatic, as the spec requires.
- **Edge**: A start with Automatic never writes the marker, so a crash on Automatic triggers
  nothing (spec Edge Cases).

## R9 — Showing the method in use (FR-012)

- **Decision**: After the main window opens, ask its compositor
  (`ElementComposition.GetElementVisual(window).Compositor`) for `TryGetCompositionGpuInterop()`:
  - `null` means CPU drawing.
  - Otherwise the supported image-handle types tell Direct3D (ANGLE), OpenGL or Vulkan apart, and
    `DeviceLuid` is matched to an adapter name through DXGI (Windows; R4 interop).
  - Safe mode and the crash fallback (R8) are known to Nota itself.
- **Verify during implementation**: the exact handle-type names on each OS. If the method can't be
  told reliably, the line shows "GPU" or "CPU" plus the card name. FR-012 is a SHOULD.

## R10 — The one-time notice after a fallback

- **Decision**: Reuse the main window's launch-dialog path (it already shows recovery and other
  start-up messages once the window is up). A plain message names the failed choice and offers
  "Open Graphics settings", which calls `PreferencesWindow.ShowPage("Graphics")`.

## R11 — Where the page lives

- **Decision**: A new Preferences page "Graphics" in the General group, after Appearance, with a
  display/monitor glyph (reuse an existing `GlyphKind` if one fits, else add one). Its restart note
  and button reuse the Language page's pattern and `AppRestart`.
