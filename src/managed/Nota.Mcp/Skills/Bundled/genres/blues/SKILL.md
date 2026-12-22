---
name: blues
description: How to write blues in Nota with built-in devices - the 12-bar form, shuffle and slow 12/8 feels, dominant 7th chords, blue notes and bends, and call and response between voice and guitar.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [blues, 12-bar, shuffle, guitar, delta]
targets:
  genre: blues
---

# Blues

African-American music from the Deep South and the cities it moved to: the 12-bar form,
dominant 7th chords, blue notes and string bends, shuffle and slow 12/8 grooves, and call and
response between the voice and the guitar or harmonica. Delta blues is solo acoustic; Chicago
blues is electric with a band.

## Tempo and feel

- **Tempo:** slow blues 50–70 (12/8); shuffles 90–140.
- **Swing:** triplet shuffle (67 %).
- **Feel:** expressive, raw, soulful.

## Form

The **12-bar blues** (I7 – IV7 – V7), repeated:

| Bars | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | 12 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Chord | I7 | IV7 | I7 | I7 | IV7 | IV7 | I7 | I7 | V7 | IV7 | I7 | V7 |

(Bar 2 on IV is the "quick change"; bar 12 is the turnaround.) AAB lyrics: a line, the line
repeated, an answering line. Songs run 3–6 choruses with solo choruses between.

## Drums

The shuffle (triplet grid, 12 steps per bar):

```
Kick   x . . x . . x . . x . .
Snare  . . . x . . . . . x . .     backbeat on 2 and 4
Hat    x . x x . x x . x x . x     the shuffle "long-short"
```

- In Nota, use **Nota Drum Rack** with the *Atelier* or *Velvet* kit; Swing 66 %.

## Bass and harmony

- **Keys:** E, A, G, C, B♭.
- **Chords:** dominant 7ths and 9ths; the 12-bar and 8-bar blues; minor blues (i – iv – V7).
- **Bass:** walking lines or the shuffle boogie (root, 3rd, 5th, 6th, ♭7).
- **Melody:** minor pentatonic and blues scale over major chords; bends, slides, vibrato;
  the guitar answers each vocal line.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Atelier* or *Velvet* | Swing 66 % |
| Electric guitar | recorded through `nota-valve` | `nota-valve.Model` Blues (2), `nota-valve.Gain` 5–6, `nota-valve.Middle` 7 |
| Harmonica | `nota-mosaic` with a multisample, through `nota-valve` | `nota-valve.Model` Boost (1) for the "bullet mic" tone |
| Piano | `nota-mosaic` | boogie-woogie left hand |
| Organ | Nota Volt with `nota-orbit` | |
| Bass | `nota-mosaic` or `nota-sampler` | |
| Space | `nota-reverb` | spring-like short room; `nota-delay` slapback |

## Plug-in alternatives

Nota's built-ins cover the effects. No plug-in skill is required.

## Arrangement

- **Call and response:** the instrument fills the gaps after each vocal line.
- **Solo choruses** between vocal choruses.

## Mix and loudness targets

- **Warm and live,** mid-forward guitar.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −13 to −10 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Straight 1/8s:** most blues shuffles.
- **Too many notes:** blues is about phrasing and space.
