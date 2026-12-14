<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Profile contract

Both profiles use [format 1](../051-controller-auto-mapping/contracts/controller-profile.md). The generic profile declares eight knobs, four faders and the main wheel with and without Shift. The MCU profile owns a separate whole input. Existing per-port preferences own remaps and protocol overrides. No project data changes.

The new encoder value `relative-offset-direction` interprets CC values below 64 as one negative step and above 64 as one positive step. Value 64 is neutral. The existing `relative-offset` keeps its full step magnitude.

The OLED uses two volatile lines with up to 16 printable ASCII bytes each. The top line names the track or parameter. The lower line shows the device, a volume percentage or the normalized parameter percentage. Unsupported characters are replaced. No display state is persisted.
