# Seeded MIDI variation (#613, #614)
## User scenarios and acceptance
1. P1. A performer sees a labelled preview before input, then the current or last played
   bar including dropped notes. At zero amounts the display follows the player's pitches.
   At 100% every note rolls, and a visible count reports actual changes even when all round to zero.
2. P1. An editor previews eight notes with Note ±3 and probability 100%, applies, edits
   ordinary notes and undoes in one step. A selection limits input. Add retains originals.
3. P2. Find Randomize through Tools and the command palette, choose a scale, reroll and
   reproduce a pattern using the displayed seed.
## Requirements and success criteria
- Drop 0% keeps all and 100% removes all. At 50% roughly half disappear even at zero Chance.
- Explain controls and show ranges in semitones, velocity steps, milliseconds, octaves
  and percent. Dice shows the pitch range. Bound the visible history for dense bars.
- Matching locked seed, bar key, onset, pitch, order and settings produce matching draws
  for Gauss, Even and Walk at either rate. Live timing delays only. Offline timing can
  advance or delay, stays inside the clip and respects the current scale when requested.
## Assumptions
Preserve saved parameter positions. Use locked bar zero by default. Optional device Bake
and editable distributions are out of scope. Randomize operates on existing notes.
