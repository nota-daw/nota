<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Track template data model

## Catalogue and revision

A folder has a parent and display name. A template entry has a stable ID, parent, display name and current revision ID. Proposed name policy trims whitespace and compares case-insensitively within one folder. Reject blank names, separators, traversal and cycles. Use generated IDs for storage paths. Confirm replacement against the revision shown to the user.

A revision contains a format version, project track schema version, content and copy flags, ordered tracks, route records, media manifest and embedded device state. Reject unknown future versions. Migrate older supported track payloads before resolving references. Exclude project globals, history and unrelated assets.

## Tracks and relationships

Each track has a local key, optional included parent, type, settings and device chains. Flatten selected roots in project order, retaining nested descendants once. Detach roots from omitted parents. Map every local track, clip, link group and device reference to fresh identities per insertion. Preserve relationships within this copy only. Exclude arrangement clips, takes, Session content and automation when content is off. Keep setup including instrument samples in all cases.

Routes record owner, role, level or filter, and destination variant (master, local key, external name and type, or hardware endpoint). Resolve references in either direction for inputs and outputs. Never modify an existing track to recreate an omitted source. Map return sends and their automation together. Keep Session slots by scene position without replacing destination scene settings. Fail clearly on insufficient capacity.

## Assets and lifecycle

Media records identify use sites, source kind, content digest and either a confined relative asset key or an absolute reference. Validate all use sites and file readability before insertion. Embedded device state is independent of the copy setting. Third-party libraries remain external.

Save progresses from captured to staged to verified to committed. Publish the new entry last, keep the old revision until active readers finish and discard failed staging. Insertion progresses from resolved to prepared to committed or aborted. Promote copied assets into destination-owned sample storage before publication, retaining them through undo and redo and bundling on normal project save. On abort release only assets acquired by this attempt.

## Duplicate field audit

TrackLifecycle.cpp deepCloneTrack and TrackDto both represent track kind, name, colour, fold, edit link, volume, pan, mute, solo, arm, cue, input channels, monitor, MIDI sources, filter, offset, articulation, sends and main output. TrackDto stores parent and routing references by document position. Included tracks occupy the first positions, external endpoints follow them only during wiring. Each insertion allocates live identities. Return slots require independent mapping for both levels and automation.

CaptureTracks retains instrument, MIDI effects and insert chains plus their preset tags in either mode. The optional content block covers arrangement clips, takes, Session slots and automation. Template capture clears linked clip source IDs as Duplicate does. Project restore also supports master and transport state. The template path bypasses both.
