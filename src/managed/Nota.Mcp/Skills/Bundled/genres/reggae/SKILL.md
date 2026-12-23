---
name: reggae
description: How to write reggae in Nota with built-in devices - 60-90 BPM one-drop grooves, off-beat guitar skank and organ bubble, deep melodic bass, dub-style delays and spring reverb, and conscious vocals.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [reggae, roots, dub, jamaican, one-drop]
targets:
  genre: reggae
---

# Reggae

Jamaican music from the late 1960s: the **one drop** (kick and snare together on beat 3), a
guitar skank on the off-beats, an organ "bubble", a deep, melodic bass that is the lead
instrument, and conscious or romantic vocals. Dub strips it down and adds echo and reverb.

## Tempo and feel

- **Tempo:** 60–90 BPM (felt in half-time).
- **Swing:** a light triplet lilt on hats (55–60 %).
- **Feel:** laid-back, heavy, spiritual.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Riddim or a horn line |
| Verse | 16 | |
| Chorus | 8 | Harmonies |
| Verse / chorus | 24 | |
| Dub / break | 8–16 | Drop to drums and bass with echoes |
| Outro | 8 | |

## Drums

The **one drop** (one bar, sixteen 1/16 steps):

```
Kick   . . . . . . . . x . . . . . . .     kick on beat 3 only
Snare  . . . . . . . . x . . . . . . .     rim shot with the kick on 3
Hat    x . x . x . x . x . x . x . x .     swung hats
Skank  . . . . x . . . . . . . x . . .     guitar chop on 2 and 4 (off-beats of the half-time feel)
```

- **Rockers** and **steppers** variants put the kick on more beats.
- In Nota, use **Nota Drum Rack** or **Nota Rhythm** with the *Yard* kit.

## Bass and harmony

- **Keys:** minor and major.
- **Chords:** i – iv, I – IV – V, two-chord vamps.
- **Bass:** deep, melodic, with space; the hook of the riddim; skips beat 1 often.
- **Organ bubble:** short 1/16 chords between the skanks.
- **Melody:** soulful vocals, harmonies, horn lines.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack or Nota Rhythm, kit *Yard* | Swing 56 % |
| Skank guitar | recorded through `nota-valve` | `nota-valve.Model` Clean (0), `nota-valve.Bass` 2, short, bright |
| Organ bubble | Nota Volt with `nota-orbit` | short chords |
| Bass | Nota Volt (sine-triangle) or `nota-sampler` | deep, low-passed |
| Dub delay | `nota-delay` | `nota-delay.Tape Mode` on, `nota-delay.Feedback` 60–75 %, 3/16 or 1/4 dotted, automated sends |
| Spring reverb | `nota-reverb` | short, bright |
| Dub filter | `nota-auto-filter` | sweeps on sends |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Space:** every part has its slot.
- **Dub mixing:** mute and unmute parts, throw echoes.

## Mix and loudness targets

- **Bass dominant,** drums dry, skank bright and short.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −11 to −9 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Kick on beat 1:** the one drop leaves it out.
- **Long guitar chords:** the skank is short.
