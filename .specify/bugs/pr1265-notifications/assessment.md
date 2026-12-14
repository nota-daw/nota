# Bug assessment for PR #1265, learned MIDI notifications

2026-12-14 · [Review](https://github.com/nota-daw/nota/pull/1265#discussion_r4917070389) · #1211
Verdict **valid**, medium severity.

## Report and symptom
A learned MiniLab CC changes the target and OLED but scripts and Recent Controls miss it.

## Reproduction
Map CC 86 to Pan with MiniLab feedback active. Move it once and check the incoming event and discovery count. Both should report one move.

## Suspected code paths and root cause
MidiLearnService.Tick records controls and raises Incoming. DispatchFromController bypasses both when the controller claims the message. MainWindow.Scripts uses Incoming for midiCc.

## Proposed remediation
Share observation logic across both paths. Notify once for a matched forwarded message outside the per-target loop.

## Tests and risks
Extend the headless MiniLab check for fan-out, unmapped messages, zero CC values and note releases. Preserve one application per target and avoid duplicate activity.

## Open questions
None.
