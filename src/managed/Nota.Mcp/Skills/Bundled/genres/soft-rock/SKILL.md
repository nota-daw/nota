---
name: soft-rock
description: How to write soft rock in Nota with built-in devices - 70-110 BPM mellow grooves, clean and chorused guitars, electric piano, smooth vocal harmonies, gentle drums and a polished, warm mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [soft-rock, yacht-rock, rock, 70s, mellow]
targets:
  genre: soft-rock
---

# Soft Rock

Mellow, melodic rock of the 1970s and early 1980s: smooth vocals and harmonies, clean and
chorused guitars, electric piano, gentle drums and a polished studio sound. Yacht rock adds
jazz chords and session-player grooves.

## Tempo and feel

- **Tempo:** 70–110 BPM.
- **Swing:** straight or a light 1/16 swing in yacht rock.
- **Feel:** relaxed, smooth, warm.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Electric piano or clean guitar |
| Verse | 16 | Gentle groove, vocal |
| Chorus | 8 | Harmonies, fuller band |
| Verse / chorus | 24 | |
| Bridge / solo | 8 | A tasteful guitar or sax solo |
| Final chorus | 8–16 | Fade-out |

## Drums

```
Kick   x . . . . . . . x . . x . . . .
Snare  . . . . x . . . . . . . x . . .     soft snare or rim click in verses
Hat    x . x . x . x . x . x . x . x .     1/8 or light 1/16
```

- Dry, tight, damped drums (the 1970s "dead" sound).
- In Nota, use **Nota Drum Rack** with the *Atelier* kit; short decays.

## Bass and harmony

- **Keys:** major (C, F, G, D); jazz colour in yacht rock.
- **Chords:** major 7, minor 7, sus4, add9; I – IVmaj7 – iii7 – vi7, ii – V – I movements.
- **Bass:** smooth, melodic, sometimes syncopated.
- **Melody:** smooth, warm vocals with stacked harmonies.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Atelier* | humanised, damped |
| Electric piano | `nota-keys` | `nota-keys.model` Tine, `nota-keys.tremolo` on, slow |
| Clean guitar | recorded guitar through `nota-valve` and `nota-chorus` | `nota-valve.Model` Clean (0); `nota-chorus.mode` Classic |
| Acoustic guitar | recorded or `nota-mosaic` | |
| Bass | recorded bass or `nota-sampler` | smooth |
| Pads and strings | Nota Consort or Nota Aurora | soft |
| Vocal | `nota-compressor`, `nota-dynamic-eq` | smooth |
| Space | `nota-reverb` | plate on vocals, `nota-delay` on guitar |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Density:** drums, bass, keys, 1–2 guitars, vocal and harmonies.
- **Space:** each part plays little; tasteful fills only.

## Mix and loudness targets

- **Smooth and warm:** no harsh highs; soft compression.
- **Vocal:** in front with lush harmonies.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −13 to −10 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Distorted guitars:** soft rock is clean.
- **Busy parts:** session players leave space.
- **Over-bright modern mix:** keep it warm.
