<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Research

Transport currently exposes one numerator and denominator. The click renderer already converts quarter-note time to denominator beats, while several editor paths use one fixed bar length. A meter region therefore needs explicit bar geometry for all consumers. Tempo integration stays in Transport and keeps its quarter-note coordinate system.

The metronome button already opens count-in options on right-click. Place those controls under Options in the new popover so existing settings remain reachable.

Use bar numbers as marker anchors. Editing an earlier meter can shift the quarter-note position of later markers while their bar numbers stay stable. MIDI, audio and tempo automation positions stay on their existing timeline coordinates.
