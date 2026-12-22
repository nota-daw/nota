---
name: boom-bap
description: How to make boom bap beats in Nota with built-in devices - 84-96 BPM swung MPC-style drums, a hard kick and cracking snare, chopped soul and jazz samples, filtered basslines and dusty texture.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [boom-bap, hip-hop, rap, sampling, 90s]
targets:
  genre: boom-bap
---

# Boom Bap

The sound of 1990s East Coast hip-hop: a booming kick and a cracking snare ("boom" and
"bap"), swung drums from a sampler, chopped soul, jazz and funk samples, a filtered bass that
follows the kick, and a dusty, vinyl texture. The `hip-hop` skill covers rap beats in general;
this one goes deeper into the sample-based craft.

## Tempo and feel

- **Tempo:** 84–96 BPM; 88–92 classic.
- **Swing:** 56–62 % on 1/16 notes, the sampler swing that makes hats and ghost kicks lag.
- **Humanise:** kicks played in by hand, quantised 70–85 %; hats with wide velocity.
- **Feel:** head-nodding, gritty, confident.

## Form

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | The sample alone, filtered, or a vocal snippet |
| Verse | 16 | Drums, bass, sample loop |
| Hook | 8 | Scratched vocal samples (a cut-up hook) or a sung chorus |
| Verse / hook | 24 | A variation: a different chop, the bass dropped for 2 bars |
| Outro | 4–8 | Loop and fade, or a scratch solo |

## Drums

```
Kick   x . . . . . . x . . x . . . . .     the classic: 1, the "a" of 2, the "and" of 3
Snare  . . . . x . . . . . . . x . . .
Hat    x . x . x . x x x . x . x . x x     swung, with skips
Ghost  . . . . . . . . . . . . . . . g     a ghost kick or snare to lead into the next bar
Var    x . . x . . . . x . x . . . . .     alternative kick pattern for the second bar
```

- **Kick:** layered — a punchy kick under a sampled break kick; short, low-passed click.
- **Snare:** a crack with room, often layered with a clap.
- **Drum source:** chopped breaks re-sequenced, or one-shots.
- In Nota, use **Nota Drum Rack** with the *Crate* (90s boom bap) or *Cellar* kit, Swing 58 %.

## Bass and harmony

- **Keys:** set by the sample; minor jazz and soul keys (E♭, A♭, F, C minor).
- **Harmony:** a 1–2 bar chopped loop: a jazz piano phrase, a horn stab, strings, a soul vocal.
  Rearrange chops so the loop is new, not just the original phrase.
- **Bass:** an upright or electric bass sample, or a filtered sine, following the kick; often
  the sample's own bass low-passed and re-pitched.
- **Hooks:** scratched vocal phrases from other records, or a chanted chorus.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Drum Rack, kit *Crate* or *Cellar* | Swing 58 %, per-pad decay short |
| Sample chops | `nota-sampler` in Slice mode | `nota-sampler.voices` 1 for one-chop-at-a-time; `nota-sampler.transposeSt` to fit the key |
| Sampler grit | `nota-crush` on the loop and drums | `nota-crush.Bits` 12, `nota-crush.Rate` reduced, `nota-crush.Dry/Wet` 40 % |
| Filtered bass | `nota-auto-filter` on a copy of the loop | low-pass at 150–250 Hz to pull the bass out of the sample |
| Vinyl | `nota-vintage` | `nota-vintage.Crackle` low, `nota-vintage.Tone` darker |
| Drum bus | `nota-compressor` | `nota-compressor.Ratio` 4:1, 4–6 dB, slow attack for punch |
| Scratch effects | `nota-sampler` | pitch automation on a vocal chop |
| Space | `nota-reverb` | short room on the snare |

## Plug-in alternatives

Nota's built-ins cover the palette. No plug-in skill is required.

## Arrangement

- **Density:** drums, bass, one loop, maybe a second sample in the hook.
- **Variation:** drop the drums or the bass for a bar; switch the chop in the hook.

## Mix and loudness targets

- **Drums loud** and punchy; the loop sits behind, darker.
- **Vocal space:** cut 1–4 kHz in the loop.
- **Low end:** mono below 120 Hz.
- **Master:** `nota-ceiling` at −1 dBTP.
- **Loudness:** −10 to −8 LUFS integrated. Check with `nota-level`.

## Common mistakes

- **Unswung drums:** the swing is the genre.
- **Looping a sample untouched:** chop and rearrange it.
- **Too clean:** boom bap needs some grit.
- **Uncleared samples:** sample what you have rights to, or replay the phrase.
