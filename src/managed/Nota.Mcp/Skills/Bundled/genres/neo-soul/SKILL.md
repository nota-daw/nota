---
name: neo-soul
description: How to write neo-soul in Nota with built-in devices - 70-95 BPM laid-back, behind-the-beat grooves, lush jazz chords on Rhodes, melodic bass, live drums with ghost notes and warm, organic vocals.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [neo-soul, soul, r-and-b, jazz, groove]
targets:
  genre: neo-soul
---

# Neo-Soul

Late-1990s soul revival with jazz and hip-hop: laid-back grooves where drums sit behind the
beat ("drunk" or "dilla" feel), lush extended chords on Rhodes, a melodic bass, live drums
with ghost notes and warm, organic, improvisational vocals.

## Tempo and feel

- **Tempo:** 70–95 BPM.
- **Swing:** 56–62 %, with the snare and hats late and the kick loose — unquantised feel.
- **Feel:** warm, relaxed, sensual.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Rhodes chords |
| Verse | 16 | Groove, vocal |
| Chorus | 8 | Harmonies |
| Verse / chorus | 24 | |
| Bridge / vamp | 8–16 | Vocal improvisation over a vamp |

## Drums

```
Kick   x . . . . . . x . . x . . . . .     loose, played
Snare  . . . . x . . g . . . . x . . g     late snare, ghost notes
Hat    x . x x x . x . x . x x x . x .     swung, behind the beat
```

- Push the snare 10–25 ms late; leave kicks unquantised.
- In Nota, use **Nota Drum Rack** with the *Velvet* or *Crate* kit; `nota-random`
  (`nota-random.timingMaxMs` 15) and Swing 60 %.

## Bass and harmony

- **Keys:** E♭, A♭, D♭, F minor, with jazz colour.
- **Chords:** minor 9, minor 11, major 9, dominant 13, chromatic slides: E♭maj9 – D7♯9 –
  Gm9 – C13; Fm9 – B♭13 – E♭maj9.
- **Bass:** melodic electric bass with slides, behind the beat.
- **Melody:** warm vocals with improvisation, harmonies, ad-libs.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Velvet* or *Crate* | late snare, Swing 60 % |
| Rhodes | `nota-keys` | `nota-keys.model` Tine, `nota-keys.hardnessPercent` 30, `nota-keys.tremolo` slow |
| Chord voicings | `nota-chord` | `nota-chord.shifts` for 9ths and 11ths, `nota-chord.strumMs` 10 |
| Bass | recorded or `nota-sampler` with an electric bass | `nota-sampler.glideMs` for slides |
| Organ | Nota Volt with `nota-orbit` | |
| Warmth | `nota-vintage` | `nota-vintage.Drive` low |
| Space | `nota-reverb` | room and plate |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Organic:** live-sounding drums, bass, keys, vocals.
- **Vamps:** long outros for improvisation.

## Mix and loudness targets

- **Warm,** soft highs, natural dynamics.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −12 to −10 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Quantised drums:** the behind-the-beat feel is the style.
- **Triads:** use extended chords.
