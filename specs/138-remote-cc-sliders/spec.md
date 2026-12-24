<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Remote CC sliders (#1158)

**Mockup**: [mockup.html](mockup.html)

A player can add, name and remove independent touch sliders, choose a supported CC and channel 1-16 and see values 0-127. Only a gesture sends MIDI to the selected track. Preserve settings on the device across reconnects. Reject reserved controllers and notes-only sessions.

## Companion articulation controls

Switch between tracks with loaded maps without replacing their maps. Show enabled techniques and the editable selection in the open piano roll. Assign or clear in one undo step. Reject stale map or selection changes, locked clips and play-only devices.

## Try it

1. Pair a phone with play and control access. Select an instrument track and open **CC**.
2. Move Modulation or Expression. Tap a slider name to edit or remove it. Use **Add slider** to choose another controller and channel. Values show the last local setting. Reloading does not send MIDI.
3. Load an articulation map on an instrument track in Nota. Open **CC > Articulations** and choose the track and map.
4. Select notes in the desktop piano roll. Tap a coloured technique to assign it or **Clear assignment** to restore default playback. Undo in Nota.

The controller picker omits data entry, RPN/NRPN and channel mode messages reserved by the engine. The layout is stored per browser and server origin.
