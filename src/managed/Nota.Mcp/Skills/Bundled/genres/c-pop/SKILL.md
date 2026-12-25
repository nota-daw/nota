---
name: c-pop
description: How to write C-pop and Mandopop in Nota with built-in devices - 70-120 BPM emotional ballads and R&B-pop, lush piano and strings, pentatonic melodies and Chinese instrument colours.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [c-pop, mandopop, chinese, ballad, pop]
targets:
  genre: c-pop
---

# C-Pop / Mandopop

Chinese-language pop from Taiwan, Hong Kong (Cantopop) and mainland China: emotional ballads
and R&B-influenced pop, lush piano and strings, pentatonic melodies, sometimes Chinese
instruments (erhu, guzheng, dizi — the "Zhongguo feng" style) and a polished, vocal-led mix.

## Tempo and feel

- **Tempo:** ballads 60–80; pop 90–120.
- **Swing:** straight; light R&B swing in some songs.
- **Feel:** emotional, polished, melodic.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Piano or a traditional instrument |
| Verse | 16 | |
| Pre-chorus | 8 | |
| Chorus | 8–16 | |
| Verse / chorus | 24–32 | |
| Bridge | 8 | |
| Final chorus | 16 | Key change |

## Drums

```
Kick   x . . . . . . . x . x . . . . .
Snare  . . . . x . . . . . . . x . . .
Hat    x . x . x . x . x . x . x . x .
```

- Soft in ballads, pop kit in up-tempo songs.
- In Nota, use **Nota Drum Rack** with the *Atelier* or *Neon* kit.

## Bass and harmony

- **Keys:** major and relative minor.
- **Chords:** I – V – vi – iii – IV – I – IV – V (the Canon-like progression), vi – IV – I – V.
- **Bass:** smooth, supportive.
- **Melody:** pentatonic-based, singable, emotional peaks; traditional instruments double hooks.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Atelier* or *Neon* | |
| Piano | `nota-mosaic` with a piano | |
| Strings | `nota-mosaic` or Nota Consort | |
| Chinese instruments | `nota-mosaic` with erhu, guzheng or dizi multisamples; `nota-physical` for plucked colours | |
| Melody key | `nota-scale` | `nota-scale.scale` major pentatonic |
| Bass | `nota-sampler` | |
| Vocal | `nota-auto-shift`, `nota-compressor` | |
| Space | `nota-reverb` | lush |

## Plug-in alternatives

Nota's built-ins cover the effects; traditional instruments come from samples or recordings.
No plug-in skill is required.

## Arrangement

- **Build from piano** to full strings in the final chorus.

## Mix and loudness targets

- **Vocal front;** warm strings.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Buried vocal:** C-pop is vocal-led.
