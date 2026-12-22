---
name: drum-and-bass
description: How to write drum and bass in Nota with built-in devices - 170-176 BPM two-step breakbeats, chopped Amen-style breaks, deep sub or Reese basses, half-time pads and a 16-bar DJ form.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [drum-and-bass, dnb, jungle, electronic, breakbeat, bass]
targets:
  genre: drum-and-bass
---

# Drum and Bass

Fast breakbeat music with a heavy bass: syncopated drums at around 174 BPM over a sub bass
or a growling mid-bass that moves at half the speed. It grew from UK jungle in the 1990s and
spans liquid (soulful, melodic), neurofunk (technical, aggressive basses), jump-up (bouncy,
simple riffs) and rollers (minimal and hypnotic). The drums are fast; everything else feels
half as fast.

## Tempo and feel

- **Tempo:** 170–176 BPM; 174 is the standard. Meter 4/4. Jungle sits at 160–170.
- **Swing:** straight drums with small timing offsets; ghost snares and hats add the shuffle.
- **Humanise:** velocity on hats and ghost notes (±15); the main kick and snare stay steady.
- **Feel:** fast and rolling on top, slow and heavy underneath. Pads and vocals move as if at
  87 BPM.

## Form

Phrases of 16 bars; tracks of 5–6 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 32 | Atmosphere and filtered drums, for mixing; the hook teased |
| Build | 16 | Drums and a riser, a vocal or a stab |
| Drop 1 | 32 | Full beat and the main bass |
| Breakdown | 16–32 | Drums out; pads, a melody, a vocal |
| Build | 8–16 | Snare roll, filter rise |
| Drop 2 | 32 | Main bass with variations or a new bass |
| Outro | 32 | Stripped drums for mixing out |

## Drums

Grid: one bar of sixteen 1/16 steps, `x` = hit, `g` = ghost note, `.` = rest. The **two-step**:

```
Kick   x . . . . . . . . . x . . . . .     on 1 and on the "and" of 3
Snare  . . . . x . . . . . . . x . . .     backbeat on 2 and 4
Ghost  . . . . . . . g . g . . . . . g     quiet snares between
CH     x . x . x . x . x . x . x . x .     1/8 hats, or 1/16 shaker
Ride   . . x . . . x . . . x . . . x .     liquid and rollers
```

- **Breaks:** layer or replace the programmed beat with a chopped break (an Amen- or
  Think-style loop sliced into hits and re-ordered). Load a break into `nota-sampler` and use
  its Slice mode, or play it from a Drum Rack.
- **Kick:** short and punchy (it must not mask the sub).
- **Snare:** loud, bright and snappy, 200 Hz body and 3–6 kHz crack; often layered.
- In Nota, use **Nota Drum Rack** or **Nota Rhythm** with the *Breakline* (jungle break) kit;
  *Neon* for a modern sub-forward sound.

## Bass and harmony

- **Keys:** minor (F, E, G minor; F is common because the sub sits around 44 Hz).
- **Sub:** a sine or triangle sub that plays long notes, 30–80 Hz, often with pitch bends.
- **Mid-bass (Reese):** two or more detuned saws, low-passed and distorted, with slow filter
  and phase movement; neurofunk adds FM and resampled growls. Layer it above the sub, high-passed
  at 100–150 Hz.
- **Chords:** liquid uses minor 7th and 9th pads and Rhodes; half-time feel, one chord per
  2 bars: Fm9 – D♭maj7 – B♭m7 – Cm7.
- **Melody:** vocal hooks, a piano or Rhodes line, a stab in jump-up; phrases at half-time.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack or Nota Rhythm, kit *Breakline* or *Neon* | straight, ghost notes at velocity 30–50 |
| Break chops | `nota-sampler` with a break loop | Slice by transients, `nota-sampler.voices` 1 to choke |
| Sub | Nota Volt (sine) | Mono, glide 30–60 ms |
| Reese | Nota Volt (two detuned saws) or Nota Aurora | unison, low-pass 300–1500 Hz moving slowly |
| Bass distortion | `nota-forge` on the Reese | `nota-forge.routing` Multiband, mids driven, low band clean |
| Bass movement | `nota-auto-filter` | `nota-auto-filter.LFO Sync` on, `nota-auto-filter.LFO Rate` 1/2 or 1/4 |
| Liquid keys | `nota-keys` | `nota-keys.model` Tine, `nota-keys.tremolo` slow |
| Pads | Nota Aurora or Nota Pentad | long attack and release |
| Space | `nota-reverb` on a return | plate on the snare, hall on pads, `nota-reverb.Low Cut` 300 Hz |
| Echoes | `nota-delay` on a return | 1/8 dotted or 1/4, `nota-delay.Ping-Pong` on |
| Drum glue | `nota-compressor` on the drum bus | `nota-compressor.Ratio` 4:1, fast attack off, 3–5 dB |
| Bass ducking | `nota-compressor` on bass keyed from kick and snare | fast, release 60–100 ms |

## Plug-in alternatives

Nota's built-ins cover the palette. Neurofunk producers often use a wavetable synth plug-in
for complex basses. No plug-in skill is required.

## Arrangement

- **Density:** 5–8 elements in a drop; fewer in liquid.
- **Energy curve:** intro → build → drop → breakdown → drop; the second drop varies the bass.
- **Variation:** a drum fill every 8 bars, a bass change every 16; switch between two bass
  patches in a call-and-response.
- **Transitions:** a snare roll, a reversed reverb, a one-beat drop-out before the drop.

## Mix and loudness targets

- **Sub:** mono, clean and steady; check it in mono below 100 Hz (`nota-utility.Mono Below`).
- **Kick and sub:** short kick, sidechained sub; or EQ the kick's low end around the sub.
- **Snare:** the loudest transient; it defines the groove.
- **Reese:** wide above 200 Hz, mono below.
- **Master:** `nota-ceiling` at −1 dBTP after a bus compressor and gentle saturation.
- **Loudness:** −7 to −5 LUFS integrated for club tracks, −9 to −8 for liquid and streaming.
  Check with `nota-level`.

## Common mistakes

- **Kick on every beat:** four-on-the-floor kills the breakbeat; use the two-step.
- **Weak snare:** the snare carries the track; it must cut through.
- **Muddy low end:** sub and Reese overlapping below 120 Hz; split them.
- **Fast melodies:** chords and vocals feel best at half-time.
- **Stereo sub:** wide low end collapses on club systems.
