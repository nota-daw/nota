---
name: deep-house
description: How to write deep house in Nota with built-in devices - 120-124 BPM four-on-the-floor, swung hats, minor 7th and 9th chord stabs, warm Rhodes, a round sub bass and a long DJ-friendly form.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [house, deep-house, electronic, dance, four-on-the-floor]
targets:
  genre: deep-house
---

# Deep House

Warm, hypnotic house music: a steady four-on-the-floor kick, shuffling hats, jazzy extended
chords, a round bass that locks with the kick, and slow changes rather than big drops. It grew
out of Chicago and New York house in the late 1980s; today it spans soulful vocal tracks and
darker, more minimal club cuts. The groove and the chord colour matter more than sound design.

## Tempo and feel

- **Tempo:** 120–124 BPM; 122 is a safe middle. Meter 4/4.
- **Swing:** 54–58 % on 1/16 notes (hats, shakers, percussion). The kick and clap stay straight.
- **Humanise:** small velocity variation on hats and percussion (±8–12), none on the kick.
  Timing variation of 2–5 ms on percussion only.
- **Feel:** relaxed and rolling, never aggressive. Dynamics come from filters and layering,
  not from loud transitions.

## Form

House tracks are built from 8- and 16-bar blocks so DJs can mix them. A typical 6–7 minute
club track at 122 BPM:

| Section | Bars | What happens |
|---|---|---|
| Intro | 16–32 | Kick and hats only, for mixing in; add percussion after 8 bars |
| Groove A | 16 | Bass enters; clap on 2 and 4 |
| Chords in | 16 | Chord stabs or pad, filtered at first |
| Breakdown | 8–16 | Kick out; chords, pad, vocal or a lead line in front |
| Groove B (main) | 32 | Everything; the fullest part |
| Variation | 16 | Drop a layer, change the hat pattern or the bass rhythm |
| Outro | 16–32 | Strip back to kick and hats for mixing out |

Change something every 8 bars (a percussion layer, a filter position, a fill on bar 8), and
something bigger every 16 or 32.

## Drums

Grid: one bar of sixteen 1/16 steps, `x` = hit, `.` = rest.

```
Kick   x . . . x . . . x . . . x . . .
Clap   . . . . x . . . . . . . x . . .
CH     . . x . . . x . . . x . . . x .     closed hat on the off-beat 8ths
OH     . . x . . . . . . . x . . . . .     optional open hat, choked by the closed hat
Shaker x x x x x x x x x x x x x x x x     soft, swung, velocity 50-80 with accents on the off-beats
Perc   . . . x . . . . . . . x . . x .     rim or conga, changes every 8 bars
```

- The **kick** is round and soft-edged (decay 300–450 ms), not clicky. Tune it to the key's
  root or fifth.
- The **clap or snare** is layered with a short room reverb. Some tracks skip it for a rim.
- **Fills:** on bar 8 or 16, drop the kick for one beat, add a snare or tom roll, or open the hats.
- In Nota, use **Nota Rhythm** with the *Kompakt* (punchy analog house) or *Volta* (warm
  analog) kit, set its Swing to 55–58 %, and write the steps with `set_rhythm_pattern`. A
  **Nota Drum Rack** with the same kit also works when each sound needs its own MIDI clip.

## Bass and harmony

- **Keys:** minor keys dominate — A minor, F minor, C minor, G minor. Dorian colour (a raised
  6th) is very common, and so are major 7th chords on the relative major.
- **Chords:** minor 7th, minor 9th, minor 11th, major 7th and dominant 9th voicings, often
  played as short stabs on off-beats. Two- or four-chord loops that repeat for 16–32 bars:
  - Am9 – Dm9 (i9 – iv9), one bar each;
  - Fm7 – B♭m7 – E♭maj7 – A♭maj7 (i – iv – VII – III);
  - Cm9 – Fm9 – A♭maj7 – G7sus4.
- **Voicing:** keep chords in the middle register (C3–C5), close voiced, with the root left
  to the bass. Leave out the 5th; keep the 3rd, 7th and 9th.
- **Bass:** a round sub or a warm analog bass. It plays the root on off-beats or in short
  syncopated phrases that avoid the kick (the "in-between" notes), often with octave jumps
  and a passing note into the next chord. Keep it mono and mostly below 200 Hz. Glide between
  notes (30–80 ms) suits the genre.
- **Melody and topline:** short, repeated phrases — a vocal hook, a Rhodes riff, a pluck
  answering the chords. Pentatonic minor and Dorian notes. A soulful vocal or a chopped vocal
  phrase is typical; leave space for it.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm, kit *Kompakt* or *Volta* | Swing 55–58 %, Humanize low, the Glue compressor on |
| Chords (Rhodes) | `nota-keys` | `nota-keys.model` Tine, `nota-keys.hardnessPercent` 35–45, `nota-keys.tremolo` stereo with `nota-keys.tremoloRate` 1/8, `nota-keys.tremoloDepthPercent` 30–40 |
| Chord stabs | `nota-chord` on a synth track | `nota-chord.type` min7 or min9 shapes via `nota-chord.shifts` [3, 7, 10, 14] |
| Chord width | `nota-chorus` | `nota-chorus.mode` Classic, `nota-chorus.mixPercent` 25–35, `nota-chorus.hpfHz` 200 |
| Pads | Nota Volt or Nota Pentad, a soft saw pad | slow attack (300–800 ms), low-pass filter around 2–4 kHz |
| Bass | Nota Volt (sine or triangle sub, or a filtered saw) | Mono with glide 40–60 ms; or `nota-sampler` with a sub one-shot, `nota-sampler.voices` mono and `nota-sampler.glideMs` 50 |
| Movement | `nota-auto-filter` on chords or pad | `nota-auto-filter.Freq` swept slowly by automation over 16 bars; `nota-auto-filter.LFO Amt` low |
| Space | `nota-reverb` on a return | `nota-reverb.Wet Only` on, `nota-reverb.Decay` medium, `nota-reverb.Low Cut` 250–300 Hz |
| Echoes | `nota-delay` on a return | `nota-delay.Sync` on, dotted 1/8 or 1/4, `nota-delay.Feedback` 30–40 %, `nota-delay.High Cut` 5 kHz |
| Warmth | `nota-vintage` on chords or the bus | low `nota-vintage.Drive`, a little `nota-vintage.Wow` for a tape feel |
| Sidechain pump | `nota-compressor` on bass and pad, keyed from the kick | `nota-compressor.External Key` on, `nota-compressor.Ratio` 4:1, fast attack, release 100–150 ms |

Program the chords with `nota-scale` in front (`nota-scale.root` and `nota-scale.scale` minor or
dorian) when generating notes, so passing tones stay in key.

## Plug-in alternatives

Nota's built-ins cover the whole palette. If a hosted plug-in is installed and has a skill in
this registry, it can replace a part: a wavetable synth for pads and plucks, or an
electric-piano plug-in for the Rhodes. No plug-in skill is required by this genre skill.

## Arrangement

- **Density:** 4–7 elements at once. Intro: 2–3 (kick, hats, shaker). Main groove: 6–7
  (drums, bass, chords, pad, a hook, percussion). Breakdown: 2–4.
- **Energy curve:** a slow rise. Energy comes from adding and removing layers and from opening
  a filter, not from build-ups with risers and snare rolls (those belong to progressive house
  or EDM).
- **Variation:** every 8 bars something changes; every 16–32 bars a new layer arrives or
  leaves. Automate filter cutoff, reverb send and hat decay for slow movement.
- **Ear candy:** a vocal chop, a reversed cymbal into a section, a short delay throw on the
  last word of a phrase.

## Mix and loudness targets

- **Kick and bass:** the kick owns 50–60 Hz, the bass sits around it (sidechain or
  EQ carving). Both mono below 120 Hz; use `nota-utility` with `nota-utility.Mono Below` on
  the bass bus.
- **Clarity:** high-pass everything except kick and bass at 100–150 Hz. Pads and chords get a
  gentle dip at 250–400 Hz with `nota-eq-8` (`nota-eq-8.band[3].gainDb` −2…−3).
- **Width:** drums and bass centred; chords, pads and percussion wide.
- **Master:** a gentle bus compressor (`nota-compressor.Ratio` 2:1, slow attack, 1–2 dB of
  reduction), then a limiter (`nota-ceiling`, `nota-ceiling.Ceiling` −1 dBTP).
- **Loudness:** club masters around −8 to −7 LUFS integrated; streaming masters −10 to −9
  LUFS with true peak ≤ −1 dBTP. Check with `nota-level` on the master (`nota-level.mode`
  Manual, read `nota-level.outputLufs` and `nota-level.truePeakDbtp`) or `nota-lens`.
- **Dynamics:** keep the crest factor healthy (short-term LUFS within about 3 LU between
  sections); deep house should breathe.

## Common mistakes

- **Too fast or too hard:** above 125 BPM with a punchy, clicky kick it turns into tech house.
- **Straight hats:** without swing the groove feels stiff.
- **Busy bass:** a bass playing on every 1/16 or clashing with the kick muddies the low end.
- **Plain triads:** major and minor triads without 7ths and 9ths lose the jazzy colour.
- **EDM build-ups:** long risers, snare rolls and big drops do not fit; use filter sweeps and
  layer changes.
- **Over-bright mix:** deep house is warm; tame harsh highs above 8–10 kHz instead of boosting.
- **Too short:** a 3-minute track with no intro and outro is hard for a DJ to mix.
