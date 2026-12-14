# State ownership and transitions

All models below are proposed in-memory concepts. There are no new serialized project fields, engine handles, settings keys or public IPC messages.

| Owner | Data and identity | Transitions and invariants |
|---|---|---|
| Detail coordinator | Placement, visible tab, mode, current target, selection origin, selected track, ordered clips, session slot and eligibility | Each event yields one decision for visible surface, hidden target, editor action and device track. Keep, clear and replace are distinct. An empty slot cannot retain the old Pattern target. |
| Selection adapter | Project revision and native track IDs, arrangement clip index or session scene | Use a discriminated target (none, arrangement, session) rather than passing sentinel values around. Re-read indices after structural edits or project replacement. Never treat a scene as an arrangement index. |
| Similar-search state | Monotonic request generation, requested path, rows, reference, status | Idle → pending → results, empty or failed. Clear, newer search, disposal, applied tree replacement and successful reveal invalidate older generations before publishing changes. A failed reveal keeps the current intent. Only the current result can publish on the UI thread. Folder listing has an independent generation. |
| Appearance section | Current header side, menu visibility and platform capability | Read initial snapshot, subscribe once while active, synchronize external changes, release on detach. A user choice differing from the persisted value writes once. External refresh never writes. Reattach re-reads current state. |
| Tab selection | Device instance, available tab IDs and active ID | Initialize against device defaults. Selection updates highlight, content and extras together. Callback order follows the device contract. Destroying a card releases its handlers. |
| Group move | Gesture ID, original row indices, row kinds, linked partner flags, copy mode, requested delta | Begin captures stable inputs. Preview and commit use one validity rule. If the project invalidates the row mapping, cancel and reload before applying any edit. |
| Stretch | Original clip ownership, note indices, starts, lengths, anchor, edge, direction, scale bounds and grid | Preview is always derived from original values. Commit uses the last valid result. Cancellation restores the original notes, lengths and owners. Invalidate on project replacement. |
| Feature review | Area, tracked path, logical symbol, decision, owner, scenario, test ID, evidence, disposition | Seed paths in [inventory.tsv](inventory.tsv). Expand mixed types by decision. Unreviewed → change required or retained with rationale → verified. Carry symbol mappings through moves and splits. |
| Quality finding | Rule, project, symbol or clone fingerprint, measured value, locations and comparison value | New, unchanged, improved, worsened or resolved. A reviewed exception has one rule and target, bound, rationale and review condition. A baseline entry is temporary debt. |

## Lifetime rules

The current UI thread remains responsible for publishing screen state. Build an immutable input snapshot once per selection or gesture start where possible. Retain mutable scratch buffers within one gesture to avoid allocating a new note collection on every move. Versions are local to their owner. Do not use a global generation that cancels unrelated features.

Keep one owner for each external subscription, timer and cancellation source. When a panel moves to a floating host, transfer or rebind the host without duplicating subscriptions. Closing a host cannot dispose application services. The app lifetime owns the engine. Existing render suspension excludes both polling and autosave. Neither the note preview clock nor frame callbacks become sources of musical time.
