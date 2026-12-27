# Data model: ARA2 plug-ins on audio clips

## Engine

**AraLink** (shared by a clip and its split parts)

| Field | Meaning |
|---|---|
| `id` | stable, never 0, saved in the project |
| `copyOf` | id whose edits it starts from, or 0 |
| `ready` | atomic: the plug-in plays this clip |
| `progress` | atomic, 0–1, while analysing |
| `failed` | atomic: analysis failed |

`AudioClip::ara` is null on a track without an ARA plug-in that plays clips.

**AraSource**: a sample, its direction and its transposition. Two clips of one file share it when all three match.

**AraRegion** (derived, never saved): link, source, start and length in the source, start and length on the timeline (seconds), stretched or not.

**AraDocumentState** (what the engine hands to the plug-in after an edit): regions, tempo points, time signatures, track name and colour.

### Rules

- At most one device on a track plays clips: the first in the chain that can. While it is bypassed, the clips play as recorded.
- Clips with the same link never play overlapping parts of a source.
- Only audio tracks. Session clips have no link.

### States of a clip

```text
as recorded ──plug-in gets it──▶ analysing ──▶ played by the plug-in
     ▲                              │  │                 │
     │                              │  └── fails ──▶ as recorded, says so
     └── plug-in off, missing or removed ────────────────┘
```

## Project file

| Where | Field | |
|---|---|---|
| audio clip | `AraId` (optional) | the link id |
| plug-in state | container | plug-in state, then ARA archives, each with its ids |

The format version goes up by one. Older files need no migration.
