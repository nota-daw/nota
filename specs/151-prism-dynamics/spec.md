# Feature Specification — Nota Prism multiband dynamics

**Feature Branch** `feat/prism-dynamics` · **Created** 2026-12-24 · **Issue** [#70](https://github.com/nota-daw/nota/issues/70)
**Mockup**: [mockup.html](mockup.html) — Dynamics, crossovers, band detail, time, spectrum and compact card.
**Input** Producers want direct three-band control and an aggressive, easy-to-find OTT sound.

## Nota Context

The same Prism effect must serve both subtle mix processing and sound design. Keep the existing sound of saved projects and the Studio device card sizes. Follow [Design](../../DESIGN.md) and [Contributing](../../CONTRIBUTING.md).

## User Scenarios & Testing

### User Story 1 — Set dynamics across bands (P1)

A producer needs to balance transients against tails without leaving the main page.
Test by loading Prism on a bus and adjusting each row independently.

1. For High, Mid and Low, drag a threshold handle sideways. Only the corresponding threshold moves, and handles stay separated and movable even when both thresholds meet. Adjust Below ratio, Above ratio, Band gain and crossovers directly with rotary knobs (or drag vertically inside a range region). The visual fill responds and the value is readable.
2. Drag either crossover in the small spectrum or turn its crossover knob. The frequency and the split in Spectrum follow. Select or solo one band and check its input, output and signed change.
3. Switch to two bands, then one. Unused controls become unavailable and the middle band remains editable.

### User Story 2 — Start with OTT (P1)

Finding a strong sound quickly matters for sound design. Search for OTT, load the factory preset and compare quiet and loud passages with the original signal.

1. Quiet components rise and loud components are compressed across all three bands. Soft clipping is on. The preset is distinct from Upward Squash.
2. Reduce Upward or Downward independently, adjust Depth and Time, then return them to 100%. The original per-band values and sound return. Input, Dry/wet and Output are separate controls.

### User Story 3 — Refine and recall (P2)

For detailed edits, use the transfer curve, times, sidechain and spectrum. Save, reopen and compare the result. Old projects, existing presets, automation and the compact view must keep working.

### Edge Cases

Silence stays silent. Extreme ratios, near-coincident thresholds, narrow bands, capture loss and invalid typed values must keep controls usable. Switching band count must never leave the audible band muted by an unavailable solo.

## Requirements

### Functional Requirements

- FR-01 Show all three rows in descending frequency order. Expose per-band bypass (on/off), solo, both thresholds, inline rotary ratio and gain knobs, below enable, live stereo L/R (or M/S) meters, peak hold, Delta audition, crossover knobs and draggable crossover lines on Dynamics, plus a horizontal stereo output meter above the Input / Dry-wet / Output strip. Keep per-band bypass and solo accessible on Band detail, Time and Spectrum, with crossover band-count selection on Spectrum and Compact.
- FR-02 Use rotary knobs for ratios, gains, crossovers, band detail, timing, lookahead and stereo link (no horizontal slider bars). Keep bookend threshold handles separated even when touching, with drag-direction unsticking, and allow dragging the open middle window between thresholds to slide both together while preserving their gap. Vertical drag inside either range region matches the rotary knobs (up increases Below lift or Above compression; down on the left expands). Support fine motion, reset, typed entry and automation gestures.
- FR-03 Ship a searchable OTT preset using the stereo-power OTT detector mode (88.3 Hz / 2.5 kHz LR4, 10 ms stereo RMS, fast-rise / smooth multiplicative-decay linear-amplitude envelope, Depth-scaled pre/post band weights, 2-sample detector sync, uniform +36 dB upward ceiling for even reverb-tail decay, linked stereo). Preserve all old presets.
- FR-04 Provide independent Depth, Time, Upward and Downward macros alongside input trim, mix, output and Depth scale. Changes must preserve the underlying band edits.
- FR-05 Retain the detailed curve, knee, floor, attack, release, automatic release, 3-way detector (`Peak` / `OTT` 10 ms stereo-power envelope / `RMS`), independent Above/Below envelopes, sliding-window Lookahead, Stereo Link, Mid/Side with Low-Side upward suppression, Feedback mode, makeup, 2× oversampled soft clipping, spectrum with live band activity, compact view and project recall.

### Key Entities

A Prism instance owns global settings, two band splits and three groups of band settings. A preset recalls sound settings independently of card size.

## Success Criteria

- SC-01 All six thresholds and six ratios plus both crossovers are adjustable from one page in the 700 × 260 card.
- SC-02 On steady signals well inside each band, OTT lifts a quiet input and attenuates a loud input by at least 6 dB each. Silence and all measured outputs remain finite.
- SC-03 Returning each macro to its default restores the original response. Project recall preserves the saved settings and existing automation targets.

## Assumptions

The standard initial preset stays gentle. OTT is optional. Depth displays the existing Amount control. Time ranges from 20% to 500%. Upward scales lifting only, leaving expansion available. The small spectrum supplements the full Spectrum page.
