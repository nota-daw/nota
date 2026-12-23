---
name: uk-garage
description: How to write UK garage and 2-step in Nota with built-in devices - 130-136 BPM shuffled 2-step drums, skippy hats, chopped and pitched vocals, organ and 7th chord stabs, and warm sub basses.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [uk-garage, 2-step, speed-garage, electronic, dance]
targets:
  genre: uk-garage
---

# UK Garage

Shuffled, bouncy British dance music: swung 2-step drums that skip the kick on beats 2 and
4, chopped and pitched R&B vocals, jazzy chords and a warm sub bass. Late-1990s 2-step and
speed garage (four-on-the-floor with big basses) are the two main branches; modern UKG and
bassline revive both.

## Tempo and feel

- **Tempo:** 130–136 BPM; 132 or 134 typical. Meter 4/4.
- **Swing:** heavy, 60–66 % on 1/16; it defines the genre.
- **Humanise:** velocity on hats and percussion (±12).
- **Feel:** skippy and bouncy, with gaps in the kick pattern; sexy rather than aggressive.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 16 | Drums and a vocal chop, for mixing |
| Verse | 16 | Bass, chords, vocal verse or chops |
| Chorus / hook | 16 | The vocal hook, full groove |
| Breakdown | 8 | Drums out; chords, vocal |
| Verse / hook | 16–32 | Variation and hook |
| Outro | 16 | Drums for mixing out |

Radio edits are 3–4 minutes with verse–chorus structure.

## Drums

Grid: one bar of sixteen 1/16 steps, swung 62 %.

```
Kick   x . . . . . . . . . x . . . . .     2-step: kick on 1 and the "and" of 3; never on 2 and 4
Snare  . . . . x . . . . . . . x . . .     snare or clap on 2 and 4
CH     x . x x . . x . x . x x . . x .     skippy, swung 1/16 hats
OH     . . . . . . . . . . . . . . x .
Perc   . . . x . . . . . x . . . . . .     rim shots and shakers
Var    x . . . . . . x . . x . . . . .     a kick pickup on the "a" of 2 for bounce
```

- **Kick:** round and punchy; speed garage uses four-on-the-floor instead.
- **Snare:** a crisp snare or clap with a short reverb; rim shots between.
- In Nota, use **Nota Rhythm** or **Nota Drum Rack** with the *Shuffle* (UK garage) kit, Swing
  60–64 %.

## Bass and harmony

- **Keys:** minor and Dorian (F, G, A minor), with jazzy major 7ths.
- **Chords:** minor 7, minor 9, major 7 and dominant 9 stabs, or organ chords, on off-beats:
  - Fm9 – B♭m9 – E♭maj7 – Cm7;
  - Gm7 – Cm7 – F9 – B♭maj7.
- **Bass:** a warm sub with short, syncopated notes that follow the chords; speed garage uses
  a big, filtered, distorted "dark" bass that bends.
- **Vocals:** chopped and pitched R&B vocals, re-sequenced into new rhythms — the signature;
  male MC vocals over the drop.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm or Nota Drum Rack, kit *Shuffle* | Swing 60–64 % |
| Vocal chops | `nota-sampler` | Slice a vocal; `nota-sampler.transposeSt` ±3–12 for pitched chops |
| Chord stabs | `nota-keys` or Nota Volt organ | `nota-keys.model` Tine; `nota-chord.type` min7 |
| Organ | Nota Volt (square plus sine) or Nota Operator | short decay, a little drive |
| Sub | Nota Volt (sine) | Mono, short notes |
| Speed garage bass | Nota Volt (saw, low-pass) with `nota-forge` | pitch envelope, `nota-forge.amountDb` 10 |
| Movement | `nota-auto-filter` on the chords | `nota-auto-filter.LFO Sync` on, slow |
| Space | `nota-reverb` on a return | short plate, `nota-reverb.Low Cut` 300 Hz |
| Echoes | `nota-delay` on a return | 1/8 dotted, low feedback, on vocal chops |
| Pump | `nota-compressor` keyed from the kick | on sub and chords |

## Plug-in alternatives

Nota's built-ins cover the palette. An organ or electric-piano plug-in can replace the stabs.
No plug-in skill is required.

## Arrangement

- **Density:** 5–7 elements.
- **Energy curve:** verse–hook–breakdown–hook, with the vocal hook as the peak.
- **Variation:** change the vocal chop pattern every 8 bars; drop the kick for a bar.

## Mix and loudness targets

- **Low end:** sub and kick mono below 120 Hz (`nota-utility.Mono Below`), sidechained.
- **Vocals:** upfront, bright, with de-essing (`nota-dynamic-eq` around 6–8 kHz).
- **Hats:** crisp but not harsh; panned slightly.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −8 to −7 LUFS integrated for clubs, −10 to −9 for streaming. Check with
  `nota-level`.

## Common mistakes

- **No swing:** straight 1/16s turn it into house.
- **Kick on every beat** (outside speed garage): the 2-step skip is essential.
- **Static vocals:** UKG vocals are chopped and re-arranged, not just looped.
- **Muddy chords:** keep stabs short and above 200 Hz.
