<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Implementation

Persist validated slider state in the browser. Route authenticated integer CC messages through the selected track live queue and scope the instrument event channel to each message. Leave the existing C API intact.

The phone requests the CC screen over the existing WebSocket. The host publishes maps only to controllers with full access. The desktop supplies colours through the same palette lookup as the piano roll. A revision combines the project, map and editable selection. Recheck the revision, track, raw map and enabled articulation before calling the roll's existing undoable edit. Changing maps selects the owning track on the phone and never replaces the map.

The live queue distinguishes output channels when coalescing controller changes. The renderer saves and restores the instrument channel around each CC. Existing untargeted events retain their old routing. Channel-specific recording and independent keyswitch audition are outside this change.
