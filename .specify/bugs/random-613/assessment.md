# #613 — misleading Random feedback
Confirmed by inspection on 04980ec35. Medium severity. Set every amount to zero and restart.
RandomModel.Input still supplies eight pitches. MidiRandom gates Skip on hit, so Chance zero
prevents any drops. The device counts notes cumulatively and exposes only the last pitch.
Keep saved indices, decouple Drop and publish bounded actual results. Explain rounded draws
and show changed and dropped counts. Exercise a real clip, stop, and inspect the last bar.
