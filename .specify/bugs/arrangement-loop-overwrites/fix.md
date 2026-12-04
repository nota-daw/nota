# Arrangement loop overwrite and handle fix

- Looping MIDI and audio overwrite remainders use the same slice paths as split clips, preserving the source phase and audio fade timing.
- The Arrangement uses one bottom-right loop target for drag selection and ADSR hit-testing. A release handle near the corner moves above it and remains editable.
