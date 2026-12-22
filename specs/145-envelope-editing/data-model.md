<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Data model: Envelope editing

## Clip ADSR

| Field | Type | Range | Default |
|---|---|---|---|
| attack, decay, release | beats | ≥ 0 | 0 |
| sustain | gain | 0…1 | 1 |
| **attack curve, decay curve, release curve** | float | −1…1 | 0 (straight) |

Rules: a value that is not finite becomes its default. A stage of zero length has curve 0. The identity test
ignores curves. Fitting to a shorter clip keeps curves. A cut clears the release curve of the left piece and the
attack and decay curves of the right. A stage created or lengthened by the split fade is straight.

Project file (format 39): `adsr.attackCurve`, `decayCurve`, `releaseCurve`, each absent when 0.
Migration 38 → 39 changes nothing.

## Automation range move (transient)

Input: points in time order, start, end, limits, levels (0 or ≥ 2), current value.
States: *armed* (press) → *moving* (first change, undo group open) → *committed* | *cancelled*.
A release while armed is a click.

## Live envelope edit (transient)

*idle* → *held* (envelope read at press) → *writing* (group open) → *committed* | *cancelled* |
*lost* (the clip or its envelope changed elsewhere: no more writes).
