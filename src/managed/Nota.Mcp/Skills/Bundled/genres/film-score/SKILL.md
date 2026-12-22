---
name: film-score
description: How to write a soundtrack or film score in Nota with built-in devices - themes and leitmotifs, scoring to picture and hit points, orchestral and hybrid palettes and broadcast loudness.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [film-score, soundtrack, orchestral, cinematic, hybrid]
targets:
  genre: film-score
---

# Soundtrack / Film Score

Music written to serve a picture: themes and leitmotifs that stand for characters and ideas,
cues timed to the edit and its hit points, orchestral, hybrid (orchestra plus synths and
percussion) or electronic palettes, and constant attention to tension, release and dialogue.
The `classical` skill covers orchestration and mock-up basics.

## Tempo and feel

- **Tempo:** set by the scene; pick a tempo whose bar lines land on key cuts (use tempo changes
  to hit points).
- **Meter:** 4/4 plus changes to fit picture.
- **Feel:** whatever the scene needs — under the emotion, never over the dialogue.

## Form

Cues, not songs:

| Part | Length | What happens |
|---|---|---|
| In | — | Enter softly or on a cut |
| Establish | 8–16 bars | Mood and motif |
| Develop | as long as the scene | Follow the action, build tension |
| Hit point | an instant | An accent, a stinger, a key change on a cut |
| Resolve / out | 4–8 bars | Release, or a sting-out into silence |

A whole score: main theme, character motifs, a palette per location, suites for the soundtrack
album.

## Drums

Hybrid action ostinato (sixteen 1/16 steps):

```
Taiko  x . . x . . x . x . . x . . x .     big drums in 3+3+2 accents
Toms   . . x . . x . . . . x . . x . .
Hits   x . . . . . . . . . . . . . . .     impacts on downbeats and hit points
Pulse  x x x x x x x x x x x x x x x x     a string or synth ostinato
```

- In Nota, use **Nota Drum Rack** with the *Titan* (trailer percussion) or *Pit* (orchestral)
  kit.

## Bass and harmony

- **Keys:** any; modulate for emotional turns.
- **Harmony:** epic minor (i – ♭VI – ♭III – ♭VII), chromatic mediants (I – ♭VI, I – III)
  for wonder, clusters and drones for tension, Lydian for magic.
- **Bass:** low strings, brass, synth sub, or low drones.
- **Themes:** a short, memorable motif (3–6 notes) that can be varied: slowed, inverted,
  reharmonised, played by different instruments.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Orchestra | `nota-mosaic` with orchestral multisamples, one track per section | `nota-mosaic.releaseTriggers` on |
| Hybrid synths | Nota Aurora, Nota Volt | pulses, drones, risers |
| Ostinatos | `nota-arp` | `nota-arp.rate` 1/16, `nota-arp.order` as-played |
| Percussion | Nota Drum Rack, kit *Titan* or *Pit* | |
| Textures | Nota Grain | granular drones |
| Risers and impacts | Nota Volt noise through `nota-auto-filter`; `nota-reverb` tails | |
| Hall | `nota-chamber` | `nota-chamber.Conv On` with a hall IR |
| Loudness | `nota-level` | `nota-level.targetLufs` −24 for broadcast |

## Plug-in alternatives

Large orchestral and hybrid sample libraries (often plug-ins) are standard; plug-in skills for
them can be used where available. No plug-in skill is required.

## Arrangement

- **Under dialogue:** avoid 1–4 kHz busy lines while people speak.
- **Hit points:** place accents exactly on cuts and actions.
- **Leave silence:** not every moment needs music.

## Mix and loudness targets

- **Stems:** deliver separate stems (strings, brass, percussion, synths) for the dub stage.
- **Dynamics:** keep wide range; no heavy limiting.
- **Loudness:** −24 LUFS integrated (±2) for broadcast, −27 for film dialogue-anchored mixes;
  soundtrack albums −16 to −12. True peak ≤ −2 dBTP. Check with `nota-level`.

## Common mistakes

- **Fighting dialogue:** music competes with speech.
- **Ignoring picture:** cues must land with the edit.
- **Too many themes:** a few strong motifs, developed.
