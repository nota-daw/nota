# Decisions

- The [Live 12 manual](https://www.ableton.com/en/live-manual/12/live-audio-effect-reference/#shifter) and its expanded and collapsed illustrations define the layout and behavior. Use native Nota controls and draw both curves from the processing function to avoid a second waveform model.
- Variable-rate overlapping delay taps preserve duration without a new library or FFT scheduling. Share Fusion's quadrature filter for image rejection in Freq. Scalar multiplication produces both Ring sidebands.
- The MIDI key path supplies held notes and events. Wheel events already arrive on the source expression stream. Carry normalized wheel data alongside key blocks through automation slices and deferred Master processing. This avoids encoding controllers as notes.
- Use the existing instrument-track MIDI output, including its MIDI effects. The native source menu has a single tap per MIDI track.
- A fixed 50 ms two-head window reproduced 440 Hz at +12 st but put the
  strongest partial of a 220 Hz note at 460 Hz. Matching the tap separation
  to a whole number of periods after consistent positive crossings restores
  the octave. For irregular signals the requested window stays in effect.
  The regression test measures 220, 330, 440 and 523 Hz inputs.
