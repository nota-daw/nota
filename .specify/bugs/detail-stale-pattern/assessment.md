# Bug Assessment · Stale Pattern after track selection

- **Slug** detail-stale-pattern
- **Created** 2026-12-14
- **Source** [Pattern survives cleared editor state](https://github.com/nota-daw/nota/pull/1271#discussion_r4918582898)
- **Verdict** valid
- **Severity** high

## Report

Greptile identified a mounted Pattern grid after its backing editor state had been cleared in #1271 (Refs #1247).

## Symptom

Selecting the track header leaves the grid mounted. The base shows the empty Clip tab or the first MIDI clip in Track mode.

## Reproduction

1. Select a MIDI clip on the Devices tab in Arrangement.
2. Open Pattern directly and click the same track header.
3. Repeat with Track mode enabled. Both checks fail on 7b54122f and pass on 757cd1c9.

## Suspected Code Paths

- `src/managed/Nota.App/Shell/DetailHost.cs` captures visibility before reset.
- `src/managed/Nota.Presentation/Detail/DetailDecision.cs` keeps a visible editor.

## Root Cause Hypothesis

High confidence. A standalone Pattern belongs to no surviving editor. The stale visibility flag suppresses the Track mode fallback and requests Keep despite reset.

## Proposed Remediation

**Preferred** Compute visibility only for surviving editors. Use this fact for both fallback discovery and the decision.

**Files likely to change**

- `src/managed/Nota.App/Shell/DetailHost.cs`
- `tests/Nota.ModularUiTest/DetailSelectionChecks.cs`

**Tests to add or update**

Exercise the actual host in both modes and verify the resulting content and target.

## Risks & Considerations

Preserve an existing same-track editor when no reset occurs. No API, persistence or engine changes.
