---
name: indie-pop
description: How to write indie pop in Nota with built-in devices - 90-130 BPM jangly guitars, warm analog synths, live-feel drums, melodic bass, intimate vocals and a lo-fi-to-polished DIY sound.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [indie-pop, indie, pop, guitar, bedroom-pop]
targets:
  genre: indie-pop
---

# Indie Pop

Catchy, melodic pop with an independent, hand-made sound: jangly or clean guitars, warm
synths, live-feel drums, a melodic bass and intimate vocals. It ranges from bedroom pop (lo-fi,
home-made, soft) to polished festival indie with big choruses.

## Tempo and feel

- **Tempo:** 90–130 BPM; bedroom pop 70–100.
- **Swing:** straight or a loose, human feel; light swing on shakers.
- **Feel:** warm, honest, slightly imperfect.

## Form

Verse–chorus, 3–4 minutes; intros may be longer than in mainstream pop.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | A guitar or synth riff |
| Verse | 8–16 | Drums, bass, guitar, vocal |
| Chorus | 8 | Fuller; harmonies, a synth line |
| Verse 2 / chorus | 16–24 | |
| Bridge | 8 | A change of texture or a key shift |
| Final chorus | 8–16 | |
| Outro | 4–8 | Riff or fade |

## Drums

```
Kick   x . . . . . . . x . . x . . . .
Snare  . . . . x . . . . . . . x . . .
Hat    x . x . x . x . x . x . x . x .
Shaker x x x x x x x x x x x x x x x x     soft, human
```

- Live drum sounds, roomy and slightly compressed; or a vintage drum machine in bedroom pop.
- In Nota, use **Nota Drum Rack** with the *Atelier* (acoustic studio) or *Micron* kit;
  `nota-random` (`nota-random.timingMaxMs` 5–8, `nota-random.velocityRange` 12) for a played feel.

## Bass and harmony

- **Keys:** major with borrowed minor chords; major 7ths and add9s.
- **Chords:** I – iii – IV – iv, I – IV – vi – V, Imaj7 – IVmaj7; jangly open voicings.
- **Bass:** melodic, moving lines with passing notes (a played electric bass).
- **Melody:** intimate, mid-range vocals; doubled or harmonised choruses; a guitar or synth
  counter-melody.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Atelier* or *Micron* | humanised |
| Guitars | recorded or sampled guitar through `nota-valve` | `nota-valve.Model` Clean (0), `nota-valve.Gain` 2–3, `nota-valve.Bright` on |
| Jangle | `nota-chorus` on guitars | `nota-chorus.mode` Classic, `nota-chorus.mixPercent` 30 |
| Analog synths | Nota Pentad or Nota Volt | warm saw pads, mono leads |
| Keys | `nota-keys` | `nota-keys.model` Suitcase or Reed |
| Bass | `nota-sampler` with a bass guitar, or Nota Volt | short release |
| Tape warmth | `nota-vintage` on the bus | `nota-vintage.Wow` low, `nota-vintage.Drive` low |
| Space | `nota-reverb` on a return | room or spring-like plate |
| Echoes | `nota-delay` on guitars | 1/8 dotted, `nota-delay.Tape Mode` on |

## Plug-in alternatives

Nota's built-ins cover the palette; guitars are usually recorded. No plug-in skill is required.

## Arrangement

- **Density:** 4–7 elements.
- **Energy curve:** modest lifts; dynamics come from the band playing harder.
- **Texture:** guitar and synth parts interlock rather than stack.

## Mix and loudness targets

- **Natural:** less compression and brightness than mainstream pop.
- **Vocal:** intimate, close, sometimes slightly buried in the band.
- **Low end:** warm bass, mono below 120 Hz.
- **Master:** `nota-ceiling` at −1 dBTP after light compression.
- **Loudness:** −12 to −9 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Over-polishing:** quantised, tuned, squashed indie loses its charm.
- **Muddy guitars and synths:** carve 200–500 Hz.
- **No hook:** indie is still pop; the chorus needs a memorable line.
