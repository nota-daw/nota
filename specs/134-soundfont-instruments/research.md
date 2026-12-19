# Research: SoundFont Instruments

**Feature**: [spec.md](spec.md) · **Plan**: [plan.md](plan.md) · **Date**: 2026-12-16

Each entry: Decision · Rationale · Alternatives considered. Paths are repository-relative.

## R1. One engine instrument kind, many browser entries

- **Decision**: Add **one** built-in instrument kind, `SoundFont = 21` (slug `soundfont`), whose state names the file to play. The browser lists one row per discovered `.sf2` file; inserting a row creates kind 21 and hands it that file.
- **Rationale**: This is how plug-ins already work: one host, one row per scanned plug-in (`BrowserViewModel.RebuildPluginRows`). The user sees each SoundFont as its own instrument (FR-005), while the engine has a single, testable playback path. The next free instrument kind is 21 (`modules/devices/include/nota/devices/DeviceIds.h`: `ExternalMidi = 19`, `Custom = 20`).
- **Alternatives**: A kind per file (impossible — kinds are compile-time); converting SoundFonts into Nota Mosaic programs (rejected by the user: this feature is not built on Mosaic).

## R2. Where the file reference lives: the instrument's state blob

- **Decision**: The instrument's `getState`/`setState` blob carries the params **and** the source (absolute file path, bank, program). No SoundFont-specific C ABI for loading, preset switching or saving.
- **Rationale**: Project save already persists every built-in instrument without special code through `devices.GetPluginState(-1)` / `SetPluginState(-1, blob)` (`Nota.Infrastructure/Persistence/ProjectService.cs`, the generic "every other built-in instrument" branch). Undoable edits already go through `nota_track_instrument_set_state_undoable`, which calls `setState` **in place** on the live instrument and records undo (`engine/src/devices/EngineDevices.cpp: DeviceOps::instrumentSetStateUndoable`). Duplicating a track clones the instrument (`clone()`), which copies the source. Choosing a preset or locating a missing file are therefore just state edits, with undo for free.
- **Alternatives**: Mosaic-style dedicated calls (`nota_track_mosaic_set_program` / `_status`) — more ABI surface and per-kind managed persistence code for no gain.

## R3. The only new C ABI call: adding a SoundFont track

- **Decision**: Add `nota_engine_add_soundfont_track(NotaEngine*)`, mirroring `nota_engine_add_twin_track` / `nota_engine_add_mosaic_track`, plus the managed `InstrumentKind.SoundFont` and its `TrackCollection.Editing` mapping.
- **Rationale**: Each built-in instrument has its own add-track call (`nota_engine.h` around line 954–1020); there is no generic add-by-kind for instrument tracks. Status (loading / ready / missing / unplayable) is read through the existing generic `nota_track_instrument_scope` telemetry (`scopeRead`), as every built-in card already does for its live displays.
- **Alternatives**: A new status struct call like `nota_track_mosaic_status` — unnecessary; a few telemetry floats suffice.

## R4. SF2 parsing: in-tree, twice (headers in C#, full in C++)

- **Decision**: A C++ reader (`modules/devices/src/instruments/soundfont/Sf2Reader.*`) parses the whole RIFF `sfbk` file for playback: `LIST INFO` (`ifil`, `INAM`), `LIST sdta` (`smpl`, optional `sm24`), `LIST pdta` (`phdr`, `pbag`, `pmod`, `pgen`, `inst`, `ibag`, `imod`, `igen`, `shdr`). A small C# reader (`Nota.Application/Instruments/SoundFont/Sf2Header.cs`) reads only `INFO` and `pdta/phdr` (skipping `sdta` by chunk size) to list a file's presets for the browser and the picker.
- **Rationale**: FR-023 forbids a new dependency. Listing presets needs only the `phdr` chunk (38 bytes per preset), which sits after the sample data but is reached by seeking past `sdta` — a few KB read per file, so a folder of large files scans fast (FR-003, SC-002) and the picker needs no native round trip. Playback parsing must be native because the engine owns the samples.
- **Validation** (both readers): RIFF/`sfbk` magic, chunk sizes within the file, record counts consistent (terminal "EOP"/"EOI"/"EOS" records), bag/gen indices monotonic and in range, sample start/end/loop within `smpl`. Any failure → unplayable (FR-004). SF3 is detected (`ifil` major 3, or `shdr` sample type with the compressed bit 0x10) and reported as unsupported.
- **Alternatives**: TinySoundFont (MIT) — allocates during rendering and its threading model does not meet AR-6; FluidSynth (LGPL) — a copyleft dependency not already accounted for, rejected by CONTRIBUTING.md § Adding a dependency.

## R5. Generator semantics (what the instrument honours)

- **Decision**: Flatten the chosen preset into a region table on the message thread: for every preset zone × instrument zone whose key and velocity ranges intersect, resolve generators as *instrument-level value (or instrument global zone, or default)* **plus** *preset-level offset (or preset global zone)*, ranges intersected, per the SF2 2.04 rules. Honour: `keyRange`, `velRange`, `overridingRootKey`, `sampleID`, `coarseTune`, `fineTune`, `scaleTuning`, `initialAttenuation`, `pan`, `startAddrsOffset`/`endAddrsOffset`/`startloopAddrsOffset`/`endloopAddrsOffset` (+ coarse variants), `sampleModes` (0 none, 1 continuous loop, 3 loop until release), `exclusiveClass`, the volume envelope `delayVolEnv`, `attackVolEnv`, `holdVolEnv`, `decayVolEnv`, `sustainVolEnv`, `releaseVolEnv`, and `keynumToVolEnvHold`/`keynumToVolEnvDecay`. Sample root key and correction come from `shdr.originalPitch` / `pitchCorrection` unless overridden.
- **Attenuation scaling**: apply `initialAttenuation` with the 0.4 factor most players use (EMU hardware convention) so files authored on that hardware sound at their intended balance; document it in the code header.
- **Ignored (out of scope, FR / spec Assumptions)**: modulators (`pmod`/`imod`, including the SF2 default modulators except velocity→attenuation, which is applied as a fixed curve so velocity works), LFOs, the modulation envelope, the initial filter, chorus/reverb sends. Ignored generators are counted per file for a debug log line, not shown to users.
- **Stereo**: SF2 stereo pairs are two zones (left and right samples, usually panned hard). Playing every matching zone with its pan produces stereo naturally (FR-010); no special linking needed beyond starting both voices together.

## R6. Sample memory and sharing

- **Decision**: Keep sample data as **16-bit integers** (plus the optional 8-bit `sm24` low byte when present) in a process-wide, read-only `SoundFontBank` shared by path through a weak cache; convert to float in the voice's read head.
- **Rationale**: A 500 MB `smpl` chunk would double to 1 GB as float. Sharing by canonical path means ten tracks of one file hold it once (FR-013, SC-004). The bank is immutable after loading, so the audio thread reads it without locks.
- **Alternatives**: `nota::media::SampleBuffer` (float, one buffer per file) — too much memory for large banks and not designed for one file holding thousands of samples.

## R7. Background loading and publication (AR-4/AR-5/AR-6)

- **Decision**: `setState` (message thread) records the source and, if the bank is not cached, starts a loader thread that reads and validates the file and builds the `SoundFontBank`. When it is ready, the message thread (on the next `setState`, status poll or `wake`) builds the region table for the chosen preset and **publishes** it through an atomic raw pointer; the previous table is retired and freed only after two render epochs have passed, the pattern the engine already uses for preview buffers. The audio thread only loads the atomic pointer; it never allocates, locks or touches files. Notes before the table is published are silent (FR-012).
- **Preset switching** publishes a new region table on the same instrument, so voices already sounding keep reading the old table (kept alive until retired) and finish without a click (User Story 3, scenario 3).
- **Alternatives**: Loading inside `setState` synchronously — would block the UI for large files; publishing by swapping the whole instrument — cuts sounding notes.

## R8. Voice engine

- **Decision**: 64 voices (plus a fade-out pool for stolen voices), per-voice: 4-point Hermite read head with pitch ratio `2^((key − root + tune)/12) × sampleRate/projectRate`, loop handling per `sampleModes`, a DAHDSR volume envelope in SF2 units, pan with an equal-power law, sustain pedal (CC64) holding released keys, pitch bend ±2 semitones, exclusive classes cutting earlier voices in the same class with a short fade. Steal the quietest released voice, then the quietest, then the oldest, with a ~5 ms fade. Auto-sleep through `isIdle()` after a silent hangover; `wake()` on note, param or state change (FR-016).
- **Rationale**: Matches the conventions in the `nota-instrument` skill (16+ voices, steal the quietest, sleep only when fully decayed) and the Sampler's existing read-head quality.
- **Control rate**: envelope stage math per sample is cheap (multiply/add); pitch recomputed when bend or tune changes, not per sample.

## R9. The card's envelope adjusts the file's envelopes (FR-018)

- **Decision**: Four normalized params, neutral at 0.5: **Attack**, **Decay**, **Release** multiply each zone's time by `2^((v − 0.5) × 2 × log2(16))` → ×1/16 … ×16, neutral ×1; **Sustain** moves each zone's sustain level toward silence below 0.5 and toward full level above 0.5, neutral = the file's level. The envelope panel draws a representative curve (the first region at middle C of the chosen preset) with the adjustment applied, so the drawn shape matches what plays.
- **Rationale**: The user chose "adjust" so pianos and drum kits keep their designed decays at the default setting. Exponential time scaling gives fine control near neutral and a wide range.
- **Shared panel**: reuse `Nota.App/DeviceCards/EnvPanel.cs` (Volt and the other built-ins). Its `Spec` names A/D/S/R param ids and time ranges; the card passes the scaled representative times. Curve-shape params (decay/release curve, Exp) are not added: SF2 envelopes have a defined shape (linear attack, dB-linear decay/release).

## R10. Browser rows reuse the built-in instrument row kind

- **Decision**: SoundFont rows are `BrowserItemKind.BuiltinInstrument` items with `BuiltinKind = 21` and a new `SoundFontPath` property; `LibraryKey` becomes `sf:<file name, lower-case>` when `SoundFontPath` is set (favorites and tags survive the folder moving). There is **no** catalog row for kind 21 itself, so no empty "SoundFont" instrument appears.
- **Rationale**: About 29 call sites switch on `BrowserItemKind.PluginInstrument`/`BuiltinInstrument` (drag and drop, recent items, session view, palette, insertion). Reusing the built-in row kind keeps every one of them working; only insertion needs to pass the file on (`DeviceInsertService`: widen the `BuiltinKind is >= 0 and <= 20` guard to 21 and apply the source after `AddInstrument`). The palette reads `BrowserViewModel.InstrumentTree`, so rows appear there with no extra code (`Nota.Presentation/PaletteProviders.cs`).
- **Descriptor**: each row carries a semantic descriptor built from the file (role `sampler`, aliases `soundfont sf2` + the file and preset name tokens) so palette search finds it.
- **Category chip**: `Samplers` (the instrument category the existing sampler-style built-ins use in `Nota.Application/Palette/DeviceCategories.cs`).
- **Racks**: the Instrument Rack "add chain" and Drum Rack "add pad" menus (`Nota.App/DeviceCards/Rack/RackCard.Chains.cs`, `RackCardView.Drum.cs`) skip rows with `SoundFontPath` (FR-008).
- **Alternatives**: A new `BrowserItemKind.SoundFont` — cleaner type but every one of the ~29 sites would need a new case.

## R11. Folders, discovery and the library cache

- **Decision**: `Settings.SoundFontFolders` (list of paths) with a default `<data dir>/SoundFonts` folder created on first run. `Nota.Infrastructure/SoundFonts/SoundFontLibrary.cs` scans the folders recursively on a background task at start-up and on Rescan, reads headers with `Sf2Header`, and caches results in `<data dir>/soundfont-index.json` keyed by path + size + modified time so unchanged files are not re-read. Preferences → Plug-ins gains a **SoundFont folders** block with the same list, Default tag, Add folder / Remove / Restore defaults / Rescan as the plug-in scan folders (`Nota.App/PreferencesWindow.Plugins.cs`).
- **Rationale**: The plug-in folder list is stored by the native plug-in host; SoundFont folders are purely an app concern, so a managed setting is simpler and keeps the engine out of it. The user asked for the same management workflow as VST folders, so the block lives on the same page with the same layout.
- **Alternatives**: Folder watching (deferred: spec Assumptions say Rescan only); a separate Preferences page (rejected: the user asked for the VST-folder workflow).

## R12. Missing files and portability

- **Decision**: The project stores the absolute path. On project load, if the path does not exist, the managed side asks `SoundFontLibrary` for a file with the same name (and, if several, the same size) in the current SoundFont folders and substitutes it silently, recording a warning in the load report. Otherwise the instrument reports *missing* (telemetry), keeps its params and preset choice, and the card shows **Locate…**; picking a file sends a new state with the new path through the undoable state call (FR-022).
- **Rationale**: Covers the common "same library, different drive or computer" case without dialogs, and keeps the explicit locate flow for the rest.

## R13. Preset choice and fallback

- **Decision**: A new instrument starts on the lowest bank, then lowest program. If a saved bank/program no longer exists in the file, the instrument plays the first preset and sets a "fell back" telemetry flag; the card shows "Saved preset not found — playing <name>".

## R14. Controller pages, automation, remote

- **Decision**: Automation needs nothing new: built-in instruments (kind ≥ 0) list their plugin params directly via `BuildBuiltinInstrumentAutoMenu`. Controller pages: add `soundfont` to `Nota.Application/Controllers/DevicePageCatalog.cs` and a `builtin:inst:soundfont` entry to `DevicePages.json` (page 1: Attack, Decay, Sustain, Release, Volume, Pan, Transpose, Fine) — the smoke test `--controllers` fails for a kind without pages. The phone remote name map (`Nota.Remote/RemoteParams.cs`) gets `21 => "SoundFont"`.

## R15. Testing approach

- **Decision**: No binary fixtures in the repo. Both test suites **generate** small valid SF2 files in code (a writer producing `INFO`/`sdta`/`pdta` with a sine-cycle sample, one or several presets, loops, two velocity layers, a stereo pair, an exclusive class) plus deliberately broken variants (truncated, bad counts, SF3 flag, wrong magic).
  - Native catch2 test: reader validation and generator resolution against the generated files.
  - Smoke test (`tests/Nota.SmokeTest/SoundFontTests.cs`): load, wait for ready, play notes and check pitch/level, change preset, automate Volume, save/reload, duplicate, missing-file and locate, the broken-file set (SC-007), and the controller pages check.
  - Unit tests (`tests/Nota.UnitTests`): `Sf2Header` and the library index.
- **Risk to check during implementation**: the smoke test's "every built-in device auditions its default sound" and render-speed checks iterate built-in kinds; kind 21 with no file is silent. Either feed it a generated file in that check or exclude kind 21 with a reason, following how the check already declines the Instrument Rack ("the Instrument Rack declines with a reason").
