# Filter and EQ coordinates · 056

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/056-curves/spec.md) · [Plan](../slices/056-curves/plan.md) · [Tasks](../slices/056-curves/tasks.md)

A graph draws its curve and moves its handles by one frequency axis. A drag counts from where the press found
the values, ends once, and Esc takes all of it back.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Where a frequency is on a graph, and which one is there | LogAxis (new) | CurvesTests, `--curves` |
| What a drag of an EQ node changes, for the picked bands together | EqBandDrag (new) | `--curves` |
| Which parameters a drag has in hand, and what they were | ParamHold (new) | `--curves` |
| When a handle drag starts and ends | ValueGrab (054) | `--value-controls` |
| Which automation lanes a drag wrote | DragHistory (054) | `--value-controls` |
| Which gain-reduction readings are shown | RecentReadings (055) | `--curves`, CurvesTests |

LogAxis replaces eight copies of the same arithmetic. EqBandDrag replaces the two copies in EQ-8 and the
Dynamic EQ.

## Cases

1. **The edited band matches the curve.** At three graph sizes and each dB scale, the dragged node of both EQs
   is under the pointer and at the band's own response at its frequency, within 0.6 px.
2. **Past the graph is the limit.** Dragged far outside, frequency, gain, Q and the Dynamic EQ's range stop at the
   parameter's limits and come back with the pointer. Two picked bands keep their distance after one of them
   met a limit.

## Defects

46 checks failed on the base: 9 of `--curves`, 37 of `--value-controls`. Both cases already held for the nodes.

- Esc did nothing during a drag on the EQs, the filter, compressor and Vocoder graphs.
- A node's drag writes up to three automation lanes. With recording on, only the first could be taken back.
- The compressor's gain-reduction graph is marked −4 s and showed about eight. Time it was hidden for was cut
  out, and the two ends were joined.

## Kept as it is

- The spectrum matching, the EQ dock, the pitch graphs, the limiter graphs and the splash art hold no
  coordinates that are edited. They were read and not changed.
- Alt-drag on a Dynamic EQ node is meant to set the band's range. Alt-click opens the typed value first, so
  the drag never starts. It was so before this change and is left for an issue of its own.
