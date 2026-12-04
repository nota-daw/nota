---

description: "Tasks: graphics rendering preferences"
---

# Tasks: Graphics rendering preferences

**Input**: Design documents from `/specs/121-graphics-rendering-prefs/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: The smoke test covers the pure parts (the plan's Testing line and Constitution IV). There
are no UI unit tests; manual checks follow [quickstart.md](quickstart.md).

**Organization**: Tasks are grouped by user story (spec.md: US1 safe start-up P1, US2 CPU/Automatic
choice P1, US3 specific GPU method P2, US4 Windows card and presentation P2, US5 method in use P3).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to

---

## Phase 1: Setup

- [X] T001 Add three settings fields to `src/managed/Nota.Application/Settings.cs`, next to `Language`, with doc comments in the file's style:
  - `GraphicsRendering`, `GraphicsCard` and `GraphicsPresentation`, all `string`, default `""`.
  - Allowed values per data-model.md. `""` = Automatic; an unknown value reads as Automatic.

---

## Phase 2: Foundational (blocks every story)

- [X] T002 [P] Create `src/managed/Nota.Application/Graphics/GraphicsChoice.cs` (SPDX header and a why-comment; spec 121):
  - Enums `GraphicsRendering { Automatic, Angle, Wgl, Metal, OpenGl, Egl, Glx, Vulkan, Cpu }`, `GraphicsCard { Automatic, PowerSaving, HighPerformance }` and `GraphicsPresentation { Automatic, LowLatency, Compatibility }`; an `enum GraphicsOs { Windows, MacOs, Linux }`.
  - `sealed record GraphicsChoice(Rendering, Card, Presentation, bool SafeMode)` with `IsAllAutomatic`.
  - `static GraphicsChoice Resolve(string? rendering, string? card, string? presentation, GraphicsOs os, bool safe)`. It is pure and never throws:
    - a value this OS doesn't offer means Automatic (Windows: angle/wgl/vulkan/cpu; macOS: metal/opengl/cpu; Linux: egl/glx/vulkan/cpu);
    - card and presentation off Windows mean Automatic;
    - card is honoured only when rendering is Automatic or Angle;
    - safe → `(Cpu, Automatic, Automatic, true)`.
  - `static IReadOnlyList<GraphicsRendering> Offered(GraphicsOs os)` in list order: Automatic, the GPU methods per data-model.md, Cpu.
  - Stable string ids: `ToId` / `FromId` with "", "angle", "wgl", "metal", "opengl", "egl", "glx", "vulkan", "cpu", "power-saving", "high-performance", "low-latency", "compatibility".
- [X] T003 [P] Add a generic, pure fallback-list builder to `GraphicsChoice.cs`: `static IReadOnlyList<T> FallbackList<T>(T chosen, IReadOnlyList<T> defaults, T software)`. It returns `[chosen] + defaults without chosen and software + [software]`, de-duplicated, with `software` last. When `chosen` equals `software`, it returns `[software]`.
- [X] T004 [P] Create `src/managed/Nota.Application/Graphics/GraphicsStartMarker.cs` (SPDX header, spec 121):
  - Pure file logic in a given folder:
    - `Write(dir, rendering, card, presentation)` writes one JSON line to `graphics-start.pending`;
    - `TryTake(dir, out values)` reads and deletes it, and returns false when it is absent or unreadable (an unreadable file is deleted too);
    - `Clear(dir)`.
  - Every method is best-effort and never throws.
- [X] T005 Add the safe-graphics switch to `GraphicsChoice.cs`: `static bool IsSafeSwitch(IEnumerable<string> args, string? env)`. It is true when an argument equals `--safe-graphics` (case-insensitive), or `env` is non-empty and not `"0"`.
- [X] T006 Add smoke checks in a new `tests/Nota.SmokeTest/GraphicsChoiceCheck.cs` (SPDX header), wired from `tests/Nota.SmokeTest/Program.cs` next to `RunAccent()`. They cover:
  - empty, valid, unknown and foreign-OS values for each OS;
  - card ignored under Wgl/Vulkan/Cpu and off Windows;
  - safe mode;
  - `Offered` order per OS;
  - `FallbackList`: Software last, no duplicates, `[Software]` for Cpu;
  - `IsSafeSwitch` cases;
  - the marker write → take → absent cycle in a temp folder, plus a garbage-content marker.
- [X] T007 Create `src/managed/Nota.App/GraphicsStartup.cs` (SPDX header and a why-comment; spec 121; no Avalonia types before `Apply`). It holds:
  - `static GraphicsStartup Read(string[] args)`, which:
    - works out the safe switch (args plus `NOTA_SAFE_GRAPHICS`);
    - reads `settings.json` in `NotaPaths.DataDir` with `JsonDocument` (only the three fields; a missing or corrupt file reads as all empty);
    - runs `GraphicsStartMarker.TryTake`. When a marker was found and not in safe mode, it ignores the saved values, sets `FellBackFrom` (the marker's values) and `ResetPending = true`;
    - resolves `GraphicsChoice` for the current OS. When not all-Automatic and not safe, it writes the marker.
  - The properties `Choice`, `FellBackFrom`, `ResetPending`.
  - `static GraphicsStartup Current`, set by `Read`.
- [X] T008 Add `AppBuilder Apply(AppBuilder b)` to `GraphicsStartup`. It returns `b` unchanged when `Choice.IsAllAutomatic`. Otherwise:
  - Windows: `.With(new Win32PlatformOptions { RenderingMode = FallbackList(mapped, new Win32PlatformOptions().RenderingMode, Software) })`.
  - Linux: the same with `X11PlatformOptions`.
  - macOS: the same with `AvaloniaNativePlatformOptions`.
  - Vulkan: if research R3 shows Avalonia needs it, also `.With(new VulkanOptions())`.
- [X] T009 Wire it into `src/managed/Nota.App/Program.cs`. `Main` calls `GraphicsStartup.Read(args)` before `BuildAvaloniaApp()`, and `BuildAvaloniaApp()` calls `.UsePlatformDetect()` then `GraphicsStartup.Current?.Apply(...)`, so the designer path (no `Read`) stays on defaults. Update the file's comments.
- [X] T010 Add marker clearing in `src/managed/Nota.App/App.axaml.cs`. When the splash window opens, request one animation frame; in its callback call `GraphicsStartMarker.Clear(NotaPaths.DataDir)` (research R8). Also, after the settings service is up and `GraphicsStartup.Current.ResetPending` is set, store `""` in the three settings fields and `Save()`.

**Checkpoint**: Hand-edited settings.json values change the backend after a restart, the safe switch works, and a killed start falls back. The UI is not built yet.

---

## Phase 3: User Story 1 — Start Nota when the graphics driver misbehaves (P1) 🎯 MVP

**Goal**: The safe switch and failed-start recovery work end to end, and the user is told.

**Independent Test**: quickstart.md rows 7, 8 and 9.

- [X] T011 [US1] Add texts to `src/managed/Nota.Application/Localization/en.json`: `graphics.fallback.title` ("Graphics settings were reset"), `graphics.fallback.body` (names the failed choice; "Nota started with automatic graphics."), `graphics.fallback.open` ("Open Graphics settings").
- [X] T012 [US1] Add the one-time notice to the main window's launch-dialog path (find where `PendingRecovery` and other launch dialogs are shown in `src/managed/Nota.App/MainWindow*.cs`). When `GraphicsStartup.Current.FellBackFrom` is set, show the notice with "Open Graphics settings" (`PreferencesWindow` → `ShowPage("Graphics")`) and OK. Reuse `ConfirmWindow` or the existing info-dialog helper.
- [X] T013 [US1] Log the effective choice once at start-up (method list, safe mode, fallback) through the app log, in `src/managed/Nota.App/App.axaml.cs`.

---

## Phase 4: User Story 2 — Choose CPU or Automatic in Preferences (P1)

**Goal**: The Graphics page exists with the Rendering list (Automatic and CPU at minimum), the restart note and the Restart button.

**Independent Test**: quickstart.md rows 1, 2 and 10.

- [X] T014 [US2] Register the page in `src/managed/Nota.App/PreferencesWindow.cs`:
  - `new Page("Graphics", Loc.T("preferences.graphics"), Loc.T("preferences.graphics_subtitle"), <glyph>)` in the General group, after Appearance;
  - use an existing display-like `GlyphKind`, or add one following the Glyph conventions (nota-design skill);
  - route the page id to a builder in the new partial.
- [X] T015 [US2] Create `src/managed/Nota.App/PreferencesWindow.Graphics.cs` (SPDX header and a why-comment; spec 121):
  - a Rendering dropdown fed by `GraphicsChoice.Offered(current OS)`, with localised labels; selecting saves `GraphicsRendering` immediately via `ISettingsService`;
  - the restart note and Restart button, copied in behaviour from `PreferencesWindow.Language.cs` (`AppRestart.CanRelaunch`, `Request()`, close the main window through its usual path), shown when the stored values differ from `GraphicsStartup.Current`'s values for this run;
  - in safe mode, an extra line.
  - Follow DESIGN.md and the form-row helpers used by other pages (`LabelCol`).
- [X] T016 [US2] Add the page texts to `en.json`: `preferences.graphics`, `preferences.graphics_subtitle`, `preferences.graphics.rendering`, the method labels (Automatic, ANGLE (Direct3D), OpenGL, Vulkan (experimental), Metal, EGL, GLX, CPU), `preferences.graphics.applies_after_restart`, `preferences.graphics.applies_next_start`, `preferences.graphics.safe_mode_active`. Reuse `preferences.language.restart` wording if a shared key exists.

---

## Phase 5: User Story 3 — Pick a specific GPU method (P2)

**Goal**: Every GPU method of the OS can be chosen and actually takes effect.

**Independent Test**: quickstart.md rows 3 and 4.

- [X] T017 [US3] In `GraphicsStartup.Apply`, map every method to its Avalonia enum (data-model.md mapping table) and confirm on Windows that ANGLE, OpenGL (WGL) and Vulkan each start. If Vulkan can't start on Avalonia 12.1.4 even on a capable machine, remove it from `Offered` and record that in research.md R3.
- [X] T018 [US3] Show "(experimental)" on Vulkan in the dropdown label (`PreferencesWindow.Graphics.cs`).

---

## Phase 6: User Story 4 — Windows: graphics card and frame presentation (P2)

**Goal**: Windows users can pick power-saving or high-performance graphics and the presentation mode.

**Independent Test**: quickstart.md rows 5 and 6.

- [X] T019 [P] [US4] Create `src/managed/Nota.App/GraphicsAdapters.cs` (SPDX header, `[SupportedOSPlatform("windows")]`), read-only DXGI interop:
  - `CreateDXGIFactory2` → `IDXGIFactory6.EnumAdapterByGpuPreference(0, preference)` → `IDXGIAdapter1.GetDesc1` LUID;
  - `static byte[]? PreferredLuid(bool highPerformance)` and `static string? NameForLuid(byte[] luid)`;
  - every failure returns null; COM objects are released.
- [X] T020 [US4] In `GraphicsStartup.Apply` (Windows):
  - when `Card != Automatic`, set `GraphicsAdapterSelectionCallback`: it returns the index of the adapter whose `DeviceLuid` matches `PreferredLuid(...)`, else 0;
  - when `Presentation != Automatic`, set `CompositionMode` = `FallbackList(LowLatencyDxgiSwapChain | RedirectionSurface, new Win32PlatformOptions().CompositionMode, RedirectionSurface)`, de-duplicated.
  - Note: Automatic for both still leaves the options untouched, so a choice of only card or only presentation must still construct `Win32PlatformOptions` with `RenderingMode` left at its default.
- [X] T021 [US4] Add the Graphics card and Frame presentation rows to `PreferencesWindow.Graphics.cs`, Windows only:
  - Graphics card is disabled with a hint unless Rendering is Automatic or ANGLE;
  - both save immediately;
  - add their texts to `en.json`.

---

## Phase 7: User Story 5 — See what Nota is drawing with (P3)

**Goal**: The page shows the method actually in use.

**Independent Test**: quickstart.md rows 1, 7 and 8, the In use line.

- [X] T022 [P] [US5] Create `src/managed/Nota.App/GraphicsInUse.cs` (SPDX header, spec 121):
  - after the main window opens, read `ElementComposition.GetElementVisual(main)?.Compositor.TryGetCompositionGpuInterop()`;
  - null → Cpu; otherwise infer Direct3D/OpenGL/Vulkan/Metal from the supported image-handle types, and the card name from `DeviceLuid` via `GraphicsAdapters.NameForLuid` on Windows;
  - Reason comes from `GraphicsStartup.Current`;
  - cache the result. If the handle types can't be told apart reliably, fall back to "GPU" (research R9).
- [X] T023 [US5] Add the read-only "In use" row to `PreferencesWindow.Graphics.cs` and its texts to `en.json`.

---

## Phase 8: Polish & cross-cutting

- [ ] T024 Run [quickstart.md](quickstart.md) rows 1–10 on Windows, and record results in the PR. Note which rows could not be run (macOS/Linux, two-GPU laptop).
- [ ] T025 Check that start-up time with default settings is unchanged (SC-002): compare time-to-main-window before and after on the same machine, three runs each.

### Nota closing tasks *(PR gates)*

- [ ] T026 Run `scripts/build-win.ps1` until native + managed + smoke test are green
- [X] T027 AGPL-3.0-only SPDX two-line header on every new source file (GraphicsChoice.cs, GraphicsStartMarker.cs, GraphicsStartup.cs, GraphicsAdapters.cs, GraphicsInUse.cs, PreferencesWindow.Graphics.cs, GraphicsChoiceCheck.cs)
- [X] T028 New dependency: N/A (Avalonia.Vulkan ships in the Avalonia package; DXGI is an OS component)
- [X] T029 `CHANGELOG.md` `[Unreleased]` → Added: the Preferences → Graphics page, `--safe-graphics`, and automatic recovery after a failed start
- [ ] T030 FEATURES.md via `nota-features`; the user manual (Preferences page and the safe-graphics troubleshooting note, EN + RU) via `nota-docs`; shortcuts N/A
- [X] T031 Engine behaviour change: N/A (the smoke test is extended for the pure logic in T006)
- [ ] T032 `/speckit-converge` reports Converged

---

## Dependencies & Execution Order

- Phase 1 (T001) → Phase 2 (T002–T010). T002, T003 and T004 are parallel; T005 follows T002; T006 follows T002–T005; T007–T010 run in order.
- US1 (T011–T013) needs Phase 2 only.
- US2 (T014–T016) needs Phase 2. T012's "Open Graphics settings" needs the page id from T014 (a no-op until then).
- US3 (T017–T018) needs US2's page.
- US4 (T019–T021): T019 is parallel with anything; T020 needs T008; T021 needs T015.
- US5 (T022–T023): T022 needs T019 for card names on Windows; T023 needs T015.
- Polish last.

## Parallel examples

- Phase 2: T002, T003 and T004 (separate files) together.
- After Phase 2: T011 (texts) with T019 (DXGI interop) with T022 (in-use detection).

## Implementation strategy

1. **MVP** = Phase 1–2 + US1 + US2 (Automatic/CPU list). That already rescues broken-driver machines and gives the everyday control.
2. Then US3 (all methods), US4 (Windows card and presentation), US5 (in-use line).
3. One PR for the whole feature (Constitution V; the issue is one change). Commit per phase.

## Phase 9: Convergence

- [ ] T033 Keep the unrelated `ArrangementShowMeterTrack` default change in `src/managed/Nota.Application/Settings.cs` out of this feature's commits (stage only the three graphics fields) per Constitution V (unrequested)
- [ ] T034 Add the Preferences → Graphics page and the `--safe-graphics` troubleshooting note to the user manual (EN + RU) in ../nota-docs via the `nota-docs` skill per Constitution VI (missing)
- [ ] T035 Measure time-to-main-window with default settings on this branch against `develop`, three runs each, and record the result per SC-002 (partial)
- [ ] T036 Check whether the "four indivisible VST3 jobs" render-pool timing check also fails on `develop` on this machine, so the build gate result can be attributed per Constitution IV (partial)
- [X] T037 Check the In use line under OpenGL (WGL) and Vulkan and, if it shows only "Graphics card", tell the methods apart in `src/managed/Nota.App/GraphicsInUse.cs` per FR-012 / research R9 (partial) — done: Vulkan→Direct3D and any GPU→CPU fallbacks are named; WGL vs ANGLE cannot be told apart on a machine without an OpenGL driver, so a WGL fallback shows only the API in use
- [X] T038 Hide the whole In use reason row in `src/managed/Nota.App/PreferencesWindow.Graphics.cs` when there is no reason, so it leaves no empty gap per contracts/preferences-page.md (partial)
- [ ] T039 Run quickstart rows 5 (two-GPU laptop) and the macOS / Linux rows on hardware that has them, or note them as unverified in the PR, per SC-003 (partial)

## Phase 10: Review follow-ups (PR #1174)

- [X] T040 Make the failed-start marker name the process that wrote it, and clear it only from that process's first frame, so a safe-mode run no longer erases a failed start's marker, in `src/managed/Nota.Application/Graphics/GraphicsStartMarker.cs` and `src/managed/Nota.App/GraphicsStartup.cs` per FR-015 (contradicts)
- [X] T041 Treat a marker whose process is still running as no failure, so a second copy of Nota launched while the first is opening does not reset the graphics settings, in `src/managed/Nota.Application/Graphics/GraphicsStartMarker.cs` per FR-015 (contradicts)
- [X] T042 Remove `NOTA_SAFE_GRAPHICS` from the restart helper's environment so Restart in Settings ends safe graphics mode, in `src/managed/Nota.App/AppRestart.cs` per FR-009 / FR-010 (contradicts)
- [X] T043 Read non-string graphics values in settings.json as Automatic without the settings service rejecting the whole file, via `src/managed/Nota.Application/Graphics/LenientStringConverter.cs` on the three fields in `src/managed/Nota.Application/Settings.cs` per FR-008 (partial)
- [X] T044 Cover T040–T043's data rules in `tests/Nota.SmokeTest/GraphicsChoiceCheck.cs` (marker ownership, live owner, older marker, lenient settings fields)
