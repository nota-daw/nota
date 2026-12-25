# Mixer routing and meters · 048

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/048-mixer/spec.md) · [Plan](../slices/048-mixer/plan.md) · [Tasks](../slices/048-mixer/tasks.md)

One MixerView moves between the panel and its own window. Only a Mixer that can be seen reads meters.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| Whether the tick reads the Mixer's meters | MainWindow.IsMixerSeen | MixerChecks |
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
