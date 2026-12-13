Each note references an immutable expression containing audible Bend in semitones, LILT vibrato and expression contributions, and one routing descriptor. Retakes subtract the prior contribution before adding its replacement.

Stored dimensions 4–9 are BendRoute, LiltVibrato, LiltExpression (attack),
LiltRelease, LiltDrift and LiltSettings. Pressure and Slide remain independent.
BendRoute stores channel in bits 0–4 (0 selects MPE), semitone range in 5–11
and controller plus one in 12–18 (0 selects pitch wheel).
LiltSettings uses field indices in the beat column. In order the fields are version 5,
four exact 24-bit seeds (vibrato, attack, release, drift), speed, depth, humanization,
asymmetry, onset, fade in, fade out, attack amount, release amount, drift amount,
packed route, bypass flag and optional phase offset in radians (default zero).
Splitting copies metadata to both parts. Manual vibrato uses marker −1 followed by
rate, depth, phase, delay, fade and automatic timing flag. Its contribution uses
the same stored vibrato dimension so edits can preserve hand-drawn offsets.
