<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# Research: MIDI Map tab redesign

## R1. Following names and colours

**Decision**: compare what should be shown with what is shown four times a second while the tab is
visible, as the track inspector does, and at once when the mappings change.

**Rationale**: the engine raises no event for a renamed track, scene or replaced device. The track
inspector already solves this the same way, including not reading a suspended engine.

**Rejected**: refreshing only when the tab opens (names go stale while it is visible).

## R2. Keeping drags, typing and scroll

**Decision**: one row control per mapping object, reused between refreshes. While a value is being
dragged the refresh waits, and runs when the drag ends.

**Rationale**: a control that leaves the visual tree loses the pointer. Reused rows also keep the
scroll position without saving and restoring it.

**Rejected**: rebuilding all rows, as today.

## R3. The range bar

**Decision**: add a `Shell` look to `RangeSliderTrack`: flat, grey, orange only during a drag, with a
wedge that rises towards where full travel lands.

**Rationale**: the picking of an end, fine steps and typing are already there. In the shell look it
also follows a vertical drag, as other shell bars do.

**Rejected**: a separate control (repeats the same pointer code).

## R4. Three widths

**Decision**: the row is a panel that places its parts itself. The list tells it the layout: wide
above 250, narrow to 191, tight at 190 and below, measured on the tab without the rail.

**Rationale**: the parts change order between widths; nested grids would have to be rebuilt.

## R5. Device names

**Decision**: read the name from the device the mapping drives now, using the same addresses as
`ControlApplier`: track device, instrument, MIDI effect, rack, device in a rack, nested Drum Rack,
Rhythm voice. "Nota " is dropped, as in rack macros.

## R6. Where unusual targets go

**Decision**: a device on the Master track is in "Transport and master". A clip launch on a deleted
track is under "Missing track". Transport targets show "Transport" in the device's place, as in the
mockup.
