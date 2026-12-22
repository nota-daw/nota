---
name: country
description: How to write country in Nota with built-in devices - 70-130 BPM train beats and two-step grooves, acoustic and twangy electric guitars, steel and fiddle lines, walking bass and storytelling vocals.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [country, americana, nashville, acoustic, guitar]
targets:
  genre: country
---

# Country

American storytelling music: clear vocals telling a story, acoustic and twangy electric
guitars, pedal steel and fiddle, a walking or root-fifth bass and simple, strong chord
progressions. Modern country borrows pop and rock production; traditional country keeps the
two-step and the shuffle.

## Tempo and feel

- **Tempo:** 70–130 BPM; ballads 60–80; two-steps 100–130 (often felt in 2).
- **Swing:** straight, or shuffle (triplet) for honky-tonk and western swing.
- **Feel:** warm, honest, conversational.

## Form

Verse–chorus with a hook title, 3–4 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | A guitar, steel or fiddle lick |
| Verse 1 | 16 | The story |
| Chorus | 8–16 | The title hook |
| Verse 2 | 16 | The story moves on |
| Chorus | 8–16 | |
| Bridge | 8 | A twist in the story |
| Instrumental | 8 | A steel, fiddle or guitar solo |
| Final chorus | 8–16 | Sometimes a key lift |

## Drums

```
Kick   x . . . . . . . x . . . . . . .     two-step: kick on 1 and 3
Snare  . . . . x . . . . . . . x . . .     snare (or a rim click in ballads) on 2 and 4
Hat    x . x . x . x . x . x . x . x .
Train  x g g x x g g x x g g x x g g x     train beat on the snare with brushes (g = ghost)
```

- Brushes and rim clicks in verses; sticks in choruses.
- In Nota, use **Nota Drum Rack** with the *Atelier* kit, or *Velvet* (jazz brushes) for
  brushed parts.

## Bass and harmony

- **Keys:** G, A, D, E, C major (open-string keys).
- **Chords:** I – IV – V, I – V – vi – IV, I – IV – I – V; secondary dominants (II7).
- **Bass:** root–fifth alternating on 1 and 3 (the "boom-chick"), with walk-ups between chords.
- **Melody:** conversational, story-driven verses; a hook title sung on the chorus downbeat;
  pentatonic major melodies; licks fill the gaps between vocal lines.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Atelier* or *Velvet* | humanised |
| Acoustic guitar | recorded, or a multisample in `nota-mosaic` | `nota-mosaic.releaseTriggers` on |
| Twangy electric | recorded guitar through `nota-valve` | `nota-valve.Model` Clean (0), `nota-valve.Bright` on, `nota-valve.Treble` 7, `nota-valve.Middle` 4 |
| Pedal steel and fiddle | `nota-mosaic` with a multisample, or Nota Volt with glide | slow attack, glide for slides |
| Piano | `nota-mosaic` with a piano multisample | |
| Bass | `nota-sampler` with a bass guitar, or Nota Volt | short release |
| Guitar slapback | `nota-delay` | 100–140 ms, one repeat |
| Vocal | `nota-compressor`, `nota-eq-8`, `nota-dynamic-eq` | clear and upfront |
| Space | `nota-reverb` | plate on vocals, room on drums |

## Plug-in alternatives

Nota's built-ins cover the effects; country relies on recorded or sampled acoustic
instruments (guitars, steel, fiddle, banjo). No plug-in skill is required.

## Arrangement

- **Density:** drums, bass, acoustic and electric guitar, one lead instrument, vocal.
- **Fills:** steel, fiddle or guitar answer the vocal between lines, never over it.
- **Energy curve:** verses intimate, choruses full; a solo before the last chorus.

## Mix and loudness targets

- **Vocal:** front and centre; the lyrics must be understood.
- **Acoustic guitar:** bright strum, high-passed at 100 Hz.
- **Low end:** warm, not booming.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated for modern country; −12 to −10 traditional. Check
  with `nota-level`.

## Common mistakes

- **Lyrics buried:** country is storytelling.
- **Fills over the vocal:** answer between lines.
- **Overly dense production:** space keeps it honest.
