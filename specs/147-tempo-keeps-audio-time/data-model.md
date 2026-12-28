# Data model: Unwarped audio keeps its place in time

No project file field, C ABI entry or managed type is added.

## Graph

| Field | Type | Meaning |
|---|---|---|
| `flatBpm` | number, BPM | The flat tempo the positions in this graph are written for |

- Set on every publish to the authoring BPM. Not saved: a project file already holds its BPM.
- Used only while the graph has no tempo map and is not held by hand (specs/146).
- Copied with the other graph-level fields (`inheritGraphLevel`).

## Conversion on a flat BPM change, `r = newBpm / oldBpm`

| Item | Warp off | Warp on |
|---|---|---|
| Clip start | × r | unchanged |
| Clip volume and pan envelope points, ADSR times | × r | unchanged |
| Source range, pitch, edge fades | unchanged | unchanged |
| Take origin and beats per frame | × r | × r (a take is always at natural speed) |
| Start of a linear recording in progress | × r | — |

MIDI, track automation, sections, markers, the loop and Session slots are unchanged.

## When it runs

| Event | Conversion |
|---|---|
| BPM set, no Tempo lane leading | yes |
| BPM set while a hand leads over the Tempo lane | no |
| Undo, redo or take retry, graph `flatBpm` ≠ current BPM | yes, on a copy |
| Undo to a graph with a Tempo lane, leading or held | no |
| Project load | no clips yet, nothing to convert |
