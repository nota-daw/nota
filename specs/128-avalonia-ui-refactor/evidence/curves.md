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

## Timing

A band of each EQ and the filter graph's handle dragged in circles, one move for each frame at 30 frames a
second, 055 against 056, three pairs stopped and three playing (Windows, Release). Frame times are p50 / p95 / p99.

| Run | Phase | Base, ms | Candidate, ms | p95 | Bytes | Dropouts |
|---|---|---|---|---|---|---|
| Stopped 1 | eq8 | 52.975 / 56.982 / 57.857 | 53.084 / 56.912 / 57.666 | -0.1 % | +0.1 % | 0 / 0 |
| Stopped 1 | dynamic | 53.560 / 58.090 / 77.943 | 53.575 / 57.710 / 59.004 | -0.7 % | +0.1 % | 0 / 0 |
| Stopped 1 | filter | 51.367 / 55.134 / 55.634 | 51.196 / 54.975 / 56.701 | -0.3 % | +0.0 % | 0 / 0 |
| Stopped 2 | eq8 | 53.389 / 57.219 / 58.077 | 53.181 / 57.170 / 57.649 | -0.1 % | +0.1 % | 0 / 0 |
| Stopped 2 | dynamic | 53.595 / 57.581 / 58.716 | 53.586 / 57.300 / 57.907 | -0.5 % | +0.1 % | 0 / 0 |
| Stopped 2 | filter | 51.233 / 55.250 / 55.916 | 51.845 / 63.751 / 81.900 | +15.4 % | +0.0 % | 0 / 0 |
| Stopped 3 | eq8 | 53.165 / 57.264 / 57.857 | 53.214 / 56.894 / 57.976 | -0.6 % | +0.1 % | 0 / 0 |
| Stopped 3 | dynamic | 53.652 / 57.825 / 58.604 | 53.667 / 57.634 / 58.191 | -0.3 % | +0.1 % | 0 / 0 |
| Stopped 3 | filter | 51.222 / 55.139 / 56.188 | 51.838 / 59.164 / 101.637 | +7.3 % | +0.0 % | 0 / 0 |
| Playing 1 | eq8 | 53.106 / 56.893 / 57.772 | 53.337 / 57.923 / 80.160 | +1.8 % | +0.1 % | 0 / 0 |
| Playing 1 | dynamic | 53.594 / 57.607 / 58.395 | 53.577 / 57.436 / 58.112 | -0.3 % | +0.1 % | 0 / 0 |
| Playing 1 | filter | 51.425 / 55.365 / 55.915 | 51.614 / 57.151 / 66.833 | +3.2 % | +0.0 % | 0 / 0 |
| Playing 2 | eq8 | 53.282 / 57.130 / 57.763 | 53.579 / 57.663 / 58.684 | +0.9 % | +0.1 % | 0 / 0 |
| Playing 2 | dynamic | 53.706 / 57.648 / 58.395 | 53.917 / 58.108 / 59.606 | +0.8 % | +0.1 % | 0 / 0 |
| Playing 2 | filter | 51.614 / 55.537 / 56.181 | 51.689 / 55.793 / 56.642 | +0.5 % | -0.0 % | 0 / 0 |
| Playing 3 | eq8 | 53.483 / 59.021 / 73.639 | 53.439 / 57.631 / 60.151 | -2.4 % | +0.1 % | 0 / 0 |
| Playing 3 | dynamic | 53.814 / 57.812 / 67.882 | 53.761 / 57.872 / 63.361 | +0.1 % | +0.1 % | 0 / 0 |
| Playing 3 | filter | 51.538 / 55.543 / 59.781 | 51.548 / 55.507 / 56.441 | -0.1 % | +0.0 % | 0 / 0 |

The filter phase had tail spikes in two stopped pairs, only in the candidate, which always ran second. With the
order reversed they did not come back, so they belong to the machine and not to the change:

| Stopped, candidate first | Base, ms | Candidate, ms |
|---|---|---|
| 1 | 51.623 / 55.497 / 56.830 | 51.652 / 55.782 / 56.414 |
| 2 | 51.413 / 55.172 / 55.767 | 51.625 / 55.659 / 56.442 |
| 3 | 51.324 / 55.305 / 56.247 | 51.589 / 55.598 / 56.459 |

There were no dropouts.
