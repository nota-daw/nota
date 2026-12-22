---
name: synthwave
description: How to write synthwave and retrowave in Nota with built-in devices - 80-118 BPM 1980s-style gated drums, analog poly synths, arpeggiated basses, big chorused pads and neon-bright leads.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [synthwave, retrowave, outrun, 80s, electronic]
targets:
  genre: synthwave
---

# Synthwave

Retro-futurist electronic music inspired by 1980s film soundtracks, video games and synth-pop:
big gated drums, analog polysynths, pulsing arpeggiated basses, wide chorused pads and bright
leads. Outrun is fast and driving, dreamwave slow and nostalgic, darksynth heavy and
aggressive.

## Tempo and feel

- **Tempo:** 80–118 BPM; outrun and darksynth 100–118, dreamwave 80–95 (or double-time 160+).
- **Swing:** straight; the 1/16 bass arp drives.
- **Feel:** nostalgic, cinematic and driving.

## Form

Song form, 3:30–5 minutes.

| Section | Bars | What happens |
|---|---|---|
| Intro | 8–16 | A pad or arp alone, filtered |
| Verse | 16 | Drums and the bass arp, a lead or vocal |
| Pre-chorus / build | 8 | A snare build, chords rising |
| Chorus | 16 | The main lead hook, full pads |
| Bridge / solo | 8–16 | A synth or saxophone-like solo |
| Chorus | 16 | Hook with added layers |
| Outro | 8–16 | Fade or the intro pad |

## Drums

```
Kick   x . . . x . . . x . . . x . . .     or x . . . . . . . x . x . . . . . (a rock pattern)
Snare  . . . . x . . . . . . . x . . .     big, gated reverb snare on 2 and 4
CH     x . x . x . x . x . x . x . x .     1/8 hats
Tom    . . . . . . . . . . . . x x x x     tom fills at the end of 4 bars
```

- **Snare:** the signature 1980s gated reverb — a short, dense reverb cut off abruptly.
- **Drum machines:** 80s PCM and analog machine sounds.
- In Nota, use **Nota Rhythm** or **Nota Drum Rack** with the *Linnwood* (80s PCM machine)
  or *Micron* kit.

## Bass and harmony

- **Keys:** minor (A, E, F♯ minor), with borrowed major chords.
- **Chords:** i – VI – III – VII and i – VI – VII loops: Am – F – C – G; Em – C – D. Add 9ths
  and sus chords for dreamwave.
- **Bass:** a 1/16 or 1/8 arpeggiated bass on the root, octave-jumping (`x x x x` per beat with
  an octave on every second note), from a saw or square analog synth.
- **Melody:** bright saw or square leads with portamento, a saxophone-like lead or vocals;
  melodies are simple and singable.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm or Nota Drum Rack, kit *Linnwood* or *Micron* | straight |
| Gated snare | `nota-reverb` then `nota-shutter` on the snare return | `nota-reverb.Decay` medium, `nota-reverb.Size` large; `nota-shutter.Threshold` set to cut the tail, `nota-shutter.Hold` 150–250 ms, `nota-shutter.Release` short |
| Analog poly pads | Nota Pentad or Nota Volt | saw, slow attack, low-pass 2–5 kHz |
| Bass arp | `nota-arp` in front of Nota Volt | `nota-arp.rate` 1/16, `nota-arp.order` up, `nota-arp.octaves` 2, `nota-arp.gatePercent` 50 |
| Leads | Nota Volt (saw or square, glide) | glide 60–120 ms, vibrato on the mod wheel |
| Lush width | `nota-chorus` on pads and leads | `nota-chorus.mode` Classic, `nota-chorus.mixPercent` 40–50 |
| Tape character | `nota-vintage` on the bus | `nota-vintage.Wow` low, `nota-vintage.Drive` low |
| Echoes | `nota-delay` on a return | 1/8 dotted, `nota-delay.Ping-Pong` on, `nota-delay.Feedback` 40 % |
| Space | `nota-reverb` on a return | large hall, `nota-reverb.Decay` 3–5 s |
| Pump | `nota-compressor` keyed from the kick | on pads, moderate |

## Plug-in alternatives

Nota's built-ins cover the palette. Emulations of 1980s polysynths are popular plug-in
choices. No plug-in skill is required.

## Arrangement

- **Density:** 5–8 elements.
- **Energy curve:** pop-like; the chorus is the peak.
- **Ear candy:** tom fills, reversed cymbals, filter sweeps on the arp.

## Mix and loudness targets

- **Reverb and chorus:** generous; the sound is big and wide.
- **Low end:** the bass arp mono below 120 Hz; kick and bass sidechained.
- **Highs:** bright leads, airy pads; tame 2–4 kHz harshness in saws.
- **Master:** a bus compressor for glue, `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated; true peak ≤ −1 dBTP. Check with `nota-level`.

## Common mistakes

- **Modern sounds:** supersaws and trap hats sound out of era; stay with 80s timbres.
- **Dry snare:** without the gated reverb it loses the period sound.
- **No chorus:** pads and leads sound thin.
- **Too many parts:** the bass arp, a pad and a lead usually carry it.
