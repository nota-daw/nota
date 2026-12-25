# Mixer routing and meters · 048

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/048-mixer/spec.md) · [Plan](../slices/048-mixer/plan.md) · [Tasks](../slices/048-mixer/tasks.md)

One MixerView moves between the panel and its own window. Only a Mixer that can be seen reads meters.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Whether the tick reads the Mixer's meters | VisibleViews (from package 049, before that MainWindow.IsMixerSeen) | MixerChecks |
| When the Stereo Map asks for a frame | StereoMapView.RequestFrame | MixerChecks |
| Which track and bus a send edits | SendControl | MixerChecks |
| A track's Cue, and every key that shows it | CueKey | MixerChecks, CueOutputTests |
| One undo step per volume or pan gesture | MixGesture | MixUndoTests |
| Section visibility and strip devices | StripSection, MixerDeviceList | MixerDevicesChecks |

The sends, Cue keys and gestures had one owner each already, apart from the faders that draw them, so
they stay. MixerChecks (`--mixer-hosts`) is a new route in the three build scripts.

## Cases

1. **Cue and send changes update the intended track in either host.** In the panel, in the window and in
   the panel again, with full and compact strips, a send and a Cue key change their own track only. This
   also holds when another track goes during the drag.
2. **Hidden meters stop, and one listener comes back.** The tick reads the strips once while they can be
   seen and not at all otherwise. The Stereo Map draws once for each rendered frame, also after it moved
   between hosts three times or its window closed.

## Defects

Each failed on the base.

- With the clip editor maximized or the Mixer window minimized, the tick went on reading every strip.
- A hidden Stereo Map asked for a new frame on every frame.
- With the main window minimized, the meters of an open Mixer window stood still.

## Behaviour to know

- When a track is added, or a Cue key brings in the Cue strip, the strips are built again. A fader drag in
  progress ends there, with its value and undo step kept, as before.
- Sends have no undo step, as before.

## Timing

A temporary harness, not committed, runs the app's own tick over 16 instrument tracks and the main window
at 1500 × 900. After 30 s of warm-up it measures 15 s with the Mixer docked, in its own window, hidden
(that window minimized) and docked again. Base and candidate alternate. Interval is the time from frame to
frame, p50/p95/p99 in ms.

| Pair | Mixer | Base | Candidate | p95 | Bytes base / candidate | Xruns |
|---|---|---|---|---:|---:|---:|
| stop 1 | docked | 48.851/49.743/50.302 | 48.820/49.772/50.140 | +0.1% | 1605888 / 1579816 | 0 / 0 |
| stop 1 | detached | 50.084/51.127/51.804 | 50.013/51.244/51.884 | +0.2% | 2587840 / 2282584 | 0 / 0 |
| stop 1 | hidden | 48.886/49.731/50.091 | 48.742/49.547/49.963 | -0.4% | 1974800 / 1543872 | 0 / 0 |
| stop 1 | restored | 48.811/49.767/50.110 | 48.834/49.699/50.083 | -0.1% | 1410384 / 1325016 | 0 / 0 |
| stop 2 | docked | 48.743/49.769/50.291 | 48.808/49.675/50.082 | -0.2% | 1459744 / 1525440 | 0 / 0 |
| stop 2 | detached | 50.044/51.013/51.555 | 50.143/51.217/51.628 | +0.4% | 2509184 / 2553504 | 0 / 0 |
| stop 2 | hidden | 48.774/49.723/50.100 | 48.748/49.598/50.179 | -0.3% | 1995664 / 1560824 | 0 / 0 |
| stop 2 | restored | 48.769/49.635/49.897 | 48.842/49.559/49.971 | -0.2% | 1333840 / 1378856 | 0 / 0 |
| stop 3 | docked | 48.751/49.545/50.035 | 48.768/49.639/50.082 | +0.2% | 1565720 / 1240008 | 0 / 0 |
| stop 3 | detached | 50.041/51.093/51.526 | 49.994/51.108/51.555 | +0.0% | 2589600 / 2479752 | 0 / 0 |
| stop 3 | hidden | 48.822/49.655/50.081 | 48.812/55.531/109.160 | +11.8% | 1990976 / 1515744 | 0 / 0 |
| stop 3 | restored | 48.791/49.498/49.892 | 48.756/49.677/50.220 | +0.4% | 1302784 / 1363528 | 0 / 0 |
| play 1 | docked | 61.452/62.961/63.866 | 60.646/62.173/63.928 | -1.3% | 64535584 / 34785096 | 0 / 0 |
| play 1 | detached | 68.031/70.073/71.708 | 67.290/69.029/69.883 | -1.5% | 67686888 / 67635824 | 0 / 0 |
| play 1 | hidden | 66.786/68.358/68.876 | 60.363/61.936/63.356 | -9.4% | 67017616 / 59740960 | 0 / 0 |
| play 1 | restored | 61.195/63.063/64.325 | 60.691/62.305/64.008 | -1.2% | 64484712 / 64462832 | 0 / 0 |
| play 2 | docked | 60.628/62.071/63.652 | 60.627/62.671/64.293 | +1.0% | 34762000 / 64523704 | 0 / 0 |
| play 2 | detached | 67.457/69.406/70.757 | 67.582/69.757/72.663 | +0.5% | 67577216 / 67650664 | 0 / 0 |
| play 2 | hidden | 66.008/68.004/69.920 | 60.405/61.857/62.596 | -9.0% | 66926760 / 59734000 | 0 / 0 |
| play 2 | restored | 60.582/62.312/64.338 | 60.564/62.306/64.660 | -0.0% | 64472360 / 64473488 | 0 / 0 |
| play 3 | docked | 60.553/62.015/62.847 | 61.325/63.014/64.351 | +1.6% | 34780640 / 64548336 | 0 / 0 |
| play 3 | detached | 67.580/69.697/74.381 | 68.249/70.149/72.479 | +0.6% | 67661888 / 67551816 | 0 / 0 |
| play 3 | hidden | 66.028/68.090/90.096 | 61.114/62.680/63.673 | -7.9% | 66988128 / 59735304 | 0 / 0 |
| play 3 | restored | 60.787/62.355/64.044 | 61.212/62.987/64.079 | +1.0% | 64487048 / 64475600 | 0 / 0 |

While playing, a hidden Mixer now costs 8 to 9% less at p95 and allocates 11% less. The other hosts stay
within 2%. In stop 3 the hidden Mixer has one burst of slow frames, which the two other pairs do not
repeat. The first stopped pair was disturbed by a build of another program and was taken again. In some
runs about 30 MB more is allocated once in the first phase, in base and candidate alike.

## Verification

Local Windows build on top of 047: 666 unit tests, every headless route of `scripts/build-win.ps1` and
`--localization` passed, and `--mixer-hosts` runs 46 cases. After the last merge of 047 the unit tests,
`--mixer-hosts` and the architecture check were run again. That check reports 0 above candidate limits.
The full smoke run was not repeated locally, because it runs out of memory on this 8 GB machine. CI covers
it.

No file-format change. No new dependencies or native edits.
