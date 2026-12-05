# Feature Specification: Graphics rendering preferences

**Feature Branch**: `feat/graphics-rendering-prefs`

**Created**: 2026-12-04

**Status**: Draft

**Input**: User description: "Graphics rendering preferences (issue nota-daw/nota#1172, approved). Add a Graphics section to Preferences, applied after restart: (1) Rendering: Automatic / GPU / CPU; (2) advanced Graphics API per OS; (3) Windows graphics card: Automatic / Power saving / High performance; (4) Windows frame presentation: Automatic / Low latency / Compatibility. Safety: CPU drawing always the last fallback; a --safe-graphics switch forces CPU drawing; the setting is read before the UI starts; the UI marks 'applies after restart'; nice to have: show the active backend. Out of scope: renderer tuning knobs, render-on-UI-thread, changing the defaults."

**Issue**: [nota-daw/nota#1172](https://github.com/nota-daw/nota/issues/1172) (approved)

## Clarifications

### Session 2026-12-04

- Q: What happens after a start-up with custom graphics options crashes before its window appears? → A: The next start uses Automatic (today's defaults), resets the options to Automatic and tells the user once (FR-015).
- Q: Should Rendering (Automatic/GPU/CPU) and Graphics API be two options or one list? → A: One Rendering list: Automatic, this OS's GPU methods, CPU (a separate "GPU" value would duplicate Automatic).

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [ ] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

Precedent in the app: the interface language (spec 068) is also fixed for a run, read at
start-up and applied after a restart, with a "Restart" button where Nota can start itself again.
This feature follows the same pattern.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Start Nota on a machine whose graphics driver misbehaves (Priority: P1)

A musician's GPU driver is old or broken: Nota opens to a black window, flickers or closes at
start-up. They start Nota in safe graphics mode (a documented command-line switch or environment
variable), which draws with the CPU whatever is saved. Nota opens, and they can switch Rendering to
CPU in Preferences so normal starts work from then on.

**Why this priority**: Without it the user is locked out of the app entirely, which also locks them out
of every other preference. It is the safety net the rest of the feature relies on.

**Independent Test**: Start Nota with the safe-graphics switch on a machine where GPU drawing is set
(or broken). Nota opens and draws with the CPU, and the saved preference is left untouched.

**Acceptance Scenarios**:

1. **Given** any saved graphics preference, **When** Nota is started with the safe-graphics switch, **Then** it draws with the CPU and the saved preference is unchanged.
2. **Given** Rendering is set to CPU, **When** Nota starts normally, **Then** it draws with the CPU.
3. **Given** the chosen GPU drawing method cannot start on this machine, **When** Nota starts, **Then** it falls back to the next working method and finally to CPU drawing instead of showing a blank window.
4. **Given** the previous start with non-Automatic graphics options crashed before its window appeared, **When** Nota starts again normally, **Then** it starts with Automatic (today's defaults), the graphics options read Automatic, and a one-time notice says which choice failed.

---

### User Story 2 - Choose CPU or automatic drawing in Preferences (Priority: P1)

The user opens Preferences → Graphics and picks from the one Rendering list: Automatic (today's
behaviour, GPU first) or CPU. A note says the change applies after a restart, with a Restart button where Nota can start
itself again (as for the interface language).

**Why this priority**: This is the core, everyday control that the issue asks for.

**Independent Test**: Change Rendering to CPU, restart and confirm CPU drawing is in use. Change it back
to Automatic and confirm the original behaviour returns.

**Acceptance Scenarios**:

1. **Given** a fresh install, **When** the user opens Preferences → Graphics, **Then** every option reads Automatic and Nota behaves exactly as before this feature.
2. **Given** the user changes any graphics option, **When** they look at the page, **Then** they see that it applies after restart and, where Nota can relaunch itself, a Restart button.
3. **Given** the user presses Restart with unsaved project changes, **When** the unsaved-changes prompt appears and they cancel, **Then** Nota does not restart.

---

### User Story 3 - Pick a specific GPU method (advanced) (Priority: P2)

A user troubleshooting glitches picks a specific GPU method from the same Rendering list, which sits
between Automatic and CPU and shows only what this operating system offers: on Windows ANGLE
(Direct3D), OpenGL or Vulkan (experimental); on macOS Metal or OpenGL; on Linux EGL, GLX or
Vulkan (experimental).

**Why this priority**: Useful for troubleshooting and support, but most users never need it.

**Independent Test**: On each OS, pick a non-default method, restart and confirm (through the active
method line, Story 5) that it is in use.

**Acceptance Scenarios**:

1. **Given** Windows, **When** the user opens the Rendering list, **Then** it offers Automatic, ANGLE (Direct3D), OpenGL, Vulkan (experimental) and CPU, and nothing from other operating systems.
2. **Given** an experimental method is chosen, **When** the user reads the option, **Then** it is clearly labelled experimental.

---

### User Story 4 - Windows: choose the graphics card and frame presentation (Priority: P2)

On a Windows laptop with integrated and dedicated graphics, the user picks Graphics card:
Automatic, Power saving or High performance. A user who sees the playhead or meters stutter tries
Frame presentation: Automatic, Low latency or Compatibility.

**Why this priority**: These options address real Windows complaints (battery life, display stutter)
but apply to one platform only.

**Independent Test**: On a two-GPU Windows machine, pick High performance, restart and confirm the
dedicated card is used. Pick Low latency and confirm Nota starts and draws normally.

**Acceptance Scenarios**:

1. **Given** macOS or Linux, **When** the user opens Preferences → Graphics, **Then** the Graphics card and Frame presentation options are not shown.
2. **Given** a machine with one graphics card, **When** the user picks Power saving or High performance, **Then** Nota uses that one card and starts normally.
3. **Given** Rendering is CPU, **When** the user looks at Graphics card and Frame presentation, **Then** Graphics card is disabled.

---

### User Story 5 - See what Nota is actually drawing with (Priority: P3)

The Graphics page shows a read-only line with the drawing method in use for this run (for example
"In use: ANGLE (Direct3D) on NVIDIA GeForce …" or "In use: CPU, safe graphics mode"). It helps the
user, and a support conversation, tell whether a fallback happened.

**Why this priority**: Nice to have (stated so in the issue); it makes the other stories verifiable.

**Independent Test**: Start in safe graphics mode and confirm the line says CPU and safe mode.

**Acceptance Scenarios**:

1. **Given** the saved choice could not start and Nota fell back, **When** the user opens the page, **Then** the line shows the method actually in use, not the saved one.

---

### Edge Cases

- settings.json is missing, unreadable or holds an unknown or malformed graphics value: Nota uses
  Automatic for that option and starts normally, without an error dialog.
- A preference saved on one OS (synced or copied settings folder) names a method another OS lacks:
  Automatic is used for that option on this OS, and the saved value is left untouched.
- Every GPU method fails: CPU drawing is used.
- A start-up with non-Automatic graphics options never reaches its first window (crash, hang that
  the user kills, driver failure): the next start ignores the saved choice, starts with Automatic
  (today's defaults), resets the saved graphics options to Automatic and tells the user once why
  (FR-015).
- A start-up already on Automatic never reaches its first window: nothing changes automatically;
  the user recovers with the safe-graphics switch.
- The chosen method crashes later, after the window has appeared: not treated as a failed start;
  the user can change the option in Preferences or use the safe-graphics switch.
- A development run (`dotnet run`) cannot relaunch itself: the page says the change applies the
  next time Nota starts, as the language page does.
- Safe-graphics mode is active and the user changes graphics options: the changes are saved for
  the next normal start, and the page says safe graphics mode is active for this run.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Preferences MUST have a Graphics page with the options Rendering, and on Windows only
  Graphics card and Frame presentation. Each option defaults to Automatic.
- **FR-002**: With every option on Automatic, Nota MUST behave exactly as it does today (same drawing
  methods, in the same order of preference).
- **FR-003**: Rendering MUST be one list: Automatic, then the GPU methods this OS offers, then CPU.
  Automatic keeps today's order of methods. CPU draws with the processor only. A specific GPU
  method is tried first, followed by the Automatic order.
- **FR-004**: The GPU methods listed MUST be only those this OS offers (Windows: ANGLE (Direct3D),
  OpenGL, Vulkan; macOS: Metal, OpenGL; Linux: EGL, GLX, Vulkan), and Vulkan MUST be labelled
  experimental.
- **FR-005**: Graphics card (Windows) MUST offer Automatic, Power saving and High performance.
- **FR-006**: Frame presentation (Windows) MUST offer Automatic, Low latency and Compatibility.
- **FR-007**: CPU drawing MUST always remain the last fallback, whatever the user chose, so that a
  method that cannot start never leaves a blank window.
- **FR-008**: The graphics preferences MUST be read at start-up, before any window is created. A
  missing, unreadable or unknown value MUST mean Automatic for that option.
- **FR-009**: A safe-graphics switch, available both as a command-line flag (`--safe-graphics`) and as
  an environment variable, MUST force CPU drawing for that run, ignore the saved graphics preferences
  and leave them unchanged.
- **FR-010**: Changes MUST be saved immediately and take effect at the next start. The page MUST
  say so, and offer a Restart button where Nota can relaunch itself, using the same restart flow as
  the interface language, including the unsaved-changes prompt.
- **FR-011**: Options that have no effect under the current Rendering choice (Graphics card
  under anything but Automatic and ANGLE (Direct3D), the only method that can pick a card) MUST be disabled, not hidden.
- **FR-012**: The page SHOULD show the drawing method actually in use for this run, including when a
  fallback happened or safe-graphics mode is on.
- **FR-013**: All new text MUST be localisable, like the rest of Preferences.
- **FR-014**: The feature MUST NOT touch the audio engine or the audio thread.
- **FR-015**: Nota MUST record when a start-up with non-Automatic graphics options did not reach its
  first window. On the next start it MUST use Automatic for all graphics options, save them as
  Automatic, and show the user a one-time notice naming the choice that failed and pointing to
  Preferences → Graphics. A start on Automatic, or in safe-graphics mode, MUST NOT trigger this.

### Key Entities

- **Graphics preferences**: three values stored with the other app settings: Rendering
  (Automatic, one GPU method of this OS, or CPU), Graphics card
  (Automatic/Power saving/High performance) and Frame presentation (Automatic/Low latency/Compatibility).
  Each value is per machine and survives updates.
- **Active drawing method**: for this run, what was actually used: method, graphics card (when
  known), and whether safe-graphics mode or a fallback decided it. Not saved.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: On a machine whose GPU drawing fails at start-up, a user can get Nota open by using
  the documented safe-graphics switch, in one attempt.
- **SC-002**: With default settings, start-up and drawing are indistinguishable from the previous
  release: same method in use, start-up time within 5%.
- **SC-003**: Each of the 3 options, set to each of its values on its supported OS, results after
  one restart in Nota starting with a visible, working window; in 100% of cases a method that
  cannot start falls back to the next.
- **SC-004**: A user can find and change the rendering mode in Preferences and restart in under
  30 seconds.
- **SC-005**: Malformed or foreign graphics values in the settings file never prevent Nota from
  starting (0 failures across the edge-case set above).

## Assumptions

- The graphics preferences are stored in the existing settings file (settings.json) alongside the
  other preferences, and read directly from it at start-up, before the UI starts.
- The Restart flow and wording reuse the interface-language precedent (spec 068): "applies after
  restart" with a Restart button, or "applies the next time Nota starts" where relaunch is not possible.
- The environment variable for safe graphics mode is named `NOTA_SAFE_GRAPHICS` (any non-empty
  value other than `0` turns it on).
- "Power saving" and "High performance" pick, respectively, the integrated and the dedicated
  graphics card when the system can tell them apart; otherwise the first card the system offers.
- "Low latency" and "Compatibility" frame presentation map to the platform's low-latency swap chain
  and its classic redirection-surface presentation. Automatic keeps today's choice.
- Vulkan availability depends on what the shipped UI framework includes; if it is not available in
  the build, it is not listed (confirmed during planning).
- Renderer tuning knobs, rendering on the UI thread and changing the default methods are out of
  scope (issue #1172).

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [ ] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned (if Vulkan needs a package, check it in planning)
- [x] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5) — UI start-up only, engine untouched
- [x] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); JUCE confined to `modules/pluginhost/` and `modules/pluginscanner/src/backends/juce/` (`0` dynamic exports) — no native change
- [x] Engine readability & architecture gates (when touching native code) — not applicable, no native code
- [ ] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest` (no engine change; consider a start-up test of the settings parsing)
- [ ] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned (and FEATURES.md / user docs via the nota-features / nota-docs skills when working with an agent that has them)
- [ ] UI change → follows `DESIGN.md` (Studio design language)
