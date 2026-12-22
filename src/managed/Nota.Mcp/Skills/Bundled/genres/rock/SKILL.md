---
name: rock
description: How to write rock in Nota with built-in devices - 100-150 BPM live drums with a backbeat, driven electric guitars through an amp, bass locked to the kick, power chords and riffs, and a band mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [rock, guitar, band, live]
targets:
  genre: rock
---

# Rock

Band music built on drums, bass and electric guitars: a strong backbeat, riffs and power
chords, a singer on top. It covers everything from 1960s rock'n'roll to modern radio rock;
the subgenres (hard rock, punk, metal, indie) push one quality further. The sound is a band
playing in a room, even when every part is programmed.

## Tempo and feel

- **Tempo:** 100–150 BPM; ballads 60–80; punk-leaning songs 160+.
- **Swing:** straight 1/8 notes; shuffle (triplet) feel in blues rock.
- **Humanise:** drums and bass slightly loose; accents on crashes and snare.
- **Feel:** energetic, physical, loud.

## Form

Verse–chorus with a guitar solo, 3–4:30 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | The main riff |
| Verse | 8–16 | Muted or lighter guitars, vocal |
| Pre-chorus | 4–8 | Build; open chords |
| Chorus | 8 | Full band, open power chords, crashes |
| Verse 2 / chorus | 16–24 | |
| Solo | 8–16 | Lead guitar over the verse or chorus chords |
| Bridge | 8 | A breakdown or a new riff |
| Final chorus | 8–16 | Often doubled |
| Outro | 4–8 | Riff or a big ending on a held chord |

## Drums

```
Kick   x . . . . . . . x . x . . . . .     rock beat: 1, 3 and the "and" of 3
Snare  . . . . x . . . . . . . x . . .     backbeat on 2 and 4
Hat    x . x . x . x . x . x . x . x .     1/8 hats in verses
Ride   x . x . x . x . x . x . x . x .     ride or open hat in choruses; crash on bar 1
```

- **Fills:** a tom or snare fill on the last beat of every 4th or 8th bar; a crash on the
  next downbeat.
- **Sound:** an acoustic kit with room ambience; the snare big and bright.
- In Nota, use **Nota Drum Rack** with the *Brass Room* (live rock kit in a big room) or
  *Atelier* kit; humanise with `nota-random` (`nota-random.timingMaxMs` 5, `nota-random.velocityRange` 15).

## Bass and harmony

- **Keys:** E, A, D, G (guitar-friendly), major and minor, with blues notes.
- **Chords:** power chords (root and fifth) and open chords; progressions such as
  I – IV – V, I – ♭VII – IV, i – ♭VI – ♭VII, and the blues I – IV – I – V.
- **Riffs:** short, repeated guitar figures built on the minor pentatonic and blues scale.
- **Bass:** root notes in 1/8 notes locked with the kick; walks between chords.
- **Melody:** a strong, chesty vocal; the chorus higher and longer-held than the verse.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Brass Room* or *Atelier* | humanised |
| Guitars | recorded DI guitar (or a sampled guitar in `nota-mosaic`) through `nota-valve` | rhythm: `nota-valve.Model` Rock (3), `nota-valve.Gain` 5–7; lead: Lead (4), `nota-valve.Gain` 7–8, `nota-valve.Gate` on |
| Guitar cabinet | `nota-valve` | `nota-valve.Cab On` on, `nota-valve.Mic` on-axis for bite |
| Double-tracking | two guitar takes panned hard left and right | different `nota-valve.Mic Position` for each |
| Bass | recorded bass or `nota-sampler` through `nota-valve` | `nota-valve.Model` Bass (6), `nota-valve.Mix` 0.5 |
| Organ and keys | Nota Volt (organ-like) or `nota-keys` | `nota-keys.model` Reed for a Wurlitzer |
| Drum bus | `nota-compressor` | `nota-compressor.Ratio` 4:1, parallel via `nota-compressor.Mix` 40 % |
| Vocal | `nota-compressor`, `nota-eq-8`, `nota-dynamic-eq` | strong compression, presence at 3–5 kHz |
| Space | `nota-reverb` on returns | room on drums, plate on vocals |
| Slapback | `nota-delay` on the vocal | 80–120 ms, low feedback |

## Plug-in alternatives

Nota's built-ins cover amp and effects. Guitar amp, cabinet impulse and drum sampler
plug-ins are common in rock. No plug-in skill is required.

## Arrangement

- **Density:** drums, bass, 2–4 guitars, vocal, maybe keys.
- **Energy curve:** verses hold back (palm mutes, single guitar), choruses open up (both
  guitars, crashes).
- **Solo:** 8–16 bars, building from low to high notes.

## Mix and loudness targets

- **Guitars:** double-tracked and panned wide; high-pass at 80–100 Hz, cut 200–400 Hz mud.
- **Kick and bass:** the kick click at 2–4 kHz cuts through guitars; the bass owns 60–200 Hz.
- **Vocal:** in front of the guitars; carve 2–4 kHz in guitars under the vocal.
- **Master:** bus compression, `nota-ceiling` at −1 dBTP.
- **Loudness:** −9 to −7 LUFS integrated; true peak ≤ −1 dBTP. Check with `nota-level`.

## Common mistakes

- **Too much gain:** heavy distortion makes rhythm guitars small and fizzy.
- **Robotic drums:** quantised, same-velocity hits sound programmed.
- **Bass and kick out of sync:** they must play together.
- **Guitars masking the vocal:** carve space for the voice.
