---
name: ambient
description: How to write ambient music in Nota with built-in devices - free or slow tempo, evolving pads and drones, long reverbs and delays, generative patterns, slow harmonic change and a quiet, dynamic mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [ambient, electronic, drone, generative, atmospheric]
targets:
  genre: ambient
---

# Ambient

Music of atmosphere and texture rather than rhythm: slowly evolving pads, drones and
textures, long reverbs and delays, sparse melodic fragments and patterns that repeat out of
phase. It ranges from calm, consonant "music for spaces" to dark drone and field-recording
pieces. Change is slow; space and timbre are the content.

## Tempo and feel

- **Tempo:** often no audible pulse. When a grid helps, 60–90 BPM; delays and LFOs are
  synced to it or deliberately free.
- **Swing:** not applicable; timing is loose or generative.
- **Feel:** calm, spacious and immersive. Nothing should startle the listener.

## Form

Through-composed or loop-based, 4–20 minutes; sections blend over 30–90 seconds.

| Section | Length | What happens |
|---|---|---|
| Emergence | 1–2 min | A drone or a texture fades in |
| Development | 3–8 min | Layers enter and leave; harmony shifts slowly |
| Peak (optional) | 1–3 min | The densest or brightest moment |
| Dissolution | 1–3 min | Layers thin out into reverb tails |

Think in minutes, not bars: one harmonic change every 8–32 bars at 70 BPM.

## Drums

Usually none. When used:

```
Pulse  x . . . . . . . x . . . . . . .     a soft, filtered kick or a heartbeat, every 2 beats
Tick   . . x . . . . . . . x . . . . .     a quiet click, shaker or granular texture
```

- Keep percussion soft, filtered and reverberant; it marks time without driving it.
- In Nota, the *Aether* (ambient) kit on **Nota Rhythm** or **Nota Drum Rack** suits subtle
  pulses; `nota-physical` gives mallet and resonant metal tones.

## Bass and harmony

- **Keys and modes:** major, Lydian and Dorian for light pieces; minor and Phrygian for dark
  ones. Pentatonic material avoids clashes between independent layers.
- **Harmony:** drones on the root and fifth; slow chords with added 9ths, 11ths and sus
  notes: Cmaj9 – Am11 – Fmaj7♯11 – Gsus2, each 8–16 bars.
- **Bass:** a long drone or slowly moving root notes; often no bass at all.
- **Melody:** fragments of 2–5 notes, repeated with gaps; phasing loops of different lengths
  (for example 17 and 23 beats) that drift against each other.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Pads and drones | Nota Aurora (wavetable) or Nota Grain | slow attack (1–4 s), long release, slow wavetable or grain position movement |
| Generative melody | `nota-pendulum` | `nota-pendulum.balls` 3–6, `nota-pendulum.motion` Ease, slow `nota-pendulum.ratePercent`, `nota-pendulum.scale` "C major penta", `nota-pendulum.wave` Glass or Bell |
| Variation | `nota-random` on a melody track | `nota-random.chancePercent` 30, `nota-random.skipPercent` 40, `nota-random.stayInScale` on |
| Keys in scale | `nota-scale` | `nota-scale.scale` lydian or major pentatonic |
| Bells and mallets | `nota-physical` | `nota-physical.Res1 Decay` long, soft `nota-physical.Mallet Stiffness` |
| Textures | `nota-sampler` with a field recording | `nota-sampler.loop` on, `nota-sampler.crossfadeMs` long |
| Huge spaces | `nota-chamber` | `nota-chamber.Algo Decay` long, `nota-chamber.Shimmer Amount` 20–40 % |
| Reverb | `nota-reverb` | `nota-reverb.Decay` 8–20 s, `nota-reverb.Freeze` for drones |
| Echoes | `nota-delay` | free times, `nota-delay.Feedback` 50–70 %, `nota-delay.Diffuse` on |
| Slow movement | `nota-auto-filter` and `nota-chorus` | `nota-auto-filter.LFO Rate` very slow; `nota-chorus.mode` Ensemble |

## Plug-in alternatives

Nota's built-ins cover the palette. Granular and convolution plug-ins are common additions.
No plug-in skill is required.

## Arrangement

- **Density:** 2–6 layers, each with its own register and pace.
- **Energy curve:** gentle arcs; the loudest moment is still calm.
- **Evolution:** automate filter cutoff, reverb send, wavetable position and layer levels
  over minutes; never let a layer stay unchanged for long.
- **Fades:** long crossfades between sections (8–32 bars).

## Mix and loudness targets

- **Dynamics:** keep them; little or no bus compression.
- **Low end:** clean drones below 100 Hz; high-pass reverbs at 150–250 Hz to avoid mud.
- **Width:** wide and immersive, but check mono compatibility with `nota-lens`.
- **Master:** a gentle limiter only (`nota-ceiling.Ceiling` −1 dBTP), catching peaks.
- **Loudness:** −18 to −14 LUFS integrated, true peak ≤ −1 dBTP. Check with `nota-level`.

## Common mistakes

- **Too much happening:** ambient needs space; remove layers rather than add.
- **Static pads:** without slow movement, a pad becomes wallpaper.
- **Muddy reverb:** long tails without low cut fill the bass.
- **Over-compression:** squashing removes the breathing quality.
- **Clashing loops:** independent loops in different keys; keep them in one scale.
