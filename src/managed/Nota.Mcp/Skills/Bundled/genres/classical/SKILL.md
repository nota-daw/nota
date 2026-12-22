---
name: classical
description: How to compose and mock up classical and orchestral music in Nota with built-in devices - orchestration, voice leading, expressive tempo and dynamics, articulations and a natural hall.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [classical, orchestral, orchestra, piano, chamber]
targets:
  genre: classical
---

# Classical

Western art music for orchestra, chamber ensembles, piano and voice, from the Baroque to the
present, plus its descendant, film and media orchestral music. In a DAW the work is twofold:
**composing** (melody, harmony, voice leading, form, orchestration) and **mock-up** (making
sampled or synthesized instruments sound like players in a hall).

## Tempo and feel

- **Tempo:** wide — Largo 40–60, Adagio 60–76, Andante 76–108, Allegro 120–156, Presto 168+.
- **Rubato:** tempo bends with phrasing; slow down at cadences and phrase ends (automate the
  tempo track or draw tempo changes).
- **Meter:** 4/4, 3/4, 6/8 and changing meters in modern works.
- **Feel:** expressive; dynamics from pp to ff.

## Form

Classical forms, shown with typical lengths for a single movement:

| Form | Shape | Notes |
|---|---|---|
| Binary / ternary | A B / A B A | Dances, short pieces, slow movements |
| Sonata form | Exposition (theme 1, transition, theme 2) – development – recapitulation – coda | First movements |
| Rondo | A B A C A | Finales |
| Theme and variations | A A' A'' … | |
| Film cue | Built to picture: a motif, development, a hit point, resolution | 1–3 minutes |

Phrases are usually 4 or 8 bars, in antecedent–consequent pairs (a question ending on a half
cadence, an answer ending on a full cadence).

## Drums

Orchestral percussion, not a drum kit:

```
Timpani  x . . . . . . . x . . . . . . .     root and fifth; rolls for swells
Bass drm x . . . . . . . . . . . . . . .     climaxes only
Cymbals  x . . . . . . . . . . . . . . .     crash on arrival points; suspended cymbal rolls into them
Snare    . . . . x x x x . . . . x x x x     military figures and rolls
```

- In Nota, use **Nota Drum Rack** with the *Pit* (orchestral percussion) kit; *Titan* (trailer
  percussion) for epic film music.

## Bass and harmony

- **Keys:** any; major and minor, with modulations to related keys (dominant, relative).
- **Harmony:** functional progressions — I – IV – V – I, I – vi – ii – V – I, circle of fifths
  sequences, secondary dominants, Neapolitan and augmented sixth chords before cadences.
- **Voice leading:** four-part writing as a base — move each voice by the smallest step,
  avoid parallel fifths and octaves, resolve leading tones up and 7ths down.
- **Bass line:** cellos and basses carry the harmonic bass; basses double cellos an octave
  below.
- **Melody:** singable themes with a clear climax note; motifs developed by sequence,
  inversion, augmentation and fragmentation.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Strings, woodwinds, brass, choir, piano | `nota-mosaic` with orchestral multisamples (SFZ, SF2 or sample packs), one track per section | `nota-mosaic.releaseTriggers` on, `nota-mosaic.velocityCurve` tuned per instrument |
| Expressive swells | automation of `nota-mosaic.volumeDb` or a CC on the sample set | dynamics drawn per phrase |
| Legato lines | `nota-mosaic` | `nota-mosaic.voiceMode` Mono, `nota-mosaic.glideMs` 20–60 for portamento |
| Synth orchestra | Nota Consort or Nota Aurora | string-like pads when samples are not available |
| Percussion | Nota Drum Rack, kit *Pit* or *Titan* | |
| Harp, celesta, mallets | `nota-physical` | bar and bell resonators |
| Humanised timing | `nota-random` | `nota-random.timingMaxMs` 10–20 per section |
| Hall | `nota-chamber` or `nota-reverb` on a shared return | `nota-chamber.Conv On` with a hall IR, or `nota-reverb.Decay` 2–3 s, `nota-reverb.Pre-Delay` 20–40 ms |
| Section EQ | `nota-eq-8` | gentle cuts only; no heavy processing |

## Plug-in alternatives

Nota's built-ins cover the effects and Mosaic plays sample sets. Large orchestral sample
libraries (often plug-ins) give the most realistic mock-ups; plug-in skills for them can be
used where available. No plug-in skill is required.

## Arrangement

Orchestration basics:
- **Registers:** melody in violins, flutes or a solo instrument; harmony in violas, horns,
  clarinets; bass in cellos, basses, bassoons.
- **Doubling:** a melody doubled at the octave (violins and flutes) carries further.
- **Contrast:** alternate sections (strings alone, then winds, then tutti).
- **Climaxes:** brass and percussion enter at the arrival point; save the full orchestra.
- **Mock-up:** stagger note starts, vary velocities and lengths, overlap legato notes slightly.

## Mix and loudness targets

- **Seating:** pan as the orchestra sits — violins left, violas centre-left, cellos centre-right,
  basses right, winds centre, brass centre-right, percussion at the back (more reverb).
- **Depth:** one shared hall reverb; send more for instruments further back.
- **Dynamics:** keep them; no bus compression or loud limiting.
- **Master:** a transparent limiter catching peaks, `nota-ceiling` at −1 dBTP.
- **Loudness:** −23 to −16 LUFS integrated (classical releases are quiet); film cues −24 LUFS
  for broadcast. Check with `nota-level` (`nota-level.outputLufs`).

## Common mistakes

- **Machine timing and flat dynamics:** the mock-up must breathe.
- **Every section playing all the time:** orchestration is about choosing who plays.
- **Parallel fifths and muddy low voicings:** keep wide intervals in the bass, close ones up high.
- **Several different reverbs:** one hall for all instruments keeps them in the same room.
- **Over-loud master:** classical music depends on its dynamic range.
