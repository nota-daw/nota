---
name: motown
description: How to write Motown-style soul in Nota with built-in devices - 110-135 BPM backbeat with tambourine, melodic bass, vibes, strings and horns, call-and-response vocals and bright hooks.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [motown, soul, 60s, pop, detroit]
targets:
  genre: motown
---

# Motown

The 1960s Detroit soul-pop sound: a driving beat with the snare and tambourine on every
beat, a busy melodic bass, vibraphone and piano, strings and horns, bright call-and-response
vocals and immediate hooks.

## Tempo and feel

- **Tempo:** 110–135 BPM; ballads 70–90.
- **Swing:** straight, slightly pushed.
- **Feel:** upbeat, joyful, danceable.

## Form

Short pop songs: 2:30–3 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4 | A bass riff, vibes or a drum fill |
| Verse | 8–16 | Lead and band |
| Chorus | 8 | Hook with backing vocals |
| Verse / chorus | 16–24 | |
| Bridge | 8 | A key change often follows |
| Final chorus | 8–16 | Up a step |

## Drums

```
Kick   x . . . x . . . x . . . x . . .
Snare  . . . . x . . . . . . . x . . .     or on every beat ("four on the snare")
Tamb   x . . . x . . . x . . . x . . .     tambourine on every beat
Hat    x . x . x . x . x . x . x . x .
```

- In Nota, use **Nota Drum Rack** with the *Atelier* or *Mirrorball* kit.

## Bass and harmony

- **Keys:** major (C, F, G, B♭).
- **Chords:** I – vi – IV – V, I – IV – V, secondary dominants; key change up a step.
- **Bass:** busy, melodic, syncopated with chromatic approach notes.
- **Melody:** bright lead with backing vocal answers ("ooh", echoed lines).

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Atelier* or *Mirrorball* | tambourine on every beat |
| Bass | recorded or `nota-sampler` with an electric bass | warm |
| Piano | `nota-mosaic` with a piano | |
| Vibraphone | `nota-physical` with `nota-orbit` | `nota-orbit.Rate` medium |
| Strings and horns | `nota-mosaic` with multisamples | |
| Guitar | recorded through `nota-valve` | `nota-valve.Model` Clean (0), chops on 2 and 4 |
| Mono feel | `nota-utility` | `nota-utility.Width` low on the band for a period sound |
| Space | `nota-reverb` | plate or echo chamber feel |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Full band** with strings and horns in choruses.
- **Key change** before the last chorus.

## Mix and loudness targets

- **Mid-forward,** bright vocals, tight bass.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −12 to −10 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Missing tambourine:** it drives the groove.
- **Static bass:** Motown bass is melodic and busy.
