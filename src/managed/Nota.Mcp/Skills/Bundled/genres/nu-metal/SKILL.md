---
name: nu-metal
description: How to write nu metal in Nota with built-in devices - 90-120 BPM hip-hop grooves under down-tuned syncopated riffs, rap verses and screamed choruses, DJ scratches, samples and a scooped heavy mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [nu-metal, metal, rap-metal, 2000s, alternative-metal]
targets:
  genre: nu-metal
---

# Nu Metal

Late-1990s and 2000s metal crossed with hip-hop: down-tuned 7-string riffs that are rhythmic
rather than melodic, hip-hop drum grooves, rapped verses and screamed or sung choruses, DJ
scratches, samples and electronic textures.

## Tempo and feel

- **Tempo:** 90–120 BPM.
- **Swing:** straight with hip-hop syncopation; some light swing on hats.
- **Feel:** groovy, angry, bouncy.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | A sample, scratch or riff |
| Verse | 16 | Rap, sparse bouncy riff |
| Pre-chorus | 4–8 | Tension |
| Chorus | 8 | Screamed or sung, full riff |
| Verse / chorus | 24 | |
| Bridge | 8 | Breakdown, whispered then screamed |
| Final chorus | 8–16 | |

## Drums

```
Kick   x . . x . . x . . . x . . . . .     syncopated, hip-hop-like
Snare  . . . . x . . . . . . . x . . .
Hat    x . x . x . x . x . x . x . x .
```

- Punchy, processed drums with hip-hop feel.
- In Nota, use **Nota Drum Rack** with the *Brass Room* kit layered with *Crate* for hip-hop
  snares.

## Bass and harmony

- **Tuning:** drop A or B; minor, chromatic.
- **Riffs:** syncopated chugs on the open low string; few chords.
- **Bass:** slapped or heavily distorted, following the chug rhythm.
- **Vocals:** rap verses, screamed or melodic choruses.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kits *Brass Room* and *Crate* | |
| Guitars | recorded through `nota-valve` | `nota-valve.Model` Heavy (5), `nota-valve.Gain` 7, `nota-valve.Middle` 2 (scooped) |
| Bass | recorded bass through `nota-forge` | `nota-forge.routing` Multiband |
| Samples and scratches | `nota-sampler` | short chops, `nota-sampler.reverse` |
| Electronic textures | Nota Volt, `nota-crush` | |
| Vocal | `nota-compressor`, `nota-forge` | distorted megaphone-like effect with `nota-eq-8` band-pass |
| Space | `nota-reverb` | short |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Space in verses:** riffs leave room for the rap.
- **Big choruses:** full guitars and screams.

## Mix and loudness targets

- **Scooped guitars,** big low end, clear vocals.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −8 to −6 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Too many chords:** nu metal riffs are rhythmic.
- **Muddy low end:** down-tuned guitars and bass clash.
