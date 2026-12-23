# State

Kind 30, slug shifter. Ordered normalized slots in ShifterParams.h are the
project and automation contract. Separate slots retain semitone and Hz values
and independent sync divisions. Clamp to [0,1] and restore defaults on nonfinite
writes. Copy parameter values and source track ID on clone. Rebuild volatile
audio history at sample-rate setup. Select the newest note, falling back to
another held key or neutral tuning after release. A disconnection clears bend.
