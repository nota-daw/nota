<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Track template research

## Capture only the selected tracks

**Decision** Extract the per-track portions of Nota.Infrastructure/Persistence/ProjectService.cs (Capture, CaptureDevices, CaptureLanes and CaptureCv) and reuse TrackDto with a versioned template envelope. Compare every field with TrackLifecycle.cpp deepCloneTrack, including cue, input filters, articulation, links, device state and nested racks. Add template-specific fields for gaps. Capture automation, Session slots, takes and clips only on request.

**Rationale** Project capture already knows how to serialise device states and preset tags. ProjectService.Apply calls target.Reset() and would replace the open song. Filtering a full capture also touches unrelated plug-ins and risks retaining omitted recordings. PresetStore targets individual devices. Neither is an insertion operation.

## Restore in the destination engine

**Decision** Add a narrowly scoped control-thread insertion transaction. Hydrate fresh tracks using the destination's sample registry and host. Factor the placement and graph validation logic from TrackLifecycle.cpp insertTrackClones. Preserve expandTrackSet ordering and exclusion of returns and master. Use copied identities for internal links and a frozen destination lookup for external routes.

**Rationale** Existing paste retains external identifiers valid only within its source song. compactReturns demonstrates that a send's automation target must move with its return slot. An undo group can publish intermediate graphs. EngineHistory.cpp records graph checkpoints, so defer history and publication until the candidate succeeds. Avoid a second live engine with unrelated sample and plug-in ownership.

## Media and storage

**Decision** Reuse BundleContent hashing and ClipFiles.Source provenance lookup for clips, takes, Session audio and device samples including racks. Keep plug-in state blobs in both modes. Use versioned immutable payloads and switch a small library entry atomically after verification.

**Rationale** A recording may exist only in memory. In reference mode fail before replacing anything and suggest enabling copying if no durable source exists. Copy mode must materialise that recording. Referencing template-owned files directly from the destination would break existing songs after replacement. Import copied assets into project-owned storage.

## Discovery

**Decision** Share one catalogue between BrowserView and ArrangementView. Follow ShowEmptyAreaMenu, AddTrackItems and PlaceNewTrack for labels and placement. Use the standard MenuKit and themed dialog resources from DESIGN.md.

**Rationale** Scanning three trees independently could expose different revisions and block menu opening. The existing preset folders describe device categories and cannot express track insertion anchors.
