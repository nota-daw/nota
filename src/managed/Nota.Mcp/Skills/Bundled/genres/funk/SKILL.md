---
name: funk
description: How to write funk in Nota with built-in devices - 95-120 BPM syncopated grooves on "the one", slap and pick bass, chicken-scratch guitar, clavinet, horn stabs and tight 16th-note interplay.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [funk, groove, bass, 70s, soul]
targets:
  genre: funk
---

# Funk

Groove music where every instrument is a drum: syncopated 1/16 interplay between drums, bass,
guitar and keys, with the strongest accent on the first beat of the bar ("the one"). Short,
percussive guitar and clavinet parts, slap or pick bass, tight horn stabs and chanted vocals.
P-funk adds synths; modern funk adds talk box and synth bass.

## Tempo and feel

- **Tempo:** 95–120 BPM.
- **Swing:** light 1/16 swing (52–57 %).
- **Feel:** tight and syncopated; everything locks; emphasis on the one.

## Form

Groove-based; vamps more than chord changes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Drum break or a guitar riff |
| Groove A | 16 | The main vamp, vocal |
| Hook | 8 | Chanted chorus, horns |
| Groove A | 16 | |
| Bridge / B section | 8 | A chord change or a breakdown |
| Break | 4–8 | Drums or bass alone |
| Groove / outro | 16 | Solos over the vamp |

## Drums

```
Kick   x . . x . . x . . . x . . . . .     syncopated kick, strong on 1
Snare  . . . . x . . g . g . . x . . g     backbeat plus ghost notes
Hat    x x x x x x x x x x x x x x x x     1/16 hats with accents
OH     . . . . . . . . . . . . . . x .
```

- Ghost notes on the snare are essential.
- In Nota, use **Nota Drum Rack** with the *Atelier* or *Mirrorball* kit, ghost notes at
  velocity 25–45.

## Bass and harmony

- **Keys:** E, A, D, G; Dorian and Mixolydian.
- **Chords:** one-chord vamps on dominant 7, 9 and 13 chords and minor 7 chords (E9, Am7); two-chord
  vamps (E7 – A7). Chromatic slides into chords.
- **Bass:** syncopated 1/16 lines with octaves, dead notes and slides; hits hard on the one.
- **Guitar:** muted 1/16 chicken-scratch strums on 9th chords; single-note riffs.
- **Melody:** chanted, rhythmic vocals; horn riffs as hooks.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Atelier* or *Mirrorball* | Swing 54 %, ghost notes |
| Clavinet | `nota-keys` | `nota-keys.model` Clav, `nota-keys.pickup` Upper, `nota-keys.damperPercent` 70 |
| Clav wah | `nota-auto-filter` on the clav or guitar | `nota-auto-filter.Env On` on, `nota-auto-filter.Env Amt` high (envelope filter) |
| Guitar | recorded guitar through `nota-valve` | `nota-valve.Model` Clean (0), `nota-valve.Treble` 7 |
| Bass | recorded bass, `nota-sampler`, or Nota Volt (synth bass, P-funk) | short, punchy |
| Bass compression | `nota-compressor` | `nota-compressor.Ratio` 4:1, fast attack |
| Horns | `nota-sampler` or `nota-mosaic` with brass | tight stabs |
| Synth lead | Nota Volt (square, glide) | P-funk style lead |
| Phaser | `nota-phaser` on the clav or Rhodes | |
| Space | `nota-reverb` | short room, mostly dry |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Interplay:** each instrument plays a different 1/16 rhythm; together they fill the grid.
- **Density:** drums, bass, guitar, clav or keys, horns, vocals.
- **Breaks:** drop to drums or bass alone, then bring everyone back on the one.

## Mix and loudness targets

- **Tight and dry:** little reverb; transients clear.
- **Bass:** loud and punchy; the low mids (200–800 Hz) carry its tone.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −11 to −9 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Everyone on the same rhythm:** funk needs interlocking parts.
- **Missing ghost notes:** the snare must breathe.
- **Long chords:** funk chords are short and percussive.
- **Losing the one:** the downbeat must hit hardest.
