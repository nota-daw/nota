---
name: folk-rock
description: How to write folk rock in Nota with built-in devices - 90-130 BPM strummed acoustic guitars with a rock rhythm section, jangly 12-string-style electric, harmony vocals and storytelling lyrics.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [folk-rock, folk, rock, acoustic, americana]
targets:
  genre: folk-rock
---

# Folk Rock

Folk songs played with a rock band: strummed acoustic guitars, a jangly electric (often
12-string-like), bass and drums, harmony vocals and storytelling lyrics. From 1960s folk rock
to modern indie folk and stomp-clap anthems.

## Tempo and feel

- **Tempo:** 90–130 BPM; ballads 70–90.
- **Swing:** straight; some 6/8 and 3/4.
- **Feel:** earthy, honest, singalong.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Acoustic strum or a jangly riff |
| Verse | 16 | Acoustic and vocal, band enters |
| Chorus | 8 | Harmonies, full band |
| Verse / chorus | 24 | |
| Bridge / instrumental | 8 | Harmonica, mandolin or guitar lead |
| Final chorus | 8–16 | |

## Drums

```
Kick   x . . . . . . . x . . . . . . .
Snare  . . . . x . . . . . . . x . . .
Tamb   x . x . x . x . x . x . x . x .     tambourine on 1/8
Stomp  x . . . x . . . x . . . x . . .     modern stomp-clap: kick on every beat, claps on 2 and 4
```

- In Nota, use **Nota Drum Rack** with the *Atelier* kit.

## Bass and harmony

- **Keys:** G, D, C, A (open-string keys, capo).
- **Chords:** I – IV – V, I – V – vi – IV, I – ♭VII – IV; open chords with drones.
- **Bass:** root–fifth patterns with walk-ups.
- **Melody:** singable, narrative melodies; two- and three-part harmonies.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Atelier* | humanised |
| Acoustic guitar | recorded, or `nota-mosaic` with a multisample | |
| Jangly electric | recorded guitar through `nota-valve` and `nota-chorus` | `nota-valve.Model` Clean (0), `nota-valve.Bright` on; `nota-chorus.mode` Classic, short delay for a 12-string feel |
| Mandolin and banjo | `nota-mosaic` with multisamples | |
| Organ | Nota Volt with `nota-orbit` | |
| Bass | recorded bass or `nota-sampler` | |
| Space | `nota-reverb` | room or plate |

## Plug-in alternatives

Nota's built-ins cover the effects; acoustic instruments are recorded or sampled. No plug-in
skill is required.

## Arrangement

- **Density:** acoustic guitar is the foundation; band layers add up.
- **Harmonies:** on choruses; a group singalong in the final chorus.

## Mix and loudness targets

- **Acoustic:** bright strum, high-passed at 100 Hz.
- **Natural:** moderate compression.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −12 to −9 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Electric overpowering acoustic:** the strum is the core.
- **Over-produced vocals:** keep them natural.
