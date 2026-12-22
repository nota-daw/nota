---
name: techno
description: How to write techno in Nota with built-in devices - 125-140 BPM relentless four-on-the-floor, rumbling kick-bass, hypnotic loops, industrial textures and slow evolution over long DJ-oriented tracks.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [techno, electronic, dance, club, industrial, minimal]
targets:
  genre: techno
---

# Techno

Repetitive, machine-driven dance music: a relentless kick, hypnotic loops that evolve slowly,
and sound design over melody. Detroit techno is soulful and synth-led; Berlin techno is dark,
loud and minimal; peak-time and industrial techno are faster and harsher. What unites them is
the hypnotic loop and the slow, DJ-oriented evolution.

## Tempo and feel

- **Tempo:** 125–135 BPM for Detroit and minimal; 130–140 for Berlin and peak-time; up to
  150 for hard and industrial techno. Meter 4/4.
- **Swing:** mostly straight; 52–54 % on percussion for a rolling feel.
- **Feel:** hypnotic and physical; tension from repetition and gradual change.

## Form

Tracks are 6–8 minutes, built for mixing.

| Section | Bars | What happens |
|---|---|---|
| Intro | 32 | Kick and hats, a percussion loop |
| Main loop | 32–64 | Rumble bass, the main synth loop, more percussion |
| Breakdown | 16–32 | Kick out or filtered; a drone, a stab, an atmosphere |
| Build | 8–16 | Filter and resonance rising, a snare or noise riser |
| Peak | 32–64 | Everything, the loop at its most open |
| Outro | 32 | Back to kick and percussion |

Change one parameter every 8–16 bars: a filter, a decay, a delay send, a percussion layer.

## Drums

```
Kick   x . . . x . . . x . . . x . . .
Clap   . . . . x . . . . . . . x . . .     often a clap or snare only in parts
OH     . . x . . . x . . . x . . . x .
CH     x x x x x x x x x x x x x x x x     1/16 hats, accents on the off-beats
Ride   x . x . x . x . x . x . x . x .     peak sections
Perc   . . x . . x . . . . x . . x . .     metallic hits, toms or noise bursts
```

- **Kick:** the core. Hard and punchy, often with a long tail; for the **rumble**, send the
  kick to a reverb, low-pass and distort the return, and sidechain it to the kick so it fills
  the gaps (an off-beat low drone).
- **Percussion:** metallic, industrial and noisy; panned and delayed.
- In Nota, use **Nota Rhythm** with the *Bunker* (warehouse techno) or *Foundry* (industrial
  metal) kit; *Circuit* or *Micron* for Detroit and electro-leaning tracks.

## Bass and harmony

- **Keys:** minor or modal (Phrygian, Aeolian) — often a single note or a minor chord.
- **Bass:** a rumble (see above), a short off-beat bass note, or a sequenced 1/16 synth bass
  with filter modulation. Mono.
- **Harmony:** a single minor or sus chord stab, often with delay; Detroit techno uses
  minor 7th and 9th pads and strings.
- **Melody:** a hypnotic sequence of 2–5 notes repeated for minutes, changing by filter,
  envelope and delay rather than by notes. An acid line (a resonant 303-style bass) is common.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm, kit *Bunker* or *Foundry* | straight, short decays on hats |
| Rumble | `nota-reverb` on the kick send, then `nota-forge` and `nota-auto-filter` | `nota-reverb.Wet Only` on; `nota-forge.amountDb` 10–20; low-pass at 150–250 Hz |
| Rumble ducking | `nota-compressor` on the rumble keyed from the kick | `nota-compressor.External Key` on, fast attack, release 150–250 ms |
| Sequenced synth | Nota Volt with `nota-arp` | `nota-arp.rate` 1/16, `nota-arp.order` as-played, `nota-arp.steps` 3, 5 or 7 for polymeters |
| Acid line | Nota Volt, saw, 24 dB low-pass, high resonance | `nota-auto-filter.Freq` and `nota-auto-filter.Res` automated |
| Stabs | Nota Operator (FM) or Nota Volt | short, with delay |
| Industrial texture | `nota-forge` and `nota-crush` on percussion | `nota-forge.stage[1].type` Fuzz; `nota-crush.Bits` 8–10 |
| Space | `nota-reverb` on a return | dark hall, `nota-reverb.High Cut` low |
| Echoes | `nota-delay` on a return | 1/8 dotted or 3/16, `nota-delay.Feedback` 50 %, `nota-delay.Tape Mode` on |
| Variation | `nota-random` on the sequence | `nota-random.skipPercent` 10, `nota-random.locked` on |

## Plug-in alternatives

Nota's built-ins cover the whole palette. A 303-style bass plug-in can replace Nota Volt for
acid lines. No plug-in skill is required.

## Arrangement

- **Density:** 4–8 elements; fewer than most genres, each with more space.
- **Energy curve:** long plateaus with gradual rises; one breakdown; tension from filters,
  resonance and reverb.
- **Evolution:** automate one parameter at all times — filter cutoff, decay, delay feedback,
  distortion.
- **Polymeters:** loops of 3, 5 or 7 steps against the 4/4 grid keep long loops interesting.

## Mix and loudness targets

- **Kick:** the loudest element; the rumble sits under it and ducks out of its way.
- **Low end:** mono below 150 Hz (`nota-utility.Mono Below`).
- **Highs:** hats and rides bright but not harsh; tame 3–5 kHz harshness in industrial sounds
  with `nota-dynamic-eq`.
- **Master:** `nota-ceiling` at −1 dBTP after a light bus compressor.
- **Loudness:** −8 to −6 LUFS integrated for clubs, −9 to −8 for streaming. Check with
  `nota-level`.

## Common mistakes

- **Too much melody:** techno is about loops and sound design, not chord progressions.
- **Weak kick:** without a powerful kick nothing works.
- **Static loops:** a loop that does not evolve for minutes becomes boring.
- **Muddy rumble:** an undocked rumble masks the kick; sidechain it.
- **EDM drops:** big, sudden drops break the hypnotic flow.
