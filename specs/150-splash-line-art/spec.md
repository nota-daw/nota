<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Feature Specification: Splash line art

**Feature Branch**: `feat/150-splash-line-art`

**Created**: 2026-12-23

**Status**: Implemented

**Mockup**: [`mockup.html`](mockup.html) — the splash for any version and date, the eight kinds of line, the four holiday pictures, all four themes; agreed 2026-12-23

**Issue**: none — waived by the core maintainer for this feature (constitution § 0).

**Input**: "Look at the About window in [pull request 1461](https://github.com/nota-daw/nota/pull/1461). Prepare new kinds of splash screens based on lines like the ones in that window, just as varied from version to version. Until 10 January the splash should have a Christmas theme. Add gradients to the background."

**Supersedes**: the pictures of [`specs/074-release-splash-art`](../074-release-splash-art/spec.md). Its principles stay: generated from the version, no image files, no release step, theme tokens only, a plain card if the art fails.

## User Scenarios & Testing

### User Story 1 - Each release opens with its own line picture (Priority: P1)

A musician updates Nota and sees a new picture on the splash: thin lines stepping between two
shapes and two colours, clearly related to the About window. It stays the same for that release.

**Independent Test**: render the splash for a range of versions and compare.

**Acceptance Scenarios**:

1. **Given** a version outside the holiday dates, **When** Nota starts twice, **Then** the picture is the same.
2. **Given** two consecutive patch versions, **When** each starts, **Then** they show different kinds of line.
3. **Given** any built-in theme, **When** the splash shows, **Then** the lines and the gradient use that theme's track colours.

### User Story 2 - A holiday picture around the New Year (Priority: P1)

From 15 December to 10 January, both included, the splash shows a fir, baubles, a snowflake or a
garland in the same lines. From 11 January the release's usual picture is back.

**Independent Test**: render the splash for the dates on both sides of each boundary.

**Acceptance Scenarios**:

1. **Given** 15 December or 10 January, **When** Nota starts, **Then** the splash shows a holiday picture.
2. **Given** 14 December or 11 January, **When** Nota starts, **Then** it shows the usual picture.
3. **Given** version 0.64.1 in the season, **When** it starts, **Then** it shows the baubles.

### User Story 3 - The splash stays readable (Priority: P2)

The mark, name, version and progress stay clear of the lines and legible over the gradient.

**Independent Test**: measure text contrast over the gradient for many versions in every theme.

### Edge Cases

- **A version string that is not `MAJOR.MINOR.PATCH`**: still gives a valid picture.
- **A pre-release** (`0.71.0-beta.1`): the same kind of line as its release, with its own details.
- **A wrong computer clock**: the season follows the local date, so the wrong picture may show. Nothing else depends on it.
- **Midnight during launch**: the date is read once, when the splash opens.
- **The art fails**: the plain card from before shows.

## Requirements

- **FR-001**: The splash MUST draw one bundle of thin lines (0.85 px) stepping between shapes, coloured from one of the theme's track colours to another.
- **FR-002**: There MUST be eight kinds: ribbon, string, orbit, filter, weave, ripple, envelope, phase. The version picks the kind, shape, colours, layout and gradient.
- **FR-003**: Consecutive patch versions MUST show different kinds. The next minor version after patch 0–4 MUST too.
- **FR-004**: From 15 December to 10 January by the local date the splash MUST show a holiday picture (fir, baubles, snowflake, garland) picked by the version; 0.64.1 shows the baubles.
- **FR-005**: The ground MUST carry a soft gradient: track colours fading into the panel at no more than 20 %, in one of four shapes.
- **FR-006**: No line may enter the text's area, and the name and version MUST keep at least 4.5:1 in every built-in theme.
- **FR-007**: The art MUST NOT use orange, glow, blur, shadows, images or animation. Orange stays on the mark and the progress bar.
- **FR-008**: The picture MUST be ready at the first paint and add no noticeable delay.
- **FR-009**: Any version and date MUST be renderable without building that version.

## Success Criteria

- **SC-001**: The same version, date and theme give an identical picture every time.
- **SC-002**: 200 versions (0.60.0–0.79.9) give 200 different usual pictures. Holiday pictures may recur between releases; consecutive patches still differ.
- **SC-003**: Every kind draws what the agreed mockup draws.
- **SC-004**: The lowest text contrast across those versions is at least 4.5:1 in each theme.
- **SC-005**: Composing a picture takes under 10 ms.

## Clarifications

### Session 2026-12-23

- Q: How strong should the gradient be? → A: The soft one.
- Q: Which holiday picture for 0.64.1? → A: Baubles.
- Q: When does the season start? → A: 15 December, as proposed in the mockup; the maintainer set the end, 10 January.
- Q: An orange line in the bundle? → A: No; the mockup was agreed with it off.
- Q: Is an issue needed? → A: No, waived by the maintainer.

## Assumptions

- The splash keeps its size (420 × 300), its content and its three layouts.
- After the agreement one detail of the mockup changed: the baubles' outline is now always a true circle.
- The mark is the app's own `BrandMark`, so it follows the About window's version once pull request 1461 merges.
- The About window itself is out of scope.
