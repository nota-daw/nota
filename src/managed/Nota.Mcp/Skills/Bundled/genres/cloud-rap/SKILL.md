---
name: cloud-rap
description: How to make cloud rap in Nota with built-in devices - 60-80 BPM half-time hazy beats, ethereal pads and vocal samples drowned in reverb, soft 808s, sparse trap drums and dreamy, lazy flows.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [cloud-rap, hip-hop, trap, ethereal, internet-rap]
targets:
  genre: cloud-rap
---

# Cloud Rap

Hazy, dreamlike internet hip-hop: ethereal pads and pitched vocal samples drowned in reverb,
soft 808s, sparse trap drums and lazy, mumbled flows. The beat sounds like it is floating.

## Tempo and feel

- **Tempo:** 60–80 BPM (or 120–160 half-time).
- **Swing:** straight.
- **Feel:** dreamy, detached, melancholic.

## Form

Short, loop-based; 2–3 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | The pad or vocal sample |
| Verse | 16 | Sparse drums, 808 |
| Hook | 8 | Repeated phrase |
| Verse / hook | 16–24 | |
| Outro | 4–8 | Fade |

## Drums

```
Kick   x . . . . . . . . . x . . . . .
Snare  . . . . . . . . x . . . . . . .     half-time
Hat    x . x . x . x . x . x . x . x .     soft hats, few rolls
```

- In Nota, use **Nota Drum Rack** with the *Neon* or *Aether* kit; low velocity hats.

## Bass and harmony

- **Keys:** major-ish, Lydian, dreamy minor.
- **Chords:** sustained major 7 and add9 pads, slow changes.
- **Bass:** a soft 808, long notes.
- **Melody:** pitched-up vocal samples, choir pads, video-game-like synths.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Neon* or *Aether* | |
| 808 | `nota-sampler` with an 808 | soft, long |
| Pads | Nota Aurora | slow attack |
| Vocal samples | `nota-sampler` | `nota-sampler.transposeSt` +5…+12 |
| Haze | `nota-chamber` | `nota-chamber.Shimmer Amount` 30 %, long decay |
| Reverb | `nota-reverb` | `nota-reverb.Decay` 6–10 s |
| Wobble | `nota-vintage` | `nota-vintage.Wow` medium |
| Vocal | `nota-auto-shift`, `nota-reverb` | soft autotune, heavy reverb |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Minimal:** 3–5 elements.
- **Atmosphere first.**

## Mix and loudness targets

- **Soft and wide,** reverb-heavy; the 808 clean and mono.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −11 to −8 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Hard drums:** keep them soft.
- **Dry mix:** cloud rap floats in reverb.
