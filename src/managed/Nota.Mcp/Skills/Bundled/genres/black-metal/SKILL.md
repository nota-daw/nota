---
name: black-metal
description: How to write black metal in Nota with built-in devices - 140-240 BPM blast beats, tremolo-picked minor riffs, shrieked vocals, thin cold guitars, atmospheric keyboards and a raw or epic mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [black-metal, metal, extreme, atmospheric, raw]
targets:
  genre: black-metal
---

# Black Metal

Cold, raw extreme metal: blast beats, tremolo-picked minor-key riffs that sound like walls of
sound, high shrieked vocals, thin and trebly guitars, and atmospheric keyboards. Second-wave
black metal is lo-fi and raw; atmospheric and post-black metal are epic and layered.

## Tempo and feel

- **Tempo:** 140–240 BPM; mid-tempo marching sections 100–140.
- **Swing:** straight.
- **Feel:** cold, hypnotic, epic.

## Form

Long, riff-based pieces; 5–10 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 8–16 | Ambient or keyboards |
| Riff A | 16–32 | Blast beat, tremolo riff |
| Riff B | 16–32 | Mid-tempo |
| Vocal sections | 16 | Shrieks over riffs |
| Atmospheric break | 16 | Keys, clean guitar |
| Riff A / outro | 16–32 | |

## Drums

```
Kick   x . x . x . x . x . x . x . x .     blast beat
Snare  . x . x . x . x . x . x . x . x
Cymbal x . x . x . x . x . x . x . x .
```

- Thin, distant drums in raw black metal; big in atmospheric styles.
- In Nota, use **Nota Drum Rack** with the *Foundry* or *Brass Room* kit.

## Bass and harmony

- **Keys:** minor; open-string drones, Phrygian and harmonic minor.
- **Harmony:** minor triads moving by step, dissonant intervals.
- **Riffs:** tremolo-picked melodies and chords.
- **Vocals:** high, rasping shrieks.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Foundry* or *Brass Room* | |
| Guitars | recorded, through `nota-valve` | `nota-valve.Model` Heavy (5), `nota-valve.Gain` 8, `nota-valve.Bass` 3, `nota-valve.Treble` 8 (thin, cold) |
| Raw sound | `nota-crush` or `nota-vintage` on the bus | light lo-fi |
| Keyboards | Nota Aurora or Nota Volt | choirs, strings, organ |
| Bass | recorded bass | often low in the mix |
| Space | `nota-reverb` | long halls on vocals and keys |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Hypnotic repetition:** riffs repeat for long stretches.
- **Atmosphere:** keys and reverbs add the epic layer.

## Mix and loudness targets

- **Raw:** trebly, thin guitars; vocals reverbed; bass low.
- **Atmospheric:** wide and layered.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −7 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Modern scooped tone:** black metal guitars are thin and cold.
- **Changing riffs too often:** let them repeat.
