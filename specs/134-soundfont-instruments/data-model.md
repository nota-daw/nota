# Data Model: SoundFont Instruments

**Feature**: [spec.md](spec.md) · **Plan**: [plan.md](plan.md) · **Research**: [research.md](research.md)

## Managed (app) entities

### SoundFontFolder

| Field | Type | Notes |
|---|---|---|
| Path | string | Absolute folder path. |
| IsDefault | bool | `<data dir>/SoundFonts`; created on first run; tagged "Default". |
| Readable | bool | Computed at scan time; unreadable folders are listed with a note and skipped (spec edge case). |

Stored as `Settings.SoundFontFolders: List<string>`. **Restore defaults** resets it to the default folder only. Order = display order.

### SoundFontEntry (one browser row per file)

| Field | Type | Notes |
|---|---|---|
| Path | string | Absolute file path. Identity. |
| DisplayName | string | File name without extension ("Rhodes.sf2" → "Rhodes"). |
| Folder | string | The listed folder it was found under (secondary text when names clash). |
| Size, Modified | long, DateTime | Index cache key with Path. |
| BankName | string | `INFO/INAM`, if present (shown in the card header tooltip). |
| Presets | list of SoundFontPresetInfo | Sorted by bank, then program. ≥ 1 for a playable file. |
| Status | Playable · Unsupported (SF3) · Invalid | Only Playable entries become browser rows (FR-004). |

Validation (C# `Sf2Header`): RIFF + `sfbk` magic; chunk sizes within the file; `phdr` size a multiple of 38 and ≥ 2 records (last = "EOP"); `ifil` major 2 (3 → Unsupported). Read cost: `INFO` + seek past `sdta` + `phdr` only.

### SoundFontPresetInfo

| Field | Type | Notes |
|---|---|---|
| Bank | int 0–16383 | `phdr.wBank` (128 = GM percussion by convention). |
| Program | int 0–127 | `phdr.wPreset`. |
| Name | string | `phdr.achPresetName`, trimmed at NUL, Latin-1. |

**First preset** = min (Bank, Program).

### Discovery index (`<data dir>/soundfont-index.json`)

`{ "version": 1, "files": [ { "path", "size", "modified", "status", "bankName", "presets": [ { "bank", "program", "name" } ] } ] }` — rebuilt for a file whenever size or modified time differ; entries for files no longer found are dropped on rescan.

### BrowserItem additions

| Field | Notes |
|---|---|
| `SoundFontPath` (string?) | Set for SoundFont rows; `Kind = BuiltinInstrument`, `BuiltinKind = 21`. |
| `LibraryKey` | `sf:<file name, lower-case>` when `SoundFontPath` is set, else unchanged. |
| `Sub` | "SoundFont", or "SoundFont · <folder name>" when two rows share a name. |
| `DeviceCategory` | "Samplers". |

## Engine (native) entities

### SoundFontBank (shared, immutable after load)

| Part | Notes |
|---|---|
| `path` | Canonical absolute path; key of the process-wide weak cache (FR-013). |
| `samples16` | `std::vector<int16_t>` — the `smpl` chunk. |
| `samples8` | `std::vector<uint8_t>` — the `sm24` low bytes, empty if absent. |
| `presets`, `presetBags`, `presetGens`, `instruments`, `instBags`, `instGens`, `sampleHeaders` | The `pdta` records, validated (research R4). |
| `info` | `ifil` version, `INAM`. |
| `state` | Loading · Ready · Unplayable(reason) — atomic, set by the loader thread. |

Built by a loader thread; read without locks once `Ready`.

### Region (flattened, per chosen preset)

| Field | Type | Source (SF2 generator) |
|---|---|---|
| keyLo, keyHi, velLo, velHi | int | `keyRange`, `velRange` (preset ∩ instrument) |
| sample | index into `sampleHeaders` | `sampleID` |
| start, end, loopStart, loopEnd | frames into `smpl` | `shdr` + address offset gens (+ coarse ×32768) |
| loopMode | 0 none · 1 continuous · 3 until release | `sampleModes` |
| rootKey | int | `overridingRootKey`, else `shdr.originalPitch` |
| tuneCents | float | `coarseTune`×100 + `fineTune` + `shdr.pitchCorrection` |
| scaleTuning | float | cents per key (default 100) |
| attenDb | float | `initialAttenuation` × 0.4 / 10 (research R5) |
| pan | float −1..+1 | `pan` / 500 |
| exclusiveClass | int | `exclusiveClass` (0 = none) |
| env | delay, attack, hold, decay (s), sustain (dB below peak), release (s), keyToHold, keyToDecay | `*VolEnv`, `keynumToVolEnv*` (timecents → seconds) |
| sampleRate | float | `shdr.dwSampleRate` |

Resolution: instrument zone value (else instrument global zone, else SF2 default) **+** preset zone offset (else preset global zone, else 0); ranges intersect. Regions whose ranges do not intersect are dropped.

### RegionTable (published to the audio thread)

| Part | Notes |
|---|---|
| `regions` | `std::vector<Region>` sorted by keyLo. |
| `byKey[128]` | Index ranges into `regions` per key, so note-on scans only candidates. |
| `bank` | `shared_ptr<const SoundFontBank>` keeping samples alive while any table refers to them. |
| `presetFound` | false if the saved bank/program was not in the file (fell back to first). |
| `representativeEnv` | The envelope of the first region covering key 60 at velocity 100 (card's drawn curve). |

Published by atomic raw pointer; retired after two render epochs.

### SoundFontInstrument (kind 21)

| Part | Notes |
|---|---|
| params `pn_[kNumParams]` | `std::atomic<float>`, normalized 0..1 — see [contracts/state-blob.md](contracts/state-blob.md). |
| source | path, bank, program — message-thread only; copied by `clone()`. |
| voices | 64 + fade-out pool, pre-sized at construction. |
| live table | atomic pointer to the current `RegionTable` (null = silent). |
| telemetry | see below. |

### Instrument status (state machine)

```text
            setState(path)                 bank Ready + table published
  Empty ───────────────────▶ Loading ─────────────────────────────────▶ Ready
    ▲                          │  │                                      │
    │ setState(no path)        │  └── file absent ──▶ Missing ◀──────────┤ (setState: new path that is absent)
    └──────────────────────────┤                         │               │
                               └── parse/validate fail ─▶ Unplayable     │
                                                          ▲              │
      Missing / Unplayable ── setState(new path) ──▶ Loading             │
      Ready ── setState(other preset, same path) ──▶ Ready (new table, no reload)
```

Notes are silent in every state except Ready. Params and source are kept in every state, so saving a project with a Missing instrument keeps everything (FR-022).

### Telemetry (`scopeRead`, read by the card at 60 Hz)

| Index | Meaning |
|---|---|
| 0 | status: 0 empty · 1 loading · 2 ready · 3 missing · 4 unplayable |
| 1 | load progress 0..1 (bytes read / file size) |
| 2 | active voices |
| 3 | preset found (1) or fell back (0) |
| 4, 5 | playing bank, program |
| 6 | output peak since last read |
| 7 | unplayable reason code (0 none · 1 not SF2 · 2 truncated · 3 SF3 unsupported · 4 inconsistent records) |
| 8–15 | representative envelope after adjustment: delay, attack, hold, decay, sustain level, release (s/0..1), 2 reserved |
| 16 … | loudest voice's envelope stage and progress (as other built-ins, for the drawn curve's playhead) |
| 18–21 | the file's own representative attack, decay (s), sustain level and release (s), before the card's adjustments |
| 22 | holders of the loaded file's samples (rises with each track using the same file: one copy in memory) |

Indices are APPEND-ONLY; the managed `SoundFontModel` mirrors them.
