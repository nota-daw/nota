# Feature Specification: Bug queue

Branch `codex/1298-bug-queue` · 2026-12-16 · [Issue #1298](https://github.com/nota-daw/nota/issues/1298)

## Nota Context
Repository maintenance only. No application changes.

## User Scenarios & Testing
### US1 — Select work (P1)
A maintainer previews all open bugs. A critical new report outranks an older
approved report, which outranks an ordinary bug. Within a tier the oldest
eligible report goes first. Assigned bugs and work with open PRs are skipped.

### US2 — Delegate safely (P1)
Every half hour eligible reports go to Copilot for reproduction, regression
tests and a draft PR against develop. Review and merge belong to humans.

### Edge Cases
If access is missing, preview only. If a request times out, preserve its
reservation. Flag inconclusive investigations for review without retrying.

## Requirements
### Functional Requirements
- FR1 Include existing and future bugs without an age cutoff. Skip blocked work.
- FR2 Limit starts to ten per Moscow calendar day across all runs.
- FR3 Allow two investigations and reserve room for at most five open agent PRs.
- FR4 Show progress, linked PRs and reports needing human attention.

### Key Entities
A reservation records a bug number and start time. A linked PR ends investigation.

## Success Criteria
### Measurable Outcomes
Replaying the queue issues zero duplicate assignments, an eleventh start is
refused, and preview makes zero writes. No automatic merge is possible.

## Assumptions
Priority comes from labels. Ten counts attempts, including inconclusive ones.
Maintainers can manually classify a blocked report as needing details or unreproducible.

## Nota Compliance Checklist
- [x] AGPL headers required. No runtime dependencies or audio, ABI, UI or smoke changes.
