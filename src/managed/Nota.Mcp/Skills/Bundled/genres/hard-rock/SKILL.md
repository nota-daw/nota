---
name: hard-rock
description: How to write hard rock in Nota with built-in devices - 100-150 BPM heavy backbeats, high-gain power-chord riffs, driving bass, big gang choruses, shredding solos and a loud, punchy mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [hard-rock, rock, heavy, guitar, arena]
targets:
  genre: hard-rock
---

# Hard Rock

Heavier, louder rock: high-gain guitar riffs built on power chords, a pounding backbeat, a
driving 1/8-note bass, big shouted or belted choruses and virtuosic solos. It runs from 1970s
blues-based hard rock to 1980s arena rock and modern hard rock.

## Tempo and feel

- **Tempo:** 100–150 BPM.
- **Swing:** straight; some shuffle riffs.
- **Feel:** powerful, confident, anthemic.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | The main riff |
| Verse | 8–16 | Palm-muted riff, vocal |
| Pre-chorus | 4–8 | Build |
| Chorus | 8 | Open power chords, gang vocals |
| Verse / chorus | 16–24 | |
| Solo | 8–16 | |
| Bridge | 8 | Half-time or breakdown |
| Final chorus | 8–16 | |

## Drums

```
Kick   x . . . . . x . x . x . . . . .     driving kick with pickups
Snare  . . . . x . . . . . . . x . . .     big backbeat
Ride   x . x . x . x . x . x . x . x .     crash-ride or open hats in choruses
Crash  x . . . . . . . . . . . . . . .
```

- Big, roomy drums with a fat snare; double kick fills.
- In Nota, use **Nota Drum Rack** with the *Brass Room* kit.

## Bass and harmony

- **Keys:** E, A, D (and drop D).
- **Chords:** power chords; I – ♭VII – IV, i – ♭VI – ♭VII, chromatic riffs.
- **Bass:** 1/8-note root drive locked with the kick.
- **Melody:** high, powerful vocals; gang vocals on chorus hooks.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Brass Room* | humanised |
| Rhythm guitars | recorded guitar through `nota-valve`, two takes panned | `nota-valve.Model` Lead (4), `nota-valve.Gain` 6–7, `nota-valve.Gate` on |
| Lead guitar | `nota-valve` | `nota-valve.Model` Lead (4), `nota-valve.Gain` 8; `nota-delay` 1/8, `nota-reverb` |
| Bass | recorded bass through `nota-valve` | `nota-valve.Model` Bass (6), `nota-valve.Gain` 4–5 |
| Drum bus | `nota-compressor` | parallel, `nota-compressor.Mix` 40 % |
| Vocal | `nota-compressor`, `nota-forge` | `nota-forge.stage[1].type` Tube, light |
| Space | `nota-reverb` | big room on drums, plate on vocals |

## Plug-in alternatives

Nota's built-ins cover amp and effects. No plug-in skill is required.

## Arrangement

- **Density:** drums, bass, 2–4 guitars, vocal, gang vocals.
- **Contrast:** palm-muted verses, open choruses.

## Mix and loudness targets

- **Guitars:** wide and thick; high-pass at 80–100 Hz; cut 200–400 Hz.
- **Kick:** a clear click (2–5 kHz) through the guitars.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −9 to −7 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Too much gain:** loses punch and clarity.
- **Single-tracked rhythm guitar:** sounds thin.
- **Weak chorus:** hard rock lives on big hooks.
