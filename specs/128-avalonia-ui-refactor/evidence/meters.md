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

- MeterBar and MeterFader already repaint only when something moved, and hold no subscriptions.
- NotaGraph, SpectrumFill and Fft are stateless drawing and arithmetic.
- The compressor's gain-reduction history has the same 60 Hz mistake. It belongs to 056.
