---
name: pop-punk
description: How to write pop punk in Nota with built-in devices - 150-200 BPM fast punk beats, palm-muted power chords, catchy melodic choruses, gang vocals, double-tracked guitars and a bright, tight mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [pop-punk, punk, rock, emo, guitar]
targets:
  genre: pop-punk
---

# Pop Punk

Fast punk energy with pop hooks: skate-punk beats, palm-muted power chords that open in the
chorus, catchy melodic vocals, gang shouts and a bright, tight, heavily edited sound.

## Tempo and feel

- **Tempo:** 150–200 BPM; half-time sections for contrast.
- **Swing:** straight.
- **Feel:** energetic, youthful, singalong.

## Form

2:30–3:30 minutes, verse–chorus.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Riff or drum fill |
| Verse | 8–16 | Palm-muted chords |
| Pre-chorus | 4–8 | Build, half-time |
| Chorus | 8 | Open chords, big hook |
| Verse / chorus | 16–24 | |
| Bridge | 8 | Half-time breakdown, gang vocals |
| Final chorus | 8–16 | |

## Drums

The skate-punk beat (sixteen 1/16 steps):

```
Kick   x . . . x . . . x . . . x . . .     or kick-snare alternating 1/8 notes (the "punk beat")
Snare  . . x . . . x . . . x . . . x .     snare on every off-beat 1/8
Hat    x . x . x . x . x . x . x . x .     crash-ride in choruses
```

- Tight, punchy, sample-reinforced drums.
- In Nota, use **Nota Drum Rack** with the *Brass Room* kit; tighter decays.

## Bass and harmony

- **Keys:** major and relative minor.
- **Chords:** I – V – vi – IV, IV – I – V – vi; power chords.
- **Bass:** 1/8-note roots locked to the kick.
- **Melody:** nasal, earnest, catchy vocals; gang "whoa-oh" chants.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Brass Room* | tight |
| Rhythm guitars | recorded, 2–4 takes panned hard, through `nota-valve` | `nota-valve.Model` Lead (4), `nota-valve.Gain` 6, `nota-valve.Gate` on |
| Lead lines | `nota-valve` | Lead (4) |
| Bass | recorded bass through `nota-valve` | `nota-valve.Model` Bass (6), punchy |
| Vocal | `nota-compressor`, `nota-dynamic-eq` | bright, double-tracked choruses |
| Drum bus | `nota-compressor` | parallel |
| Space | `nota-reverb` | short room |

## Plug-in alternatives

Nota's built-ins cover amp and effects. No plug-in skill is required.

## Arrangement

- **Density:** drums, bass, 2–4 guitars, lead and gang vocals.
- **Contrast:** palm-muted verses vs open choruses; a half-time bridge.

## Mix and loudness targets

- **Tight and bright:** heavily edited drums and guitars.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −8 to −6 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Sloppy timing:** pop punk is tight.
- **Weak hook:** the chorus must be singable.
