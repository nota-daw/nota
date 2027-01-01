<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Implementation plan for track templates

**Git branch** develop · **Spec Kit feature** 164-track-templates · 2026-12-16
[Issue #1290](https://github.com/nota-daw/nota/issues/1290) · [Specification](spec.md)

## Summary

Save an ordered track selection into a per-user library. Restore it additively into the current song through one validated graph edit. All insertion surfaces use the same catalogue and workflow. The project file format stays unchanged.

## Nota guidance

Follow [architecture](../../ARCHITECTURE.md), [Studio design](../../DESIGN.md), [contribution rules](../../CONTRIBUTING.md) and the [managed engine boundary](../129-managed-engine-library/plan.md).

## Technical Context

- Desktop on Windows, macOS and Linux. C++20, pure C ABI, .NET 10 and Avalonia. Use existing dependencies only.
- Store under the NotaPaths user data root in TrackTemplates. Honour NOTA_DATA_DIR. Separate catalogue metadata from media so opening a menu never reads audio.
- Scale from one track to the engine's existing limits. Validate capacity before insertion. Stream large copies and deduplicate by content within each revision.
- Audio-thread impact under AR-4 through AR-7 and AR-9: no new callback work, locks, allocation or I/O. Capture stable state on the serialized control thread. Perform file work on workers with pinned source lifetimes. Restore devices on their required control thread. Publish one graph per successful insert, zero for failure. Leave transport, tempo and existing Session scenes untouched.
- Verify shared engine and storage behaviour through unit, native and smoke tests, including rendered playback. Exercise UI behaviour headlessly in all four themes. Reserve manual Windows checks for restart, physical drag, both insertion menus, Explorer and deletion. See the [verification matrix](quickstart.md#verification-matrix) for the agreed coverage and evidence.

## Constitution Check

| Gate | Before research | After design |
| --- | --- | --- |
| Issue and scope (0, V, VII) | Open #1290, clarified spec | Single local feature. Agree tasks before code |
| Audio and boundaries (I, II, VIII) | Structural edit requires isolation | Candidate graph, pure ABI, focused capabilities, no exceptions to AR rules |
| Licensing (III) | Existing stack | Standard headers, no new packages |
| Verification and docs (IV, VI, IX) | Engine and UI gates apply | Tests, formatting, docs and convergence required before submission |

Design review passes both checks. Build and runtime gates remain to be executed during implementation.

## Project Structure

### Documentation

[Research](research.md) · [Data model](data-model.md) · [Contracts](contracts/track-templates.md) · [Validation](quickstart.md). Task breakdown follows in the tasks phase.

### Source code

1. In src/native/nota.engine/modules/engine/src/tracks, isolate selection expansion and candidate insertion from TrackLifecycle.cpp. First prove successful commit and abort with a populated redo stack. Add the narrow ABI under modules/c_abi and cover it with smoke tests. Bind only in src/managed/Nota.Engine/Interop and expose a scoped operation through TrackCollection.
2. Under src/managed/Nota.Application add template workflow ports and pure routing, placement and naming policies. Under Nota.Infrastructure/Persistence extract small shared track readers and writers from ProjectService with project round-trip regression tests. Keep the template schema, migrations, strict restore and storage separate. Inject focused capabilities in the desktop composition root.
3. Capture eligible tracks and resolve media before replacing a catalogue entry. On insertion load and verify dependencies first, then recheck project identity, destination revision and placement. Abort a stale request without modifying either song. Build all track identities before restoring relationships. Apply the [transaction contract](contracts/track-templates.md).
4. In Nota.Presentation own catalogue and dialog state. In Nota.App use thin BrowserView and ArrangementView adapters, typed drag data, localized strings and shared menu builders. Refresh all surfaces after save. Keep large view files within desktop architecture limits by extracting focused collaborators.
5. Extend tests/Nota.UnitTests and tests/Nota.SmokeTest. Update CHANGELOG.md under Unreleased, FEATURES.md and the manual via the applicable Nota skills. No new key binding. Run convergence after tasks and implementation.

## Complexity Tracking

The main risk is accidental publication during multi-pass restore. Prove isolation before UI work. If any setter bypasses staging, isolate its writes and add a failure test before enabling that path. No architecture exemptions proposed.

Reuse the effects preset flyout, confirmation and platform reveal command. Resolve the current revision through the store. Serialize deletion with replacement under the catalogue writer lock and refresh the shared tree.

Reflect catalogue folders in generated storage directories. Migrate legacy flat entries under the writer lock. Check the snapshot before removing a subtree and refresh the shared Browser and menu model.
