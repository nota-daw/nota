# Research: SoundFonts in Nota Mosaic

Decisions behind [plan.md](plan.md). Each one: what was chosen, why, what else was weighed.

## R1 — Where SF2 becomes a Mosaic program: managed import, like SFZ

**Decision**: A managed `Sf2Importer` (next to `SfzImporter` in
`Nota.Application/Instruments/Mosaic/`) reads the file's preset data and writes a
`MosaicProgram`: one Mosaic zone per SF2 zone of the chosen preset, an import report, and
the envelope / filter parameters from the first played zone (`ParamsFrom`, as SFZ does).
The engine never sees "an SF2 preset"; it sees a Mosaic program whose files are samples
inside an `.sf2`.

**Rationale**: Mosaic already takes its program as text built in managed code, saves it
with the project / preset, edits it in the Zones tab, and shows an import report for SFZ.
Doing SF2 the same way gives racks, presets, cloning, undo and MCP for free (FR-009) and
keeps one voice engine (the maintainers' point). The preset-generator rules (preset zone
adds to instrument zone, ranges intersect, global zones) are about 200 lines; they exist
in C++ in `SoundFontRegions.cpp` and move to C# with their tests.

**Alternatives**: (a) The engine parses the SF2 and builds zones itself — rejected: Mosaic's
program would no longer be the saved truth, Zones-tab edits couldn't be kept, and the
report would need a new C ABI. (b) Extract samples to WAV files on import — rejected:
copies hundreds of MB, breaks "referenced, not copied" (FR-002).

## R2 — How a Mosaic file names a sample inside an `.sf2`

**Decision**: The program's `file` record gains an optional key: `file <escaped path>
sf2=<sample index>`. The Mosaic loader, seeing `sf2=`, reads that sample's frames out of the
file (16-bit `smpl`, plus `sm24` when present) instead of decoding an audio file. The
process-wide sample cache is keyed `path#index`, so every Mosaic using the same sample —
on any track, rack chain or pad — holds it once (FR-011).

**Rationale**: Unknown keys are skipped by the parser, so the grammar stays backwards
compatible. The loader already runs on its own worker threads (FR-012); reading a sample
range from a file is the same kind of work as decoding a WAV. Path resolution, missing-file
counting and progress (`diskBytes`) keep working; `diskBytes` becomes the sample's byte
length rather than the file size.

**Alternatives**: A pseudo root (`sf2:3@C:\…`) — rejected: collides with `resolve()`'s
root syntax and with Windows drive letters. A `#3` suffix on the path — rejected: `#` is
legal in file names.

**Reading**: The SF2 chunk walk and `shdr` parsing from PR #1307's `Sf2Reader` move to
`devices/src/instruments/mosaic/Sf2Samples.{h,cpp}`, trimmed to "find sample N's frame range
and read it". A load opens each `.sf2` once and reads all its wanted samples (the loader
groups refs by path); the parsed `shdr` table is not kept after the load.

## R3 — Changing preset without cutting notes

**Decision**: Two Mosaic changes, both on the message thread / audio thread split that
exists today:

1. `live()` keeps returning the last *ready* program while a newer one loads, instead of
   `nullptr`. A preset switch (new files) no longer silences the instrument while loading.
2. Voices whose sample is not in the new program keep sounding to their natural end rather
   than being deactivated. Their zone index is cleared (`zone = -1`, as already done for
   out-of-range zones); everything else a voice plays from is already copied into the voice
   (`buf`, start/end/loop points, gains). The audio thread publishes a count of such
   orphan voices; `reap()` keeps retired programs (and so their buffers) alive while that
   count is non-zero, then drops them two renders later as now.

**Rationale**: FR-005 requires it, and SFZ articulation switching in the same card gets the
same benefit. No allocation or lock is added on the audio thread (the count is one atomic
store per render); freeing stays on the message thread.

**Alternatives**: Accept the cut (Mosaic's current behaviour for any program change) —
rejected by FR-005. Load every preset of a bank up front — rejected: a GM bank's samples
are shared, but holding all presets' zones and switching inside the engine needs a new
program model.

**Risk**: A voice with a very long release (or a held pedal) keeps the old program's
samples in RAM until it ends. Bounded by the voice limit; acceptable.

## R4 — Envelope, filter and what is ignored

**Decision** (from the spec's clarification): one amp envelope per program, taken from the
first played zone (lowest key, highest velocity layer of the preset's first zone order, the
zone SFZ import also picks), converted from timecents / centibels to Mosaic's seconds and
sustain level. `initialFilterFc` of that zone sets the cutoff when below 20 kHz. The report
counts: zones with another envelope, modulators, vibrato / modulation LFOs, the modulation
envelope, `keynumTo*`, chorus / reverb sends, `scaleTuning` other than 100, SF3 samples.

**Mapping** (per zone): key / velocity range (intersection of preset and instrument zone),
`overridingRootKey` or the sample's root, coarse + fine tune + the sample's pitch
correction → cents, `initialAttenuation` (cB / 10 → dB, negated), `pan` (/500 → −1..+1),
start / end / loop offsets (fine + 32768 × coarse) → frames, `sampleModes` 1 → forward
loop, 3 → forward loop (release past the loop is ignored and reported), 0 / 2 → no loop,
`exclusiveClass` → `excl` and `off` both set to the class (SF2 cuts its own class). Linked
stereo samples need no special case: each side is its own SF2 zone with its own pan.

## R5 — The Browser and SoundFont discovery

**Decision**: `SoundFontLibrary` scans the Browser's own sample folders
(`Settings.ResolvedSampleFolders()`); there is no separate `SoundFontFolders` setting or
Preferences page. The Files tree lists every `.sf2` / `.sfz` file as a SoundFont row, the
disk browse list shows them too, and the playable ones stay at the top level of the
instruments list. Any row inserts **Nota Mosaic** with the file imported (SF2 through
`Sf2Importer` first preset, SFZ through `SfzImporter`); dragging from Explorer onto a
Mosaic card or the Arrangement does the same. Selecting a SoundFont row auditions its
first preset in Nota Mosaic (`AuditionSubjectKind.SoundFont`).

**Rationale**: One folder list, the one the user already adds to, and the same
drag/drop gestures the app already teaches for `.sfz` and samples.

## R6 — Relinking a moved `.sf2`

**Decision**: On project / preset load, a Mosaic whose program has `source sf2 <path>`
and whose path doesn't exist is relinked through `SoundFontRelink` (same name, size match
first) against the Browser sample folders; every `file … sf2=` ref with the old path is rewritten
to the new one before the program reaches the engine. Not found: the program loads as is,
counts its samples missing, and the card's existing missing-source banner offers Locate…
(same rewrite with the chosen file).

**Alternatives**: A `soundfonts:` root in `mosaic::resolve` — rejected: there can be many
sample folders, and a root maps one name to one folder.

## R7 — What happens to PR #1307's standalone instrument

**Decision**: Remove kind 21 end to end: the engine instrument (`SoundFontInstrument`,
`Voice`, `Regions`, `Params`, `Bank`), its registration and `DeviceIds` entry, the
`nota_engine_add_soundfont_track` C ABI function, `SoundFontModel`, `SoundFontState`, its
device-page / display / rack-rule / remote entries, the card, and their tests. Keep and
move: `Sf2Reader` (trimmed, R2), `Sf2Header` (preset list for the picker), the folder /
library / relink code, `SoundFontPresetPicker` (re-pointed at Mosaic). The generator-merge
tests move to the C# importer's unit tests; the engine keeps a test for SF2 sample reading.

**Rationale**: The instrument never shipped, so nothing saved needs migrating (spec
Assumptions). Constitution V asks for one logical change; this PR is still "SoundFont
support", now done through Mosaic.
