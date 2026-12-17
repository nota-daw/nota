<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug Fix: Confirm insertion without missing media

- **Slug**: template-missing-media
- **Fixed**: 2026-12-17
- **Assessment**: ./assessment.md
- **Status**: applied

## Summary
Ask once before omitting unavailable external media.

## Changes
The template store validates the document and gathers absent external files. The desktop controller offers Cancel and Continue with a scrollable list. After confirmation the store checks the project, revision and files again. Only the detached insertion document loses unavailable clips, takes, audio slots and sample assignments.

## Tests Added or Updated
TrackTemplateTests covers cancellation, mixed availability, all files missing, undo and reinsertion after restoring originals.

## Local Verification
The Release build and focused tests passed.

## Deviations from Assessment
None.

## Follow-ups
Confirm the Windows drag interaction during the final feature review.
