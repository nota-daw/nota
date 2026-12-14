# Fix for PR #1265

## Summary
Corrected the four controller findings and registered MiniLabFeedback in the controller inventory for #1211.

## Changes
- MiniLabPorts pairs inputs by ALSA client or an unambiguous pair. ProtocolSurface checks that specific main input before suppressing mirrored bends.
- RoleRouter retains learned CC claims when a display is attached. ConnectedController forwards them to MIDI Learn, which reports the applied mapping to the originating display.
- Both capture paths give ControlClassifier the port name for MiniLab wheel detection.
- MiniLabFeedback reads selection and device focus independently of knob mode. Send labels follow the target bus.
- Reduced the measured ControllerService size and DrainSurface complexity limits.

## Tests added or updated
MiniLabTests covers port ambiguity, saved wheel direction and learned claims. The Modular UI test accepts `--minilab` for engine-backed feedback checks.

## Local verification
The solution built, both targeted smoke suites passed, and the architecture check accepted the new inventory entry.

## Deviations from assessment
None.

## Follow-ups
Check the new hardware cases in specs/130-minilab-3/quickstart.md.
