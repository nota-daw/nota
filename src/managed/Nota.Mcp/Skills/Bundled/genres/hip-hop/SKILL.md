---
name: hip-hop
description: How to write hip-hop and rap beats in Nota with built-in devices - 80-100 BPM boom bap and modern grooves, sampled loops, hard kicks and snares, a bass that follows the kick, and room for the rap.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [hip-hop, rap, boom-bap, beats, sampling]
targets:
  genre: hip-hop
---

# Hip-Hop / Rap

Beat-driven music made for rapping: a drum groove with a hard kick and snare, a loop (sampled
or played), a bass that follows the kick, and space for the voice. Boom bap (1990s East Coast)
is sample-based and swung; West Coast adds synth leads and funk; modern hip-hop borrows from
trap (see the `trap` skill). The beat serves the rapper.

## Tempo and feel

- **Tempo:** 80–100 BPM for boom bap; 85–95 typical. West Coast 90–105.
- **Swing:** 56–62 % on 1/16 — the "MPC swing"; kicks and snares slightly off-grid.
- **Humanise:** velocity variation on hats (±15); quantise kicks to 80–90 %.
- **Feel:** head-nodding, confident.

## Form

Built around 16-bar verses and 8-bar hooks; 3–4 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | The loop alone, or filtered |
| Verse 1 | 16 | Full beat, the rap |
| Hook | 8 | A sung or chanted hook, sometimes an extra layer |
| Verse 2 | 16 | A variation (drop the bass for 2 bars, a new sample chop) |
| Hook | 8 | |
| Verse 3 or bridge | 8–16 | |
| Hook / outro | 8 | |

## Drums

```
Kick   x . . . . . . x . . x . . . . .     boom bap: 1, the "a" of 2, the "and" of 3
Snare  . . . . x . . . . . . . x . . .     hard snare on 2 and 4
Hat    x . x . x . x . x . x . x . x .     swung 1/8 or 1/16 hats, velocity varied
Ghost  . . . . . . . . . . . g . . . .     a ghost kick or snare
```

- **Kick:** punchy and round, often layered; **snare:** loud and cracking, with a short room.
- **Variations:** drop the drums for the last bar of a 4 or 8; switch kick patterns between
  verse and hook.
- In Nota, use **Nota Drum Rack** or **Nota Rhythm** with the *Crate* (90s boom bap) kit, or
  *Cellar*; Swing 58–60 %.

## Bass and harmony

- **Keys:** minor; samples decide the key (jazz and soul loops in E♭, A♭, F minor).
- **Harmony:** a 1–4 bar loop — a sampled phrase, a piano or Rhodes progression, strings, horns.
  Minor 7th and 9th chords; ii – V movements from jazz samples.
- **Bass:** follows the kick rhythm on the root; a deep sine or a filtered bass guitar.
- **Melody and flow:** the rap is the melody; keep the loop sparse in the vocal range
  (1–4 kHz) and leave gaps for the flow. Hooks are chanted or sung.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack or Nota Rhythm, kit *Crate* or *Cellar* | Swing 58–60 % |
| Sample loop | `nota-sampler` | Slice a phrase, re-sequence the chops; `nota-sampler.transposeSt` to fit the key |
| Keys | `nota-keys` | `nota-keys.model` Tine, a little `nota-keys.agePercent` |
| Bass | Nota Volt (sine) or `nota-sampler` with a bass sample | Mono, following the kick |
| Vinyl colour | `nota-vintage` on the loop | `nota-vintage.Crackle` low, `nota-vintage.Tone` darker |
| Sampler grit | `nota-crush` on drums | `nota-crush.Bits` 12, `nota-crush.Rate` reduced, light |
| Drum bus | `nota-compressor` | `nota-compressor.Ratio` 4:1, 4–6 dB, parallel |
| Vocal | `nota-compressor`, `nota-dynamic-eq`, `nota-eq-8` | heavy compression, de-essing |
| Space | `nota-reverb` and `nota-delay` | short room on the snare; delay throws on the hook |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Density:** drums, bass, a loop and 1–2 extra layers; leave space for the voice.
- **Energy curve:** steady; variation through drop-outs and hook layers.
- **Drops:** cut the drums or the bass for a bar to emphasise a line.

## Mix and loudness targets

- **Kick and snare:** the loudest elements after the vocal.
- **Vocal:** dry, upfront and dense; compress for consistency.
- **Loop:** cut 1–4 kHz where the voice sits; high-pass at 100–150 Hz.
- **Low end:** mono below 120 Hz (`nota-utility.Mono Below`).
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −9 to −7 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Busy loop:** a dense loop fights the rap.
- **Quantised drums:** without swing the groove dies.
- **Weak snare:** boom bap lives on the snare.
- **Uncleared samples:** use your own recordings, a pack you have rights to, or replay.
