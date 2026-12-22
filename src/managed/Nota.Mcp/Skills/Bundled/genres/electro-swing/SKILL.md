---
name: electro-swing
description: How to write electro swing in Nota with built-in devices - 115-130 BPM swung house beats under 1920s-40s jazz, brass and clarinet riffs, walking or slap bass, chopped vintage vocals and crackle.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [electro-swing, swing, jazz, house, electronic]
targets:
  genre: electro-swing
---

# Electro Swing

Vintage swing and jazz of the 1920s–1940s on modern dance beats: a four-on-the-floor or
broken house beat with heavy shuffle, brass and clarinet riffs, upright or slap bass, piano
and chopped vintage vocals, with a coat of gramophone crackle. Energetic, playful and
theatrical.

## Tempo and feel

- **Tempo:** 115–130 BPM (some 90–100 for hip-hop-style swing). Meter 4/4.
- **Swing:** heavy triplet swing, 62–67 % on 1/8 and 1/16; everything swings together.
- **Feel:** bouncy, cheeky and big-band energetic.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 8–16 | A vintage sample with crackle, filtered |
| Groove | 16 | Beat, bass, brass riff |
| Vocal / hook | 16 | Chopped vintage vocal and horn hook |
| Break | 8–16 | Beat out; piano or clarinet solo, scratchy sample |
| Build | 8 | Snare roll, brass crescendo |
| Drop | 16–32 | Full band and beat |
| Outro | 8–16 | Back to the vintage sample |

## Drums

Grid: sixteen 1/16 steps, swung 65 %.

```
Kick   x . . . x . . . x . . . x . . .     house kick, or a broken beat
Snare  . . . . x . . . . . . . x . . .     clap and snare, often a brushed snare layer
Hat    x . . x x . . x x . . x x . . x     the swing ride pattern: "ding, ding-a ding"
Ride   x . . . x . . x x . . . x . . x
```

- **Sounds:** a modern punchy kick under vintage-sounding snares, rides and brushes.
- In Nota, use **Nota Drum Rack** or **Nota Rhythm** with the *Velvet* (jazz brushes) kit,
  layered with *Kompakt* for the kick.

## Bass and harmony

- **Keys:** minor and major swing keys (B♭, E♭, F, C minor); diminished and dominant 7ths.
- **Chords:** jazz progressions: I – vi7 – ii7 – V7 (C – Am7 – Dm7 – G7); minor swing
  i – iv – V7 (Am – Dm – E7); rhythm changes.
- **Bass:** a walking upright bass (quarter notes through the chord tones) or a slap bass;
  modern layers add a sub under it.
- **Melody:** brass section riffs (trumpets, trombones, saxes), clarinet runs, a vintage vocal
  chopped into hooks, scat phrases.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack or Nota Rhythm, kit *Velvet* plus a house kick | Swing 64–66 % |
| Vintage samples | `nota-sampler` | Slice a phrase; `nota-sampler.detectRoot` for tuning |
| Piano | `nota-mosaic` with a piano program, or `nota-keys` | short stride chords |
| Brass and clarinet | `nota-sampler` with brass hits, or Nota Volt (bright saw, filter envelope) | short stabs |
| Upright bass | `nota-sampler` with an upright bass sample, or Nota Volt (triangle, fast decay) | `nota-sampler.releaseMs` short, `nota-sampler.velocityPercent` 60–80 |
| Gramophone sound | `nota-vintage` | `nota-vintage.Crackle` medium, `nota-vintage.Noise` low, `nota-vintage.Tone` narrow band |
| Telephone filter | `nota-auto-filter` or `nota-eq-8` on vocals | band-pass 500 Hz–3 kHz |
| Swing in MIDI | `nota-arp` groove | `nota-arp.swingPercent` 60–66 on arpeggiated parts |
| Space | `nota-reverb` on a return | a small hall, `nota-reverb.Vintage` on |
| Pump | `nota-compressor` keyed from the kick | on bass and brass |

## Plug-in alternatives

Nota's built-ins cover the palette. Sampled brass, upright bass and piano plug-ins add
realism. No plug-in skill is required.

## Arrangement

- **Density:** 6–9 elements in the drop.
- **Energy curve:** house-style build and drop with solo breaks.
- **Contrast:** alternate the full modern beat with sections that sound like an old record.

## Mix and loudness targets

- **Vintage and modern:** keep samples band-limited and lo-fi, but the kick and sub modern and clean.
- **Low end:** mono below 120 Hz; the walking bass sidechained to the kick.
- **Brass:** bright and forward, 1–4 kHz.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −9 to −7 LUFS integrated; −10 to −9 for streaming. Check with `nota-level`.

## Common mistakes

- **Straight drums:** the swing must match the samples.
- **Samples out of time:** vintage recordings drift; slice them to the grid.
- **All lo-fi:** without a modern low end it lacks punch.
- **Keys clashing:** tune samples to the track's key.
