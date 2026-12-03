<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Feature Specification: Redesign Nota EQ-8 and Dynamic EQ-8 with Bottom Band/Shape Dock and Pro-Q-Class DSP

**Feature Branch**: `feat/1151-eq-redesign`

**Created**: 2026-12-01

**Status**: Draft

**Issue**: [#1151](https://github.com/nota-daw/nota/issues/1151) (approved)

**Input**: User description: "Redesign Nota EQ-8 and Dynamic EQ-8 with an Ableton-style bottom band and shape selector dock, Studio palette, 700×260 L card (plus XL and Pop-out Window), keeping EQ-8 as a pure 8-band EQ and upgrading Dynamic EQ-8 alongside it with FabFilter Pro-Q-class DSP and workflow."

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [x] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

**Nota docs to keep in mind**:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Select bands and filter shapes from an intuitive bottom dock on both EQ-8 and Dynamic EQ-8 (Priority: P1)

A producer opens `Nota EQ-8` or `Nota Dynamic EQ-8` in the device chain (`700 × 260` L card, `XL` panel above the chain, or floating `DeviceWindow`). Instead of scanning tiny top chips and squeezing shape/channel controls into a cramped side column, all eight band slots (1–8) sit directly below the response graph showing each band's power state, filter shape icon, frequency, channel badge, and (in `Dynamic EQ-8`) dynamic gain activity bar. Directly underneath the eight slots sits an always-accessible shape bar displaying all filter shapes as icons alongside slope, stereo placement (`St / M / S / L / R`), band solo audition, and band annotation access, while the right column focuses cleanly on frequency, gain, Q, and device globals or per-band dynamics.

**Why this priority**: This directly addresses the core usability goal of an intuitive Ableton-inspired bottom band/shape workflow within Nota's card geometry and Studio visual language.

**Independent Test**: Load both `Nota EQ-8` and `Nota Dynamic EQ-8` in `L` (`700 × 260`), `S` (`260 × 260`), `XL`, and Pop-out Window modes; switch bands, toggle band power, and pick shapes/slopes/channels from the bottom dock and verify zero clipped controls and identical sound/param updates.

**Acceptance Scenarios**:

1. **Given** an `EQ-8` or `Dynamic EQ-8` card in `L` (`700 × 260`), **When** the user inspects the body, **Then** the eight band slots and filter-shape icons appear below the frequency graph, all controls fit inside `700 × 260` without clipping, and `Freq`, `Gain`, and `Q` knobs sit cleanly in the right column.
2. **Given** a selected band in the bottom dock, **When** the user clicks any shape icon in the bottom shape bar, **Then** the band changes shape immediately and both the graph curve and the band slot icon update.
3. **Given** either device in `XL` or Pop-out Window, **When** the panel resizes, **Then** the graph expands smoothly to fill the extra space while the bottom dock expands its slot readouts (gain, Q, slope, label) and `Dynamic EQ-8` reveals inline timing sliders.

---

### User Story 2 - Shape sound with Pro-Q-class precision: 10 filter shapes, slopes up to 96 dB/oct + Brickwall, Nyquist-matched Zero Latency, Natural Phase, Linear Phase, and Band Solo (Priority: P1)

An engineer mixing or mastering needs surgical and musical EQ tools comparable to top mastering equalizers: analog-matched minimum phase without high-frequency Nyquist cramping (`Zero Latency`), oversampled `Natural Phase`, phase-coherent `Linear Phase` with automatic latency compensation, expanded gain (`±30 dB`) and Q (`0.025..40`), 10 filter shapes (`Low Cut`, `Low Shelf`, `Bell`, `Notch`, `Band Pass`, `High Shelf`, `High Cut`, `Tilt Shelf`, `Flat Tilt`, `All-Pass`), slopes up to `96 dB/oct` plus `Brickwall` (and variable slopes on shelves and bells), stereo placement (`St / M / S / L / R`) on both `EQ-8` and `Dynamic EQ-8`, Band Split (`M/S` and `L/R`), and Band Solo audition (headphones).

**Why this priority**: Elevating the DSP and filter arsenal is what puts `EQ-8` and `Dynamic EQ-8` in FabFilter Pro-Q's sonic and functional class.

**Independent Test**: Render test tones and noise through each shape, slope (`6..96 dB/oct` + Brickwall), stereo placement (`St/M/S/L/R`), phase mode (`Zero/Natural/Linear`), and Band Solo, verifying finite output, expected attenuation/phase linearity, accurate latency reporting, and full backward compatibility with legacy projects.

**Acceptance Scenarios**:

1. **Given** a 15 kHz bell boost at 44.1 kHz in `Zero Latency` mode, **When** audio is processed, **Then** the boost shape stays symmetrical without severe Nyquist cramping.
2. **Given** `EQ-8` switched to `Linear Phase` (`Low / Med / High / Max`), **When** audio passes through active bands, **Then** phase response remains linear with compensated latency reported to the engine (`PDC`) and zero clicks during parameter changes.
3. **Given** `Dynamic EQ-8` with a band set to `Side` or `Mid` and a `24 dB/oct` or `48 dB/oct` slope, **When** stereo audio is processed, **Then** dynamic filtering acts strictly on the chosen channel component at the selected steepness.
4. **Given** Band Solo enabled on a band, **When** audio plays, **Then** the user auditions the isolated band frequency region (or removed cut content on cut filters) without affecting saved presets.

---

### User Story 3 - Fluid Pro-Q-style on-graph workflow, Dynamic Auto-Threshold, Spectrum Grab, Piano Ruler, Sidechain Collision, and EQ Match (Priority: P2)

Working directly on the response display, a user double-clicks empty space to spawn context-appropriate shapes (cuts/shelves near spectrum edges, bells in the middle), `Ctrl/Cmd+drags` or scrolls for Q, `Shift+drags` for fine adjustments, selects multiple bands simultaneously, zooms the vertical dB display (`±3 / ±6 / ±12 / ±18 / ±30 dB`), snaps frequencies to musical notes on a Piano ruler, grabs resonant peaks directly from the tilted/frozen analyzer (`Spectrum Grab`), views overlapping masking frequencies from a sidechained track (`Collision`), and in `EQ-8` can match spectral balance from a reference signal (`EQ Match`), while in `Dynamic EQ-8` can use effortless `Auto Threshold`, adjustable `Knee`, and `Lookahead`.

**Why this priority**: These workflow accelerators turn raw DSP power into fast, intuitive day-to-day mixing and mastering speed.

**Independent Test**: Verify multi-band graph gestures, vertical dB range scaling, Piano note snapping, Spectrum Grab cut creation, Sidechain Collision rendering, EQ Match band placement as one undo step, and `Dynamic EQ-8` Auto-Threshold engagement on varying input levels.

**Acceptance Scenarios**:

1. **Given** a live or frozen spectrum with a prominent resonant peak, **When** the user hovers and pulls the peak down (`Spectrum Grab`), **Then** an unused band enables as a narrow Bell cut at that peak frequency.
2. **Given** an external sidechain track routed to `EQ-8` or `Dynamic EQ-8` with `Collision` enabled, **When** both tracks play overlapping frequencies, **Then** the analyzer overlays the sidechain spectrum and highlights colliding frequency zones.
3. **Given** a reference spectrum captured via sidechain or snapshot in `EQ-8`, **When** the user runs `EQ Match`, **Then** `EQ-8` places corrective bands in one undoable step to approximate the target spectral balance.
4. **Given** a dynamic band in `Dynamic EQ-8` with `Auto Threshold` active, **When** audio plays across quiet and loud passages, **Then** dynamic gain adapts relative to the band's program level without manual threshold chasing.

---

### User Story 4 - Preserve 100% compatibility with existing projects, factory presets, MCP tools, and Studio themes (Priority: P1)

Existing `.nota` projects, user/factory presets, automation lanes, MIDI learn bindings, band labels/notes, controller pages, and MCP tools referencing `Nota EQ-8` or `Nota Dynamic EQ-8` continue to open and behave accurately without breaking stored settings.

**Why this priority**: Protecting existing user sessions and passing automated smoke and design checks is mandatory for built-in devices.

**Independent Test**: Load legacy `EQ-8` (64-param) and `Dynamic EQ-8` (93-param) projects/presets and run existing analyzer, band-label, glide, XL, MCP, and `DesignTokenCheck` smoke suites.

**Acceptance Scenarios**:

1. **Given** a project saved before this feature with `Slope = 0 / 1 / 2` and `Gain` in `±18 dB`, **When** opened in the updated `EQ-8`, **Then** slopes still map to `12 / 24 / 48 dB/oct` and audio renders transparently.
2. **Given** all four built-in themes (`Studio Dark`, `Studio Light`, `Ember Graphite`, `Ember Paper`), **When** inspecting both cards in `S`, `L`, `XL`, and `DeviceWindow`, **Then** every colour, icon, radius, font, and label passes `DesignTokenCheck`.

---

### Edge Cases

- Switching `Phase Mode` (`Zero Latency` ↔ `Natural Phase` ↔ `Linear Phase`) or `Linear Quality` or `Lookahead` during playback must update track latency (`PDC`) cleanly without stale delay buffer clicks or audio-thread allocation.
- Dragging parameters while in `Linear Phase` must crossfade impulse responses smoothly without zipper noise.
- Bypassing a card, switching all 8 bands off, or running silent audio must preserve auto-sleep / zero-tail behaviour in `Zero Latency` and reset convolution buffers cleanly when idle/waking.
- When all 8 bands are already active and the user double-clicks empty graph space or triggers `Spectrum Grab`, no crash occurs and existing bands remain intact.
- Changing `Solo Band` or display-only analyzer/graph zoom params must not pollute factory presets or A/B sound snapshots.
- Narrowing `S` (`260 × 260`) keeps the card usable with graph, compact 8-band bar, and 4 knobs (`Freq`, `Gain`, `Q`, `Output`).

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Both `Nota EQ-8` (kind 0) and `Nota Dynamic EQ-8` (kind 13) MUST retain 8 bands and remain separate built-in audio effects (`EQ-8` pure EQ without per-band dynamics; `Dynamic EQ-8` dedicated dynamic EQ).
- **FR-002**: In `L` (`700 × 260`), `XL`, and `DeviceWindow`, both devices MUST provide an Ableton-style 2-row bottom dock directly under the graph containing: (a) 8 band selector slots with power toggle, filter-shape glyph, frequency, channel badge, and (for `Dynamic EQ-8`) dynamic gain bar; and (b) a direct filter-shape icon strip, slope selector, channel placement (`St / M / S / L / R`), band solo audition toggle, and band annotation access.
- **FR-003**: Both devices MUST support 10 filter shapes (`Low Cut`, `Low Shelf`, `Bell`, `Notch`, `Band Pass`, `High Shelf`, `High Cut`, `Tilt Shelf`, `Flat Tilt`, `All-Pass`), slopes (`6, 12, 18, 24, 36, 48, 72, 96 dB/oct`, and `Brickwall` on cuts; `6..48 dB/oct` on shelves and bells), Gain `−30..+30 dB`, Q `0.025..40`, and per-band `Stereo / Mid / Side / Left / Right` routing.
- **FR-004**: Both devices MUST implement Nyquist-unwarped analog-matched `Zero Latency` filtering and oversampled `Natural Phase` mode; `Nota EQ-8` MUST additionally implement `Linear Phase` (`Low / Med / High / Max`) reporting exact latency to engine PDC.
- **FR-005**: Both devices MUST provide Band Solo audition (`Solo Band`), Band Split (`Split M/S` and `Split L/R`), selectable graph dB zoom (`±3 / ±6 / ±12 / ±18 / ±30 dB`), smart double-click band placement, multi-band graph selection, Piano ruler with note snap, and a unified 256-point `Pre / Post / Sidechain / Off` spectrum analyzer with Tilt (`0..6 dB/oct`, default `4.5 dB/oct`), Freeze, Peak Hold, Spectrum Grab, and Sidechain Collision highlighting.
- **FR-006**: `Nota EQ-8` MUST additionally provide perceptual Auto-Gain, optional Adaptive Q, clean/warm Character option, and single-undo-step `EQ Match` from a sidechain or captured reference spectrum.
- **FR-007**: `Nota Dynamic EQ-8` MUST additionally provide `Auto Threshold` mode alongside manual threshold, adjustable `Knee`, optional `Lookahead` with PDC latency reporting, and per-band dynamic range `−30..+30 dB` editable both on the panel and on the graph node ring.
- **FR-008**: Existing parameter indices `0..63` (`EQ-8`) and `0..92` (`Dynamic EQ-8`) and legacy slope values (`0=12, 1=24, 2=48`) MUST remain backward compatible via append-only parameter additions.
- **FR-009**: All UI icons, typography, spacing, and colours MUST follow `DESIGN.md` (Studio palette across all 4 themes) and pass `DesignTokenCheck` without hardcoded colour/path/label violations.
- **FR-010**: All real-time DSP paths MUST execute without allocations, locks, or I/O on the audio thread (`AR-6`), and native engine code must pass `clang-format`, strict compiler warnings, and header isolation checks.

### Key Entities

- **Shared EQ Filter Bank**: Reusable native DSP building block supporting 10 filter shapes, Vicanek matched zero-latency coefficients, up to 8-section cascades (`96 dB/oct` + `Brickwall`), and band-solo filtering.
- **Linear Phase Convolution Engine**: Pre-allocated double-buffered FFT overlap-save processor generating zero-phase FIR kernels with smooth crossfade and exact PDC latency.
- **Unified EQ Bottom Dock & Graph View**: Shared UI layer rendering the 8-slot band strip, 10-shape icon bar, interactive multi-select response plot, Piano ruler, Spectrum Grab, and Collision overlay across `S / L / XL / Window`.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: In `L` (`700 × 260`), all 8 band slots, all 10 filter shape buttons, slope, channel, solo, and right-column precision controls render cleanly with zero clipping across all 4 themes.
- **SC-002**: A 15 kHz Bell boost (`+6 dB`, `Q=1.0`) at 44.1 kHz in `Zero Latency` mode deviates from ideal analog magnitude symmetry at 18–20 kHz by less than 1 dB compared to standard bilinear cramping.
- **SC-003**: `Linear Phase` impulse response measurement shows symmetric pre/post ringing and phase linearity, with engine PDC aligning parallel wet/dry paths sample-accurately.
- **SC-004**: `Dynamic EQ-8` supports `Mid/Side/Left/Right` dynamic processing and `Auto Threshold`, responding smoothly across `-40 dBFS` and `-10 dBFS` signals without manual threshold edits.
- **SC-005**: All existing and extended `Nota.SmokeTest` checks (including `EqAnalyzerTests`, `EqLabelTests`, `FilterGlideTests`, `DeviceXlTests`, `DesignTokenCheck`, and MCP `read_eq8` / `read_dynamic_eq`) pass green alongside `./scripts/build.sh`.

## Assumptions

- Existing `Nota Dynamic EQ-8` (`kind 13`) factory presets and project files continue opening identically by defaulting new parameters (`Slope`, `Channel`, `Auto Thresh`, `Knee`, `Phase Mode`, `Lookahead`) to legacy behaviour (`12 dB/oct`, `Stereo`, `Manual Thresh`, `6 dB knee`, `Zero Latency`, `0 ms lookahead`) when absent, while fresh instances default to upgraded defaults where appropriate (e.g., `4.5 dB/oct` analyzer tilt).
- Band count remains 8 across both devices; dynamic band counts (>8) are out of scope.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [x] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [x] No new dependency — reuses existing `nota::math::RealFft`, `nota::dsp::Oversampler`, `nota::dsp::BiquadCascade`, `nota::dsp::SpectrumAnalyzer`
- [x] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), double-buffered FIR swaps, pre-sized buffers
- [x] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); zero JUCE
- [x] Engine readability & architecture gates: `PUBLIC include/` vs `PRIVATE src/` isolation, split `> 400`-line devices into focused files, `NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `clang-format -i`
- [x] Smoke-test impact assessed: extend `tests/Nota.SmokeTest` (`Program.cs`, `EqLabelTests.cs`, `EqAnalyzerTests.cs`, `FilterGlideTests.cs`)
- [x] User-visible change → `CHANGELOG.md` `[Unreleased]` entry and `FEATURES.md` / `nota-docs` planned in final finish phase
- [x] UI change → follows `DESIGN.md` (Studio design language)
