---
name: garage-rock
description: How to write garage rock in Nota with built-in devices - 120-170 BPM raw, simple three-chord songs, fuzzy cranked amps, cheap organ, loose pounding drums and a lo-fi, live-in-a-room recording.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [garage-rock, rock, lo-fi, 60s, raw]
targets:
  genre: garage-rock
---

# Garage Rock

Raw, simple rock'n'roll recorded fast and loud: three-chord songs, fuzzy cranked amps, cheap
combo organ, pounding loose drums and shouted vocals. From 1960s garage bands to the 2000s
revival; the lo-fi, live-in-a-room sound is the point.

## Tempo and feel

- **Tempo:** 120–170 BPM.
- **Swing:** straight, with a loose, rushing feel.
- **Feel:** energetic, rough, rebellious.

## Form

Short: 2–3 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4 | Riff |
| Verse | 8–16 | |
| Chorus | 8 | Shouted hook |
| Verse / chorus | 16–24 | |
| Solo | 8 | Short, noisy |
| Chorus / end | 8 | Abrupt end |

## Drums

```
Kick   x . . . x . . . x . . . x . . .
Snare  . . . . x . . . . . . . x . . .
Hat    x . x . x . x . x . x . x . x .     washy hats or ride
```

- Loose, trashy, few mics; room sound.
- In Nota, use **Nota Drum Rack** with the *Brass Room* or *Cellar* kit, then `nota-crush`
  or `nota-forge` on the drum bus.

## Bass and harmony

- **Keys:** E, A, G.
- **Chords:** I – IV – V, I – ♭VII – IV; power chords and barre chords.
- **Bass:** simple root notes.
- **Melody:** shouted, raw vocals with call-and-response chants.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Brass Room* or *Cellar* | humanised; `nota-forge.stage[1].type` Tape on the bus |
| Fuzz guitar | recorded guitar through `nota-forge` and `nota-valve` | `nota-forge.stage[1].type` Fuzz; `nota-valve.Model` Rock (3), `nota-valve.Gain` 7 |
| Combo organ | Nota Volt (square organ) through `nota-valve` | `nota-valve.Model` Boost (1) |
| Bass | recorded bass through `nota-valve` | `nota-valve.Model` Bass (6), gritty |
| Lo-fi | `nota-vintage` on the bus | `nota-vintage.Drive` medium, `nota-vintage.Noise` low |
| Vocal | `nota-valve` or `nota-forge` | crunchy, with slapback `nota-delay` |
| Space | `nota-reverb` | short room |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Density:** drums, bass, guitar, maybe organ, vocal.
- **Simplicity:** few parts played hard.

## Mix and loudness targets

- **Raw:** mid-heavy, saturated, roomy.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Polished production:** garage rock is raw.
- **Long songs:** keep them short.
