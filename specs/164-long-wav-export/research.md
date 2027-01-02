# Design decisions

[EBU Tech 3306](https://tech.ebu.ch/docs/tech/tech3306v1_1.pdf) puts ds64 first
after WAVE. Its three 64-bit counts cover file bytes minus eight, audio bytes
and frames per channel. The chunk table is empty. The RIFF and data fields use
the 32-bit sentinel.

Reserving JUNK for every output would shift small files away from byte 44.
The existing normalization pass and tests rely on that offset. Export knows
its range before writing, so selecting the layout up front also avoids moving
gigabytes of audio at close. Other callers that lack an estimate must get an
error instead of a wrapped header if they exceed the RIFF limit.

A 95-minute stereo float file at 96 kHz on develop contained 4,377,600,000
audio bytes. libsndfile read only 10,329,088 frames, or 107.595 seconds.
