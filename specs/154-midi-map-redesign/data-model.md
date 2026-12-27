<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# Data model: MIDI Map tab redesign

Nothing saved changes. These are built for display only.

**Group**: kind (general, track, Session, user tools, missing), track id, name, colour index (tracks
only), rows. Order: general, tracks in project order, Session, user tools, missing. Never empty.

**Row**: the mapping, source icon, source text, channel, source tooltip, target name, device name.
Order: as in the mapping list. Two rows are equal when all of these are, which is how the view knows
that nothing changed.

**Mapping** (existing): Min and Max from 0 to 1, in any order; Invert. Full travel lands on Max, or
on Min when inverted.
