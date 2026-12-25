# Contract: notes a track is sounding

One new read in `nota_engine.h`, beside `nota_engine_live_held_notes`:

```c
/* The pitches the track's instrument is currently held on, whatever holds them (clips, Session,
 * live input, routed MIDI), after the track's MIDI effects: out_bits[0] = pitches 0..63,
 * out_bits[1] = 64..127, bit = pitch % 64. Returns how many are held; 0 and cleared bits for an
 * unknown track, a frozen one or one whose instrument is missing or bypassed. Lock-free; for drawing. */
NOTA_API int32_t nota_track_sounding_notes(const NotaEngine* engine, int32_t track_id, uint64_t out_bits[2]);
```

- **Audio thread**: stores two relaxed atomics when the held set changes. No allocation, lock or I/O.
- **Routed MIDI**: added when read, from the words of the track's MIDI sources, so it costs the audio
  thread nothing.
- **Any null argument**: returns 0.
- **Managed**: `Track.ReadSoundingNotes(out ulong low, out ulong high)` in `Nota.Engine`; the import
  stays internal in `Nota.Engine/Interop`.
- **Smoke test**: a clip note appears and goes at its end; a live note to one track shows on that
  track only; a Chord effect's extra notes are included; stop clears the set; an unknown track gives 0.
