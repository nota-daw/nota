# Bug assessment for PR #1265

Slug `pr1265-review` · 2026-12-14 · [GitHub review](https://github.com/nota-daw/nota/pull/1265) · Issue #1211
Verdict **valid**. High severity for fader loss.

## Report and symptom
A second MiniLab can lose its MCU faders. Learned controls lack OLED feedback, relearning the wheel changes its step size and mixer modes hide track names. Linux job 151836320816 failed the architecture check.

## Reproduction
Enable a main profile alongside another keyboard’s MCU profile. Move a learned CC, recapture CC 28 or 29 with values 65 and 62, then switch tracks in mixer mode. Expect independent faders, a parameter value, symmetric steps and updated track names. Run the architecture check with the PR files tracked.

## Suspected code paths and root cause hypothesis
ProtocolSurface searches all active profiles. RoleRouter releases learned CCs into a queue without source IDs. ControlClassifier lacks port context. MiniLabFeedback uses the mode-dependent controller summary. The architecture inventory omits MiniLabFeedback.cs.

## Proposed remediation
Pair only unambiguous inputs in MiniLabPorts and filter by active paired UID. Preserve source-aware dispatch for learned MiniLab controls in ControllerService and MidiLearnService. Pass port names through ControlCatcher and the mapping and setup windows. Use track selection and device focus for idle feedback. Register the new controller file in the input inventory.

## Tests to add or update
Extend MiniLabTests for multiple ports, learned claims, wheel capture and display state. Run managed checks including the inventory and controller smoke suites.

## Risks and considerations
Avoid guessing at physical identity from WinMM indices. Keep other controllers and playable notes unchanged. Preserve one MIDI Learn dispatch per gesture.

## Open questions
None.
