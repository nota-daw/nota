---
name: pop
description: How to write modern pop in Nota with built-in devices - 90-130 BPM verse-pre-chorus-chorus songs, a vocal-first mix, four-chord loops, a punchy beat, hooks in every section and loud, polished masters.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [pop, mainstream, songwriting, vocal]
targets:
  genre: pop
---

# Pop

Song-first music built around a lead vocal and a hook the listener remembers after one play.
Modern pop borrows its production from whatever is current — electronic, hip-hop, R&B, rock —
but the rules stay the same: a clear verse–pre-chorus–chorus form, short intros, a hook in
every section, and a polished, vocal-forward mix.

## Tempo and feel

- **Tempo:** 90–130 BPM; ballads 60–80; many hits sit at 100–120.
- **Swing:** straight, or light (52–55 %) when the beat leans on R&B or hip-hop.
- **Feel:** immediate and catchy; nothing gets in the way of the vocal.

## Form

2:30–3:30 minutes. Get to the first chorus within 45–60 seconds.

| Section | Bars | What happens |
|---|---|---|
| Intro | 2–8 | The hook in miniature (a riff, a vocal chop) |
| Verse 1 | 8–16 | Sparse beat, lower vocal range, the story |
| Pre-chorus | 4–8 | Rising melody and tension, drums thin or build |
| Chorus | 8 | The title hook, the fullest arrangement, the highest notes |
| Verse 2 | 8 | Shorter; one new element |
| Pre-chorus | 4–8 | |
| Chorus | 8 | |
| Bridge / middle 8 | 8 | New chords or a breakdown; contrast |
| Final chorus | 8–16 | Biggest version; often a key lift or extra vocal lines |
| Outro | 2–8 | The hook again, or a cold ending |

## Drums

Grid: one bar of sixteen 1/16 steps.

```
Kick   x . . . . . . . x . x . . . . .     pop kick: 1, 3 and a pickup
Snare  . . . . x . . . . . . . x . . .     clap or snare on 2 and 4
Hat    x . x . x . x . x . x . x . x .     1/8 hats; 1/16 in choruses
Perc   . . . . . . . x . . . . . . x .     snaps, shakers, tambourine in choruses
```

- Verses are sparse (kick and snap, or no drums), choruses full.
- Fills: a one-beat drop-out or a reverse cymbal into the chorus.
- In Nota, use **Nota Drum Rack** or **Nota Rhythm** with the *Neon* or *Kompakt* kit for
  electronic pop, *Atelier* (acoustic studio) for band pop.

## Bass and harmony

- **Keys:** major for upbeat songs, minor for darker pop; vocal range decides the key.
- **Chords:** four-chord loops, one per bar:
  - I – V – vi – IV (C – G – Am – F);
  - vi – IV – I – V (Am – F – C – G);
  - I – vi – IV – V; IV – I – V – vi.
- **Bass:** follows the roots in 1/8 notes or long sub notes; syncopates with the kick.
- **Melody and topline:** verses low and talky; the chorus jumps up a 4th–6th to the hook.
  The hook is short (2–4 words), repeated 2–4 times. Rhythms are syllabic and conversational.
  Leave gaps for breaths and ad-libs; doubles and harmonies on the chorus.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack or Nota Rhythm, kit *Neon*, *Kompakt* or *Atelier* | straight |
| Piano | `nota-mosaic` with a piano multisample (SFZ, SF2 or a sample pack) | `nota-mosaic.pedal` on, `nota-mosaic.velocityCurve` 0 |
| Electric piano | `nota-keys` | `nota-keys.model` Tine |
| Synth chords and pads | Nota Volt or Nota Aurora | soft attack in verses, bright in choruses |
| Bass | Nota Volt (sine or filtered saw) | Mono |
| Plucks | Nota Volt or `nota-physical` | short decay, with delay |
| Vocal tuning | `nota-auto-shift` | key and scale set, `nota-auto-shift.Speed` 20–50 ms for natural, fast for an effect |
| Vocal compression | `nota-compressor` | `nota-compressor.Ratio` 4:1, 4–8 dB |
| De-essing | `nota-dynamic-eq` | one band at 6–8 kHz, `nota-dynamic-eq.band[1].mode` dynamic |
| Vocal space | `nota-reverb` and `nota-delay` on returns | short plate; 1/4 or 1/8 dotted throws |
| Width | `nota-chorus` on backing vocals and pads | `nota-chorus.mixPercent` 20–30 |

## Plug-in alternatives

Nota's built-ins cover the palette. Pop productions often add sampled pianos and guitars or a
dedicated vocal chain. No plug-in skill is required.

## Arrangement

- **Density:** verse 3–5 elements, chorus 6–10.
- **Energy curve:** each chorus bigger than the last; the bridge is the low point before the
  final chorus.
- **Contrast:** drop elements before the chorus (a bar of silence or filtered drums) so it hits.
- **Ear candy:** vocal chops, risers, reversed vocals, a new sound every 8 bars.

## Mix and loudness targets

- **Vocal first:** the lead vocal is the loudest element; automate it so every word reads.
- **Low end:** kick and bass mono below 120 Hz (`nota-utility.Mono Below`), sidechained or EQ-split.
- **Clarity:** carve 1–4 kHz in pads and guitars under the vocal with `nota-eq-8` or
  `nota-dynamic-eq` keyed from the vocal.
- **Master:** bus compression 2:1 for 1–3 dB, `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated for release, true peak ≤ −1 dBTP; streaming services
  turn it down to about −14. Check with `nota-level`.

## Common mistakes

- **Long intro:** listeners skip before the first chorus.
- **Weak chorus lift:** the chorus must be higher, louder and fuller than the verse.
- **Buried vocal:** pop is the vocal; everything else supports it.
- **Too many ideas:** one strong hook beats five weak ones.
- **Same energy throughout:** without sparse verses the chorus cannot grow.
