<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Track template contracts

## Desktop

- Save as Track Template acts on the selected headers. Show folder, new folder, name, Include track content (off) and Copy media into template (on) on each opening. Cancelling leaves the prior revision intact.
- Selected header → Add track → From template inserts after the clicked row in its group, or as last children of a clicked group. Empty track-list space → Add track from template appends at root even with a selection.
- Browser → Track Templates mirrors the same folder paths. Drag a template ID and revision to the visible drop target. Resolve the anchor again at commit. Disable unavailable actions and reject stale entries.
- Use localized, keyboard-accessible standard menus and dialogs. Report unresolved routes together after success. On failure identify the missing resource or invalid operation.

## Application

List returns a metadata tree. Save accepts selection, folder, name, options and optional confirmed replacement revision. Insert accepts entry revision and placement. Success returns new track IDs in order and warnings. Errors distinguish cancellation, stale state, invalid data, missing dependencies, capacity and storage failure. Failed operations leave selection, history, clipboard and project unchanged.

Match external tracks against the pre-insertion snapshot by exact name and type. A unique valid match reconnects. Missing or ambiguous inputs and sends disconnect, their dependent automation is omitted and unresolved main outputs use master. Warn for each fallback. Reject invalid graphs including cycles.

## Engine boundary proposal

Begin, commit and abort a scoped track insertion on the serialized control thread. Use opaque ownership, integer results and existing engine handles under nota_engine.h. Keep handles internal to Nota.Engine. Reject nesting. Dispose aborts unfinished work.

During the scope, direct track creation and hydration to a private graph sharing existing tracks read-only. Only new tracks accept writes. Defer graph publication, latency updates, history and notifications. Never yield to other edits during this scope. Check device counts and state restore results, map all sources, validate graph order and prepare latency compensation. Commit one undoable graph change. Abort releases staged resources without consuming undo or redo. No managed exception crosses the ABI. No changes to existing project-open or clipboard semantics.

Insert may request confirmation for absent external media before starting the edit. Only affirmative consent permits omission. Embedded files and integrity checks remain mandatory.
