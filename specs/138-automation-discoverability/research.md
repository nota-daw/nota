<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Research: Automation you can find and get back to (spec 138)

What the code does today, and the decisions this plan takes from it.

## R1. Overrides are already per lane inside the engine

- **Found**: `EngineRuntime::overrides_` is a `std::vector<OverrideTarget{trackId, laneIndex}>`,
  filled by `AutomationOps::beginAutomationWrite` when Record is off and the lane has points
  (`EngineAutomationWrite.cpp`), cleared by `reenableAutomation()`. It lives on the control
  thread; the audio side sees only each lane's `suppressRead` flag (`setLaneSuppressRead`).
  The C ABI exposes just `nota_engine_automation_overridden` (any?) and
  `nota_engine_reenable_automation` (all).
- **Decision**: add three C functions over the existing list: count, item at index, and
  re-enable one lane (see [contracts/c-abi.md](contracts/c-abi.md)). No new engine state, no
  audio-thread change: re-enabling one lane calls the same `setLaneSuppressRead(track, lane,
  false)` the all-lanes path calls.
- **Alternatives**: a per-lane query only (`lane_overridden(track, lane)`): the app would have
  to ask every lane of every track on each poll; a list is cheaper and gives the markers what
  they need in one call.

## R2. Removing a lane leaves a stale override (bug found while reading)

- **Found**: `AutomationOps::removeAutomationLane` erases the lane but not its entry in
  `overrides_`, and does not shift later lanes' indices. Rack ungroup / remove
  (`EngineRack.cpp:421`, `EngineRackGrouping.cpp:214`) already do this with `laneGone`.
  Today this is invisible (only "any overridden?" is asked); with per-lane markers it would
  mark the wrong lane, and the chip could stay up for a lane that no longer exists.
- **Decision**: `removeAutomationLane` drops the removed lane's override and shifts higher
  indices down, as the rack paths do. Covered by the smoke test. This is what makes
  "Delete automation while overridden" (spec edge case) correct.

## R3. "Touch a control → its lane" (#264 part 2) already exists

- **Found**: `AutomationController.WriteStarted` fires on every gesture begin; the Arrangement
  handles it in `OnAutomationWriteStarted` (`ArrangementView.Automation.cs`) and switches the
  track's lane while automation mode is on. The report predates or hit a gap:
  - the handler ignores targets inside racks (chain / slot / nested lanes);
  - custom-drawn controls (filter curves, XY pads, ADSR editors) may set values without a
    `BeginWrite`, so nothing fires.
- **Decision**: no new mechanism. Extend the handler to nested targets, make it use the
  per-track "shows automation" check (R5) instead of the global flag, and audit custom-drawn
  editors of the built-in devices for missing `BeginWrite`/`EndWrite` (the same audit also
  feeds undo, specs/016). Auto Filter's Freq on the curve is the reported case.

## R4. One way to know what a control automates: its MIDI Learn binding

- **Found**: ~45 call sites tag controls with `MidiLearn.Bind(control, MidiTarget, name)`;
  `ControllerContextMenu` already finds the control under a right-click through that binding
  with one window-level tunnel handler (no per-card code). `MidiTarget` covers device, plugin
  and MIDI-effect params, track volume / pan / send, rack chain and nested params — the
  same set automation lanes can target. `ControlApplier.Lane()` maps only volume and pan.
- **Decision**: one mapping `MidiTarget → AutomationAddress` (track, target, device, param,
  paramId, chain, slot) in the app, used by the menu, the markers and Show automation. The
  automation menu items are added by the same window-level handler pattern
  (`AutomationContextMenu`), placed **before** the Controller submenu. Controls with no
  binding get no automation items; coverage is enforced by a test that walks every built-in
  device card and checks each automatable parameter has a bound control (SC-002).
- **Alternatives**: a context menu inside `Knob`, `SliderTrack`, … — rejected: the issue asks
  for "built once", and many cards draw their own controls.

## R5. Per-track show state on top of the global toggle

- **Found**: `ArrangementView._automationMode` (global) gates drawing and pointer routing in
  ~15 places (`LaneControl`, `Controls`, `AutoEditor`). Each track's shown target is kept in
  `_autoTargets` (not saved; cleared on project open by `ForgetAutoTargets`).
- **Decision** (Clarifications Q1): each `TrackVM` gets `ShowsAutomation`. Every
  `_automationMode` check that concerns one row becomes `ShowsAutomation(row)`. The global
  toggle becomes "all": checked when every track shows automation; clicking it sets all on or
  all off. Its shortcut (`view.automation`) keeps working. Show automation from a control
  turns on its track only.
- **Persistence**: `TrackDto` gets optional `AutomationView { Shown, Target… }` (returns and
  master too); absent = hidden, as today. Format version bump, old files load unchanged.
- **Indicator**: a small automation glyph in the track header when any lane has points,
  drawn whether shown or not; clicking it is the per-track toggle. It is overridden-coloured
  when one of the track's lanes is overridden.

## R6. Markers on controls

- **Decision**: an attached `AutomationState` (None / Automated / Overridden) on bound
  controls, set by one `AutomationMarkers` service from the engine's lane info and the
  override list. Shared controls (`Knob`, `PanKnob`, `SliderTrack`, `VFader`, `MeterFader`,
  `MiniFader`, `ToggleSwitch`, `SwitchTrack`) draw a small dot next to the value: Automated in
  the device-value colour, Overridden hollow/grey with the accent ring, per `DESIGN.md`
  (the `nota-design` skill picks the exact tokens).
- **Refresh**: recomputed when lanes change (existing `Changed` events) and when the override
  list's count/contents change, checked on the UI tick that already runs
  `SyncReenableAutomation`. No per-frame visual-tree walk: the service keeps weak references
  to bound controls registered on attach.

## R7. The Re-enable chip

- **Found**: the chip sits in the `ToolbarPart.Automation` group; when the transport doesn't
  fit, the whole group moves into the overflow menu (`MainWindow.TransportOverflow.cs`).
- **Decision**: the chip becomes its own pinned part that the fit never collapses; it uses
  the accent chip style and the label "Re-enable automation" (short "Re-enable" + glyph only
  if the bar is below its minimum). Tooltip lists how many lanes are overridden.

## R8. Reset to default

- **Found**: `Knob` already resets on double-click / Alt-click (`Default`, `SetByHand`);
  `ValueEntry` has its own "Reset to default" menu item.
- **Decision**: a small `IResettableControl { bool CanReset; void ResetToDefault(); }`
  implemented by the shared controls; the automation menu adds "Reset to default" only when
  the control implements it and its own menu doesn't already have the item. Reset goes
  through the control's normal gesture path, so it is one undo step and respects overrides.

## R9. MCP

- **Decision**: `list_automation` reports `overridden` per lane; new tool
  `reenable_automation` with optional track + lane index (no arguments = all). Lane addressing
  by stable id is #636 and stays out.

## Implementation notes (as built)

- **Per-track lanes** live in `AutomationLaneVisibility`: the toolbar toggle is "all", a
  header key flips one track against it, the toggle clears the flips. Saved in the
  `track-view.json` sidecar as `automationShown` (track indices, `-1` = master), additive like
  the tempo lane range, so the project format version does not change. Lane targets are not
  saved: a shown track picks its target as before (first lane with points, else Volume).
- **Header key**: on track, group and return headers. The master row has no header key; it
  shows its lane through the toolbar toggle or a control's Show automation.
- **Overridden marker**: a hollow grey ring at the control's top-right corner (automated is a
  filled orange dot); the overridden lane draws at 40 % opacity; the header key's glyph turns
  orange while one of the track's lanes is overridden.
- **Rack (nested) parameters**: the control menu reaches them (`RackChainDeviceParam`), but
  their controls open no write gesture, so touching one does not switch the lane (US2 gap,
  noted in tasks).
- **Size ratchets**: new logic sits in `src/managed/Nota.App/Automation/` so
  `ArrangementView` and `MainWindow` did not grow (both ceilings lowered).
