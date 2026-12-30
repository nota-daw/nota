# Feature Specification: A hundred factory presets per instrument, more in the effects

**Feature Branch**: `feat/160-factory-presets`

**Created**: 2026-12-30

**Status**: In progress

**Input**: User description: "Go through every instrument and effect and add new presets. Bring
each instrument up to 100 and raise the number in the effects where possible. Use knowledge of
modern electronic music to make them unique."

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Find a contemporary sound in any instrument (Priority: P1)

A producer opens any built-in instrument and finds about a hundred sounds, including the ones
today's electronic music is built on: rumble and hoover for hard techno, log drums for
amapiano, organ bass for UK garage, talking basses for dubstep, dub chords, liquid pads.

**Why this priority**: It is the request.

**Independent Test**: Count the presets of each instrument in the Browser; play each one.

**Acceptance Scenarios**:

1. **Given** any instrument in the Browser that has presets of its own, **When** its presets
   are listed, **Then** there are at least 100.
2. **Given** any new preset, **When** a phrase is played through it, **Then** it sounds: not
   silent, not clipped, and not a copy of another preset of the same instrument.
3. **Given** the Browser, **When** an instrument is opened, **Then** the new presets are filed
   in its existing folders.

### User Story 2 - More starting points in the effects (Priority: P2)

Each audio and MIDI effect whose controls allow it has more presets, the small sets (Color,
Shifter, Vocoder, Transient, Fusion) most of all.

**Acceptance Scenarios**:

1. **Given** an effect with musical range, **When** its presets are listed, **Then** there are
   more than before, each with its own setting.
2. **Given** a new audio effect preset, **When** audio runs through it, **Then** the output is
   finite, audible and not clipped beyond what the existing presets of that effect do.

### Edge Cases

- Existing preset ids and values must not change: projects and favourites refer to them.
- Nota Synth and Nota Bass are retired (specs/026) and not in the Browser: no new presets.
- Nota Rhythm's kits are the factory drum kits, Nota Twin already has 117: unchanged.
- Nota Strata is a looper and Nota Lens an analyzer: they do not shape a sound, so they stay.
- Applying the whole catalog in the smoke test must not hold every device in memory (#1194).

## Requirements *(mandatory)*

- **FR-001**: Sampler, Physical, Aurora, Volt, Pendulum, Operator, Grain, Flux, Monolith,
  Pentad, Consort, Keys and Mosaic MUST each ship at least 100 presets.
- **FR-002**: Audio and MIDI effects other than Strata and Lens MUST ship more presets than before.
- **FR-003**: Existing presets MUST keep their ids, names and values.
- **FR-004**: A preset name MUST be unique within its device; every parameter it names MUST
  exist on the device and be within range.
- **FR-005**: Presets MUST be filed in folders.
- **FR-006**: Names MUST NOT use artist, product or label names.
- **FR-007**: New Mosaic multisamples MUST be rendered recipes like the existing ones; no audio
  files are added to the repository.

## Success Criteria *(mandatory)*

- **SC-001**: 13 instruments at 100 or more presets.
- **SC-002**: Every new instrument preset renders audible, unclipped audio in the Browser's
  own preview phrase.
- **SC-003**: No two presets of one instrument render to nearly the same sound.
- **SC-004**: The smoke test's catalog check stays within bounded memory.

## Assumptions

- "100 in each instrument" means the instruments a user can add today.
- No interface change: the presets appear in the existing Browser folders and header menu.
