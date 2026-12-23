<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Automation review on PR #1315
## Report and reproduction
Greptile threads on feee1b2d6 (#144, #253, #264, #456). Valid. Editing the wrong target or clip and restoring muted automation have high impact.
## Root causes and proposed remediation
- AutomationNavigator looks up a hidden row before revealing it and retains a stale row across refresh. Expand ancestors and reacquire the row.
- AutoEditor routes by hover even during clip capture. Preserve captured gestures. Use visible automation selection for keyboard commands.
- History restores suppressed graph lanes without rebuilding override indices. Reconcile on undo and redo and test deleted and shifted lanes.
- AutomationContextMenu captures the lane index. Resolve the address at click time.
- SwitchTrack paints under its background and the binding lives on its host. Forward state and paint last.
- AutomationLaneVisibility drops exceptions in global mode. Persist effective visibility.
- Master volume uses graph-level points. Map the fader and use Mixer for menu and markers.
## Risks and checks
Exercise navigation, menu mutation, persistence and graph history in the existing UI and engine tests. Keep real-time work unchanged. Run architecture checks and CI.

## Follow-up review on d7366ca25
The row binding also misses SliderTrack. Forward its state and paint it last. Map instrument and MIDI rack addresses using the engine's nested-slot convention. Store an empty list for an all-hidden project. Track the latest clipboard source so a clip copy supersedes an older envelope on keyboard paste.
