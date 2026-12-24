# Feature Specification: Mixer Devices Section on Strips

**Feature Branch**: `feature/478-mixer-effects`

**Created**: 2026-12-21

**Status**: Implemented

**Mockup**: [`mockup.html`](mockup.html)

**Input**: GitHub issue nota-daw/nota#478 — "Mixer: switch a track's effects on and off from its
strip". While mixing in the Mixer (docked or in its own window) a user wants to A/B an effect —
bypass a compressor, EQ or reverb and hear what it does — without leaving the Mixer to find the
track's device chain and click the device's power button there. The design mockup already exists
in this directory ([`mockup.html`](mockup.html), built by `mockups/build.py` from
`mockups/effects.template.html`; scenes `regular`, `scroll`, `hidden`, `compact`, all four themes). The mockup
predates the clarification session: it shows audio effects only and a single-click open, and
names the section "Effects"; the spec supersedes it on those points — see Clarifications.
The section's position, row heights, scroll and footer-toggle behaviour still come from it.

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [ ] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.App`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

**Existing behaviour this builds on**: the Mixer (`src/managed/Nota.App/MixerView.cs`, compact
strips in `MixerView.Compact.cs`) shows one strip per track — header, I/O, sends, pan, fader,
M/S/Arm — docked in the main window or in its own window (specs/054), with group bands and
compact strips (specs/070). Strips are height-adaptive: as the panel shrinks, I/O hides first,
then sends, then the fader shortens to a floor (specs/054 `FitHeight`); Sends and I/O have
footer toggles and can be pinned back on. The engine already exposes per-device bypass
(`DeviceChain.IsAudioEffectBypassed` / `SetAudioEffectBypassed`, `AudioEffect.IsBypassed` /
`SetBypassed` in `Nota.Engine`), used by the device chain's power button and the MCP
`set_device_bypass` tool — so this feature is UI-only. The section lists the whole chain:
the instrument, the MIDI effects and the audio effects. Audio effects are read through
`DeviceChain.AudioEffectCount` / `AudioEffectAt(index)` / `AudioEffectInfo` (name, builtin
kind, plugin id) in chain order; MIDI effects through `MidiEffectCount`, `GetMidiEffectName`
and `IsMidiEffectBypassed` / `SetMidiEffectBypassed`; the instrument through `InstrumentKind`
and `InstrumentPluginId` (the engine exposes no bypass state for the instrument — see
Clarifications). Racks are single top-level devices (`EffectRack`, builtin kind 5) whose inner
chains are not shown separately.

## Clarifications

### Session 2026-12-21

Decisions taken from the mockup in this directory and the issue discussion (including the
comment by alanjosh05), not open questions:

- Q: Do MIDI effects and the instrument appear in the list? → A: Yes — the section lists the
  whole chain: instrument, MIDI effects and audio effects (clarified 2026-12-21, overriding
  the issue's audio-effects-only proposal). Ordering, the instrument's switch and the compact
  form are settled in the clarification session below.
- Q: Do rack devices show their inner chains? → A: No — a rack is one row, bypassed as a
  whole with its own top-level bypass state.
- Q: Does the master strip get a Devices section? → A: No — the master has no device chain,
  so there is nothing to list; its strip keeps the current layout.
- Q: What does clicking a device name do? → A: Double-clicking a row (anywhere except the
  switch) opens a plug-in's editor or opens the Devices panel with that built-in device
  selected; a single click does nothing. The dashed empty slot at the end of the list opens
  the Devices panel to add an effect (mockup `regular`/`scroll` notes; issue marked this
  "nice to have" — it is in scope, as a P2 story).
- Q: How does the section behave in compact strips? → A: One 14 px row showing only the first
  effect (name + switch), or a dashed empty slot when the chain is empty — no scroll, no
  change to strip height, so the meters stay aligned (mockup `compact` scene).
- Q: Which section hides first when the Mixer is too short? → A: Devices, before I/O and
  sends (mockup `scroll` notes: "hide first when the mixer is short").
- Q: Does an empty chain show a "No effects" text? → A: No — the pinned dashed "Add device"
  slot is the only empty state (regular strips); compact strips show the dashed empty slot.
- Q: How should the instrument row behave when the engine has no bypass state for the
  instrument? → A: Name only, no switch; double-clicking it opens it as for any other
  device. The engine exposes bypass only for audio and MIDI effects, so giving the
  instrument a switch would mean new native/ABI surface for a UI-only feature (FR-001,
  FR-004).
- Q: In what order are the devices listed — instrument first, or the signal-flow order
  used by the Devices panel? → A: The Devices panel's signal-flow order: MIDI effects
  first, then the instrument, then audio effects in chain order (FR-001).
- Q: Should the section keep the name "Effects" now that it lists MIDI effects and the
  instrument too? → A: No — rename it (and the footer toggle) to "Devices"; the dashed
  slot's label becomes "Add device" as well (FR-001, FR-006, FR-008, FR-010).
- Q: Which single device should the compact strip's 14 px row show when a track has more
  than one device? → A: The first audio effect in chain order, name + switch; the dashed
  empty slot when the track has no audio effects. MIDI effects and the instrument are not
  shown in compact strips (FR-010).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A/B an effect without leaving the Mixer (Priority: P1)

A producer mixing in the Mixer wants to hear what the compressor on the Snare track does.
Each strip now has a Devices section between the pan control and the fader: one row per
device in the track's chain — MIDI effects, then the instrument, then audio effects, in
signal-flow order — each with the
device name and, for devices that have a bypass state, an on/off switch. Flipping a switch
bypasses or re-enables the device, and the row dims while bypassed. The fader does not move
when a switch flips. The same bypass state is what the device chain's power button,
the MCP `set_device_bypass` tool and project load all change, so the two views can never
disagree.

**Why this priority**: This is the whole issue — A/B-ing effects from the strip. Everything
else (click-through, compact form) is refinement on top of it.

**Independent Test**: Build a project with a track carrying an instrument, a MIDI effect and
two audio effects (one bypassed), open the Mixer, and flip the switch on the enabled effect:
the row dims and the device-chain power button for the same device shows bypassed; flipping it
back restores both. No other strip, section or control changes position.

**Acceptance Scenarios**:

1. **Given** a track with devices in the Mixer, **When** the strip is shown, **Then** an
   Devices section lists the MIDI effects, the instrument and the audio effects in
   signal-flow order, each with its name and (where the device has a bypass state) a
   switch showing its current on/off state.
2. **Given** an enabled effect row, **When** the user flips its switch off, **Then** the device
   is bypassed (same state as the device-chain power button) and the row dims, switch off.
3. **Given** a bypassed effect row, **When** the user flips its switch on, **Then** the device
   is re-enabled and the row undims, switch on.
4. **Given** an effect bypassed from the device chain, from MCP or from a controller,
   **When** the Mixer is visible, **Then** the corresponding row's switch and dimming
   follow without rebuilding the Mixer.
5. **Given** a track whose chain contains a rack, **When** the strip is shown, **Then** the rack
   appears as a single row and its switch toggles the rack's own bypass, not any inner chain.
6. **Given** a track with an instrument, **When** the strip is shown, **Then** the instrument
   appears as a name-only row — it has no bypass state in the engine, so no switch and no
   dimming — and double-clicking it opens it as for any other device.
6. **Given** the Mixer in both docked and pop-out form, **When** the user flips a switch,
   **Then** the behaviour is identical.

---

### User Story 2 - Long chains scroll inside the strip (Priority: P1)

A vocal track has five devices but the Mixer only has room for three rows. The Devices
section keeps a fixed height (three rows plus the pinned empty slot); the list scrolls inside
the section — with the fade and scrollbar shown in the mockup — and the fader never moves while
scrolling. The dashed "Add device" slot stays pinned at the bottom of the section, always
visible, whatever the scroll position.

**Why this priority**: Without a bounded section, a long chain would push the fader off the
strip and break the one-screen mixing flow the feature exists for.

**Independent Test**: Give a track five audio effects, shorten the Mixer so only two rows fit
(mockup `scroll` scene), and scroll the list: all five rows are reachable, the empty slot
stays at the bottom, and the fader's position and height do not change.

**Acceptance Scenarios**:

1. **Given** a chain longer than the number of rows that fit, **When** the user scrolls the
   Devices list, **Then** every effect row is reachable inside the section and the fader stays
   put.
2. **Given** any scroll position, **When** the list is scrolled, **Then** the dashed empty slot
   remains pinned at the bottom of the section.
3. **Given** a chain that fits, **When** the strip is shown, **Then** no scrollbar or fade is
   shown.

---

### User Story 3 - Hide the section, or let it auto-hide when short (Priority: P2)

Like Sends and I/O, the Devices section can be switched off for every strip at once from the
Mixer footer ("Devices" toggle), returning the strips to exactly their current layout. When the
Mixer is too short for the comfort fader height, the section auto-hides first — before I/O and
sends — and grows back as the panel is made taller; a pinned section may be shown anyway, in
which case the strip row scrolls vertically, as with the other sections.

**Why this priority**: The Mixer is height-adaptive (specs/054); a Devices section that
could not yield would force every other control to shrink instead.

**Independent Test**: Toggle Devices off in the footer: every strip loses the section and the
fader regains the space. Drag the Mixer shorter with Devices on: the section disappears before
I/O and sends, and the fader keeps its comfort height until then.

**Acceptance Scenarios**:

1. **Given** the footer Devices toggle is off, **When** any strip is shown, **Then** it has no
   Devices section, identical to the current layout.
2. **Given** the Mixer is shortened, **When** the fader would drop below its comfort height,
   **Then** the Devices section auto-hides before I/O and sends.
3. **Given** the Mixer is made taller again, **When** there is room, **Then** the Devices
   section reappears with the toggles' state intact.
4. **Given** the user pins a hidden Devices section on, **When** it does not fit, **Then** the
   strip row scrolls vertically rather than clipping the fader.

---

### User Story 4 - Open the device from its row (Priority: P2)

A user spots a device in the strip and wants to edit it. Double-clicking a row — anywhere
except the switch — opens a plug-in's editor window, or opens the Devices panel with that
built-in device selected. A single click does nothing, so a stray click cannot open a panel by
accident. The dashed empty slot at the end of the list opens the track's Devices panel to add
a device. Switching the switch never opens anything — the switch and the row are separate
targets.

**Why this priority**: Turns the strip from a read-only monitor into a working surface
(issue: "nice to have, not required"; comment by alanjosh05).

**Independent Test**: With a track selected in the Mixer, double-click a built-in device's row:
the Devices panel opens on that device. Double-click a plug-in's row: its editor opens.
Single-click a row: nothing opens. Click the dashed slot: the Devices panel opens for the
track in add mode. Flip a switch: nothing opens.

**Acceptance Scenarios**:

1. **Given** a built-in device row, **When** the user double-clicks the row (outside the
   switch), **Then** the Devices panel opens with that device selected.
2. **Given** a plug-in device row, **When** the user double-clicks the row (outside the
   switch), **Then** the plug-in's editor opens.
3. **Given** any device row, **When** the user single-clicks the row, **Then** nothing opens
   and no state changes.
4. **Given** any strip, **When** the user clicks the dashed empty slot, **Then** the track's
   Devices panel opens to add a device.
5. **Given** any device row, **When** the user flips the switch, **Then** only the bypass
   changes — no panel or window opens.

---

### User Story 5 - Compact strips keep one device row (Priority: P3)

In compact (72 px) strips there is room for exactly one device row. It shows the first
**audio** effect in the chain — name and switch — or a dashed empty slot when the track has
no audio effects. MIDI effects and the instrument are not shown in compact form. The row is a
fixed 14 px, so every strip's meter stays aligned whether or not it has effects; there is no
scroll and no section-height change.

**Why this priority**: Compact strips exist for dense sessions (specs/070); a variable-height
Devices section would destroy the alignment they are for. First-effect-only is the mockup's
reduced form.

**Independent Test**: Switch the Mixer to compact with tracks of 0, 1 and 3 audio effects
(plus MIDI effects / an instrument): every strip shows a 14 px Devices row (first audio
effect or a dashed slot), all meters stay aligned, and flipping the shown switch bypasses
that effect.

**Acceptance Scenarios**:

1. **Given** compact strips, **When** a track has audio effects, **Then** only the first
   audio effect is shown, with name and switch — even if the track also has MIDI effects or
   an instrument.
2. **Given** compact strips, **When** a track has no audio effects (even with MIDI effects
   or an instrument), **Then** a dashed empty slot is shown in the same 14 px row.
3. **Given** compact strips of mixed chains, **When** the Mixer is shown, **Then** all meter
   tracks align — the Devices row never changes strip height.

---

### Edge Cases

- A chain changes while the Mixer is open (device added, removed, reordered in the Devices
  panel): the strip's list follows on the next sync — rows appear, disappear or reorder, and a
  scrolled list does not lose its place beyond what the new content allows.
- A device is removed while its row is being flipped: the flip is a no-op, the row disappears,
  and no error surfaces.
- A plug-in is not loaded yet (waiting, failed): the row still shows its name and switch and
  toggles bypass; opening it follows the normal plug-in editor rules.
- A track with a very long device name: the name truncates with an ellipsis; the switch stays
  fully visible and clickable.
- A folded group hides member strips: hidden strips keep their Devices state; expanding the
  group shows the rows as they were left.
- Project load: bypass states saved in the project are reflected in the rows immediately,
  without a Mixer rebuild.
- The Master strip never shows a Devices section, in either layout.
- Return buses and group tracks show their own device chains, exactly like regular
  tracks (the mockup's demo project lists effects on returns and groups); audio-only tracks
  have no instrument row.
- A track whose instrument is a plug-in that has not loaded yet: the instrument row still
  shows its name; double-clicking it follows the normal plug-in editor rules.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Every non-master strip (regular track, group, return) MUST show a Devices
  section between the pan control and the fader, listing the track's whole device chain in
  signal-flow order — MIDI effects first, then the instrument, then the audio effects in
  chain order — each row showing the device name and, for devices with a bypass state, an
  on/off switch. The Master strip MUST NOT
  show a Devices section.
- **FR-002**: The switch MUST toggle the device's bypass through the same state used by the
  device chain's power button, so both views stay in sync, including
  automation-free changes from MCP or a controller, and project load.
- **FR-003**: A bypassed device's row MUST be dimmed and its switch shown off; an enabled
  device's switch MUST show on in the accent colour, like other "live" state.
- **FR-004**: A rack device MUST appear as a single row toggling the rack's own bypass; its
  inner chains MUST NOT be listed. MIDI effects MUST use their own bypass state, exactly as
  audio effects use theirs. The instrument row MUST be present on instrument tracks as a
  name-only row — no switch, never dimmed — because the engine exposes no bypass state for
  the instrument; this feature adds none.
- **FR-005**: The regular-strip section MUST have a fixed height sized for three rows plus a
  pinned empty slot (18 px rows, per the mockup); when the chain is longer, the list MUST
  scroll inside the section and the fader MUST NOT move while scrolling. No scrollbar or fade
  MUST be shown when the chain fits.
- **FR-006**: The section MUST always end with a dashed empty slot ("Add device", 18 px)
  pinned at the bottom, visible at every scroll position; clicking it MUST open the track's
  Devices panel to add a device.
- **FR-007**: Double-clicking a device row, anywhere except the switch, MUST open a
  plug-in's editor, or open the Devices panel with that built-in device selected. A single
  click on a row MUST do nothing. Flipping a switch MUST NOT open any panel or window.
- **FR-008**: The Mixer footer MUST gain a "Devices" toggle, beside the Sends and I/O
  toggles, hiding the section on every strip at once. The toggle MUST work in the docked
  Mixer and the pop-out window alike.
- **FR-009**: When the Mixer is too short, the Devices section MUST auto-hide before I/O and
  sends (the fader keeps its comfort height until then), and reappear as height returns. A
  pinned section shown when it does not fit MUST let the strip row scroll vertically, as with
  the other sections.
- **FR-010**: Compact (72 px) strips MUST show a fixed 14 px Devices row containing the
  first audio effect in the chain (name + switch), or a dashed empty slot when the track
  has no audio effects. MIDI effects and the instrument MUST NOT be shown in compact
  strips. The row MUST never change strip height and MUST NOT scroll. The footer
  Devices toggle and the auto-hide remove the row from every strip, the master's blank
  included, so the faders stay level.
- **FR-011**: Row switches MUST use the shared `SwitchTrack` (18 × 10 px, 7 px knob, inset
  1.5) and the design tokens of `DESIGN.md`; names use the track strip's secondary text,
  dimmed to the disabled token when bypassed.
- **FR-012**: Long device names MUST truncate with an ellipsis; the switch MUST stay fully
  visible and clickable.
- **FR-013**: The strip list MUST refresh when the chain changes (add, remove, reorder) or a
  bypass changes elsewhere, without rebuilding the whole Mixer; a device removed under the
  user's flip MUST be a no-op rather than an error.

### Key Entities

- **Mixer strip Devices row**: one device on one track — MIDI effect, instrument or audio
  effect — its display name, its bypass state (where the device has one), and whether it is
  a plug-in (editor opens) or a built-in (Devices panel selects it). Rows follow the
  signal-flow order (MIDI effects, instrument, audio effects) and are identified by the
  device, not by position, so reordering the chain reorders the rows.
- **Devices section visibility**: the footer toggle plus the height-adaptive auto-hide state,
  shared by every strip, with the same pin behaviour as Sends and I/O.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A user can A/B any device with a bypass state on any track from the Mixer in
  one click, without opening the Devices panel — the switch and the device-chain power button
  always agree.
- **SC-002**: With a five-effect chain in a Mixer showing only two rows, all five effects are
  reachable by scrolling inside the strip and the fader's position and height never change.
- **SC-003**: Turning the footer Devices toggle off returns every strip to exactly its
  pre-feature layout; shortening the Mixer hides Devices before I/O and sends.
- **SC-004**: In compact strips, all meters stay aligned for tracks with 0, 1 or many audio
  effects.
- **SC-005**: The feature changes no engine behaviour: no native code, no C ABI change, no
  new dependency — bypass, undo and persistence behave exactly as they do today.

## Assumptions

- The mockup in `mockups/` is the visual source of truth: section position (between Pan and
  the fader), row height (18 px regular, 14 px compact), three visible rows, the pinned dashed
  "Add device" slot, the 18 × 10 switch, and the footer toggle placement.
- Bypass is already persisted and exposed through MCP, and is not an undo step (it stays so); the Mixer rows reuse that
  state as-is and add no new engine surface. The instrument is the exception: it has no
  bypass state to reuse, so its row is name-only (Clarifications, 2026-12-21).
- The Mixer already re-syncs strip controls from the engine on changes made elsewhere
  (specs/054); the Devices rows join that sync mechanism rather than polling.
- Opening a built-in from a row reuses the existing "select device in the Devices panel" path
  used elsewhere; opening a plug-in reuses the existing plugin-editor path.
- The web remote mixer (`src/web/remote`) is out of scope, as with specs/070.
- Localisation: the new strings ("Devices", "Add device") go through the existing
  `Nota.Application` localisation resources (en + ru), following the Mixer's existing strings.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [x] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md) — planned for any new file
- [x] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned — none
- [x] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5) — UI-only; bypass goes through the existing engine call used by the device chain
- [x] Managed/native crossings go through the pure C ABI in `nota_engine.h` only (AR-7); no JUCE outside `pluginhost/` — not touched; uses existing `Nota.Engine` surface
- [x] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest` — no engine change; UI behaviour verified by the app-level checks (see tasks)
- [x] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned
- [x] UI change → follows `DESIGN.md` (Studio) — shared `SwitchTrack`, theme tokens, mockup built from the theme files
