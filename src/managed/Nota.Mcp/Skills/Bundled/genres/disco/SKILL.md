---
name: disco
description: How to write disco and nu-disco in Nota with built-in devices - 110-128 BPM four-on-the-floor with open hats, octave basslines, funky guitars, lush strings, brass stabs and soaring vocals.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [disco, nu-disco, funk, dance, 70s]
targets:
  genre: disco
---

# Disco

1970s dance music from New York clubs: a four-on-the-floor kick with open hi-hats on the
off-beats, octave-jumping basslines, funky rhythm guitar, lush string arrangements, brass
stabs and soaring vocals. Nu-disco and French house revive it with synths, filters and
samples.

## Tempo and feel

- **Tempo:** 110–128 BPM; classic disco 115–125.
- **Swing:** light (52–55 %) on 1/16 hats and guitar.
- **Humanise:** played feel — velocity variation on everything; drums slightly loose.
- **Feel:** joyful, glamorous, danceable.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 8–16 | Drums, bass or a string rise |
| Verse | 16 | Vocal, rhythm section |
| Chorus | 8–16 | Vocal hook, strings and brass |
| Break | 8–16 | Drums and bass only (the DJ break), or a percussion break |
| Verse / chorus | 16–32 | Return |
| Outro | 16 | Extended groove (12-inch mix) |

## Drums

```
Kick   x . . . x . . . x . . . x . . .
Snare  . . . . x . . . . . . . x . . .     snare (often with a hand clap) on 2 and 4
OH     . . x . . . x . . . x . . . x .     the open hat "tss" on every off-beat
CH     x x . x x x . x x x . x x x . x     1/16 closed hats around it
Perc   . . . x . . . . . . . x . . . .     congas, tambourine, cowbell
```

- **Sounds:** live-sounding drums; a tight kick, a warm snare, crisp hats.
- **Fills:** tom fills and snare pickups into choruses.
- In Nota, use **Nota Drum Rack** or **Nota Rhythm** with the *Mirrorball* (70s disco) kit.

## Bass and harmony

- **Keys:** minor and major (A minor, E minor, F, G, B♭ major); Dorian grooves.
- **Chords:** 7th and 9th chords, minor 7 vamps and descending progressions:
  - Am7 – D9 (i7 – IV9, the Dorian vamp);
  - Fmaj7 – Em7 – Dm7 – Cmaj7;
  - Em9 – A13 – Dmaj9 – Bm7.
- **Bass:** the octave bass — root on the beat, octave on the off-beat, 1/8 notes — plus
  syncopated, funky fills.
- **Guitar:** muted 1/16 funk strumming (chicken scratch) on 7th and 9th chords.
- **Melody:** big vocals, string lines (rising runs, sustained pads), brass stabs answering
  the vocal.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack or Nota Rhythm, kit *Mirrorball* | Swing 53 %, Humanize medium |
| Octave bass | Nota Volt (rounded saw, low-pass) or `nota-sampler` with a bass guitar | short decay, filter envelope |
| Strings | Nota Consort (paraphonic, string-machine style) or Nota Aurora | slow attack for pads, fast for runs |
| Rhodes and clav | `nota-keys` | `nota-keys.model` Tine for chords, Clav with `nota-keys.phaser` on for funk |
| Funk guitar | `nota-sampler` with a guitar one-shot | short `nota-sampler.releaseMs` |
| Brass stabs | Nota Volt (bright saw, filter envelope) or `nota-sampler` | short |
| Filter house (nu-disco) | `nota-auto-filter` on a sampled loop | automate `nota-auto-filter.Freq` |
| Phaser | `nota-phaser` on strings or the clav | `nota-phaser.sync` on, slow |
| Space | `nota-reverb` on a return | plate on vocals and strings |
| Pump (nu-disco) | `nota-compressor` keyed from the kick | on the music bus |

## Plug-in alternatives

Nota's built-ins cover the palette. Sampled strings, brass and guitars add realism. No
plug-in skill is required.

## Arrangement

- **Density:** 7–10 elements in a chorus; the break strips to drums and bass.
- **Energy curve:** verse–chorus with an extended groove; the break builds back into the
  chorus.
- **Strings:** rising runs into choruses, sustained chords under verses.

## Mix and loudness targets

- **Warm and open:** keep dynamics; light compression only.
- **Bass:** punchy and melodic, 60–250 Hz; mono below 120 Hz.
- **Hats:** the open hat bright and present.
- **Master:** light bus compression, `nota-ceiling` at −1 dBTP.
- **Loudness:** classic disco −12 to −10 LUFS integrated; nu-disco −9 to −7. Check with
  `nota-level`.

## Common mistakes

- **No open hat:** the off-beat hat is the disco pulse.
- **Static bass:** the octave bass needs fills and movement.
- **Programmed stiffness:** disco is played music; humanise it.
- **Too modern and loud:** over-compression kills the groove.
