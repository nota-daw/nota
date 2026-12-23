---
name: lo-fi-hip-hop
description: How to write lo-fi hip-hop in Nota with built-in devices - 70-90 BPM swung boom bap drums, jazzy 7th and 9th chords on a worn Rhodes, a soft bass, vinyl and tape colour, and a quiet, warm mix.
kind: genre
version: 1.0.0
author: Nota contributors
license: CC-BY-4.0
tags: [hip-hop, lo-fi, chill, beats, jazz]
targets:
  genre: lo-fi-hip-hop
---

# Lo-Fi Hip-Hop

Relaxed instrumental beats for studying and unwinding: lazy, swung drums from the boom bap
tradition, jazz chords played on a worn electric piano or a sampled loop, a soft bass, and a
deliberately imperfect sound — vinyl crackle, tape wobble, muffled highs. Short loop-based
pieces, quiet and warm rather than loud and bright.

## Tempo and feel

- **Tempo:** 70–90 BPM; 80–85 is typical. Meter 4/4 (some tracks feel like half-time at
  140–170).
- **Swing:** heavy, 58–66 % on 1/16 notes — the "drunk" or "lazy" feel. Hats and ghost notes
  drag behind the beat; the snare may sit 10–25 ms late.
- **Humanise:** velocity variation on everything (±10–20), timing variation 5–15 ms on hats
  and percussion. Quantise the kick less than 100 % (60–80 %) for a played feel.
- **Feel:** laid-back and intimate. Nothing hits hard.

## Form

Lo-fi pieces are short and loop-based — 1:30 to 3 minutes — built from a 4- or 8-bar loop
with small variations:

| Section | Bars | What happens |
|---|---|---|
| Intro | 4–8 | Chords alone, often filtered or with only vinyl noise; sometimes a spoken sample |
| Beat | 16 | Drums and bass enter under the chord loop |
| Variation | 8–16 | A melody or counter-line, a drum change, or the chords drop out |
| Beat | 16 | Back to the main loop, maybe with an added layer |
| Outro | 4–8 | Drums drop or the whole loop fades and filters away |

Variation comes from dropping and adding parts, not from new sections. A tape-stop or a
filtered breakdown marks the turn.

## Drums

Grid: one bar of sixteen 1/16 steps, `x` = hit, `g` = ghost note (velocity 30–50), `.` = rest.

```
Kick   x . . . . . . x . . x . . . . .     boom bap kick: on 1, the "and" of 2, and on 3's off-beat
Snare  . . . . x . . . . . . g x . . .     snare or rim on 2 and 4, ghost notes before 4
CH     x . x . x . x x x . x . x . x x     swung 8ths with an extra 1/16, velocities vary 50-95
Perc   . . . . . . . . . . . . . . x .     shaker, tambourine or a vinyl click, sparse
```

- **Kick:** short and soft, low-passed (the click rolled off).
- **Snare:** a dusty snare or a rim layered with a soft clap; muted, with a short room.
- **Hats:** dull and low in the mix; vary velocities so they never sound programmed.
- **Fills:** few; a dropped kick or a single open hat at the end of 4 or 8 bars.
- In Nota, use **Nota Rhythm** or a **Nota Drum Rack** with the *Cellar* (dusty vinyl break)
  or *Crate* (90s boom bap) kit; *Velvet* (jazz brushes) suits jazzier tracks. Set Swing to
  58–64 % and Humanize medium. Put `nota-velocity` in front of a Drum Rack to compress the
  dynamics (`nota-velocity.mode` compand, `nota-velocity.drive` 0.7) and `nota-random` for
  timing drift (`nota-random.timingMaxMs` 8–12, `nota-random.velocityRange` 10).

## Bass and harmony

- **Keys:** anything, but Eb, Ab, Db, F minor and the related majors are common (jazz keys).
- **Chords:** extended jazz chords — major 7, minor 7, minor 9, dominant 9 and 13, half-
  diminished. ii–V–I movements and chromatic slides. Example 4-bar loops:
  - Dm9 – G13 – Cmaj9 – A7♭9 (ii – V – I – VI);
  - Fmaj7 – Em7 – Dm7 – Cmaj7 (a descending line);
  - E♭maj7 – D7♯9 – Gm9 – Gm9 (a "neo-soul" turn).
- **Voicing:** rootless or spread voicings in the middle register, 4–5 notes, with the 9th
  and 13th on top. Chords may be played slightly arpeggiated or strummed (10–30 ms).
- **Bass:** a soft, round bass — an upright-like pluck or a sine-ish electric bass —
  following the chord roots with simple rhythms, often anticipating the next chord by a 1/8.
  Little or no glide. Low in the mix and sometimes absent in intros.
- **Melody:** sparse — a short Rhodes or guitar motif, a muted trumpet or flute sample, a
  vocal chop. Pentatonic and blues notes over the chords; leave long gaps.

## Palette (built-in)

| Role | Device | Settings |
|---|---|---|
| Drums | Nota Rhythm or Nota Drum Rack, kit *Cellar*, *Crate* or *Velvet* | Swing 58–64 %, Humanize medium |
| Rhodes chords | `nota-keys` | `nota-keys.model` Tine or Suitcase, `nota-keys.hardnessPercent` 25–35, `nota-keys.agePercent` 50–70, `nota-keys.brightPercent` 30–40, `nota-keys.tremolo` off or slow |
| Chord voicings | `nota-chord` | `nota-chord.shifts` for 7th and 9th shapes, `nota-chord.strumMs` 15–30 |
| Worn tape and vinyl | `nota-vintage` on the chords and on the bus | `nota-vintage.Wow` and `nota-vintage.Flutter` low to medium, `nota-vintage.Crackle` and `nota-vintage.Noise` low, `nota-vintage.Tone` darker |
| Lo-fi grit | `nota-crush` on drums or chords, blended | `nota-crush.Bits` 10–12, `nota-crush.Rate` reduced slightly, `nota-crush.Dry/Wet` 20–40 % |
| Muffled highs | `nota-auto-filter` or `nota-eq-8` | low-pass around 6–9 kHz (`nota-auto-filter.Freq`, or a low-pass on `nota-eq-8.band[8].type`) |
| Bass | `nota-sampler` with a bass one-shot, or Nota Volt with a soft sine/triangle | `nota-sampler.releaseMs` short, `nota-sampler.filter` LP with `nota-sampler.cutoffHz` 800–1500 |
| Melody | `nota-sampler` (a chopped phrase) or `nota-keys` | `nota-sampler.detectRoot` or `nota-sampler.root` to tune the sample |
| Ambience | `nota-reverb` on a return | `nota-reverb.Wet Only` on, a room or plate, `nota-reverb.Decay` short to medium, `nota-reverb.High Cut` low |
| Wobble | `nota-chorus` on the Rhodes | `nota-chorus.warmthPercent` 40–60, `nota-chorus.mixPercent` 20–30 |
| Sidechain sway | `nota-compressor` on chords, keyed from the kick | `nota-compressor.External Key` on, gentle `nota-compressor.Ratio` (2–3:1), slow release |

Pass generated notes through `nota-scale` (`nota-scale.scale` major or dorian) and humanise
them with `nota-random` (`nota-random.timingMaxMs`, `nota-random.velocityRange`) so they do not
sound quantised.

## Plug-in alternatives

Nota's built-ins cover the whole palette. If a hosted plug-in is installed and has a skill in
this registry, it can replace a part: a tape or vinyl emulation on the bus, or a sampled piano
or Rhodes. No plug-in skill is required by this genre skill.

## Arrangement

- **Density:** 3–5 elements. Intro: 1–2 (chords, noise). Main loop: 4–5 (drums, bass,
  chords, a melody, texture).
- **Energy curve:** flat and steady. The music should support focus, not demand attention.
  Changes are subtle: a layer in or out every 8 bars, a filter opening, a melody that comes
  and goes.
- **Texture:** a constant bed of vinyl crackle or room tone ties the parts together; it can
  stay on through the intro and outro.
- **Transitions:** a tape stop, a filter sweep, a reverse cymbal, or dropping the drums for a
  bar.

## Mix and loudness targets

- **Tone:** warm and dark. Roll off above 10–12 kHz on the bus; nothing should sound bright.
- **Low end:** a soft kick and bass, not booming; both mono below 120 Hz (`nota-utility` with
  `nota-utility.Mono Below`). Avoid a big sub.
- **Drums:** sit slightly behind the chords; the snare is not the loudest element.
- **Saturation:** a little everywhere (tape, gentle drive) instead of a lot in one place.
- **Master:** light bus compression (`nota-compressor.Ratio` 2:1, 1–2 dB of reduction) and a
  gentle limiter (`nota-ceiling.Ceiling` −1 dBTP).
- **Loudness:** quieter than most genres: −14 to −11 LUFS integrated, true peak ≤ −1 dBTP.
  Check with `nota-level` on the master (`nota-level.outputLufs`, `nota-level.truePeakDbtp`) or
  `nota-lens`.

## Common mistakes

- **Quantised drums:** a rigid grid kills the lazy feel; swing and humanise everything.
- **Too clean:** pristine highs and no noise sound like a demo, not lo-fi.
- **Too much degradation:** heavy crushing and loud crackle wear the listener out; blend it.
- **Simple triads:** the jazz colour comes from 7ths, 9ths and 13ths.
- **Hard-hitting drums:** loud, bright, punchy drums belong to trap or modern boom bap.
- **Too loud a master:** squashing to −8 LUFS removes the softness the genre relies on.
- **Too busy:** a lead playing all the time leaves no space; lo-fi melodies are sparse.
