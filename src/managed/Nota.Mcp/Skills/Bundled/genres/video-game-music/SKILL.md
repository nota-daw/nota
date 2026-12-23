---
name: video-game-music
description: How to write video game music in Nota with built-in devices - seamless loops, adaptive layers and stems, chiptune and orchestral palettes, memorable short themes, stingers and game-ready loudness.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [video-game-music, game-audio, chiptune, loop, adaptive]
targets:
  genre: video-game-music
---

# Video Game Music

Music that plays while someone plays: seamless loops of 1–3 minutes, adaptive layers that come
and go with the action, short memorable themes, stingers for events (victory, game over, item),
and palettes from 8-bit chiptune to full orchestra. The music must repeat for hours without
tiring the player.

## Tempo and feel

- **Tempo:** by context — exploration 70–100, action 130–180, menus 90–120.
- **Swing:** per style.
- **Feel:** supports gameplay; memorable but not distracting.

## Form

Loop-based:

| Part | Length | What happens |
|---|---|---|
| Intro (optional) | 2–4 bars | Plays once, then into the loop |
| Loop A | 16–32 bars | Main theme |
| Loop B | 16–32 bars | Contrast, then back to A |
| Loop point | — | The end flows seamlessly into the start |
| Stingers | 1–4 s | Short cues for events |

**Adaptive layers:** compose one piece in stems (base, percussion, tension, melody) that the
game mixes in and out; keep them in the same tempo and key.

## Drums

Chiptune drums (noise channel):

```
Kick   x . . . . . . . x . . . . . . .     noise burst with fast pitch drop
Snare  . . . . x . . . . . . . x . . .     white noise burst
Hat    x . x . x . x . x . x . x . x .     short high noise
```

- In Nota, use **Nota Rhythm** or **Nota Drum Rack** with the *Byte* (8-bit chip) kit for
  retro styles, *Pit* or *Titan* for orchestral and action music.

## Bass and harmony

- **Keys:** major for heroic and happy, minor for danger, Lydian for wonder, Dorian for adventure.
- **Chords:** I – ♭VII – IV, i – ♭VI – ♭VII, chromatic mediants.
- **Bass:** a pulse or triangle-wave bass (chiptune), low strings (orchestral).
- **Melody:** short, singable motifs; arpeggios standing in for chords (chiptune).

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Chip leads | Nota Volt (square, pulse width 12.5–50 %) | no filter, fast envelopes |
| Chip arps | `nota-arp` | `nota-arp.rate` 1/32, `nota-arp.order` up |
| Chip bass | Nota Volt (triangle) | |
| Chip drums | Nota Rhythm, kit *Byte* | |
| Bit-reduced sound | `nota-crush` | `nota-crush.Bits` 4–8, `nota-crush.Rate` reduced |
| Orchestral | `nota-mosaic` with orchestral multisamples | |
| Ambient exploration | Nota Aurora, `nota-pendulum` | generative layers |
| Space | `nota-reverb` | |

## Plug-in alternatives

Nota's built-ins cover chiptune fully; orchestral scores benefit from sample libraries. No
plug-in skill is required.

## Arrangement

- **Seamless loops:** check that reverb and delay tails wrap around the loop point (render the
  loop twice and keep the second pass, or bake tails into the start).
- **Variation within the loop** to fight fatigue.
- **Stems** aligned to the same length.

## Mix and loudness targets

- **Leave room** for sound effects and dialogue: avoid constant density in 1–4 kHz.
- **Loudness:** about −23 to −18 LUFS integrated for in-game music (game engines mix it
  further); soundtrack releases −14 to −10. True peak ≤ −1 dBTP. Check with `nota-level`.

## Common mistakes

- **Clicks at the loop point:** loops must be seamless.
- **Fatiguing loops:** too bright, too busy, too short.
- **Stems out of sync:** keep layers identical in length.
