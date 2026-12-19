<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Feature Specification: Automation you can find and get back to

**Feature Branch**: `feat/138-automation-discoverability`

**Created**: 2026-12-17

**Status**: Draft

**Input**: Batch of issues [#144](https://github.com/nota-daw/nota/issues/144),
[#264](https://github.com/nota-daw/nota/issues/264) (part 2 only),
[#456](https://github.com/nota-daw/nota/issues/456) and
[#253](https://github.com/nota-daw/nota/issues/253): make parameter automation easy to find
from the control, from the track, and easy to bring back after a hand override.

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [ ] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

Secondary: a small engine addition (per-lane override state and per-lane re-enable) for
Story 4.

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

**What exists today** (the baseline this spec changes):

- The Arrangement has one global **Automation** toggle. While it is on, every track draws one
  envelope over its clips; a lane chooser in the track header picks which parameter that
  envelope is. While it is off, no automation is visible anywhere.
- Right-clicking a control bound to MIDI Learn shows a **Controller** submenu; value entries
  already offer **Reset to default**. Nothing in a control's menu talks about automation.
- Moving an automated control by hand (Record off) overrides its lane. The transport bar then
  shows a small grey **Re-enable** chip that hands every overridden lane back at once; the
  narrow-window transport fit can move it into the overflow menu. Nothing says which control
  or lane is overridden.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Show a parameter's automation from the control (Priority: P1)

I right-click a knob on a device card (or a mixer fader, pan or send) and choose **Show
automation**. The Arrangement switches to automation, scrolls to the track, and that track's
lane shows this parameter, ready to draw. The same menu lets me delete the parameter's
automation or reset the control to its default.

**Why this priority**: the most-reported pain (#144, #264): today the only way in is the
lane chooser, and users don't find it.

**Independent Test**: on a fresh project with Auto Filter on a track, right-click Freq →
Show automation; the Freq lane is visible and editable on that track without touching the
lane chooser.

**Acceptance Scenarios**:

1. **Given** the Automation toggle is off, **When** I choose Show automation on a device
   knob, **Then** automation is shown, the owning track is scrolled into view and its lane
   shows that parameter.
2. **Given** a parameter has automation points, **When** I choose Delete automation,
   **Then** its lane is removed in one undoable step and the control keeps
   its current value.
3. **Given** a parameter has no automation, **When** I open its menu, **Then** Delete
   automation is absent (or disabled) and Show automation is still offered.
4. **Given** a control bound to a hardware controller, **When** I right-click it, **Then**
   the automation items and the existing Controller submenu appear in the same menu.
5. **Given** a control that cannot be automated (e.g. a display-only value), **When** I
   right-click it, **Then** no automation items appear.

---

### User Story 2 - Touching a control picks its lane (Priority: P2)

With automation shown in the Arrangement, I grab a knob on a device card; that track's lane
switches to the knob's parameter, so I can see and draw what I just touched.

**Why this priority**: removes the remaining trip through the lane chooser (#264, part 2);
depends on the same "control → lane target" mapping as Story 1.

**Independent Test**: with automation shown, drag Auto Filter's Resonance; the track's lane
now shows Resonance.

**Acceptance Scenarios**:

1. **Given** automation is shown, **When** I press or drag an automatable control,
   **Then** its track's lane switches to that parameter.
2. **Given** automation is hidden, **When** I move a control, **Then** nothing in the
   Arrangement changes.
3. **Given** automation Record is on and playback is running, **When** I move a control,
   **Then** the lane switches and the written points appear live in it.

---

### User Story 3 - See and show automation per track (Priority: P2)

From a track's header I can tell whether the track has automation, and show or hide its
automation without switching all tracks at once. Tracks that have automation are easy to
spot.

**Why this priority**: #456 — automation feels hidden and all-or-none.

**Independent Test**: in a project where only one of four tracks has automation, the header
of that track carries an automation indicator; toggling it on that track shows its lane
while the other three stay as they are.

**Acceptance Scenarios**:

1. **Given** a track has at least one lane with points, **When** I look at its header,
   **Then** an automation indicator is visible whether or not automation is shown.
2. **Given** automation is hidden on all tracks, **When** I click a track's automation
   toggle, **Then** only that track shows its automation.
3. **Given** several tracks show automation, **When** I use the global Automation toggle,
   **Then** it shows or hides automation on all tracks (today's behaviour stays available).
4. **Given** I showed automation on some tracks, **When** I save and reopen the project,
   **Then** the same tracks show the same parameters.
5. **Given** a track shows automation, **When** I pick another parameter in its lane
   chooser, **Then** the one envelope over its clips switches to that parameter (a track
   shows one lane at a time).

---

### User Story 4 - See and undo a hand override (Priority: P1)

When I move an automated control by hand and its automation stops, I can see that it
stopped, on which control and which lane, and bring back just that one — or all of them.

**Why this priority**: #253 — users conclude automation is broken. Getting automation back
matters as much as finding it.

**Independent Test**: automate Volume on a track, play, drag the fader: the fader and the
lane both show "overridden", the Re-enable chip is in the accent colour; Re-enable
automation from the fader's menu brings back Volume only, other overridden lanes stay
overridden.

**Acceptance Scenarios**:

1. **Given** a lane is overridden, **When** I look at its control (device card or mixer),
   **Then** the control shows an overridden marker distinct from its normal automated
   marker.
2. **Given** a lane is overridden, **When** I look at the lane in the Arrangement, **Then**
   its envelope is drawn dimmed and its header marks it as overridden.
3. **Given** any lane is overridden, **When** the window is narrow, **Then** the
   Re-enable chip stays in the transport bar (it is never moved to the overflow menu) and is
   drawn in the accent colour with a clear label.
4. **Given** two lanes are overridden, **When** I choose Re-enable automation in one
   control's or lane's menu, **Then** only that lane follows its automation again.
5. **Given** a parameter has automation and is not overridden, **When** I look at its
   control, **Then** it shows an "automated" marker.

---

### Edge Cases

- A device is removed or moved while its lane is shown: the lane follows the parameter or
  falls back to Volume, as the lane chooser does today.
- Show automation on a return or the master track: scrolls to the return / master lane.
- Show automation on a parameter inside a rack (nested chain): the lane targets the nested
  parameter, as the lane chooser allows today.
- Show automation on a tempo or MIDI controller target: same as any other target.
- A plug-in parameter whose plug-in is not loaded: menu offers only what can work.
- Delete automation while the lane is overridden: the override is cleared together with the
  lane.
- Undo after Delete automation restores the points and the lane being shown.
- Override happens in Session view (no Arrangement visible): control and chip markers still
  show.

## Requirements *(mandatory)*

### Functional Requirements

**Control menu (Story 1)**

- **FR-001**: Every automatable control on built-in device cards, instrument cards, mixer
  strips (volume, pan, sends) and the Arrangement track header MUST offer, in its
  right-click menu, **Show automation**, **Delete automation** (only when the parameter has
  automation) and **Reset to default**.
- **FR-002**: These items MUST be added in one shared place for all controls, not per device
  card; the existing Controller submenu MUST keep appearing in the same menu.
- **FR-003**: Show automation MUST turn automation on for the owning track, scroll the track
  into view and select the parameter as that track's lane target.
- **FR-004**: Delete automation MUST remove the parameter's automation in one undo step and
  leave the control at its current value.

**Touch to select (Story 2)**

- **FR-005**: While a track shows automation, pressing or dragging an automatable control of
  that track MUST make the parameter that track's lane target.
- **FR-006**: While automation is hidden, touching a control MUST NOT change the Arrangement.

**Per-track automation (Story 3)**

- **FR-007**: A track header MUST show an indicator when the track has automation, visible
  whether automation is shown or hidden.
- **FR-008**: Each track MUST have its own show/hide automation toggle; the global toggle
  MUST still show/hide all tracks.
- **FR-008a**: A track MUST show one automation lane at a time, drawn over its clips as
  today; separate stacked lanes under the track are out of scope.
- **FR-009**: Which tracks show automation and which parameter each shows MUST be saved
  with the project.

**Overrides (Story 4)**

- **FR-010**: An automated control MUST show an "automated" marker; an overridden control
  MUST show a distinct "overridden" marker, on device cards and in the mixer.
- **FR-011**: An overridden lane MUST draw its envelope dimmed and mark its header.
- **FR-012**: Control and lane menus MUST offer **Re-enable automation** for that one
  parameter when it is overridden.
- **FR-013**: The transport Re-enable chip MUST use the accent colour, read as re-enabling
  automation, and MUST NOT be moved into the overflow menu by the transport fit.
- **FR-014**: The override state of each lane MUST be readable by the app and a single lane
  MUST be re-enableable without touching the others.
- **FR-015**: Per-lane override state and per-lane re-enable MUST also be reachable through
  the MCP automation tools, so agents see what the user sees.

### Key Entities

- **Automation target**: what a lane controls — track, target kind (volume, pan, send,
  device parameter, plug-in parameter, MIDI controller, tempo), device position or rack
  path, parameter.
- **Lane view state** (per track): shown or hidden, the target shown. Saved with the project.
- **Override state** (per lane): following its automation, or overridden by hand.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: From a device knob, a user reaches an editable lane for that knob in 2 clicks
  (right-click, Show automation), with no lane chooser.
- **SC-002**: Every automatable control of every built-in device, the mixer and sends offers
  the automation menu (checked by a test that walks all built-in device cards).
- **SC-003**: After a hand override, the overridden control and lane are identifiable on
  screen without opening any menu.
- **SC-004**: Re-enabling one lane leaves every other overridden lane overridden.
- **SC-005**: At the narrowest supported window width, the Re-enable chip is visible in the
  transport bar whenever a lane is overridden.

## Clarifications

### Session 2026-12-17

- Q: How many automation lanes does a track show at once? → A: One, drawn over the clips as today, with a per-track show toggle and an automation indicator; the global toggle stays.
- Q: Opt-in re-enable of all automation on playback restart / loop wrap? → A: Not in this spec.

## Assumptions

- Out of scope: selecting a range on a lane and dragging it up/down (#264 part 1), lanes
  addressed by stable id in MCP (#636), **MIDI Learn** and **Map to macro** items (the
  Controller submenu already covers hardware mapping; macros are a separate request).
- Nota Remote markers for automated/overridden controls are out of scope for this spec.
- No automatic re-enable on playback restart or loop wrap in this spec (decided
  2026-12-17); the chip and per-lane Re-enable cover getting automation back.
- One lane per track (decided 2026-12-17): stacked lanes under a track (Ableton-style) are a
  later request.
- The first-time override hint (toast) is skipped; the chip and markers carry the message.
- Plug-in windows (third-party GUIs) cannot get the menu or markers; their parameters stay
  reachable through the lane chooser and the generic plug-in parameter view.
- Markers follow `DESIGN.md`: orange is for live/picked/values, so "automated" and
  "overridden" markers use the design system's existing states.
- The docs page on automation (nota-docs), FEATURES.md and CHANGELOG are updated when this
  lands.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [x] No new dependency
- [ ] Audio-thread impact considered: per-lane override state read without locks; re-enable goes through the command queue (AR-4)
- [ ] Managed/native crossings go through the pure C ABI in `nota_engine.h` only (AR-7); imports only in `Nota.Engine/Interop`
- [ ] Engine readability & architecture gates for the native addition, and `clang-format -i` on modified native files
- [ ] Smoke-test impact assessed: per-lane override / re-enable → extend `tests/Nota.SmokeTest`
- [ ] `CHANGELOG.md` `[Unreleased]` entry, FEATURES.md and nota-docs updated
- [ ] UI change follows `DESIGN.md` (Studio)
