# Mosaic render overhead
- Slug `instrument-17`, 2026-12-18
- Verdict **valid**, medium severity, Refs #1076

## Report and symptom
[PR #1307 CI](https://github.com/nota-daw/nota/actions/runs/50128712630/job/154690506286) counts 4.61 M instructions against 4.48 M (+2.86%, limit +1%).
## Reproduction
Run the engine performance gate for instrument-17 with one empty Mosaic and MIDI input.
## Suspected code paths and root cause hypothesis
Mosaic.cpp calls wake before checking the program. Every awake render publishes 160 atomic slots even when no program ever played.
## Proposed remediation
Track whether retired voices need publication in Mosaic.h and Mosaic.cpp. Clear the last slots before advancing the epoch. Extend test_devices_mosaic_sf2.cpp to cover repeated switches and slot reuse.
## Risks and considerations
Keep per-slot identity stable for concurrent reap. Preserve held samples without retaining unrelated programs.
## Open questions
Confirm the instruction delta on Linux.
