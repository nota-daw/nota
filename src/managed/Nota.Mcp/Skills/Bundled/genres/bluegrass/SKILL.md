---
name: bluegrass
description: How to write bluegrass in Nota with built-in devices - 100-200 BPM acoustic string-band music, banjo rolls, mandolin chop on the off-beat, boom-chick bass, fiddle and dobro breaks and high harmonies.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [bluegrass, acoustic, banjo, mandolin, string-band]
targets:
  genre: bluegrass
---

# Bluegrass

Fast acoustic string-band music from Appalachia: banjo playing three-finger rolls, mandolin
"chopping" on the off-beats, guitar rhythm with bass runs, an upright bass on 1 and 3,
fiddle and dobro taking breaks (solos), and high, lonesome vocal harmonies. No drums.

## Tempo and feel

- **Tempo:** 100–200 BPM; breakdowns 160+; waltzes in 3/4.
- **Swing:** straight, driving; slight push ahead of the beat.
- **Feel:** fast, virtuosic, lonesome.

## Form

| Section | Bars | What happens |
|---|---|---|
| Kick-off | 8–16 | An instrumental break |
| Verse | 16 | Lead vocal |
| Chorus | 8–16 | Trio harmony |
| Break | 16 | Banjo, fiddle, mandolin or dobro solo |
| Verse / chorus / breaks | | Alternate |
| Ending | 2–4 | A tag lick ("shave and a haircut") |

## Drums

No drums. The rhythm section in 2/4 (eight 1/8 steps over two beats):

```
Bass   x . . . x . . .     upright bass on 1 and 3 (root, fifth)
Mando  . . x . . . x .     mandolin chop on 2 and 4 (the snare's role)
Guitar x . x . x . x .     boom-chick strum with bass runs
Banjo  x x x x x x x x     three-finger rolls in 1/16
```

## Bass and harmony

- **Keys:** G, A, B♭, D, E (capo keys).
- **Chords:** I – IV – V, I – V – I, secondary dominant II7.
- **Bass:** root–fifth on 1 and 3, walking into chord changes.
- **Melody:** high, lonesome lead; tenor and baritone harmonies above and below.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Banjo, mandolin, fiddle, dobro, guitar | recorded, or `nota-mosaic` with multisamples | `nota-mosaic.releaseTriggers` on |
| Upright bass | `nota-mosaic` or `nota-sampler` | |
| Mando chop | `nota-mosaic` | short notes |
| Space | `nota-reverb` | small room |

## Plug-in alternatives

Nota's built-ins cover the effects; bluegrass relies on recorded or sampled acoustic
instruments. No plug-in skill is required.

## Arrangement

- **Breaks:** instruments take turns soloing over the form.
- **Backup:** others play quieter rhythm during a break or vocal.

## Mix and loudness targets

- **Natural acoustic band** in a small room; panned like a stage.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −14 to −11 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Adding drums:** the mandolin chop is the backbeat.
- **Slow, dragging feel:** bluegrass pushes forward.
