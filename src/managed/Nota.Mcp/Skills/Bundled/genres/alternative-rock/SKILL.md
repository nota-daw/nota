---
name: alternative-rock
description: How to write alternative rock in Nota with built-in devices - 90-150 BPM quiet-loud dynamics, clean arpeggiated verses and distorted choruses, alternate harmony, heavy bass and emotive vocals.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [alternative-rock, alt-rock, rock, guitar, 90s]
targets:
  genre: alternative-rock
---

# Alternative Rock

Rock outside the mainstream that became mainstream in the 1990s: quiet-loud dynamics, clean
or chorused arpeggiated verses that explode into distorted choruses, unusual chords, a heavy
bass and emotive or angsty vocals. It includes grunge-leaning, post-grunge and modern
alternative.

## Tempo and feel

- **Tempo:** 90–150 BPM.
- **Swing:** straight.
- **Feel:** emotional, heavy in choruses, introspective in verses.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Clean arpeggio or a heavy riff |
| Verse | 8–16 | Quiet: clean guitar, bass, light drums |
| Pre-chorus | 4–8 | Build; drums to the ride |
| Chorus | 8 | Loud: distorted guitars, crashes |
| Verse / chorus | 16–24 | |
| Bridge | 8 | A breakdown, a heavy riff or a quiet section |
| Final chorus | 8–16 | |
| Outro | 4–8 | |

## Drums

```
Kick   x . . . . . . . x . x . . . . .
Snare  . . . . x . . . . . . . x . . .
Hat    x . x . x . x . x . x . x . x .     verse: closed hats
Ride   x . x . x . x . x . x . x . x .     chorus: crash-ride or open hats
```

- Big, roomy acoustic drums; the snare heavy.
- In Nota, use **Nota Drum Rack** with the *Brass Room* kit.

## Bass and harmony

- **Keys:** E, D, A, drop-D tunings; minor and modal.
- **Chords:** power chords with unusual moves (chromatic, ♭VI, ♭III), sus2 and add9 chords in
  clean parts; e.g. Em – C – G – D, D5 – F5 – G5 – B♭5.
- **Bass:** heavy and driving; sometimes distorted in choruses.
- **Melody:** a low, intimate verse and a strained, high chorus.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Brass Room* | humanised |
| Clean verse guitar | recorded guitar through `nota-valve` and `nota-chorus` | `nota-valve.Model` Clean (0); `nota-chorus.mode` Classic |
| Distorted chorus guitar | `nota-valve` | `nota-valve.Model` Heavy (5) or Lead (4), `nota-valve.Gain` 7, `nota-valve.Middle` 4 |
| Fuzz | `nota-forge` | `nota-forge.stage[1].type` Fuzz for grungy layers |
| Bass | recorded bass through `nota-valve` | `nota-valve.Model` Bass (6), more gain in choruses |
| Vocal | `nota-compressor`, `nota-forge` | double-tracked chorus vocals |
| Space | `nota-reverb` and `nota-delay` | room on drums, delay on clean guitars |

## Plug-in alternatives

Nota's built-ins cover amp and effects. No plug-in skill is required.

## Arrangement

- **Quiet-loud:** the core device; the switch is sudden, not gradual.
- **Layers:** chorus guitars double-tracked (2–4 takes).
- **Energy curve:** verse low, chorus high, bridge either very quiet or very heavy.

## Mix and loudness targets

- **Contrast:** automate levels so the chorus feels bigger without just being louder.
- **Guitars:** wide, thick, cut 200–400 Hz.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −9 to −7 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **No dynamics:** distortion everywhere removes the genre's impact.
- **Thin chorus guitars:** single-tracked distortion sounds small.
- **Bland chords:** alternative harmony relies on unexpected moves.
