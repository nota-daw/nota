---
name: post-punk
description: How to write post-punk in Nota with built-in devices - 110-160 BPM driving bass-led grooves, angular chorused guitars, motorik or dance drums, cold synths and detached baritone vocals.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [post-punk, punk, new-wave, goth, dark]
targets:
  genre: post-punk
---

# Post-Punk

Punk's energy turned toward art and atmosphere: the bass carries the melody high up the neck,
angular, chorused or thin guitars, motorik or dance-influenced drums, cold synths and detached
or baritone vocals. From the late 1970s to modern revival and darkwave.

## Tempo and feel

- **Tempo:** 110–160 BPM.
- **Swing:** straight, mechanical.
- **Feel:** tense, cold, danceable.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 8 | Bass riff alone |
| Verse | 16 | Bass, drums, sparse guitar |
| Chorus | 8 | Guitar textures, synths |
| Verse / chorus | 24 | |
| Instrumental | 8–16 | Guitar noise or a synth line |
| Outro | 8 | |

## Drums

```
Kick   x . . . x . . . x . . . x . . .     motorik / four-on-the-floor
Snare  . . . . x . . . . . . . x . . .
Hat    x x x x x x x x x x x x x x x x     driving 1/16 or 1/8
Tom    x . . x . . x . . . x . . x . .     tribal toms (goth)
```

- Dry, gated or machine-like.
- In Nota, use **Nota Drum Rack** or **Nota Rhythm** with the *Micron* or *Linnwood* kit.

## Bass and harmony

- **Keys:** minor and modal (Dorian, Aeolian).
- **Chords:** few; minor chords, sus chords, single-note lines.
- **Bass:** the lead instrument — melodic riffs in the upper register, picked, chorused.
- **Melody:** detached, deadpan or baritone vocals.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack or Nota Rhythm, kit *Micron* or *Linnwood* | straight |
| Bass | recorded bass through `nota-valve` and `nota-chorus` | `nota-valve.Model` Bass (6); `nota-chorus.mode` Classic, `nota-chorus.hpfHz` 200 |
| Angular guitar | recorded guitar through `nota-valve` | `nota-valve.Model` Clean (0), thin `nota-valve.Bass` 3, bright |
| Guitar textures | `nota-chorus`, `nota-flanger`, `nota-delay` | chorus and long delays |
| Cold synths | Nota Volt or Nota Pentad | simple saw or square lines |
| Gated snare | `nota-reverb` then `nota-shutter` | as in the `synthwave` skill |
| Space | `nota-reverb` | dark halls |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Bass-first:** arrange around the bass riff.
- **Space:** guitars add texture, not walls of chords.

## Mix and loudness targets

- **Bass forward:** loud and clear, with upper-mid definition.
- **Cold and dry** drums; reverb on guitars and vocals.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −11 to −9 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Bass buried:** it leads in post-punk.
- **Thick distorted guitars:** keep them thin and angular.
