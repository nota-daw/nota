---
name: dubstep
description: How to write dubstep in Nota with built-in devices - 140 BPM half-time drums, wobble and growl basses, deep subs, sparse intros and heavy drops, from UK deep dubstep to brostep.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [dubstep, bass-music, electronic, half-time, wobble]
targets:
  genre: dubstep
---

# Dubstep

Half-time bass music at 140 BPM: a kick on 1 and a huge snare on 3, a deep sub, and bass
sounds that wobble, growl or scream. UK (deep) dubstep from early-2000s London is dark,
sparse and sub-heavy, with dub echoes; American brostep and riddim are louder and more
aggressive, built on resampled, heavily distorted mid-basses.

## Tempo and feel

- **Tempo:** 140 BPM (sometimes 138–150). Meter 4/4, felt as half-time (70 BPM).
- **Swing:** UK dubstep swings hats and percussion 54–58 %; brostep is straight.
- **Feel:** heavy and spacious; silence between hits is part of the impact.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 16–32 | Atmosphere, a vocal sample, filtered drums |
| Build | 8–16 | Snare roll, a riser, a vocal shout or count-in |
| Drop 1 | 16–32 | Full drums, sub and the main bass |
| Breakdown | 16 | Melody, pads, atmosphere |
| Build | 8 | Riser, filter rise, a cut before the drop |
| Drop 2 | 16–32 | New basses or a variation on drop 1 |
| Outro | 16 | Strip back |

## Drums

Grid: one bar of sixteen 1/16 steps.

```
Kick   x . . . . . . . . . . x . . . .     kick on 1, a second kick for syncopation
Snare  . . . . . . . . x . . . . . . .     the half-time snare on beat 3
CH     x . x . x . x . x . x . x . x .     1/8 hats, swung in UK dubstep
Perc   . . . x . . . . . . x . . . . x     rims, shakers, metallic hits
```

- **Snare:** huge, layered (a snare, a clap, a noise burst) with a short room; 200 Hz body,
  5 kHz crack.
- **Kick:** short and deep, leaving space for the sub.
- **Fills:** triplet hats, snare rolls at 1/16 and 1/32, pitched toms.
- In Nota, use **Nota Rhythm** or **Nota Drum Rack** with the *Neon* or *Bunker* kit; *Yard*
  (dub and reggae) for UK deep dubstep.

## Bass and harmony

- **Keys:** minor, Phrygian and diminished colours (F, E, G minor). Melody is secondary.
- **Sub:** a sine sub, 30–60 Hz, long notes following the bass root; mono.
- **Wobble:** a saw or square bass through a low-pass filter whose cutoff an LFO opens and
  closes at 1/4, 1/8, 1/8T or 1/16, changing rate per note.
- **Growl:** FM and distortion on the mid-bass, a formant or comb filter moving; brostep
  resamples and chops these into call-and-response riffs.
- **Melody:** sparse — a minor-key lead, an eastern-scale motif, dub-style stabs with echo.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm or Nota Drum Rack, kit *Neon*, *Bunker* or *Yard* | UK swing 55 %; brostep straight |
| Sub | Nota Volt (sine) | Mono, no unison |
| Wobble bass | Nota Volt (saw) with `nota-auto-filter` | `nota-auto-filter.LFO On` on, `nota-auto-filter.LFO Sync` on, `nota-auto-filter.LFO Amt` high, `nota-auto-filter.Res` medium; automate `nota-auto-filter.LFO Rate` per note |
| Growl bass | Nota Operator (FM) | high modulation index, fast pitch envelope |
| Distortion | `nota-forge` | `nota-forge.stage[1].type` Fuzz, `nota-forge.amountDb` 15–25, `nota-forge.routing` Multiband to keep the sub clean |
| Bitcrush grit | `nota-crush` | `nota-crush.Bits` 6–10, `nota-crush.Dry/Wet` 30–50 % |
| Resampling | `nota-sampler` | render a bass to audio, chop and pitch it |
| Dub echoes | `nota-delay` on a return | `nota-delay.Tape Mode` on, `nota-delay.Feedback` 55–70 %, 3/16 |
| Space | `nota-reverb` on a return | `nota-reverb.Low Cut` 300 Hz; darker for UK style |
| Pump | `nota-compressor` keyed from kick and snare | on bass layers, fast |

## Plug-in alternatives

Nota's built-ins cover the palette. A wavetable synth plug-in is common for brostep growls.
No plug-in skill is required.

## Arrangement

- **Density:** in a drop, drums + sub + one mid-bass at a time, plus ear candy. UK dubstep: 4–5
  elements.
- **Energy curve:** quiet intro, a long build, a very loud drop; the contrast is the point.
- **Variation:** change the bass sound or the wobble rate every 2–4 bars in a drop.
- **Transitions:** a beat of silence before the drop, a vocal shout, a reverse snare.

## Mix and loudness targets

- **Sub:** mono and steady (`nota-utility.Mono Below` 120 Hz); split from the mid-bass at
  100–150 Hz.
- **Mid-bass:** loud and dense, 200 Hz–4 kHz; tame harshness with `nota-dynamic-eq`.
- **Snare:** punches through the bass; carve 2–5 kHz in the bass when it hits.
- **Master:** `nota-ceiling` at −1 dBTP; heavy limiting for brostep.
- **Loudness:** brostep −5 to −4 LUFS integrated; UK dubstep −9 to −7; streaming −9 to −8.
  Check with `nota-level`.

## Common mistakes

- **Full-time drums:** a snare on 2 and 4 at 140 BPM is not dubstep; the snare is on 3.
- **Stereo sub:** keep everything below 120 Hz mono.
- **One bass sound for the whole drop:** variation keeps drops interesting.
- **No headroom in the intro:** the drop needs contrast; keep the intro quieter.
