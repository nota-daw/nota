---
name: progressive-rock
description: How to write progressive rock in Nota with built-in devices - odd meters and tempo changes, long multi-part suites, virtuosic synths and guitars, Mellotron-style strings and themes.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [progressive-rock, prog, rock, 70s, odd-meter]
targets:
  genre: progressive-rock
---

# Progressive Rock

Ambitious rock with classical and jazz ambitions: long multi-part compositions, odd meters and
tempo changes, virtuosic keyboards and guitars, Mellotron-style strings and Moog-style leads,
recurring themes and concept albums. From 1970s symphonic prog to modern prog and prog metal.

## Tempo and feel

- **Tempo:** variable; sections from 60 to 180 BPM in one piece.
- **Meter:** 7/8, 5/4, 9/8, 11/8, changing meters and polymeters alongside 4/4.
- **Feel:** dramatic, intricate, epic.

## Form

Suites of 8–25 minutes in movements:

| Section | Length | What happens |
|---|---|---|
| Overture | 1–3 min | The main themes, instrumental |
| Song part | 3–5 min | Verses and choruses |
| Instrumental development | 2–6 min | Odd-meter passages, solos, theme variations |
| Interlude | 1–2 min | Quiet: acoustic guitar, piano, Mellotron |
| Climax / reprise | 2–4 min | The main theme returns, majestic |

## Drums

A 7/8 groove as 7 1/8 steps (grouped 2+2+3):

```
Kick   x . x . x . .
Snare  . . . . . . x
Hat    x x x x x x x
```

- Busy, melodic drumming with fills that follow the riff accents.
- In Nota, use **Nota Drum Rack** with the *Brass Room* kit; set the clip and time signature
  per section.

## Bass and harmony

- **Keys:** modal; frequent modulations.
- **Harmony:** extended and slash chords, quartal voicings, chromatic movement, pedal points.
- **Bass:** melodic, high-register lines and unison riffs with guitar and keys.
- **Themes:** recurring motifs developed across movements.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Brass Room* | |
| Moog-style lead | Nota Volt (mono saw, ladder-style low-pass) | glide 50–100 ms, filter envelope |
| Mellotron-style strings | `nota-mosaic` with tape-string multisamples, or Nota Consort | `nota-vintage.Wow` for the tape wobble |
| Organ | Nota Volt with `nota-orbit` and `nota-valve` | |
| Synth pads and arps | Nota Aurora, Nota Pentad, `nota-arp` | `nota-arp.steps` 7 for odd-meter arps |
| Guitars | recorded through `nota-valve` | Clean (0) for interludes, Lead (4) for solos |
| Piano | `nota-mosaic` with a piano multisample | |
| Space | `nota-reverb` and `nota-chamber` | halls for majestic sections |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Contrast:** alternate quiet and heavy, simple and complex.
- **Unisons:** guitar, bass and keys play riffs together.
- **Themes:** reprise them transformed.

## Mix and loudness targets

- **Dynamic range:** keep it; prog uses quiet passages.
- **Clarity:** each instrument in its own register.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −14 to −10 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Complexity without themes:** the listener needs a melody to follow.
- **No contrast:** constant virtuosity tires.
