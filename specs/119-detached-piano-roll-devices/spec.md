<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Detached Piano Roll device visibility

**Feature branch** `feat/detached-piano-roll-devices`
**Created** 2026-12-02
**Input** [Issue #1123](https://github.com/nota-daw/nota/issues/1123)

## User Scenarios & Testing

### Edit MIDI with more room (P1)

Open a MIDI clip and detach the editor. Click Devices in the Piano Roll toolbar. The device chain disappears and the Piano Roll and velocity lane reclaim the released area. Click Devices again to restore the chain with its current parameters. Playback continues through both actions.

### Keep the detached layout (P2)

Hide the chain, dock the editor, then detach it again. The docked Devices tab stays usable and the detached chain stays hidden. Restart Nota and detach the editor to confirm the saved state. Change the option under Preferences → Editing and confirm that an open detached editor reflects it.

### Edge Cases

- Show devices by default for existing settings without a saved choice.
- Keep the saved visibility when switching clips, including through audio and drum-pattern views. The toolbar toggle is available when the detached Piano Roll is shown.

## Requirements

- **FR-001** Provide a Devices toggle in the detached Piano Roll toolbar.
- **FR-002** Reclaim the full device row for MIDI editing when hidden.
- **FR-003** Store one detached Devices visibility preference across windows and application sessions, editable in Preferences → Editing.
- **FR-004** Keep the main window’s docked controls and device access independent.
- **FR-005** Preserve the device chain, its settings and audio processing when visibility changes.

## Success Criteria

- **SC-001** One click hides the panel and one click restores it.
- **SC-002** No device row remains visible when hidden. The velocity lane stays visible when enabled and the note grid extends into the reclaimed area.
- **SC-003** The selected visibility survives both re-detaching and restarting.

## Assumptions

The preference applies to the detached detail window across clip types. The shown default preserves the existing layout.
