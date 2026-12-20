# Feature Specification: SoundFonts in Nota Mosaic

**Feature Branch**: `134-soundfont-instruments`

**Created**: 2026-12-17

**Status**: Draft

**Issue**: [#1076 SoundFont Support](https://github.com/nota-daw/nota/issues/1076) ·
follows the maintainer review of [PR #1307](https://github.com/nota-daw/nota/pull/1307)

**Input**: User description: "Move SoundFont (SF2) support into Nota Mosaic, issue #1076 (follow-up to PR #1307 maintainer feedback). Instead of a separate built-in SoundFont instrument, Nota Mosaic (the built-in multisampler that already imports SFZ) gains SF2 import and playback. Every soundfont (SFZ and SF2) found in the configured SoundFont folders appears in an easy-to-reach place in the instrument browser, as its own entry named after the file; inserting one creates a Nota Mosaic instance with that soundfont loaded. SoundFont folders stay configurable in Preferences like the plug-in scan folders. Files with several presets let the user pick the preset in Mosaic. The work reuses Mosaic's voice/sampler infrastructure, ecosystem (racks, presets, browser) and controls rather than duplicating them; the separate SoundFont instrument from PR #1307 is removed or folded in. The SF2 reader stays in-tree with no new dependency, loads in the background, and renders allocation-free. Out of scope: SF3 (compressed samples), SF2 modulators and LFOs."

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [x] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

The main area is the managed app: an SF2 import path into Nota Mosaic next to the
existing SFZ import, the SoundFont folder scan feeding the browser, and Mosaic's card
gaining a preset choice for multi-preset files. The engine side is Mosaic playing
samples that live inside an `.sf2` file, and removing the separate SoundFont instrument
that PR #1307 added.

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md). Prior spec this replaces:
[`134-soundfont-instruments`](../134-soundfont-instruments/spec.md).

## Clarifications

### Session 2026-12-19

- Q: Why is there a separate SoundFont folders preference? → A: There isn't; that was extra
  configuration and an extra discovery step. SoundFont files are discovered from the
  Browser's own sample folders (the ones the Files tab already adds and scans), so a
  `.sf2` / `.sfz` in a folder the user added to the Browser just appears there.
- Q: How does a SoundFont reach a track? → A: Any of these: drag its row in the Browser's
  Files tab to a new track, double-click a top-level instrument row, drag a `.sf2` from
  File Explorer onto a Nota Mosaic card, or drop a `.sf2` from Explorer on the Arrangement.
  All of them create/load Nota Mosaic with that file.
- Q: How are SF2 presets whose layers have different envelopes imported, given Mosaic has
  one amp envelope per program? → A: One envelope for the whole preset, taken from the
  first played zone (as SFZ import does); the import report notes the dropped envelopes.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Play an SF2 file in Nota Mosaic (Priority: P1)

A musician has a General MIDI piano `.sf2` in a folder they added to the Browser. They
find it in the Browser's Files tab (and at the top of the instruments list), drag it onto
a new track, and a Nota Mosaic opens with the file's first preset mapped into zones. They
play the keyboard and hear the piano across its full range and velocity layers, and they
can shape it with Mosaic's usual controls (amp envelope, filter, voices, velocity curve).

**Why this priority**: Playing an SF2 file at all is the feature; everything else builds
on it. It also proves the maintainers' direction: one sampler, not two.

**Independent Test**: Put one single-preset `.sf2` in a Browser sample folder, drag its
Files-tab row to a new track, play notes across the keyboard and velocity range; the track
plays the file's samples at the right pitches and layers in a Nota Mosaic device.

**Acceptance Scenarios**:

1. **Given** a playable `.sf2` in a Browser sample folder, **When** the user drags its
   Files-tab row to a new track, **Then** the track gets a Nota Mosaic device named after
   the file and loaded with the file's first preset.
1b. **Given** a `.sf2` file in File Explorer, **When** the user drops it on a Nota Mosaic
   card, **Then** that Mosaic loads the file's first preset (same as dropping an `.sfz`).
2. **Given** that track, **When** the user plays a note, **Then** the zone covering that key
   and velocity sounds at the pitch, tuning, loop and level the file defines for it.
3. **Given** the file is still loading, **When** the user plays, **Then** notes are silent
   (as for any Mosaic program loading in the background) and the app stays responsive.
4. **Given** the user changes Mosaic's amp envelope, filter or voice settings, **When** they
   play, **Then** the SF2 program responds like any other Mosaic program.
5. **Given** the file uses features Mosaic can't reproduce (modulators, LFOs, the
   modulation envelope), **When** it is imported, **Then** an import report names what was
   ignored, the same way SFZ import reports it.

---

### User Story 2 - SoundFonts listed in the Browser (Priority: P1)

The user adds the folder where they keep soundfonts to the Browser, the same way they add
any sample folder. Every `.sf2` and `.sfz` file in those folders appears in the Browser's
Files tree, named after the file, next to the samples; the playable ones also appear at
the top of the instruments list. Dragging a Files-tab row to a new track creates a Nota
Mosaic with that soundfont loaded.

**Why this priority**: This is the usability point of the original request and the
compromise the reviewers backed: soundfonts easy to reach, opened in Mosaic, with no
separate folder configuration.

**Independent Test**: Add a folder with two `.sf2` and one `.sfz` file to the Browser,
open the Files tab, and check that all three appear as SoundFont rows; drag one to a new
track and it opens in Mosaic.

**Acceptance Scenarios**:

1. **Given** a Browser sample folder with `.sf2` and `.sfz` files, **When** the file tree
   is built, **Then** each file appears in the Files tab as its own row named after the
   file, and each playable one is also at the top level of the instruments list next to
   the built-in instruments.
2. **Given** the user adds or removes a folder in the Browser, **When** the list updates,
   **Then** the SoundFont rows match the files in the current sample folders; there is no
   separate SoundFont folder preference to configure.
3. **Given** a SoundFont row, **When** the user inserts it, **Then** it opens in Mosaic
   with that file loaded, with its import report.
4. **Given** a file that can't be read (damaged, SF3, empty), **When** the scan runs,
   **Then** the top-level entry is left out or marked unusable and the scan carries on;
   its Files-tab row still opens Mosaic's error status if dragged.
5. **Given** a `.sf2` dragged from the Files tab to the Arrangement, or from File Explorer
   onto the Arrangement or a Mosaic card, **When** it is dropped, **Then** a Nota Mosaic
   with the file loaded is created or updated.
6. **Given** a SoundFont row selected in the browser, **When** the preview player auditions
   it, **Then** it renders the file's first preset in Nota Mosaic, not the factory felt piano,
   and re-renders when the file changes.

---

### User Story 3 - Choose a preset from a multi-preset SF2 (Priority: P2)

A General MIDI bank has 128 presets in one file. The user inserts it, then picks
"Strings" from a preset choice in Mosaic. The track now plays that preset. They can
search the list by name.

**Why this priority**: Many SF2 files are banks; without this only the first preset is
reachable. A single-preset file works without it.

**Independent Test**: Insert a multi-preset `.sf2`, pick another preset in Mosaic, play;
the new preset sounds, and the choice survives save and reload.

**Acceptance Scenarios**:

1. **Given** a Mosaic loaded from a multi-preset `.sf2`, **When** the user opens the
   preset choice, **Then** it lists every preset by bank, number and name, and can be
   filtered by typing.
2. **Given** the user picks another preset, **When** they play, **Then** the program
   switches to that preset's zones; notes already sounding finish on the old ones.
3. **Given** a single-preset file, **When** Mosaic shows it, **Then** no preset choice is
   offered (or it shows the one preset, inactive).

---

### User Story 4 - Saved, moved and shared like any Mosaic program (Priority: P2)

A project with an SF2-based Mosaic is saved, closed and reopened; it sounds the same.
The user saves the device as a user preset, duplicates the track, and uses the SF2
program inside an Instrument Rack chain or a Drum Rack pad, like any Mosaic program. On
another computer, or after the file moved, Mosaic finds the file again by name in the
SoundFont folders or offers to locate it.

**Why this priority**: The reviewers' main reason for using Mosaic is its ecosystem.
Without saving and racks it's a demo.

**Independent Test**: Save a project with an SF2 Mosaic on a track and in a rack chain,
move the `.sf2` to another SoundFont folder, reopen; both play the same preset with the
same settings.

**Acceptance Scenarios**:

1. **Given** a project with an SF2 Mosaic, **When** it is saved and reopened, **Then** the
   file, the chosen preset and all Mosaic settings come back.
2. **Given** the `.sf2` moved to another configured SoundFont folder, **When** the project
   opens, **Then** Mosaic finds it by file name and plays.
3. **Given** the file is nowhere to be found, **When** the project opens, **Then** the
   device keeps its settings, stays silent, and offers to locate the file; nothing else in
   the project is affected.
4. **Given** several tracks or rack chains use the same `.sf2`, **When** they play, **Then**
   the file's samples are held in memory once.

---

### User Story 5 - The separate SoundFont instrument is gone (Priority: P3)

The standalone "SoundFont" built-in from PR #1307 no longer exists as its own device.
There is one sampler for multisamples and soundfonts: Nota Mosaic.

**Why this priority**: Cleanup the reviewers asked for. It has no user value of its own,
but the PR can't land with two samplers.

**Independent Test**: The device list, the browser and MCP show no standalone
SoundFont instrument; every SoundFont browser entry opens Mosaic.

**Acceptance Scenarios**:

1. **Given** the built-in device list, **When** the user browses instruments, **Then** no
   standalone SoundFont device appears.
2. **Given** a SoundFont browser entry, **When** the user inserts it, **Then** the device
   created is Nota Mosaic.

---

### Edge Cases

- An `.sf2` uses compressed SF3 samples: it's reported as unsupported, not imported.
- An `.sf2` preset has zones with different envelopes per layer: Mosaic keeps one amp
  envelope per program, so import takes the first played zone's envelope for the whole
  preset (as SFZ import does) and the import report notes that other layers' envelopes
  were dropped.
- A preset has no zones, or only zones pointing at missing samples: the program loads
  empty, the import report says why, the track stays silent.
- A huge bank (hundreds of MB): it loads in the background; the app stays responsive and
  the file's samples are read once, however many tracks use it.
- Two Browser sample folders hold files with the same name: both are listed; relinking picks
  the one whose size matches, then the first found.
- A Browser sample folder disappears or is on a disconnected drive: the scan skips it; entries
  from it vanish until it's back.
- A stereo pair split into linked left/right samples: it plays as stereo.
- A loop point outside the sample, or a sample with zero length: that zone is skipped and
  counted in the import report.
- The user edits zones of an SF2 program in Mosaic's Zones tab: the edits are kept with
  the program; the `.sf2` file itself is never written.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Nota Mosaic MUST load SF2 files: each zone of the chosen preset becomes a
  Mosaic zone with the key and velocity range, root key, tuning, level, pan, sample
  start/end and loop the file defines.
- **FR-002**: Mosaic MUST play an SF2 program's samples from the `.sf2` file, referenced
  and not copied, like it references pack samples.
- **FR-003**: SF2 import MUST produce an import report in the same form as SFZ import,
  naming the SF2 features it ignored (modulators, LFOs, the modulation envelope, effects
  sends) and counting skipped zones.
- **FR-003a**: SF2 import MUST set Mosaic's single amp envelope from the first played zone
  of the preset; when other zones carry a different envelope, the import report MUST say so.
- **FR-004**: Users MUST be able to choose the preset of a multi-preset SF2 in Mosaic,
  from a list showing bank, number and name, filterable by typing.
- **FR-005**: Changing the preset MUST NOT cut notes already sounding, and MUST be saved
  with the project.
- **FR-006**: The separate SoundFont folders preference MUST NOT exist. SoundFont files
  MUST be discovered from the Browser's sample folders, the same list the Files tab scans.
- **FR-007**: Every `.sf2` and `.sfz` file in the Browser's sample folders MUST appear in
  the Browser's Files tree as its own row named after the file; every playable one MUST also
  appear at the top level of the instrument browser's instruments list, next to the
  built-in instruments. Inserting either row MUST create a Nota Mosaic with that file loaded.
- **FR-007a**: Dropping an `.sf2` file on a Nota Mosaic card (from File Explorer or from a
  Browser SoundFont row) MUST load its first preset into that Mosaic, like dropping an `.sfz`.
- **FR-007b**: Dropping a SoundFont row from the Browser on the Arrangement's empty area or an
  instrument track MUST create or replace a Nota Mosaic with the file loaded; the same holds
  for a `.sf2` dragged from File Explorer onto the Arrangement.
- **FR-007c**: Selecting a SoundFont row MUST audition the file's first preset in Nota Mosaic
  (keyed by the file's path and stamp), not the built-in Mosaic default program.
- **FR-008**: Unreadable or unsupported files MUST NOT stop the scan or break the browser.
- **FR-009**: An SF2-based Mosaic MUST work everywhere Mosaic works: tracks, Instrument
  Rack chains, Drum Rack pads, user presets, track duplication, project save and load.
- **FR-010**: When an `.sf2` is missing at load, Mosaic MUST look for it by file name in
  the Browser's sample folders, and otherwise keep the device's settings and offer to locate
  the file, as it does for missing packs.
- **FR-011**: Several Mosaic instances using the same `.sf2` MUST share one copy of its
  samples in memory.
- **FR-012**: Loading MUST happen in the background; playback MUST NOT allocate memory or
  take locks on the audio thread.
- **FR-013**: The SF2 reader MUST be written in-tree with no new third-party dependency.
- **FR-014**: The standalone SoundFont instrument from PR #1307 MUST be removed; its
  reusable parts (the SF2 reader, folder scan, relinking) MAY be kept and serve Mosaic.
- **FR-015**: MCP MUST be able to import an SF2 into Mosaic and pick its preset, alongside
  the existing `import_sfz` tool.

### Key Entities

- **SoundFont file**: an `.sf2` or `.sfz` file found in a Browser sample folder; its name,
  location, size, and (for SF2) its list of presets.
- **Browser sample folder**: a folder the user added to the Browser; it is the single list of
  folders soundfonts and samples are discovered from (there is no separate SoundFont folder).
- **SF2 preset**: a named, numbered sound inside an `.sf2` (bank, program number, name)
  made of zones that point at the file's samples.
- **Mosaic program from SF2**: a Mosaic program whose source is an `.sf2` file and a
  chosen preset; its zones reference samples inside the file.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A user goes from "file in a Browser sample folder" to hearing it on a track in
  under 30 seconds, without opening any file dialog.
- **SC-002**: A typical General MIDI bank (≈ 30 MB, 128 presets) is playable within 3
  seconds of being inserted on an ordinary laptop, and the app never stops responding
  while it loads.
- **SC-003**: Each zone of a reference set of SF2 files plays at the pitch, key range,
  velocity range and loop the file defines, checked automatically against the file.
- **SC-004**: Projects using SF2 programs reopen sounding the same in 100% of cases where
  the file is present in a Browser sample folder, even after moving it between folders.
- **SC-005**: Ten tracks using the same `.sf2` take no more sample memory than one.
- **SC-006**: Nota ships one sampler: no standalone SoundFont device remains in the device
  list, the browser or MCP.

## Assumptions

- The work continues on PR #1307's branch and replaces its standalone instrument; that
  instrument never shipped, so no saved projects or presets need migrating.
- The SF2 reader, the folder scan, the background loading and the shared sample bank from
  PR #1307 are reused where they fit Mosaic, rather than written again.
- Mosaic's own controls (amp envelope, filter, voices, velocity curve, zones editor) replace
  the standalone card's ADSR / volume / pan / tune controls; no separate SF2 card is built.
- Only `.sf2` and `.sfz` count as soundfonts here; SF3, DLS and other formats are out of
  scope. SF2 modulators and LFOs are out of scope and only reported.
- SFZ files found in the Browser's sample folders import exactly as installed packs' SFZ
  programs do today.
- The top-level instrument rows are a shortcut fed by the same sample-folder scan as the
  Files tree; they don't introduce a second folder list.
- Each SoundFont browser entry opens the file's first preset; other presets are chosen in
  Mosaic, not listed as separate browser entries.
