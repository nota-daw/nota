<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# UI contract: spec 138

## Control right-click menu (any control with an automation-capable binding)

```
Show automation
Re-enable automation        only while this parameter is overridden
Delete automation           only while this parameter has a lane with points
Reset to default            only if the control can reset and its own menu lacks it
───────────
Controller ▸                existing (specs/051), unchanged
```

- Items merge into the control's own menu if it has one (as the Controller submenu does);
  otherwise a menu with just them opens at the pointer.
- Show automation: shows automation on the owning track (not all tracks), selects the
  parameter as its lane, switches the main view to the Arrangement if Session is up, and
  scrolls the track into view.

## Lane pill menu (Arrangement, existing target menu)

Gains `Re-enable automation` (when overridden) and `Delete automation` (when it has points).

## Track header

- Automation glyph button: visible when any lane on the track has points, or while the track
  shows automation. Toggles the track's automation. Drawn in the overridden style while one
  of the track's lanes is overridden.
- Tooltip: "Show automation" / "Hide automation" (+ "· N overridden").

## Transport

- Global Automation toggle: checked when all tracks show automation; click shows all or
  hides all. Shortcut unchanged.
- Re-enable chip: own toolbar part, never moved to the overflow; accent style; label
  "Re-enable automation"; tooltip with the count of overridden lanes.

## Markers

| State | Control | Lane |
|-------|---------|------|
| Automated | small filled dot by the value | normal envelope |
| Overridden | hollow dot, accent ring | envelope dimmed; pill marked |

Exact tokens from `DESIGN.md` via the `nota-design` skill. Markers appear on device cards,
instrument cards, rack chains, mixer strips (volume, pan, sends) and the track header
controls.

## MCP

- `list_automation`: each lane gains `overridden: bool`.
- New `reenable_automation { trackId?, laneIndex? }`: no arguments = all lanes; safety Write.
