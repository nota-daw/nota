<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Feature Specification: Track templates

**Feature Branch** `develop`
**Created** 2026-12-16
**Status** Draft
**Input** [#1290](https://github.com/nota-daw/nota/issues/1290) requests reusable selections with the fidelity of Duplicate.

**Mockup**: [Interactive track templates preview](mockup.html) — saving, browsing, insertion, media warnings and deletion in all four themes. The mockup requirement postdates implementation. The contributor approved this retrospective mockup on 2027-01-01.

## Clarifications

### Session 2026-12-16

- Q: Should templates include recorded content? → A: Offer “Include track content” when saving, unchecked by default.
- Q: How should routes to tracks outside the template be restored? → A: Reconnect only to a unique match by track name and type. Warn about missing or ambiguous matches.

- Q: Where should users insert templates? → A: Support Browser drag and drop, “Add track” → “From template” on a selected track and “Add track from template” in empty track-list space.

- Q: How should templates be organised? → A: Let users create folders and subfolders and show the same hierarchy in the Browser and both context menus.

- Q: How should templates handle media? → A: Offer “Copy media into template” checked by default. When unchecked, reference the original files.

## User Scenarios & Testing

### User Story 1 - Start another song with the same band (Priority: P1)

A musician saves two rhythm guitars, bass, drums and vocals once and inserts them together in another song.

**Why this priority** Rebuilding each chain by hand is the recurring cost.

**Independent test** Save the five tracks, restart Nota and insert the template into a project with a guide track.

**Acceptance scenarios**

1. **Given** five selected headers and an unselected guide, **when** the musician saves a named template from the selection's context menu, **then** the source project stays unchanged and the guide is excluded.
2. **Given** a template saved with the default options, **when** the musician inserts it after a guide in another project, **then** all five tracks appear in original order with their settings and instrument samples but no song content. The guide stays intact.
3. **Given** one vocal track, **when** saved and inserted alone, **then** its device order, presets and manual adjustments match the source at save time.

4. **Given** a drum pattern and guitar takes, **when** the musician checks “Include track content” and saves, **then** inserting the template restores the pattern, takes and their automation. The next save dialog opens with the checkbox clear.

5. **Given** a selected track inside a group, **when** the musician right-clicks its header and chooses **Add track → From template** and a template name, **then** the set appears immediately after that track inside the group.
6. **Given** the same selection, **when** the musician right-clicks empty track-list space and chooses **Add track from template** and a name, **then** the set appears at the end outside any group.
7. **Given** a saved template under **Track Templates** in the Browser, **when** dragged to a track-list insertion point, **then** the complete set appears there in saved order.

8. **Given** a sampled instrument and a recorded vocal, **when** saved with defaults, **then** the instrument plays after moving the original files and the template contains no vocal recording. With both options checked, both play after moving the originals.
9. **Given** a template saved with “Copy media into template” unchecked, **when** a referenced file is missing at insertion, **then** Nota lists missing files and asks whether to continue. Cancel leaves the project untouched. Continue inserts every track with available content and empty sample slots where necessary. The saved template remains intact.

### User Story 2 - Reuse a routed group independently (Priority: P2)

A producer inserts a guitar group twice and adjusts each mix separately.

**Why this priority** Reusing a mix requires predictable routing and independent controls.

**Independent test** Save a group with two guitars feeding a bus inside the group. Insert it twice.

**Acceptance scenarios**

1. **Given** a group and one selected child, **when** saved and inserted, **then** each descendant appears once and both guitars feed the new bus.
2. **Given** two insertions, **when** the producer changes the second bus gain, **then** the first copy and future insertions retain their saved gain.
3. **Given** a fresh insertion, **when** undone and redone, **then** the entire set disappears and returns together with its internal routes.

4. **Given** two guitars sending to a Reverb return outside the selection, **when** the destination has one Reverb return and an audio track also called Reverb, **then** both sends connect to the return at their saved levels.

### User Story 3 - Organise reusable setups (Priority: P2)

A musician keeps electric and acoustic guitar setups in separate folders.

**Why this priority** A consistent folder path lets musicians find the same setup from any insertion point.

**Independent test** Save two different templates called Rhythm under Guitars/Electric and Guitars/Acoustic.

**Acceptance scenarios**

1. **Given** an empty library, **when** the musician creates Guitars and its two subfolders while saving, **then** both Rhythm templates appear at their respective paths in the Browser and both menus after restart.
2. **Given** both templates, **when** the musician replaces Electric/Rhythm, **then** Acoustic/Rhythm still inserts its original tracks.

### Edge Cases

- Reject blank names. Require confirmation to replace a template with the same name in the same folder. Cancelling preserves the existing template.
- With zero or two Reverb returns, leave both sends disconnected and warn which routes could not be restored. Never choose by position.
- If a template is unreadable or a required device or sample cannot be restored, identify the problem and leave the project unchanged.

## Requirements

### Functional Requirements

- **FR-001** Offer Save as Track Template from the track header context menu for one or more tracks eligible for Duplicate. Include group descendants once in project order.
- **FR-002** Save a named snapshot available across restarts and projects. Enforce the naming and cancellation rules above.
- **FR-003** Always preserve the setup copied by Duplicate, including names, colours, mixer controls, routing, inputs, monitoring, devices, instrument samples and preset adjustments. Each save dialog must open with “Include track content” unchecked. Only when checked, include audio and MIDI clips, takes, Session slot content and automation for the entire selection.
- **FR-004** Offer the same named templates in the Browser’s **Track Templates** category and both track-list context menus. Support drag and drop at the indicated insertion point. On a selected header, **Add track → From template** follows Add track placement, immediately after the clicked track in its group or at the end inside a clicked group. On empty track-list space, **Add track from template** appends at the top level regardless of selection. Insert the entire set in saved order.
- **FR-005** Restore nested groups and internal audio and MIDI routes within each new copy. Preserve routes to the master. For each reference to a track outside the template, reconnect only when exactly one pre-existing destination track matches both the saved name and track type. For missing or ambiguous matches, disconnect affected sends and inputs, redirect affected main outputs to the project master and warn which routes changed and why.
- **FR-006** Make each insertion independent of the source and template. Support one-step undo and redo. Saving and reopening the destination must preserve the inserted tracks even after template replacement.
- **FR-007** Report failed saves or insertions without partial tracks, lost templates or changes to existing tracks.

- **FR-008** Allow saving at the library root or in a chosen folder. Let users create folders and nested subfolders while saving. Mirror the Browser hierarchy as nested submenus in both insertion menus.

- **FR-009** Open each save dialog with “Copy media into template” checked. Copy only the Nota-managed audio files required by the saved setup and any included content. When unchecked, reference those files in their original locations. Instrument samples are required even when “Include track content” is off. Exclude media used solely by omitted content in both modes.

### Key Entities

- **Track template** — A named selection frozen at save time, including its order, settings and relationships.
- **Inserted tracks** — Independently editable project tracks created from one template.

## Success Criteria

### Measurable Outcomes

- **SC-001** After restarting Nota, a musician can add the five-track band in one insertion with zero manual device or routing edits when all dependencies are available.
- **SC-002** Both save modes match Duplicate for all FR-003 settings. Default saves restore zero song content. Opt-in saves restore all content copied by Duplicate.
- **SC-003** Two insertions of the guitar group produce zero cross-group routes. One undo removes exactly the latest insertion.
- **SC-004** Cancelling replacement or attempting to insert a damaged template leaves both the prior template and destination usable and unchanged.

- **SC-005** With zero, one and two matching returns, respectively, the two guitar sends restore zero, two and zero connections. Both unresolved cases identify the affected routes.

- **SC-006** After restart, both Rhythm templates are reachable by their distinct paths from all three entry points. Each path inserts the intended setup.

- **SC-007** Test all four checkbox combinations with a sampled instrument and a separate vocal recording. With originals available, the instrument plays in all four cases and the vocal only when content is included. After moving the originals, both copied templates still work and both reference-only templates offer cancellation or insertion without missing media.

## Assumptions

- Templates belong to the local user. Sharing, cloud sync and whole-project settings are outside this issue.
- Third-party plug-ins and their external libraries remain separate dependencies. Full playback of reference-only templates requires access to their original media.
- Template names are unique within each folder. Different folders may contain templates with the same name.

### Browser management (#1290)

- **FR-010** Right-clicking a saved track template offers the same Reveal and Delete actions as an effects preset. Reveal selects its saved revision in the platform file manager. Confirm deletion, preserve replacements and external media, and refresh both insertion menus and the Browser.

- **FR-011** Reveal the library root without offering Delete. Nested folders offer Reveal and Delete. Confirm recursive deletion explicitly and reject a stale confirmation. Keep external media and unrelated folders.
