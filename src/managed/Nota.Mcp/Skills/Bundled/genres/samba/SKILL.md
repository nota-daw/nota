---
name: samba
description: How to write samba in Nota with built-in devices - 2/4 Brazilian grooves from 90 to 140 BPM, surdo, tamborim, pandeiro and agogô layers, cavaquinho and 7-string guitar, and call-and-response singing.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [samba, brazilian, carnival, percussion, pagode]
targets:
  genre: samba
---

# Samba

Brazil's national rhythm: a 2/4 groove carried by layers of percussion — surdo bass drums,
tamborim, pandeiro, caixa, agogô and shaker — with cavaquinho and 7-string guitar, and
call-and-response singing. Ranges from carnival samba-enredo (big drum sections) to intimate
samba de roda and pagode.

## Tempo and feel

- **Tempo:** 90–140 BPM in 2/4 (felt in two); carnival samba up to 140+.
- **Swing:** a subtle Brazilian lilt — the 2nd and 3rd 1/16 of each beat slightly late.
- **Feel:** festive, rolling, communal.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Percussion or cavaquinho |
| Verse | 16 | Lead singer |
| Refrain | 8 | Everyone sings |
| Verse / refrain | 24–32 | |
| Percussion break (breque) | 2–4 | Drums stop or play a call |
| Final refrain | 8–16 | |

## Drums

One 2/4 bar, eight 1/16 steps:

```
Surdo1  . . . . x . . .     the low surdo marks beat 2 (the strong beat)
Surdo2  x . . . . . . .     the higher surdo answers on beat 1
Tambor  x . x x . x . x     tamborim pattern
Pandei  x x x x x x x x     pandeiro 1/16 with accents
Agogo   x . x . . x . x     agogô bell
Shaker  x x x x x x x x
```

- Beat 2 is the strong beat (the low surdo).
- In Nota, use **Nota Drum Rack** with the *Terra* (hand percussion) kit; Swing 52–54 %.

## Bass and harmony

- **Keys:** major and minor.
- **Chords:** I – vi – ii – V, secondary dominants (VI7, II7), diminished passing chords.
- **Bass:** the 7-string guitar's bass runs (baixarias) or a bass following the surdo.
- **Melody:** singable melodies, call and response.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Percussion | Nota Drum Rack, kit *Terra* | 6+ layers, humanised |
| Cavaquinho and guitar | recorded, or `nota-mosaic` with multisamples | |
| Bass | `nota-sampler` | |
| Brass (carnival) | `nota-mosaic` | |
| Space | `nota-reverb` | room |

## Plug-in alternatives

Nota's built-ins cover the effects; percussion and guitars are recorded or sampled. No
plug-in skill is required.

## Arrangement

- **Percussion layers** carry the energy; breaks create tension.

## Mix and loudness targets

- **Percussion wide,** surdo deep, voices in front.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −11 to −9 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Strong beat on 1:** samba's surdo accent is on 2.
- **Rigid 1/16s:** add the lilt.
