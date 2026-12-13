# Plan

## LILT extension for #1240

Use Nota's ONNX loader off the audio and UI threads. Commit a single selection edit only if notes still match. Store component curves and routing with expression. Reuse the Bend editor for inline strokes. Forward routed notes through bounded native MIDI scheduling and existing hosted event queues. No new dependencies, audio locks or model packaging. Validate managed inference, native routing and project round trips.

## Implementation details

The v5 kit at LILT/LILT supplies engine.py, two ONNX graphs and five 200 Hz fixtures.
The managed port runs the existing native CPU ONNX Runtime backend with one thread per session.
Each selection job opens two sessions, checks selection and clip identity before commit and stores
versioned settings plus rendered samples. The app does not load Python or PTH files.
The native engine sees the existing Bend curve and a packed route. Only hosted instruments
interpret that route. Native voices use fixed storage for 16 channels.

Local builds copy the two ONNX inference graphs beside the app. Published packages exclude them.

The Notes inspector defaults to conventional channel 1 and ±2 semitones. MPE is explicit.
Manual vibrato controls remain accessible when LILT pitch is switched off.

## Note duration and copies

Use the stored expression in note time at edit completion. Keep the oscillator independent
of the note length and adjust the end envelope. Recompose the audible bend around authored
edits. Keep editing functional without installed models, with no inference in drag handlers.

On resize or duplication run the same seeded LILT decoder used by the Vibrato retake
button. Share a worker session across the gesture. Recompute all envelopes on length
changes. Keep the note and its replacement expression together in the edit history.

Use a cancellable worker for inspector previews, the existing live note path for playback
and one final commit on release. Refresh selection state on changes and invalidate stale results.
