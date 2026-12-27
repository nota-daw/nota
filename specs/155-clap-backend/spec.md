<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Feature specification — Host CLAP plug-ins

**Issue** [#75](https://github.com/nota-daw/nota/issues/75) · **Branch** develop · **Created** 2026-12-27 · **Status** Proposed

## Nota context

Add an independent CLAP backend for locally installed instruments and effects. Nota must handle
CLAP without JUCE. Existing Settings, browser, device cards, editor
action and automation lanes consume the added format. No new or redesigned Nota control is proposed.

## User scenarios & testing

### US1 — Find and play a CLAP instrument or effect (P1)

A musician wants to use a sound available only in CLAP. Discovery and audible playback form the first useful slice.

1. Given one installation containing both an instrument and an effect, scanning twice lists each once, under the right type and marked CLAP. A broken neighbour does not stop the scan.
2. Given the same product in two formats, selecting CLAP plays that edition. Notes start and stop at the scheduled offsets. An effect processes track audio during playback and export.
3. Given a delayed effect in one of two parallel paths, playback and export keep the signals aligned after a latency change.

**Independent test** Scan a two-product test bundle, play a short note and route an impulse through its effect alongside a dry copy.

### US2 — Keep a session editable (P1)

A producer needs to trust a saved mix before using the format in a project.

1. Given a saved patch and an automated control, moving the installation, rescanning and reopening restores the same sound and control even after parameter order changes.
2. Given two copies of that device, switching one track off and on preserves its own settings and leaves the other playing.
3. Given a missing product, reopening warns and follows the existing missing-device policy. Reinstalling and rescanning restores playback when the original project is reopened.

**Independent test** Load a known test product by ID, save distinct settings and automation on two instances, relocate it and compare renders before and after reload.

### US3 — Edit in the plug-in's own window (P2)

A musician needs access to controls unique to the publisher's editor. This completes the first release.

1. Given a compatible editor, opening it from the card, resizing where supported, closing and reopening preserves sound and settings. Closing the project also closes its editors.
2. Given an editor gesture while stopped or playing, the corresponding value reaches Nota and can be recorded when automation recording is enabled.
3. Given an unavailable editor, the device continues to play and its exposed parameters remain accessible.

**Independent test** Exercise a resizable test editor and a product with no editor, including track removal while open.

### Edge cases

Handle incompatible binaries, worker timeout, malformed descriptors, repeated product IDs, unsupported audio layouts, missing parameters and rejected saved data. A failed load follows Nota's existing failure path. Never resolve a missing ID by name or report a rejected state as restored.

## Requirements

### Functional requirements

- **FR-01** Discover installed CLAP products in standard locations, CLAP_PATH, Nota's CLAP folder and user folders. Honour removals, restore defaults and folder-only scans independently of other formats.
- **FR-02** Isolate scan failures. Distinguish all supported products in a bundle, deduplicate copies deterministically and preserve visibility preferences.
- **FR-03** Load by exact format and product identity on macOS, Windows and Linux. Preserve existing VST2, VST3 and macOS Audio Unit projects.
- **FR-04** Support main mono/stereo audio, note input, transport sync, tails, bypass, sleep and wake, live and offline playback and plug-in delay compensation.
- **FR-05** Restore plug-in-provided state through project save, duplication and track deactivation. Report missing devices as for existing formats. Products without state support retain only what Nota separately automates.
- **FR-06** Address parameters by stable identity. Honour ranges, discrete values and edit restrictions. Play back automation at the scheduled offset and relay plug-in edits once.
- **FR-07** Open supported native editors, handle resize and close requests and release resources even on failed attachment.
- **FR-08** Keep scanning, hosting and editor integration independent of JUCE. Maintain Nota's real-time and module boundaries throughout.

### Key entities

A **product** has a persistent format-specific identity and a current location. Each **device instance** owns independent sound state and at most one editor. An **automation lane** targets a parameter of one instance across reloads.

## Success criteria

- **SC-01** Two scans of a fixture with two valid products, a duplicate copy and a crashing candidate yield exactly two selectable products and zero app exits.
- **SC-02** The deterministic test effect aligns parallel impulses to the same sample before and after a latency change. Scheduled notes and gain changes land at the expected sample after accounting for delay.
- **SC-03** Two independently configured instances reproduce their reference output after save, relocation, rescan, reload and track off/on. Missing controls receive zero misdirected edits.
- **SC-04** Ten open/close cycles and removal with the editor open leave zero orphan windows or callbacks. Playback continues with the editor unavailable.
- **SC-05** All three platform runs pass the existing format regression suites and Nota's performance limits.

## Assumptions

The first release covers local instruments and audio effects with a supported main bus. Additional buses may be silent or discarded where safe. Dedicated note processors, new routing, per-note expression, per-voice modulation, plug-in thread pools and Downloads distribution are outside this plan. No new missing-device placeholders. Saving over a project with missing devices has the existing risk of losing those entries. As with other formats, only discovery isolates crashes. Running third-party code remains in process.

## Nota compliance

[Architecture](../../ARCHITECTURE.md), [contribution rules](../../CONTRIBUTING.md) and [build policy](../../BUILD.md) apply. The [plan](plan.md) covers dependency licensing, real-time safety and boundary checks. The [tasks](tasks.md) include source headers, native gates, smoke coverage, documentation and visual evidence.
