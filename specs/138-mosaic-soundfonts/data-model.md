# Data Model: SoundFonts in Nota Mosaic

## SoundFont file (`SoundFontEntry`, kept from PR #1307)

| Field | Meaning |
|---|---|
| Path | Absolute path of the `.sf2` or `.sfz` file |
| DisplayName | File name without extension (browser row text) |
| Folder | The Browser sample folder it was found in |
| Size, Modified | For the browser key (`name|size`) and relinking |
| Format | **New**: `Sf2` or `Sfz` |
| Status | `Playable`, `Unsupported` (SF3), `Invalid`, `Missing` — only `Playable` rows are listed |

## Browser sample folders (the only folder list)

`Settings.SampleFolders`, the same list the Files tab adds from its **Add folder…** action and
scans. `SoundFontLibrary.Folders` is that list; there is no `Settings.SoundFontFolders`.

## SF2 preset (`Sf2Preset`, kept)

`Name`, `Bank` (0–128), `Program` (0–127); label `bbb:ppp Name`. Listed by `Sf2Header.Read`.

## SF2 zone (internal to `Sf2Importer`, from the file's preset data)

The merged result of a preset zone over an instrument zone (global zones applied):
key range, velocity range, sample index, root key, coarse / fine tune, attenuation, pan,
start / end / loop offsets, sample mode, exclusive class, volume envelope (delay, attack,
hold, decay, sustain, release), filter cutoff, and flags for ignored generators.

Validation: zones whose sample is missing, zero-length, ROM, or SF3-compressed are
skipped and counted; loop points outside the sample turn the loop off and are counted.

## Mosaic program (`MosaicProgram`, extended)

| Field | Change |
|---|---|
| `SourceKind` | New value `"sf2"` |
| `SourceRef` | The `.sf2` path (absolute, or as stored) |
| `SourcePreset` | **New**: `(Bank, Program)` of the imported preset |
| `Files` | Unchanged list of refs; for SF2 every entry is the `.sf2` path |
| `FileSamples` | **New**: per file, the SF2 sample index, or −1 for an ordinary audio file |
| `Zones`, `Groups` | Unchanged; one group per SF2 instrument, one zone per SF2 zone |

Round trip: text → `MosaicProgram` → text is lossless for the new fields
([contracts/program-text.md](contracts/program-text.md)).

## SF2 import report (`SfzImportReport` reused)

`File`, `Regions` (SF2 zones seen), `Imported`, `Groups`, `Missing`, `Ignored` (family →
zone count: `modulators`, `vibLfo`, `modLfo`, `modEnv`, `keynumTo*`, `effects`,
`scaleTuning`, `otherEnvelope`, `releaseLoop`), `Attack / Decay / Sustain / Release`,
`CutoffHz`. `CcState` / `CcLabels` stay empty for SF2.

## State transitions

- **Browser row → track**: scan lists file → user inserts → importer (background) →
  Mosaic program set → loader reads samples → Ready.
- **Preset change**: picker choice → importer → new program published → old program keeps
  playing until the new one is ready → new notes use the new program; old notes ring out.
- **Load with missing file**: program `source sf2` path missing → relink by name in
  sample folders → refs rewritten → load; not found → program loads with all samples
  missing, banner offers Locate….
