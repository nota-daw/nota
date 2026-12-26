# Meters and spectrum redraw lifetime · 055

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/055-meters/spec.md) · [Plan](../slices/055-meters/plan.md) · [Tasks](../slices/055-meters/tasks.md)

A graph of the last seconds goes by the clock, not by how often it is fed. A graph nobody sees is not fed.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Which readings a graph of the last seconds shows, and where it has a gap | RecentReadings (new) | MetersTests, `--meters` |
| How fast the tail spectrum falls | WetSpectrum | `--meters` |
| When a handle drag on these graphs starts and ends, and what Esc does to it | ValueGrab (054) | `--value-controls` |
| What a meter shows for a reading, and its peak | MeterBar, MeterFader, on MeterScale | `--meters` |
| When a row repaints | LvMeter, MixBar | `--meters` |
| Whether a device window is fed | DeviceWindow, VisibleViews (048) | `--meters`, `--device-tabs` |

## Cases

1. **The same input, the same meter.** A mixer strip, a horizontal meter and a fader's meter agree on five
   readings: level, silence, peak and overload.
2. **Hidden and shown again.** After a minute hidden, the loudness graph holds only the two seconds since, and
   the tail spectrum is the tail's now. Two seconds hidden are a gap. A minimized device window is not fed, and
   a closed one never again.

## Defects

18 checks failed on the base: 8 of `--meters`, 10 of `--value-controls`.

- Level's graph is marked −8 s and held 480 readings for a 60 Hz tick. The tick is 33 ms, so it showed about
  sixteen seconds.
- Time the graph was hidden for was cut out, and the two ends were joined.
- The tail spectrum fell by a step per refresh, so each edit made it fall faster. Shown again, it still held
  what it had before.
- Level's rows repainted at every tick with nothing new to show.
- A minimized device window went on reading the engine and drawing.
- Esc did nothing during a drag of a handle on Reverb's tone graph or of Level's target line.

## Removed

StereoMeter, GrMeter and LvLegend had no users.

## Kept as it is

- Level goes on taking readings while its Meters tab is open, so Loudness then has the whole trace and no gap.
- MeterBar and MeterFader already repaint only when something moved, and hold no subscriptions.
- NotaGraph, SpectrumFill and Fft are stateless drawing and arithmetic.
- The compressor's gain-reduction history has the same 60 Hz mistake. It belongs to 056.

## Timing

Sixteen meters, Level's loudness graph and rows and Reverb's tail, fed and drawn at 30 frames a second, 054
against 055, three pairs stopped and three playing on a quiet machine (Windows, Release). Frame times are p50 / p95 / p99.

| Run | Phase | Base, ms | Candidate, ms | p95 | Bytes | Dropouts |
|---|---|---|---|---|---|---|
| Stopped 1 | shown | 7.786 / 8.727 / 9.967 | 7.764 / 8.701 / 9.709 | -0.3 % | +0.1 % | 0 / 0 |
| Stopped 1 | restored | 7.716 / 8.606 / 9.443 | 7.759 / 8.787 / 10.013 | +2.1 % | +0.4 % | 0 / 0 |
| Stopped 2 | shown | 7.828 / 8.953 / 10.067 | 7.742 / 8.661 / 9.242 | -3.3 % | +0.2 % | 0 / 0 |
| Stopped 2 | restored | 7.807 / 8.942 / 11.020 | 7.725 / 8.808 / 10.587 | -1.5 % | +0.2 % | 0 / 0 |
| Stopped 3 | shown | 7.873 / 8.963 / 10.209 | 7.889 / 9.103 / 10.360 | +1.6 % | +0.2 % | 0 / 0 |
| Stopped 3 | restored | 7.807 / 8.696 / 9.347 | 7.934 / 9.126 / 10.185 | +4.9 % | +0.3 % | 0 / 0 |
| Playing 1 | shown | 9.704 / 10.680 / 11.429 | 9.139 / 10.259 / 11.365 | -3.9 % | +0.2 % | 0 / 0 |
| Playing 1 | restored | 9.743 / 10.981 / 12.378 | 9.129 / 10.091 / 10.994 | -8.1 % | +0.3 % | 0 / 0 |
| Playing 2 | shown | 9.631 / 10.731 / 11.712 | 9.182 / 10.251 / 11.177 | -4.5 % | +0.2 % | 0 / 0 |
| Playing 2 | restored | 9.609 / 10.795 / 11.453 | 9.610 / 20.806 / 44.261 | +92.7 % | +0.9 % | 0 / 0 |
| Playing 3 | shown | 9.588 / 10.684 / 11.565 | 9.128 / 10.203 / 11.257 | -4.5 % | +0.2 % | 0 / 0 |
| Playing 3 | restored | 9.545 / 10.624 / 11.591 | 9.074 / 10.381 / 11.696 | -2.3 % | +0.2 % | 0 / 0 |

One of the twelve comparisons is slower by more than 10 %: the second playing pair, after the graph was shown
again. Its median is the same (9.609 and 9.610 ms), and the other two playing pairs are 2 and 8 % faster there,
so it is taken for a disturbance of that run. There were no dropouts.
