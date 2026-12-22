---
name: jazz
description: How to write and arrange jazz in Nota with built-in devices - swing feel, ride cymbal patterns, walking bass, ii-V-I harmony and extended voicings, head-solos-head form and a natural, dynamic mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [jazz, swing, bebop, acoustic, improvisation]
targets:
  genre: jazz
---

# Jazz

Improvised music with a swing feel and rich harmony: a rhythm section (drums, bass, piano or
guitar) supports soloists who improvise over a song's chord changes. Swing, bebop, cool,
modal, hard bop, Latin jazz and jazz fusion all share the ii–V–I vocabulary and the
head–solos–head form. In a DAW the goal is a convincing live ensemble.

## Tempo and feel

- **Tempo:** ballads 50–80, medium swing 120–180, up-tempo bebop 200–300 BPM.
- **Swing:** triplet swing on 1/8 notes — 60–67 % at medium tempos, straighter (55–60 %) at
  fast tempos; Latin and fusion tunes are straight.
- **Humanise:** essential — timing variation 5–20 ms, wide velocity range, no two bars equal.
- **Feel:** conversational, responsive, dynamic.

## Form

The **head–solos–head** arrangement over a tune's form (32-bar AABA or 12-bar blues):

| Section | Length | What happens |
|---|---|---|
| Intro | 4–8 bars | Piano or a vamp |
| Head | 1 chorus | The melody |
| Solos | 1–4 choruses each | Soloists improvise over the changes; backgrounds behind later choruses |
| Trading fours | 1–2 choruses | Soloists alternate 4 bars with the drums |
| Head out | 1 chorus | The melody again |
| Ending | 2–8 bars | A tag (last 4 bars repeated) or a held chord |

## Drums

The **swing ride pattern** (one bar of 1/8 triplets, shown as beats with the skip):

```
Ride    1 . . 2 . 3 3 . . 4 . 4     "ding, ding-a ding, ding-a"
HH foot . . . 2 . . . . . 4 . .     hi-hat pedal on 2 and 4
Kick    feathered quietly on every beat; accents ("bombs") with the soloist
Snare   comping: sparse, conversational hits and ghost notes
```

- Brushes on ballads; sticks on medium and up-tempo; drum solos in trading fours.
- In Nota, use **Nota Drum Rack** with the *Velvet* (jazz brushes) kit; set Swing 62–66 % and
  humanise with `nota-random` (`nota-random.timingMaxMs` 10–15, `nota-random.velocityRange` 25).

## Bass and harmony

- **Keys:** B♭, E♭, F, C, A♭ (horn-friendly keys).
- **Harmony:** ii – V – I (Dm7 – G7 – Cmaj7), minor ii – V – i (Dm7♭5 – G7♭9 – Cm6), turnarounds
  (I – vi – ii – V), tritone substitutions (D♭7 for G7), rhythm changes, 12-bar jazz blues.
- **Voicings:** rootless 3–7 voicings with 9ths and 13ths (left hand), shell voicings (root,
  3rd, 7th), quartal voicings in modal jazz.
- **Walking bass:** quarter notes; chord tone on beat 1, approach notes (chromatic or scale) on
  beat 4 into the next chord.
- **Melody and solos:** bebop lines of 1/8 notes with chromatic passing tones, enclosures,
  guide-tone lines (3rds and 7ths); phrases breathe and answer each other.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Velvet* | Swing 62–66 %, humanised |
| Piano | `nota-mosaic` with a piano multisample | `nota-mosaic.pedal` on, wide velocity |
| Rhodes (fusion, soul jazz) | `nota-keys` | `nota-keys.model` Tine, `nota-keys.hardnessPercent` 30 |
| Upright bass | `nota-mosaic` or `nota-sampler` with an upright bass multisample | `nota-mosaic.releaseTriggers` on |
| Horns | `nota-mosaic` with saxophone or trumpet multisamples, or recorded | |
| Vibraphone | `nota-physical` | bar resonators, long decay; `nota-orbit` for vibrato |
| Organ (soul jazz) | Nota Volt with `nota-orbit` | rotary-like tremolo |
| Guitar | recorded guitar through `nota-valve` | `nota-valve.Model` Clean (0), `nota-valve.Treble` 3–4, warm |
| Swing timing | the clip swing, plus `nota-random` on each part | |
| Space | `nota-reverb` | a room or hall algorithm (`nota-reverb.Algorithm`), natural decay |

## Plug-in alternatives

Nota's built-ins cover the effects; jazz relies on high-quality recorded or sampled piano,
bass, drums and horns. No plug-in skill is required.

## Arrangement

- **Roles:** drums keep time and colour, bass walks, piano comps (short, syncopated chords)
  and leaves space for the soloist.
- **Dynamics:** the band follows the soloist; quieter behind bass solos.
- **Backgrounds:** horn riffs behind later solo choruses build intensity.

## Mix and loudness targets

- **Natural:** a band in a room; little compression, no limiting pumping.
- **Panning:** a stage picture (drums spread, bass centre, piano and horns placed).
- **Low end:** the upright bass clear and woody, 80–300 Hz.
- **Master:** a gentle limiter only, `nota-ceiling` at −1 dBTP.
- **Loudness:** −16 to −12 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Straight 1/8s:** swing is the foundation of the style.
- **Quantised parts:** a programmed jazz band must be humanised.
- **Root-position triads:** jazz voicings are extended and rootless.
- **Busy comping:** the piano must leave space for the soloist.
- **Over-compression:** dynamics are the music.
