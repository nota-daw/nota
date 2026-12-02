# Fix for MIDI tools clearing note mute

- Date 2026-12-02
- Status applied
- [Assessment](assessment.md)

`MidiToolUtil.Tidy` copies the complete input note before changing pitch, timing, and velocity. The regression checks the selected note resized by Span and the unselected note that passes through cleanup.
