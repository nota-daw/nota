# Bug assessment for CC redraw spikes

- Slug `cc-redraw-spikes`
- Created 2026-12-05
- Source [Nota issue #1185](https://github.com/nota-daw/nota/issues/1185), GitHub public issue
- Verdict valid
- Severity medium

A continuous swipe above or below a previous CC1 pass can leave alternating values over the swept range. The resulting spikes are present in the reported clip's controller data.

## Code path and cause

`PianoRollView.Controllers.cs` collects pointer samples in gesture order and then sorts them by beat. `ControllerStroke.Apply` replaces the original curve inside the stroke bounds. A perfectly monotonic swipe already follows that path. If the pointer doubles back while the button remains down, sorting mixes samples from the earlier and later passes within the gesture. The engine stores the submitted curve as a replacement. Confidence is high for the direction-change case. The screenshot alone cannot establish the exact pointer trajectory.

## Remediation and checks

Resolve overlapping samples in pointer order before preview and thinning. Retain the portions of the gesture and original curve outside the newly swept interval. Cover higher and lower redraws, direction reversals, and one commit per gesture with a headless pointer regression. The change stays in managed editing code.
