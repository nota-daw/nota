<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Editing cursors · [#1473](https://github.com/nota-daw/nota/issues/1473)

Use the [Penpot mockup](mockup.html) for the ten new symbols and the palette glyphs for drawing tools. Both sizes in the mockup show the same source artwork. Preserve existing commands and gesture thresholds.

- A musician hovering the grid sees the active tool only where its action is available. Note edges, playhead and velocity zones keep priority for ordinary edits. A valid split previews its actual cut.
- A clip editor can distinguish trim, lower-right loop and Alt stretch before pressing. Bend feedback follows editable segments. Ratchet feedback stays in the groove well.
- A navigator sees an open hand inside the viewport, a closed hand for pan and a directional lens when zooming.
- While captured, follow the gesture. Re-evaluate on modifier and tool changes and restore feedback on exit or cancellation. Check hotspot placement and contrast at multiple scales.
