# Feature Specification: SoundFont Instruments

**Feature Branch**: `134-soundfont-instruments`

**Created**: 2026-12-16

**Status**: Draft

**Issue**: [#1076 SoundFont Support](https://github.com/nota-daw/nota/issues/1076)

**Input**: User description: "SoundFont (SF2) instruments, issue #1076. Users configure one or more SoundFont folders in Preferences, managed like the plug-in scan folders (add / remove / restore defaults / rescan). Each .sf2 file found in those folders appears as its own instrument at the top level of the instrument browser, next to the built-in instruments (e.g. Nota Volt), named after the file. Inserting one creates a native built-in-style instrument with the same workflow as the other built-ins: a device card with basic ADSR, volume, pan and tune; settings saved with the project, automatable, clonable. For files containing several presets, a picker on the card selects which preset the track plays. The SF2 reader and playback engine are written in-tree with no new dependency, load in the background, and render allocation-free. Out of scope: SF3 (compressed samples), SF2 modulators and LFOs. This is NOT built on Nota Mosaic."

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [x] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

The main area is the engine (a new built-in instrument); the managed app and UI carry the
folder preference, the browser entries and the device card.

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md), and the `nota-instrument` skill (the built-in
instrument registration checklist, Nota Volt as the reference).

**Not built on Nota Mosaic.** The SoundFont instrument is a built-in instrument in its own
right, with its own playback engine and its own card, alongside Volt, Bass, Keys and the
rest. It shares no program format, editor or browser branch with Mosaic.

## Clarifications

### Session 2026-12-16

- Q: Should the card's A/D/S/R replace the file's per-zone envelopes or adjust them? → A: Adjust them; the neutral setting sounds exactly as the file defines (FR-018).
- Q: Should SoundFont instruments work in Instrument Rack chains and Drum Rack pads in this version? → A: No — instrument tracks only for now; racks and pads are a follow-up (FR-008).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Play a SoundFont as an instrument (Priority: P1)

A musician has SF2 files in a folder Nota already looks in. They open the instrument
browser and see each file listed at the top level, next to Nota Volt and the other
built-in instruments, named after the file ("Rhodes.sf2" shows as "Rhodes"). They drag
"Rhodes" onto the arrangement; a track is created with the SoundFont instrument on it, and
playing notes from the keyboard, a MIDI controller or a clip sounds the file's first
preset.

**Why this priority**: This is the issue's core ask — "load SF2 files as instruments". With
only this story, a user can already make music with their SoundFonts.

**Independent Test**: Put a known single-preset SF2 in the default SoundFont folder, start
Nota, insert it from the browser and play a note; audio comes out at the expected pitch.

**Acceptance Scenarios**:

1. **Given** an SF2 file in a SoundFont folder, **When** the user opens the instrument browser, **Then** the file appears as a top-level instrument named after the file (without the extension), with the other built-in instruments.
2. **Given** that entry, **When** the user drags it to the arrangement, double-clicks it or picks it from the command palette, **Then** a new instrument track is created with the SoundFont instrument loaded from that file, the same ways a built-in instrument is inserted.
3. **Given** a freshly inserted SoundFont instrument, **When** the user plays a note while the file is still loading, **Then** the note is silent rather than glitching, and notes sound normally once loading finishes.
4. **Given** a loaded SoundFont instrument, **When** the user plays notes across the keyboard at different velocities, **Then** each note sounds the file's sample for that key and velocity, at the right pitch, looping where the file says to loop.

---

### User Story 2 - Shape the sound on the device card (Priority: P1)

On the track's device tab, the SoundFont instrument shows a card like the other built-in
instruments: the envelope panel with Attack, Decay, Sustain and Release, plus Volume, Pan
and Tune. Turning a knob changes the sound immediately; each control can be automated,
mapped to a controller, and is saved with the project.

**Why this priority**: Matching the built-in workflow is what makes a SoundFont a
first-class instrument rather than a file player. Without it, the feature is not the one
the user asked for.

**Independent Test**: Insert a SoundFont instrument, change Release and Volume, draw an
automation lane for Volume, save, reopen the project — the values and the lane come back
and the sound follows them.

**Acceptance Scenarios**:

1. **Given** a SoundFont instrument on a track, **When** the user opens the device tab, **Then** a card in the Studio design language shows the envelope panel (A, D, S, R with its drawn curve), Volume, Pan and Tune.
2. **Given** the card, **When** the user changes any control while notes play, **Then** the sound changes without clicks or dropouts.
3. **Given** the card, **When** the user opens the track's automation menu, **Then** every card control is listed directly, grouped, as for other built-in instruments, and a drawn lane changes the sound.
4. **Given** a track with a SoundFont instrument, **When** the user duplicates the track, **Then** the copy plays the same file and preset with the same settings.
5. **Given** a project with SoundFont tracks, **When** the user saves and reopens it, **Then** each track has its file, preset and settings back.
6. **Given** a hardware controller following the selected device, **When** a SoundFont instrument is selected, **Then** its knobs map to the card's main controls, page by page, as for other built-ins.

---

### User Story 3 - Pick a preset from a multi-preset file (Priority: P2)

A General MIDI SoundFont holds 128 or more presets. The user inserts it like any other
SoundFont instrument; the card shows which preset is playing and a picker listing every
preset in the file by bank, number and name. Choosing another preset changes what the
track plays; the choice is saved with the project.

**Why this priority**: The issue explicitly asks to "select which instrument from the file
should be used for a track". Many SoundFonts hold one preset, so P1 already delivers value
without it.

**Independent Test**: Insert a multi-preset SF2, pick a preset other than the first, play a
note — the chosen preset sounds; save and reopen — it is still selected.

**Acceptance Scenarios**:

1. **Given** a file with several presets, **When** the instrument is inserted, **Then** it plays the file's first preset (lowest bank, then lowest program number) and the card shows its name.
2. **Given** the card of a multi-preset file, **When** the user opens the preset picker, **Then** every preset in the file is listed with its bank, program number and name, and the picker can be searched or scrolled.
3. **Given** the picker, **When** the user chooses a preset, **Then** the track switches to it; notes already sounding finish without a click.
4. **Given** a file with a single preset, **When** the card is shown, **Then** the picker shows that preset's name and does not need to be used.

---

### User Story 4 - Manage SoundFont folders in Preferences (Priority: P2)

The user keeps SoundFonts on another drive. In Preferences they find a SoundFont folders
list laid out like the plug-in scan folders: the current folders with the default one
tagged "Default", and Add folder, Remove, Restore defaults and Rescan. After adding a
folder and rescanning, its SF2 files appear in the instrument browser.

**Why this priority**: A default folder covers the first use; managing folders is how users
with existing libraries get them in. It is needed for the feature to be complete, but not
for the first sound.

**Independent Test**: Add a folder holding two SF2 files, rescan — both appear in the
browser; remove the folder, rescan — both disappear.

**Acceptance Scenarios**:

1. **Given** Preferences, **When** the user opens the SoundFont folders section, **Then** it lists the folders searched, with Nota's own default folder tagged "Default", and offers Add folder, Remove, Restore defaults and Rescan, in the same layout as the plug-in scan folders.
2. **Given** the list, **When** the user adds a folder and rescans, **Then** every `.sf2` file in that folder and its subfolders appears in the instrument browser.
3. **Given** a listed folder, **When** the user removes it and rescans, **Then** its files no longer appear in the browser; tracks already using them keep playing.
4. **Given** changed folders, **When** the user chooses Restore defaults, **Then** the list returns to the default folder only.
5. **Given** a file added to or deleted from a folder while Nota is running, **When** the user rescans, **Then** the browser reflects the change.

---

### Edge Cases

- **Missing file on project open**: a project uses a SoundFont that is no longer where it was (moved, renamed, another computer). The track keeps its settings and preset choice, stays silent, and the card says the file is missing with a way to locate it; once located, it plays without losing settings.
- **Invalid or unsupported file**: a file with the `.sf2` extension that is corrupt, truncated, or an SF3 (compressed samples). It is not offered as a playable instrument, or is listed with a clear note that it cannot be loaded; Nota never crashes or hangs on it.
- **Very large file**: a SoundFont of several hundred megabytes loads in the background without freezing the interface or interrupting playback on other tracks; the card shows that it is loading.
- **Same file on many tracks**: ten tracks use the same SoundFont; the file's sample data is held in memory once, not ten times.
- **Two files with the same name** in different folders: both are listed, distinguishable (for example by their folder shown as secondary text).
- **Folder that no longer exists or cannot be read**: listed in Preferences with a note; scanning skips it without error dialogs.
- **Preset removed from a file**: a saved project's preset is no longer in an edited file; the instrument falls back to the first preset and says so on the card.
- **Notes beyond the file's ranges**: a key or velocity no zone covers stays silent.
- **Sample rate**: the project runs at 48 kHz and the file's samples are 44.1 kHz (or any other rate); notes still play in tune.
- **Polyphony limit reached**: playing more notes than the voice limit steals the least audible voice with a short fade rather than clicking or refusing notes.
- **Sustain pedal and pitch bend**: the sustain pedal holds released notes; pitch bend retunes sounding notes.

## Requirements *(mandatory)*

### Functional Requirements

**Folders and discovery**

- **FR-001**: Nota MUST keep a list of SoundFont folders, starting with one default folder of its own, and let the user add, remove, restore defaults and rescan in Preferences, laid out like the plug-in scan folders.
- **FR-002**: Nota MUST find `.sf2` files in every listed folder, including subfolders, at start-up and on rescan, without blocking the interface.
- **FR-003**: Discovery MUST read only what is needed to list a file and its presets, so that scanning a folder of large files stays fast.
- **FR-004**: Files that cannot be played (corrupt, truncated, SF3, not SoundFont data) MUST NOT crash or hang Nota and MUST NOT be insertable as working instruments.

**Browser and insertion**

- **FR-005**: Each playable SoundFont file MUST appear as its own instrument at the top level of the instrument browser, with the built-in instruments, named after the file without its extension.
- **FR-006**: SoundFont entries MUST support the same browser interactions as built-in instruments: search, favorites, tags, category filtering, drag and drop, double-click to insert, and the command palette.
- **FR-007**: Inserting a SoundFont entry MUST create the SoundFont instrument loaded from that file, through the same insertion paths as built-in instruments (new track, drop on an existing track).
- **FR-008**: In this version, SoundFont instruments MUST be available on instrument tracks. Instrument Rack chains and Drum Rack pads are out of scope; their "add chain / add pad" menus do not offer SoundFonts.

**Instrument behaviour**

- **FR-009**: The instrument MUST play the selected preset's samples for each note's key and velocity, honouring the file's key and velocity ranges, root keys, tuning, volume, pan, sample start/end and loop points and loop mode, and exclusive classes (a new note in a class cuts the previous one).
- **FR-010**: The instrument MUST combine linked stereo samples into stereo sound.
- **FR-011**: The instrument MUST play in tune at any project sample rate, whatever the samples' own rate.
- **FR-012**: The instrument MUST load the file in the background; notes played before loading finishes MUST be silent, and the rest of the project MUST keep playing without dropouts.
- **FR-013**: Sample data of a file used by several instruments MUST be held in memory once.
- **FR-014**: The instrument MUST support the sustain pedal and pitch bend, and a fixed voice limit that steals the least audible voice with a short fade.
- **FR-015**: The instrument MUST NOT add dropouts: rendering must meet the same real-time rules as every built-in instrument.
- **FR-016**: The instrument MUST sleep when silent and wake on the next note, like other built-in instruments.

**Card and controls**

- **FR-017**: The instrument MUST have a device card in the Studio design language with the shared envelope panel (Attack, Decay, Sustain, Release), Volume, Pan and Tune, and a preset display with picker.
- **FR-018**: The envelope controls MUST adjust each zone's own envelope from the file rather than replace it. Attack, Decay and Release are absolute times on a logarithmic 0–3 s scale and Sustain an absolute level, all for the preset's representative zone; every zone's times and sustain level change in the same proportion. Decay is the time to fall from full level to the sustain level. When a file or preset is loaded the controls start at the representative zone's own values, so an untouched instrument MUST sound exactly as the file defines, and double-clicking a control returns it to the file's value. The drawn curve shows the times the controls show.
- **FR-019**: Every card control MUST be automatable (listed directly, grouped, in the automation menu), saved with the project and presets, copied when the track is duplicated, and reachable from hardware controller pages.
- **FR-020**: For a file with several presets, the user MUST be able to choose the preset from a picker listing bank, program number and name; the choice MUST be saved with the project. A newly inserted instrument MUST start on the file's first preset (lowest bank, then lowest program).

**Projects and portability**

- **FR-021**: A project MUST store a reference to the SoundFont file (not a copy of it), the chosen preset and all control values.
- **FR-022**: When a project's SoundFont file cannot be found, the track MUST keep its settings, stay silent, show the missing file on the card and offer to locate it; locating it MUST restore playback without losing settings.

**Quality and documentation**

- **FR-023**: The SoundFont reader and playback engine MUST be part of Nota's own code, with no new third-party dependency.
- **FR-024**: The smoke test MUST cover loading a SoundFont, playing notes from it, changing presets, automation, save and reload, duplication, and a missing file.
- **FR-025**: The change MUST add a `CHANGELOG.md` `[Unreleased]` entry and update FEATURES.md and the user documentation.

### Key Entities

- **SoundFont folder**: a folder Nota searches for SoundFont files. Attributes: path, whether it is the default, whether it can currently be read.
- **SoundFont file (library entry)**: a playable `.sf2` file found in a folder. Attributes: display name (file name without extension), path, folder it was found in, size, the list of presets it contains. One entry per file in the instrument browser.
- **Preset**: one playable sound inside a SoundFont file. Attributes: bank, program number, name. A file has one or more.
- **SoundFont instrument**: the instrument on a track. Attributes: the file it plays, the chosen preset, the card's control values (A, D, S, R, Volume, Pan, Tune), its loading state (loading, ready, missing, unplayable).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A user with SF2 files in a SoundFont folder can go from opening the browser to hearing a SoundFont play in under 30 seconds, with no import step.
- **SC-002**: Discovering a folder of 100 SoundFont files totalling 5 GB completes in under 5 seconds on a typical computer, and the interface stays responsive throughout.
- **SC-003**: A 500 MB SoundFont becomes playable within the time it takes to read it from disk, and during loading the rest of the project plays with no dropouts.
- **SC-004**: Ten tracks using the same 500 MB SoundFont use no more than about the memory of one copy of its samples, plus a small amount per track.
- **SC-005**: Playing 32 simultaneous SoundFont voices costs no more processing per voice than the existing sample-based built-in instruments.
- **SC-006**: Every card control round-trips through save and reopen, duplication and automation with no change in value — verified by the smoke test.
- **SC-007**: Every file in a test set of corrupt, truncated, SF3 and non-SoundFont files is handled without a crash, hang or audio dropout.
- **SC-008**: A project whose SoundFont is missing opens normally, and after locating the file it sounds the same as before the file went missing.

## Assumptions

- **Default folder**: Nota creates and lists a `SoundFonts` folder in its own user data area as the default, like the per-format default plug-in folders, tagged "Default" in Preferences.
- **Browser category**: SoundFont entries are filed under a sampler-style instrument category for the category chips, and show "SoundFont" (and, when names clash, the folder) as secondary text.
- **Files are referenced, not copied** into the project, like plug-ins and samples in the user's folders; collecting files into the project is out of scope.
- **The file's first preset** means the lowest bank number, then the lowest program number within it.
- **Voice limit**: a fixed polyphony of the order of the other sample-based built-ins (e.g. 64 voices), not user-adjustable in this version.
- **Sustain pedal (CC64) and pitch bend** with a standard range of ±2 semitones are supported; other controllers are not mapped in this version.
- **Out of scope**: Instrument Rack chains and Drum Rack pads (a follow-up); SF3 (compressed samples); SF2 modulators, LFOs, the modulation envelope, and the per-zone filter; chorus and reverb sends defined in the file; MPE; per-preset browser entries (a multi-preset file is one browser entry with a picker on the card); editing or saving SoundFont files.
- **Not Mosaic**: the instrument does not use, convert to, or open in Nota Mosaic.
- **Discovery** runs at start-up and on Rescan; it does not watch folders for changes in this version.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [x] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned *(no new dependency: reader and engine in-tree, FR-023)*
- [ ] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5)
- [ ] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); JUCE confined to `modules/pluginhost/` and `modules/pluginscanner/src/backends/juce/` (`0` dynamic exports)
- [ ] Engine readability & architecture gates (when touching native code): `PUBLIC include/` vs `PRIVATE src/` isolation (`test_headers_compile`), `< 180`-line self-contained `Engine::*` headers, split `> 400`-line devices / no `> 1,000`-line monoliths, `*_mac.mm` for ObjC++, strict C++20 (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `dev-asan`), clean `.clangd`, and mandatory `clang-format -i` on all modified C/C++/ObjC++ files before finishing
- [ ] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest` *(FR-024)*
- [ ] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned (and FEATURES.md / user docs via the nota-features / nota-docs skills when working with an agent that has them) *(FR-025)*
- [ ] UI change → follows `DESIGN.md` (Studio design language)
