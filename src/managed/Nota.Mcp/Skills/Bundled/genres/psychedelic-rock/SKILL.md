---
name: psychedelic-rock
description: How to write psychedelic rock in Nota with built-in devices - 70-130 BPM hypnotic grooves, fuzz and phased guitars, modal drones, swirling organ, tape echo and long jams.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [psychedelic-rock, psych, rock, 60s, neo-psychedelia]
targets:
  genre: psychedelic-rock
---

# Psychedelic Rock

Rock that tries to bend perception: fuzz and phased guitars, droning modal riffs, swirling
organ, tape echo and reverse effects, wide stereo movement and long, improvised jams. From
the late 1960s to modern neo-psych.

## Tempo and feel

- **Tempo:** 70–130 BPM.
- **Swing:** straight; hypnotic repetition.
- **Feel:** dreamy, hypnotic, expansive.

## Form

Loose song forms with long instrumental sections, 4–10 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 8–16 | A drone or a riff fading in |
| Verse | 16 | |
| Chorus | 8 | |
| Jam | 32–64 | Riff repeated, solos, effects building |
| Return | 16 | Verse or chorus |
| Outro | 8–32 | Dissolving into echoes |

## Drums

```
Kick   x . . . . . . . x . x . . . . .
Snare  . . . . x . . . . . . . x . . .
Hat    x . x . x . x . x . x . x . x .
Tom    . . . . . . . . . . . . x . x x     tom-heavy grooves in jams
```

- In Nota, use **Nota Drum Rack** with the *Brass Room* or *Micron* kit; `nota-flanger` on
  the drum bus for jet sweeps.

## Bass and harmony

- **Keys and modes:** Mixolydian, Dorian, Phrygian; drones on one note.
- **Chords:** one-chord vamps, I – ♭VII, chromatic movements.
- **Bass:** repetitive riffs locked to the guitar.
- **Melody:** dreamy, reverb-drenched vocals; Eastern-flavoured guitar lines.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Brass Room* or *Micron* | |
| Fuzz guitar | recorded guitar through `nota-forge` and `nota-valve` | `nota-forge.stage[1].type` Fuzz; `nota-valve.Model` Rock (3) |
| Phaser and flanger | `nota-phaser`, `nota-flanger` | slow sweeps on guitars, organ and drums |
| Organ | Nota Volt with `nota-orbit` | rotary-style tremolo |
| Tape echo | `nota-delay` | `nota-delay.Tape Mode` on, `nota-delay.Feedback` 60–80 %, automated |
| Stereo movement | `nota-orbit` | auto-pan |
| Reverse effects | `nota-sampler` | `nota-sampler.reverse` on a cymbal or vocal |
| Tape | `nota-vintage` | `nota-vintage.Wow` medium |
| Space | `nota-reverb` | long, `nota-reverb.Mod Depth` up |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Jams:** effects build the energy — feedback, filters, delays.
- **Stereo:** move sounds across the field.

## Mix and loudness targets

- **Wide:** heavy panning and movement.
- **Warm:** tape saturation; moderate compression.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −12 to −9 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Effects without a groove:** the riff must hold it together.
- **Runaway delays:** automate feedback.
