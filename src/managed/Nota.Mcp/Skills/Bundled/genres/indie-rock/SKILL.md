---
name: indie-rock
description: How to write indie rock in Nota with built-in devices - 110-160 BPM driving drums, interlocking clean and crunchy guitars, melodic bass, raw vocals and a dry, room-like band sound.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [indie-rock, indie, rock, guitar, band]
targets:
  genre: indie-rock
---

# Indie Rock

Guitar-band rock with an independent spirit: driving drums (often a disco-like hi-hat or a
motorik beat), two interlocking guitars — one clean and angular, one crunchy — a melodic bass
and raw, characterful vocals. The sound is drier and less polished than radio rock.

## Tempo and feel

- **Tempo:** 110–160 BPM; post-punk revival 130–150.
- **Swing:** straight.
- **Feel:** urgent, wiry and danceable.

## Form

Verse–chorus, 3–4 minutes, often with riff-based intros and instrumental breaks.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | A clean guitar riff |
| Verse | 8–16 | Bass and drums drive; the second guitar answers |
| Chorus | 8 | Crunch guitar opens up |
| Verse / chorus | 16–24 | |
| Break | 8 | Guitar interplay or a drum-only section |
| Final chorus | 8–16 | |
| Outro | 4–8 | Riff or abrupt end |

## Drums

```
Kick   x . . . x . . . x . . . x . . .     a four-on-the-floor indie beat, or the rock beat
Snare  . . . . x . . . . . . . x . . .
Hat    . . x . . . x . . . x . . . x .     open hat on the off-beat (disco-like)
Hat    x x x x x x x x x x x x x x x x     or driving 1/16 hats
```

- In Nota, use **Nota Drum Rack** with the *Atelier* or *Brass Room* kit, humanised.

## Bass and harmony

- **Keys:** major and minor; modal (Mixolydian, Dorian) riffs.
- **Chords:** open chords, partial chords and single-note riffs rather than power chords;
  I – V – vi – IV and modal vamps.
- **Bass:** melodic, high-register lines that move against the guitars; 1/8 note drive.
- **Melody:** raw, speech-like verses and shouted or sung-together choruses.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Atelier* or *Brass Room* | humanised |
| Clean guitar | recorded guitar through `nota-valve` | `nota-valve.Model` Clean (0), `nota-valve.Bright` on, `nota-valve.Treble` 6–7 |
| Crunch guitar | recorded guitar through `nota-valve` | `nota-valve.Model` Blues (2), `nota-valve.Gain` 5 |
| Guitar colour | `nota-chorus`, `nota-phaser`, `nota-delay` | light chorus on clean, slapback on crunch |
| Bass | recorded bass or `nota-sampler` | `nota-valve.Model` Bass for grit |
| Synth (optional) | Nota Volt or Nota Pentad | a simple lead or pad |
| Vocal | `nota-compressor`, `nota-forge` for grit | `nota-forge.stage[1].type` Tape |
| Space | `nota-reverb` | small room, dry overall |

## Plug-in alternatives

Nota's built-ins cover amp and effects. No plug-in skill is required.

## Arrangement

- **Density:** 2 guitars, bass, drums, vocal.
- **Interplay:** guitars play different rhythms and registers, not the same chords.
- **Energy curve:** riff-driven; choruses open up with crunch.

## Mix and loudness targets

- **Dry and present:** little reverb; room sound on drums.
- **Guitars:** panned left and right, each with its own frequency range.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Wall of distortion:** indie guitars are cleaner and more articulate.
- **Both guitars playing the same thing:** interlock them.
- **Over-produced vocals:** keep character and imperfection.
