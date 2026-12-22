# Data model
A patch owns four independent layer profiles, enable and level, shared voice settings and modulation. Capture replaces only the chosen profile. MIDI notes own transient oscillator, envelope and filter state.

## Stable parameter order

All 75 values are normalized. The first 20 are global sound controls. Each layer then occupies 13 consecutive values in Attack, Body, Harmonics, Tail order. The attack prefix is `strike` to distinguish it from the amplitude envelope. Each group stores enable, level, eight octave energy weights, noise, length and a label tag. The final three values are bend, mod wheel and view.

A capture analyses at most the first 480,000 frames of a clip region, trimming low-level edges before choosing the beginning, middle or end window. If the name hint cannot be resolved the UI displays a capture number. Matching names do not share audio state. Factory patches use built-in coefficients and require no sample files.
