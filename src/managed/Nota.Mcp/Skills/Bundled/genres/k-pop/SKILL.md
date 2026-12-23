---
name: k-pop
description: How to write K-pop in Nota with built-in devices - 90-130 BPM genre-switching songs, rap verses, a chant-like hook, a dance break, dense layered production and a loud, bright master.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [k-pop, pop, dance, idol, korean-pop]
targets:
  genre: k-pop
---

# K-Pop

Korean idol pop: highly produced songs for groups, mixing pop, EDM, hip-hop, R&B and more in
one track. Typical features are genre switches between sections, rap verses, a short
chant-like hook, a dance break, and dense, bright production written for choreography.

## Tempo and feel

- **Tempo:** 90–130 BPM; dance tracks 120–130; half-time switches are common.
- **Swing:** depends on the section's genre.
- **Feel:** high-energy, polished, theatrical.

## Form

3–3:30 minutes, with more sections than Western pop.

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | A signature sound, chant or spoken line |
| Verse 1 (vocal) | 8 | |
| Rap verse | 8 | Beat switches to hip-hop |
| Pre-chorus | 8 | A melodic build, often half-time |
| Chorus / hook | 8–16 | The chant-like hook (often in English), the drop |
| Verse 2 / rap / pre / chorus | 24–32 | Variations |
| Bridge | 8 | A ballad-like vocal moment with high notes |
| Dance break | 8 | Instrumental, rhythmic, made for choreography |
| Final chorus | 8–16 | Ad-libs, key lift |

## Drums

```
Kick   x . . . x . . . x . . . x . . .     four-on-the-floor in EDM sections
Kick   x . . . . . . x . . x . . . . .     trap or hip-hop pattern in rap sections
Snare  . . . . x . . . . . . . x . . .     claps and snares stacked
Hat    x x x x x x x x x x x x r r r r     trap rolls in rap sections
```

- Each section can use a different kit; layer kicks for weight.
- In Nota, use **Nota Drum Rack** with the *Neon*, *Hyper* or *Kompakt* kits — one Drum Rack
  per section style.

## Bass and harmony

- **Keys:** minor for "girl crush" and dark concepts, major for bright concepts; key changes
  into the final chorus.
- **Chords:** pop loops plus R&B extensions (7ths, 9ths); dramatic minor progressions.
- **Bass:** a distorted 808 in hip-hop sections, a synth bass in EDM sections.
- **Melody:** each member gets a line; the hook is short, rhythmic and repeated (a chant);
  a high-note climax in the bridge.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kits *Neon*, *Hyper*, *Kompakt* | one rack per section style |
| 808 | `nota-sampler` with an 808, or Nota Volt | `nota-sampler.glideMs` 50, `nota-forge` for grit |
| Synth stabs and leads | Nota Volt or Nota Aurora | bright, unison |
| Brass hits | `nota-sampler` with brass one-shots | short |
| Vocal tuning | `nota-auto-shift` | tight correction, `nota-auto-shift.Speed` fast |
| Vocal chain | `nota-compressor`, `nota-dynamic-eq`, `nota-eq-8` | bright and present |
| Transitions | `nota-beat-repeat`, `nota-auto-filter` | stutters and sweeps between sections |
| Space | `nota-reverb` and `nota-delay` on returns | |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Density:** dense; every section has a signature sound or effect.
- **Energy curve:** sharp contrasts between sections; the dance break is a high-energy peak.
- **Transitions:** risers, stutters, silence, a spoken line — never a plain cut.

## Mix and loudness targets

- **Vocals:** bright and loud; each voice clear.
- **Low end:** punchy and mono below 120 Hz.
- **Master:** bright and loud; `nota-ceiling` at −1 dBTP.
- **Loudness:** −7 to −5 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **One style throughout:** K-pop expects switches between sections.
- **No dance break:** choreography needs an instrumental section.
- **Weak hook:** the chant must be instantly repeatable.
- **Abrupt transitions:** every switch needs a bridge sound.
