---
name: soul
description: How to write soul music in Nota with built-in devices - 70-110 BPM live grooves, gospel-rooted chords, horn sections, Rhodes and organ, melodic bass and passionate, call-and-response vocals.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [soul, motown, gospel, r-and-b, vintage]
targets:
  genre: soul
---

# Soul

Passionate vocal music rooted in gospel and rhythm and blues: a live band with a tight
backbeat, organ and piano, horn sections, a melodic bass and powerful vocals with
call-and-response backing singers. Motown is bright and poppy, Southern soul raw and gritty,
neo-soul jazzy and laid-back.

## Tempo and feel

- **Tempo:** 70–110 BPM; ballads 60–75; Motown up to 130.
- **Swing:** straight with a slight lay-back; 6/8 and 12/8 for ballads.
- **Feel:** warm, emotional, played by people.

## Form

Verse–chorus, 2:30–4 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Horns or organ |
| Verse | 16 | Rhythm section, vocal |
| Chorus | 8–16 | Backing vocals answer, horns |
| Verse / chorus | 24–32 | |
| Bridge | 8 | Breakdown, often to drums and vocal |
| Vamp / outro | 8–16 | Repeated chorus line with vocal improvisation, fade |

## Drums

```
Kick   x . . . . . . . x . x . . . . .
Snare  . . . . x . . . . . . . x . . .     a fat backbeat, often with a tambourine
Hat    x . x . x . x . x . x . x . x .
Tamb   . . . . x . . . . . . . x . . .
```

- Warm, dry, slightly compressed drums; tambourine on the backbeat (Motown).
- In Nota, use **Nota Drum Rack** with the *Atelier* or *Velvet* kit, humanised.

## Bass and harmony

- **Keys:** major and minor; gospel colours.
- **Chords:** I – vi – IV – V, I – IV with gospel passing chords, minor 7 and dominant 7
  chords, plagal (IV – I) cadences.
- **Bass:** melodic and syncopated, with chromatic approach notes.
- **Melody:** powerful, expressive vocals with blue notes, bends and runs; backing singers
  answer the lead (call and response).

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Atelier* or *Velvet* | humanised with `nota-random` |
| Organ | Nota Volt (organ patch) with `nota-orbit` | `nota-orbit.Rate` for a rotary-like tremolo |
| Piano | `nota-mosaic` with a piano multisample | |
| Rhodes and Wurlitzer | `nota-keys` | `nota-keys.model` Tine or Reed |
| Horns | `nota-sampler` or `nota-mosaic` with brass multisamples | short stabs, swells |
| Bass | recorded bass or `nota-sampler` | `nota-valve.Model` Bass for warmth |
| Guitar | recorded guitar through `nota-valve` | `nota-valve.Model` Clean (0) |
| Tape warmth | `nota-vintage` on the bus | `nota-vintage.Drive` low |
| Space | `nota-reverb` | plate on vocals and horns, room on drums |

## Plug-in alternatives

Nota's built-ins cover the effects; soul relies on live or sampled instruments (organ, piano,
horns). No plug-in skill is required.

## Arrangement

- **Density:** rhythm section, keys, horns, lead and backing vocals.
- **Call and response:** backing vocals and horns answer the lead.
- **Energy curve:** builds to a vamp with vocal improvisation.

## Mix and loudness targets

- **Warm and natural:** tape-like saturation, moderate compression.
- **Vocal:** powerful and in front.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −12 to −10 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Quantised band:** soul is played; humanise everything.
- **Over-bright mix:** keep it warm.
- **Missing call and response:** the backing parts are part of the song.
