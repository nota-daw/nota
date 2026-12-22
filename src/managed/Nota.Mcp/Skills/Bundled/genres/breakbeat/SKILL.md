---
name: breakbeat
description: How to write breakbeat and big beat in Nota with built-in devices - 125-140 BPM chopped funk breaks, syncopated kicks, acid and distorted basses, stabs, samples and filter-driven energy.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [breakbeat, big-beat, breaks, electronic, dance]
targets:
  genre: breakbeat
---

# Breakbeat

Dance music built on broken, syncopated drum breaks instead of a four-on-the-floor kick.
It covers UK breaks and nu-skool breaks (130–140 BPM, rolling basslines), 1990s big beat
(funky, sample-heavy, distorted) and Florida breaks. The drums come from chopped funk and
soul breaks or are programmed in their image.

## Tempo and feel

- **Tempo:** 125–140 BPM; big beat 100–130; nu-skool breaks 130–138. Meter 4/4.
- **Swing:** taken from the break; programmed hats 52–56 %.
- **Feel:** funky and driving, with the snare on 2 and 4 and the kick moving around it.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 16 | A filtered break, a sample or a stab |
| Groove | 16–32 | Full break, the bassline, a hook |
| Breakdown | 8–16 | Break out; a vocal sample, pads |
| Build | 8 | A rising filter, a snare roll, a break edit |
| Drop | 16–32 | Full energy, the main hook |
| Outro | 16 | Break and bass, filtered |

## Drums

```
Kick   x . . . . . . . . . x . . . . .     the classic break: kick on 1 and the "and" of 3
Snare  . . . . x . . . . . . . x . . .     snare on 2 and 4
Ghost  . . . . . . . g . g . . . . g .
CH     x . x . x . x . x . x . x . x .
Var    x . . . . . x . . . x . . . . .     alternative kick for the second bar
```

- **Breaks:** slice a funk break and re-order the hits; layer a punchy kick and snare under it.
  Pitch the break up or down to fit the tempo instead of stretching it.
- **Edits:** stutters, reversed hits and half-bar repeats at the ends of phrases.
- In Nota, load a break into `nota-sampler` (Slice) or use **Nota Drum Rack** with the
  *Breakline* or *Crate* kit; *Circuit* (electro box) for electro-breaks.

## Bass and harmony

- **Keys:** minor and blues; often one or two chords.
- **Bass:** a rolling, syncopated 1/16 bassline (nu-skool), an acid line, or a distorted,
  filtered bass riff (big beat). Mono below 150 Hz.
- **Harmony:** stabs (minor chords, brass hits, organ), rock or funk guitar samples.
- **Melody and topline:** vocal samples and shouts, a short riff repeated with filter changes.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Breaks | `nota-sampler` with a break, or Nota Drum Rack, kit *Breakline* or *Crate* | Slice by transients |
| Break edits | `nota-beat-repeat` on the drums | `nota-beat-repeat.Chance` 20–40 %, `nota-beat-repeat.Grid` 1/16, `nota-beat-repeat.Interval` 1 bar |
| Bass | Nota Volt (saw, resonant low-pass) | filter envelope, glide for acid lines |
| Acid movement | `nota-auto-filter` | `nota-auto-filter.Freq` and `nota-auto-filter.Res` automated |
| Grit | `nota-forge` on drums and bass | `nota-forge.stage[1].type` Tape or Tube, `nota-forge.wetPercent` 50 |
| Lo-fi samples | `nota-crush` | `nota-crush.Rate` reduced, blended |
| Stabs | Nota Volt or Nota Operator, or `nota-sampler` with a stab | short, with delay |
| Space | `nota-reverb` on a return | short room on the break, plate on stabs |
| Echoes | `nota-delay` on a return | 1/8 dotted, `nota-delay.Feedback` 35 % |
| Drum bus | `nota-compressor` | `nota-compressor.Ratio` 4:1, 4–6 dB, parallel via `nota-compressor.Mix` 50 % |

## Plug-in alternatives

Nota's built-ins cover the palette. A 303-style plug-in suits acid lines. No plug-in skill
is required.

## Arrangement

- **Density:** 5–8 elements.
- **Energy curve:** groove → breakdown → build → drop; filters on the break carry the build.
- **Variation:** a different break chop every 8 bars; edits at the end of each phrase.

## Mix and loudness targets

- **Breaks:** compress hard in parallel; high-pass the break at 80–100 Hz when a layered kick
  carries the low end.
- **Bass and kick:** mono below 120 Hz (`nota-utility.Mono Below`); sidechain the bass.
- **Master:** saturation, bus compression and `nota-ceiling` at −1 dBTP.
- **Loudness:** −8 to −6 LUFS integrated for clubs, −9 to −8 for streaming. Check with
  `nota-level`.

## Common mistakes

- **Four-on-the-floor kick:** that turns it into house.
- **Unprocessed loops:** an untouched break played for 64 bars sounds like a demo.
- **Thin drums:** layer a modern kick and snare under old breaks.
- **Muddy break low end:** clashes with the bass; high-pass or replace the break's kick.
