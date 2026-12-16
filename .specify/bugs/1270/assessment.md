<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Articulation editor keyboard access

- Slug 1270
- Created 2026-12-15
- Source https://github.com/nota-daw/nota/pull/1270 (github.com, allowlisted), issue #1266
- Verdict valid
- Severity high because compact keyboard navigation is blocked

## Report and symptom

Greptile threads 4918185727 and 4918185742 report an unreachable list switch and an unwanted commit after Escape.

## Reproduction

1. At minimum width, focus MapLibrary by keyboard and switch lists.
2. Tab into a MIDI or timing field, edit while help is open, press Escape and leave the field. The original value should remain.

## Suspected code paths and root cause

High confidence. NotaTheme.axaml disables focus and tab stops on ToggleButton. ArticulationEditorLayout.Help handles Escape before ArticulationMapManager.Keys can reset the text, so blur commits the draft.

## Proposed remediation

Override focus locally in ArticulationEditorLayout.cs and allow Escape through to field handlers. Cover both paths in ArticulationEditorChecks.cs.

## Risks and open questions

Keep other toggles unchanged and verify help still closes. No outstanding questions.
