---
name: house
description: How to write classic and modern house in Nota with built-in devices - 120-128 BPM four-on-the-floor, off-beat hats, piano and organ stabs, a bouncing bass and DJ-friendly 8-bar blocks.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [house, electronic, dance, four-on-the-floor, club]
targets:
  genre: house
---

# House

The root of modern dance music: a kick on every beat, open hats on the off-beats, a clap on 2
and 4, and a bass and chords that bounce around them. Born in Chicago in the mid-1980s, it
spans piano house, vocal house, funky and soulful house and today's mainstream club house.
Groove, a strong hook and a steady build of layers carry it. For the warmer, jazzier branch see
the `deep-house` skill; for the drier, percussive branch see `tech-house`.

## Tempo and feel

- **Tempo:** 120–128 BPM; classic Chicago 120–124, modern club house 124–128. Meter 4/4.
- **Swing:** 52–56 % on 1/16 hats and percussion; the kick and clap stay straight.
- **Humanise:** velocity variation ±10 on hats, shakers and piano; none on the kick.
- **Feel:** upbeat and driving, made for dancing. The off-beat open hat is the pulse.

## Form

Built in 8-bar blocks for DJ mixing; 5–7 minutes for a club mix, 3–4 for a radio edit.

| Section | Bars | What happens |
|---|---|---|
| Intro | 16–32 | Kick, hats, percussion; bass after 8–16 bars |
| Verse / groove | 16 | Bass, chords, a vocal or a riff |
| Build | 8 | Filter opens, snare roll or clap build, a riser |
| Drop / chorus | 16–32 | The hook — piano stabs, vocal chorus, full groove |
| Breakdown | 8–16 | Kick out; chords and vocal, a filter sweep |
| Drop 2 | 16–32 | The hook again with an extra layer |
| Outro | 16–32 | Back to drums for mixing out |

## Drums

Grid: one bar of sixteen 1/16 steps, `x` = hit, `.` = rest.

```
Kick   x . . . x . . . x . . . x . . .
Clap   . . . . x . . . . . . . x . . .
OH     . . x . . . x . . . x . . . x .     the off-beat open hat
CH     x . . x x . . x x . . x x . . x     optional 1/16 closed hats around it, swung
Perc   . . . . . . . x . . . . . . x .     shaker, tambourine or conga
```

- **Kick:** punchy with a tight low end (decay 250–350 ms), tuned near the key's root.
- **Clap:** layered clap and snare with a short plate.
- **Fills:** a snare roll in 1/8 → 1/16 → 1/32 over the last 2–4 bars of a build; drop the kick
  for the last beat before a drop.
- In Nota, use **Nota Rhythm** or **Nota Drum Rack** with the *Kompakt* kit (punchy analog
  house) or *Volta*; for a disco-flavoured house track, *Mirrorball*.

## Bass and harmony

- **Keys:** minor keys for club house (A, F, G minor), major keys for piano and vocal house
  (C, F, G, B♭ major).
- **Chords:** piano or organ stabs on off-beats; 7th chords, sus chords and gospel turns.
  Loops of 2–4 chords:
  - Fm7 – E♭ – D♭maj7 – E♭ (i – VII – VI – VII);
  - C – Am7 – Fmaj7 – G (piano house, I – vi – IV – V);
  - Gm7 – C9 (i7 – IV9, the funky two-chord vamp).
- **Bass:** an octave-jumping or off-beat bass — root on the off-beats, octave on the 1/16
  before the beat — or a funky line that walks between chord tones. Mono, punchy, around
  50–120 Hz with some upper harmonics so it reads on small speakers.
- **Melody:** a vocal hook, a piano riff, or a synth lead with a short repeated motif.
  Pentatonic and blues notes; call-and-response with the chords.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm or Nota Drum Rack, kit *Kompakt* | Swing 54 %, Glue compressor on |
| Piano stabs | `nota-mosaic` with a piano program, or `nota-keys` | `nota-mosaic.releaseMs` short; or `nota-keys.model` Tine, `nota-keys.hardnessPercent` 55–70 |
| Organ / M1-style stabs | Nota Volt or Nota Operator | short decay, a little chorus |
| Chord shapes | `nota-chord` | `nota-chord.type` min7, maj7 or dom7, `nota-chord.strumMs` 0 |
| Bass | Nota Volt (square or saw through a low-pass) | Mono, short decay, filter envelope for the pluck |
| Filter builds | `nota-auto-filter` on the music bus | automate `nota-auto-filter.Freq` up over the build |
| Width | `nota-chorus` | `nota-chorus.mixPercent` 20–30 on stabs |
| Space | `nota-reverb` on a return | `nota-reverb.Wet Only` on, plate, `nota-reverb.Low Cut` 300 Hz |
| Echoes | `nota-delay` on a return | `nota-delay.Sync` on, 1/8 dotted, `nota-delay.Ping-Pong` on |
| Pump | `nota-compressor` keyed from the kick | `nota-compressor.External Key` on, fast attack, release 120 ms |

## Plug-in alternatives

Nota's built-ins cover the whole palette. A sampled piano or organ plug-in can replace the
stabs; a vocal chop sampler can replace `nota-sampler`. No plug-in skill is required.

## Arrangement

- **Density:** 5–8 elements in a drop; 2–3 in the intro and outro.
- **Energy curve:** rises in steps — intro, groove, build, drop, breakdown, bigger drop.
- **Builds:** 8 bars of rising filter, a snare or clap roll and a white-noise riser
  (Nota Volt noise through `nota-auto-filter`), then a beat of silence before the drop.
- **Hooks:** the main hook returns at least twice; vary it with an extra layer each time.

## Mix and loudness targets

- **Low end:** kick and bass mono below 120 Hz (`nota-utility` with `nota-utility.Mono Below`);
  sidechain the bass to the kick.
- **Mids:** carve 300–500 Hz on stabs and pads with `nota-eq-8` so the vocal sits.
- **Highs:** the open hat and the vocal air live at 8–12 kHz; keep the rest a little darker.
- **Master:** bus compression 2:1 for 1–2 dB, then `nota-ceiling` with `nota-ceiling.Ceiling`
  −1 dBTP.
- **Loudness:** club masters −8 to −6 LUFS integrated; streaming −10 to −8 LUFS, true peak
  ≤ −1 dBTP. Check with `nota-level` (`nota-level.outputLufs`, `nota-level.truePeakDbtp`).

## Common mistakes

- **No off-beat hat:** the off-beat open hat is the genre's signature.
- **Static loop:** nothing changes for 32 bars; add or remove a layer every 8.
- **Kick and bass fighting:** no sidechain and both peaking at 60 Hz.
- **Too much reverb on stabs:** they lose their punch; keep reverb on a return, short.
- **No intro or outro:** a DJ cannot mix it.
