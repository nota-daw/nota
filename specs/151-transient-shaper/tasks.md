---

description: "Task list for Nota Transient (specs/151, issue #670)"
---

# Tasks: Nota Transient — a built-in transient shaper

**Input**: Design documents from `specs/151-transient-shaper/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md),
[mockup.html](mockup.html)

**Tests**: included — the spec's success criteria are numbers (SC-001…SC-009) that only tests can
check, and the constitution requires the smoke test to cover new engine behaviour.

**Organization**: grouped by user story; each story is testable on its own once Phase 2 is done.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: US1…US4 from spec.md

---

## Phase 1: Setup

**Purpose**: the device's home and its kind.

- [X] T001 Create `src/native/nota.engine/modules/devices/src/effects/transient/` and add `src/effects/transient/Transient.cpp` to `NOTA_DEVICES_SOURCES` in `src/native/nota.engine/modules/devices/CMakeLists.txt`
- [X] T002 [P] Add `Transient = 31` to `AudioEffectKind` in `src/native/nota.engine/modules/devices/include/nota/devices/DeviceIds.h` and `{31, "transient"}` to the slug table in `src/native/nota.engine/modules/devices/src/DeviceIds.cpp` (research R1)

---

## Phase 2: Foundational (blocking)

**Purpose**: a registered device with its 13 parameters that passes audio through, and the
catalog entries that let the app insert it. No shaping yet.

**⚠️ No user story work starts before this phase is done.**

- [X] T003 Write `src/native/nota.engine/modules/devices/src/effects/transient/TransientParams.h`: the `Param` enum in the exact order of `contracts/parameters.md` (Attack … View, `Count`), names, min, max, defaults and step counts, plus helpers for the discrete params (Focus, Key Slope, Listen, Clip, View)
- [X] T004 Write `src/native/nota.engine/modules/devices/src/effects/transient/Transient.h` and `Transient.cpp`: `class Transient : public Device` with `builtinKind() = 31`, `displayName() = "Nota Transient"`, the param interface (`paramCount/paramName/paramMin/paramMax/getParam/setParam` over `std::atomic<float>`, values clamped and discrete ones rounded), `deviceText(id)` formatting per `contracts/parameters.md`, `latencySamples() = 0`, the sidechain members and overrides (`acceptsSidechain`, `setSidechain`, source track id) copied from `Compressor.h`, `setSampleRate`, and a `process` that applies only Dry/Wet for now (depends on T001, T003)
- [X] T005 Register `regFx(AudioEffectKind::Transient, [] { return std::make_shared<Transient>(); });` in `src/native/nota.engine/modules/devices/src/Registration.cpp` (depends on T002, T004)
- [X] T006 [P] Extend `src/native/nota.engine/tests/devices/test_devices.cpp`: `audioEffectKindFromSlug("transient") == 31` and `DeviceRegistry::createChainEffect(31) != nullptr` (depends on T005)
- [X] T007 [P] Add the Nota Transient entry (`AudioEffect`, kind 31, sub text, semantic descriptor: role, aliases such as "transient shaper", "transient designer", "attack", "punch", character, task) to `src/managed/Nota.Application/Palette/BuiltinDeviceCatalog.cs` and put kind 31 under Dynamics in `src/managed/Nota.Application/Palette/DeviceCategories.cs`
- [X] T008 [P] Add `new(FocusSection.Audio, 31, "transient")` to `src/managed/Nota.Application/Controllers/DevicePageCatalog.cs` and `builtin:fx:transient` pages (Main: Attack, Sustain, Speed, Release, Gain, Dry/Wet, Split, Key HP) to `src/managed/Nota.Application/Controllers/DevicePages.json`
- [X] T009 [P] Add kind 31 / "Nota Transient" to the name maps: `(31, "Nota Transient")` in `src/managed/Nota.Mcp/Tools/DeviceTools.cs`, `[31] = "Nota Transient"` in `src/managed/Nota.Infrastructure/Audition/PresetAudition.cs`, `"Nota Transient"` in `RackDeviceNames` in `src/managed/Nota.App/DeviceCards/Rack/RackCardView.cs`, and `[31] = ["Attack", "Sustain", "Dry/Wet"]` in `src/managed/Nota.Presentation/Racks/RackKeyParams.cs`
- [X] T010 [P] Raise the `AudioEffect` count from 31 to 32 (comment: + Nota Transient, specs/151) in `tests/Nota.SmokeTest/DesignTokenCheck.Browser.cs`

**Checkpoint**: kind 31 builds, registers, appears in the browser and passes audio through.

---

## Phase 3: User Story 1 — Make a sound punchier or softer (P1) 🎯 MVP

**Goal**: level-independent Attack / Sustain shaping on the whole signal, with Gain, Clip and
Dry/Wet (FR-002, FR-003, FR-006, FR-007).

**Independent Test**: a drum loop through the device; Attack and Sustain change the hits and tails
by the same amount at two input levels 20 dB apart (SC-001, SC-002, SC-004, SC-005).

### Tests for User Story 1

> Write first; they must fail before T013–T016.

- [X] T011 [P] [US1] Create `src/native/nota.engine/tests/devices/test_devices_transient.cpp` and register `nota_add_catch2_test(catch2_test_devices_transient …)` in `src/native/nota.engine/tests/devices/CMakeLists.txt`: synthetic identical hits at 48 kHz; check SC-001 (Attack +50 % raises the peak ≥ 3 dB, level 200 ms after the onset moves < 0.5 dB; Sustain −50 % lowers that tail ≥ 3 dB, peak moves < 0.5 dB), SC-002 (same gain within 0.5 dB at levels 20 dB apart), SC-003 for Focus Full (neutral settings and Dry/Wet 0 return the input), SC-004 (Clip on, Attack +100 % on a −1 dBFS loop: no sample above 1.0), SC-005 (latency 0, output aligned with input), silence adds no gain change
- [X] T012 [P] [US1] Create `tests/Nota.SmokeTest/TransientTests.cs` (mirror `ShifterTests.cs`) and call it from both run sites in `tests/Nota.SmokeTest/Program.cs`: kind 31 inserts on an audio track, 13 parameters, a value round-trips and survives `Tracks.Duplicate`, a drum loop renders finite and non-silent, Attack +50 % raises the rendered peak

### Implementation for User Story 1

- [X] T013 [US1] Write `src/native/nota.engine/modules/devices/src/effects/transient/TransientDetector.h`: the attack pair and sustain pair of one-pole followers on a linear level (research R2), the dB differences `Da` and `Ds`, the −100 dBFS floor, the −60…−70 dBFS soft gate, the gain law `Attack/100·Da + Sustain/100·Ds` clamped to ±24 dB, the ~0.5 ms gain smoothing, `reset()`; allocation-free, `FastMath` for per-sample dB
- [X] T014 [US1] Implement shaping in `Transient.cpp`: detector on `max(|L|, |R|)` of the input, one linked gain for both channels, Gain and Dry/Wet through `dsp::BlockRamp`, the Clip curve of research R5 after Gain, Dry/Wet last (depends on T013)
- [X] T015 [US1] Add sleep and wake in `Transient.h` / `Transient.cpp`: `hasTail() = true`, `isIdle()` after a quiet hangover with the gain settled at 0 dB, `wake()` resets the followers so a restart or un-bypass has no burst (depends on T014)
- [X] T016 [US1] Tune the follower constants in `TransientDetector.h` until T011 passes; run `clang-format -i` on the new native files (depends on T014)

**Checkpoint**: the MVP — the device shapes sound correctly (generic card for now).

---

## Phase 4: User Story 2 — See what the shaper is doing (P1)

**Goal**: the agreed card: L Shape tab with the graph, Attack / Sustain beside it, the live line,
the read-out and the output strip; the S card (FR-008 Shape half, FR-009, FR-010).

**Independent Test**: play a loop; the graph draws the gain change; dragging it moves Attack or
Sustain; S and L both show every value in both themes.

### Tests for User Story 2

- [X] T017 [P] [US2] Add a telemetry test to `src/native/nota.engine/tests/devices/test_devices_transient.cpp`: `scopeRead` returns `kScope + 4·kEnvN + kKeyN` values, the attack ring is positive at onsets with Attack +, the sustain ring negative in tails with Sustain −, all values finite
- [X] T018 [P] [US2] Create `tests/Nota.ModularUiTest/TransientCardChecks.cs` and hook it in `tests/Nota.ModularUiTest/DeviceTabsChecks.cs` (as `CheckShifter` is): the card builds at L and S in Studio Dark and Studio Light, the Shape tab fits 260 tall with no clipped row, no parameter index is bound twice, the bypassed card keeps its layout

### Implementation for User Story 2

- [X] T019 [US2] Publish telemetry in `Transient.h` / `Transient.cpp` per `contracts/telemetry.md`: the `S_*` scalars, the four `kEnvN` rings at 1 ms per point (input max, input min, attack dB, sustain dB), the `kKeyN` key ring, atomic write indices, `scopeRead` copying oldest → newest (depends on T014)
- [X] T020 [P] [US2] Write `TransientShapeView` in `src/managed/Nota.App/Controls/TransientViews.cs`: input min / max per point in ink 3, the gain line (attack + sustain) in `Accent`, dashed 0 dB, ±12 dB scale on the right, "No input" empty state, vertical drag routed to Attack or Sustain per `contracts/telemetry.md` with `GestureBegin` / `GestureEnd` / value events, `IValueHandles` for ⌥-click entry, tooltip naming both gestures; through `NotaGraph` and palette slots only (DESIGN.md)
- [X] T021 [US2] Write `src/managed/Nota.App/DeviceCards/Bodies/TransientDeviceBody.cs` (mirror `CompressorDeviceBody`): `Width 700`, `WidthFor` / `HeaderAccessory` via `CardLayout`, `FullBleed`, subtitle "Transient shaper"; L = `CardLayout.Large(["Shape", "Key"], …)` with the Shape view (`TransientShapeView` + `KnobColumn(Attack, Sustain)`), the Shape right panel head "Detector" with Speed and Release rows and the most boost / most cut `ReadoutBox`, tab-bar extras "Attack ±x dB · Sustain ±y dB", `CardLayout.Output(Clip switch, Dry/Wet 44, Gain)`; the Key tab as a placeholder until T029; S = `CardLayout.Mini(shape view, null, Attack, Sustain, Gain, Dry/Wet)`; every control bound through `ctx.EditEffect(index)` (automation, MIDI learn, ⌥-click, undo); one `ctx.AddDeviceRefresher` reading `ReadScope` (depends on T019, T020)
- [X] T022 [US2] Register `[31] = new TransientDeviceBody()` in `src/managed/Nota.App/DeviceCards/DeviceCardFactory.cs` (depends on T021)
- [X] T023 [P] [US2] Add the card's `device.transient.*` strings (tooltips, titles, read-out labels, empty state) to `src/managed/Nota.Application/Localization/en.json`, in sentence case
- [X] T024 [P] [US2] Add rows for `TransientDeviceBody`, `TransientShapeView` and `TransientKeyView` to `tests/Nota.ArchitectureTests/Inventory/devices.tsv` and `tests/Nota.ArchitectureTests/Inventory/shared.tsv`, in the format of the Shifter rows

**Checkpoint**: US1 + US2 — the device works and looks like the mockup's Shape tab and S card.

---

## Phase 5: User Story 3 — Shape only part of the sound (P2)

**Goal**: Focus Low / High with Split, the key high-pass and slope, Listen, and a key from another
track, with the Key tab (FR-004, FR-005, FR-008 Key half).

**Independent Test**: Focus Low leaves highs untouched; a key high-pass stops a sub-bass from
triggering; another track's hits drive this track's gain.

### Tests for User Story 3

- [X] T025 [P] [US3] Extend `src/native/nota.engine/tests/devices/test_devices_transient.cpp`: SC-003 in Focus Low and High, SC-006 (Focus Low 150 Hz, Attack +100 %: content above 1 kHz within 0.5 dB), SC-007 (Key HP 200 Hz: a 50 Hz burst gives < 0.5 dB of gain), Listen outputs the filtered key, a sidechain buffer drives the gain, a cleared sidechain falls back to the input
- [X] T026 [P] [US3] Extend `tests/Nota.ModularUiTest/TransientCardChecks.cs`: the Key tab at L in both themes, Split shown inactive at Focus Full and active at Low

### Implementation for User Story 3

- [X] T027 [US3] Add the Focus split to `Transient.cpp` per research R3 (revised): an LR4 low / high pair at Split per channel (`dsp::Lr4Splitter`), the gain on one band, dry = low + high, Focus Full runs no filters, a one-block cross-fade when Focus changes (depends on T014)
- [X] T028 [US3] Add the key path to `Transient.cpp` per research R4: the sidechain buffer when routed and arriving, else the input; Key HP per channel as one (12 dB/oct) or two (24 dB/oct) `SvfFilter` high-pass stages, 20 Hz = bypassed; Listen outputs the filtered key; `S_ExtKey` and `S_KeyPk` published (depends on T019)
- [X] T029 [P] [US3] Write `TransientKeyView` in `src/managed/Nota.App/Controls/TransientViews.cs`: the key spectrum from the key ring, the high-pass curve for the current slope, one draggable point (orange) with its value label, Listen state, gesture events and `IValueHandles` like `CompKeyView`
- [X] T030 [US3] Finish `TransientDeviceBody.cs`: Focus segments (Full / Low / High) and the Split row (inactive at Full via `Inactive.Set`) under a `Rule` in the Detector panel; the Key tab view (`TransientKeyView`) and its right panel: head "Key" with the Listen switch, Source (`SidechainSourcePicker`), `Rule`, Key HP row, Slope segments (depends on T021, T029)
- [X] T031 [P] [US3] Name Nota Transient among the devices that take a key in the `get_device_sidechain` / `set_device_sidechain` descriptions in `src/managed/Nota.Mcp/Tools/DeviceTools.cs`, and add kind 31 to any kind list in `tests/Nota.SmokeTest/SidechainPartTests.cs` that enumerates keyed audio effects

**Checkpoint**: US1–US3 — every control on the mockup works.

---

## Phase 6: User Story 4 — Start from a preset, recall, automate (P2)

**Goal**: 16 factory presets, recall and automation proven, the MCP profile, read method and skill
(FR-011, FR-012, FR-013).

**Independent Test**: load every preset; save and reopen; automate Attack; describe, read and set
the device over MCP.

### Tests for User Story 4

- [X] T032 [P] [US4] Extend `tests/Nota.SmokeTest/TransientTests.cs`: every kind-31 factory preset loads and renders finite, non-silent audio (SC-008); every parameter and the key source survive a project save and reload; an automation lane on Attack plays with no sample-to-sample jump above a click bound; the MCP profile read returns every readout of `contracts/mcp.md` and a `set_device_params` raw edit changes the parameter

### Implementation for User Story 4

- [X] T033 [P] [US4] Add `Section("Transient")` with the 16 presets of research R9 (`Fx("transient", 31, "Punchy kick", …)`, values in the parameters' units, View never set) to `src/managed/Nota.Infrastructure/Persistence/FactoryPresetCatalog.cs`
- [X] T034 [P] [US4] Write `src/managed/Nota.Mcp/Devices/Profiles/nota-transient.json` per `contracts/mcp.md`
- [X] T035 [US4] Add the `[ProfileRead(ProfileFamily.Audio, 31, "nota-transient")]` method to `src/managed/Nota.Mcp/Tools/DeviceTools.cs`: read the parameters and telemetry, return the readouts of `contracts/mcp.md` with the one-line summary (depends on T019, T034)
- [X] T036 [P] [US4] Write `src/managed/Nota.Mcp/Devices/Skills/nota-transient/SKILL.md` (front matter like `nota-compressor`, targets kind 31) and check it is picked up the way the other device skills are (csproj / bundling)

**Checkpoint**: all four stories done.

---

## Phase 7: Manual test (user)

**Purpose**: the user tries Nota Transient in the app before the polish and PR gates. Phase 8
does not start until the user reports back.

- [X] T037 Build the engine and the app so the user can start it with `scripts/run.ps1` (or `scripts/run.sh`); tell the user it is ready to try
- [X] T038 The user runs quickstart.md § 5 in the app (steps 1–6: shaping, the graph and its drag, Focus and Key, presets and S / L, save / reopen / automation, MCP) and reports what works and what does not; wait for the report
- [X] T039 Fix every problem the manual test found (with a test where one can catch it), then repeat T037–T038 until the user reports it fine

**Checkpoint**: the user has tried the feature and is happy with it.

### Amendment from the manual test: Rise and Lookahead (research R10)

The user reported the first test fine and asked for an attack ramp control (2026-12-25).

- [X] T051 [US1] Append `Rise` (0–20 ms, default 0) and `Lookahead` (0 / 1, default 0) to `TransientParams.h`; in `TransientDetector.h` move the attack gain away from 0 dB with a time constant of Rise / 3 (Rise 0 = the existing 0.25 ms smoothing, unchanged output); in `Transient.h` / `Transient.cpp` add the 20 ms delay lines (sound, attack gain, sustain gain) sized in `setSampleRate`, both gain parts delayed 20 ms with a pre-ramp that looks Rise ahead so a coming boost or cut is in on the hit's first sample, Listen through the same delay, `latencySamples()` = 20 ms in samples with Lookahead on, the rings recording the delayed input and applied gains, and Rise / Lookahead in the summary text
- [X] T052 [US1] Tests in `src/native/nota.engine/tests/devices/test_devices_transient.cpp` per SC-005 and SC-010: Rise 0 output equals the output with Rise never set; Rise 10 ms moves the boost peak later and still boosts; Lookahead reports 20 ms and at neutral settings returns the input delayed by exactly that; Lookahead with Rise 10 ms has the boost ≥ 90 % in on the hit's first sample; Lookahead off reports 0
- [X] T053 [US2] Card in `src/managed/Nota.App/DeviceCards/Bodies/TransientDeviceBody.cs`: a Rise row under Speed in the Detector panel and a Lookahead switch in its title bar, with a tooltip (en.json) that says exactly what the switch does: the 20 ms delay, the attack ramp starting Rise early, sustain and timing unchanged, the latency compensated on the other tracks and heard when playing live
- [X] T054 [P] [US2] Extend `tests/Nota.ModularUiTest/TransientCardChecks.cs`: Rise and Lookahead shown once on the L Detector panel, still fitting the 260-high card
- [X] T055 [P] [US4] MCP and skill: describe Rise and Lookahead in the read method's description (`src/managed/Nota.Mcp/Tools/DeviceTools.cs`) and in `src/managed/Nota.Mcp/Devices/Skills/nota-transient/SKILL.md`; regenerate `Devices/Profiles/nota-transient.json` with `--device-profiles`
- [X] T056 [P] [US4] `tests/Nota.SmokeTest/TransientTests.cs`: 15 parameters; Rise and Lookahead survive save and reload; Lookahead on changes the track's reported latency to 20 ms
- [X] T057 Rerun the engine, smoke, UI and MCP checks, build the app, and hand back to T038 for the retest

---

## Phase 8: Polish & cross-cutting

- [X] T040 [P] Add the `Added` entry for Nota Transient (#670) to `CHANGELOG.md` `[Unreleased]`
- [X] T041 [P] Add the Nota Transient bullet to `FEATURES.md` → Built-in devices → audio effects with the `nota-features` skill (controls, tabs, sizes, preset count, MCP)
- [X] T042 Run `clang-format -i` on every new or changed C/C++ file; build `nota_devices nota_engine` with `NOTA_STRICT_WARNINGS_AS_ERRORS=ON`; keep each new native file under 400 lines
- [X] T043 Run the architecture check on the changed files: `dotnet run --project tests/Nota.ArchitectureTests -c Release -- --check`
- [X] T044 Run quickstart.md sections 1–4 (section 5 was the manual test of Phase 7)

### Nota closing tasks *(PR gates)*

- [ ] T045 Run `scripts/build-win.ps1` (or `scripts/build.sh` / `scripts/build-linux.sh`) until native + managed + smoke test are green
- [X] T046 AGPL-3.0-only SPDX two-line header on every new source file (TransientParams.h, TransientDetector.h, Transient.h, Transient.cpp, test_devices_transient.cpp, TransientViews.cs, TransientDeviceBody.cs, TransientTests.cs, TransientCardChecks.cs)
- [X] T047 New dependency: N/A (none added)
- [X] T048 `CHANGELOG.md` `[Unreleased]` entry: covered by T040
- [X] T049 FEATURES.md: covered by T041; user manual (`nota-docs`): follow-up after the feature is in, not in this PR; shortcuts: N/A (no new key)
- [X] T050 Engine behaviour change covered in `tests/Nota.SmokeTest`: T012 and T032

---

## Dependencies & Execution Order

### Phase dependencies

- **Setup (1)** → **Foundational (2)** → user stories. Phase 2 blocks every story.
- **US1 (3)** first: it is the MVP and the DSP the others build on.
- **US2 (4)** needs T014 (shaping) for meaningful telemetry; its card work (T020, T023, T024) can
  start in parallel with US1.
- **US3 (5)** needs T014 (DSP) and T021 (card) for its card task T030; its DSP tasks (T027, T028)
  only need US1.
- **US4 (6)** needs T019 for the MCP read; presets (T033) and profile (T034) can start any time
  after Phase 2.
- **Manual test (7)** after the stories: the user tries the feature in the app.
- **Polish (8)** only after the user reports the manual test fine.

### Within a story

Tests first (they fail), then the native work, then the managed work that reads it.
`Transient.cpp` is touched by T004, T014, T015, T019, T027, T028 — those run in that order, never
in parallel. `TransientDeviceBody.cs` (T021, T030) and `TransientViews.cs` (T020, T029) likewise.

### Parallel opportunities

- Phase 2: T006–T010 together once T005 is in.
- US1: T011 and T012 together.
- US2: T017, T018, T020, T023, T024 together; T019 alongside them (native file).
- US3: T025, T026, T029, T031 together.
- US4: T032, T033, T034, T036 together.

---

## Parallel Example: User Story 2

```text
Task: "Telemetry test in src/native/nota.engine/tests/devices/test_devices_transient.cpp"   (T017)
Task: "Card checks in tests/Nota.ModularUiTest/TransientCardChecks.cs"                      (T018)
Task: "TransientShapeView in src/managed/Nota.App/Controls/TransientViews.cs"               (T020)
Task: "device.transient.* strings in src/managed/Nota.Application/Localization/en.json"     (T023)
Task: "Inventory rows in tests/Nota.ArchitectureTests/Inventory/*.tsv"                      (T024)
```

---

## Implementation Strategy

### MVP first (User Story 1)

1. Phases 1 and 2 → the device exists and passes audio.
2. Phase 3 → it shapes, proven by T011 / T012. Stop and check.

### Incremental delivery

1. + US2 → the card matches the mockup's Shape tab and S size.
2. + US3 → Focus and Key; every mockup control works.
3. + US4 → presets, recall, MCP.
4. Manual test → the user tries it in the app; fixes until it is fine.
5. Polish and gates → one PR for #670.

---

## Notes

- `[P]` = different files, no dependency on unfinished work.
- Parameter order is append-only from the first commit: `contracts/parameters.md` is the source.
- Engine final gates whenever native code changes: `clang-format -i`, strict warnings, no file over
  400 lines, clean `clangd` include diagnostics.
- Commit or push only when the user asks; CLAUDE.md is never committed.

## Phase 9: Convergence

- [X] T058 Update the Detector panel in `specs/151-transient-shaper/mockup.html` to the built card: a Rise row under Speed, the Lookahead switch in the panel's title bar, no divider between Release and Focus, and the tighter most boost / most cut box per FR-008 (partial)
- [X] T059 Add a smoke check in `tests/Nota.SmokeTest/TransientTests.cs`: render the same loop on a plain track and on a track with Nota Transient at Lookahead on (Attack and Sustain 0 %), and check that the two stay sample-aligned per SC-005 (partial)
