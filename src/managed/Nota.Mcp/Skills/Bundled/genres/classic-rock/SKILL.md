---
name: classic-rock
description: How to write 1960s-70s classic rock in Nota with built-in devices - 100-140 BPM live band grooves, crunchy amp guitars and riffs, Hammond-style organ, melodic bass, guitar solos and a warm analog mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [classic-rock, rock, 70s, guitar, band]
targets:
  genre: classic-rock
---

# Classic Rock

The rock of the late 1960s and 1970s: a live band in a room, crunchy amp-driven guitars and
blues-based riffs, organ and piano, a melodic bass, powerful vocals and long guitar solos.
The sound is warm and analog, recorded to tape with little editing.

## Tempo and feel

- **Tempo:** 100–140 BPM; ballads 65–80; boogie and shuffle 120–160.
- **Swing:** straight 1/8 rock, or a triplet shuffle for blues rock.
- **Humanise:** a band playing together — drums push and pull, no grid-perfect timing.
- **Feel:** loose, swaggering, organic.

## Form

Verse–chorus with solos, 3:30–6 minutes (longer album tracks).

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | The riff, often guitar alone, then the band |
| Verse | 8–16 | Riff or chords, vocal |
| Chorus | 8 | Open chords, backing vocals |
| Verse / chorus | 16–24 | |
| Solo | 16–32 | A long guitar or organ solo |
| Bridge | 8 | A breakdown or a new riff |
| Final chorus / outro | 8–16 | Often a jam or fade-out |

## Drums

```
Kick   x . . . . . . . x . x . . . . .
Snare  . . . . x . . . . . . . x . . .
Hat    x . x . x . x . x . x . x . x .     half-open hats in choruses
Crash  x . . . . . . . . . . . . . . .     on section downbeats
```

- **Shuffle:** hats and kick on the first and third triplet of each beat.
- **Fills:** tom rolls around the kit into choruses and solos.
- In Nota, use **Nota Drum Rack** with the *Brass Room* (live rock in a big room) kit;
  humanise with `nota-random` (`nota-random.timingMaxMs` 8, `nota-random.velocityRange` 20).

## Bass and harmony

- **Keys:** E, A, D, G; major with blues notes (♭3, ♭7).
- **Chords:** I – IV – V, I – ♭VII – IV, the 12-bar blues, power chords and open chords;
  Mixolydian riffs.
- **Riffs:** minor pentatonic and blues-scale riffs doubled by guitar and bass.
- **Bass:** melodic, following the riff or walking between roots.
- **Melody:** big, bluesy vocals with high belted choruses.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Brass Room* | humanised |
| Rhythm guitar | recorded guitar through `nota-valve` | `nota-valve.Model` Rock (3), `nota-valve.Gain` 5–6, `nota-valve.Middle` 6 |
| Lead guitar | `nota-valve` | `nota-valve.Model` Lead (4), `nota-valve.Gain` 6–7; `nota-delay` slapback |
| Organ | Nota Volt (organ patch) with `nota-orbit` and `nota-valve` | `nota-orbit.Rate` fast for the rotary feel; `nota-valve.Model` Blues (2) low gain for grit |
| Piano | `nota-mosaic` with a piano multisample | |
| Bass | recorded bass through `nota-valve` | `nota-valve.Model` Bass (6), `nota-valve.Mix` 0.5 |
| Tape | `nota-vintage` on the bus | `nota-vintage.Drive` low, `nota-vintage.Wow` very low |
| Space | `nota-reverb` | `nota-reverb.Algorithm` plate on vocals, room on drums |
| Phaser | `nota-phaser` on guitars or keys | slow |

## Plug-in alternatives

Nota's built-ins cover amp and effects; organ and piano sound best from samples or recordings.
No plug-in skill is required.

## Arrangement

- **Density:** drums, bass, 1–2 guitars, keys, vocal.
- **Solos:** long and melodic, building in register and intensity.
- **Dynamics:** come from the band, not automation.

## Mix and loudness targets

- **Warm and wide:** drums in stereo, guitars panned, vocal centre.
- **Less compression** than modern rock; tape saturation instead.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −12 to −10 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Modern high-gain tones:** classic rock is crunch, not metal distortion.
- **Grid-perfect editing:** loses the band feel.
- **Bright, hard mix:** keep it warm.
