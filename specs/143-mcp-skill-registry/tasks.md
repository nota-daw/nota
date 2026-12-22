---
description: "Tasks for MCP device interface, skill registry and store installs"
---

# Tasks: MCP device interface, skill registry and store installs

**Input**: [spec.md](spec.md), [plan.md](plan.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: Required. The spec's success criteria and the constitution's verification gate both
call for smoke tests (`tests/Nota.SmokeTest`).

**Pull requests** (research R10):
- **PR A**: Phases 1–3 + closing tasks.
- **PR B**: Phase 4.
- **PR C**: Phases 5–6.
- **Registry PR**: Phase 7, in nota-skill-registry.

Each PR runs the closing tasks.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an incomplete task)
- **[Story]**: US1 device interface · US2 skills · US3 skill installs · US4 store installs · US5 registry content

---

## Phase 1: Setup

- [X] T001 Create `src/managed/Nota.Mcp/Devices/`. Confirm `Nota.Mcp.csproj` compiles new folders by default and add an `EmbeddedResource` item for `Devices/Adapters/*.json` in `src/managed/Nota.Mcp/Nota.Mcp.csproj` — **Moved to PR B**: the Serum 2 profile keeps working from `Tools/PluginProfiles.cs`; it moves to data with the adapter skills.
- [X] T002 Record the baseline before any removal. Add `tests/Nota.SmokeTest/DeviceParityBaseline.cs`. It builds the fixture project (one of each profiled kind: EQ-8, Compressor, Utility, Valve, Auto Filter, Vintage, Orbit, Auto Shift, Beat Repeat, Crush, Dynamic EQ-8, Ceiling, EQ-3, Forge, Level, Shutter, Lens, Flanger, Phaser, Chorus on audio tracks; Keys, Pendulum, Physical, Sampler, Mosaic, Twin instruments; Arp, Chord, Scale, Length, Velocity, Random MIDI effects). It records each removed reader's answer as JSON into `tests/Nota.SmokeTest/Fixtures/device-parity/<tool>.json`. Values that change frame to frame are ignored: fields whose name contains `Peak`, `Rms`, `Lufs`, `Cpu`, `Phase`, `Now` (SC-003) — Done as a live check: `DeviceInterfaceTests.EveryProfile` reads every profiled kind through `get_device_state` and through its reader with the old tool's arguments, so no recorded fixture can go stale.

---

## Phase 2: Foundational (blocks all stories)

- [X] T003 [P] Add `DeviceAddress`, `RackSlot`, `DeviceChainKind` and JSON binding in `src/managed/Nota.Mcp/Devices/DeviceAddress.cs`, per [contracts/device-tools.md](contracts/device-tools.md) § The `device` object. Rules: "`Track` `int?` null means master", "`Index` ≥ 0. Ignored for `Instrument`", "`Rack` only when the outer device is a rack". Errors name the failing field — `DeviceRef` / `RackRef` in `Devices/DeviceAddress.cs`; the master is addressed by its `masterTrackId` (contract updated).
- [X] T004 [P] Add `DeviceIdentity`, `PluginIdentity` and `ResolvedDevice` with `DeviceResolver`. The resolver maps an address to a `DeviceEditTarget` through the track's audio, MIDI and instrument chains and `EffectRack`, `InstrumentRack` and `MidiEffectRack.GetChain*Target`, and fills identity: built-in kind or plug-in id, name, vendor, format. File: `src/managed/Nota.Mcp/Devices/DeviceResolver.cs` — `DeviceResolver` in `Devices/DeviceAddress.cs`; rack chains resolve to the rack tools' raw scopes.
- [X] T005 [P] Add the profile attributes `[ProfileRead(Family, Kind, Name, Slug, Version)]`, `[ProfileSet(Family, Kind)]`, `[ProfilePart(Family, Kind, Name, Count)]`, `[ProfileAction(Family, Kind, Name, Description)]` and `[ProfileLive]` (marks reader properties that are live meters) in `src/managed/Nota.Mcp/Devices/ProfileAttributes.cs` — `Devices/ProfileAttributes.cs`, plus `[RawParameters(scope, role)]`; the enum is `ProfileFamily` (Nota.Engine already has `DeviceFamily`). Live fields are ignored by the parity check instead of a `[ProfileLive]` marker.
- [X] T006 Add `DeviceProfile`, `ValueSpec`, `PartSpec`, `ReadoutSpec`, `ActionSpec` and `ArgSpec` in `src/managed/Nota.Mcp/Devices/DeviceProfile.cs`. `ValueSpec` comes from the setter's parameters, excluding `trackId`, `deviceIndex`, `index` and the part index: name, JSON type, `[Description]`, choices. `ReadoutSpec` comes from the reader record's public properties, with `Task<T>` unwrapped — In `Devices/DeviceProfiles.cs`.
- [X] T007 Add `DeviceProfiles`, the registry keyed by `(family, kind)`, in `src/managed/Nota.Mcp/Devices/DeviceProfiles.cs`. It scans the `[McpServerToolType]` classes in `Nota.Mcp` for profile attributes and fails at start-up on duplicate keys or a set/part/action without a read. Invokers resolve the tool-class instance from the service provider, bind `trackId` and `deviceIndex` / `index` from the address, and bind JSON values to parameters by name. They reject unknown names and wrong types, collecting every error into `DeviceEditError` before any call — `Devices/DeviceProfiles.cs`.
- [X] T008 Add `RawParameters` in `src/managed/Nota.Mcp/Devices/RawParameters.cs`: describe (index, name, min, max, default, value; for plug-ins id, text, steps, step texts, category from the adapter, with paging and `group` filter), `Snapshot` / `Restore` of every parameter value, and validated `Apply(raw[])` ("`value` in the parameter's own min..max (normalized 0..1 for plug-ins)") — Raw access re-hosts the existing raw tool methods through `[RawParameters]`; all-or-nothing uses `EditHistory.CancelGroup` rather than a snapshot, and indices and ranges are checked before any write.
- [X] T009 Move `Tools/PluginProfiles.cs` into the data form `AdapterProfile` with a loader in `src/managed/Nota.Mcp/Devices/AdapterProfile.cs`. Write the Serum 2.1.5 controls into `src/managed/Nota.Mcp/Devices/Adapters/serum-2.json` per [contracts/skill-format.md](contracts/skill-format.md) § `adapter.json`. Keep today's matching: id pattern, duplicate ids make a control ambiguous, mismatch means no profile. Delete `src/managed/Nota.Mcp/Tools/PluginProfiles.cs` and update `PluginTools.cs` and the smoke tests that used `PluginProfiles` — **Moved to PR B**: the Serum 2 profile keeps working from `Tools/PluginProfiles.cs`; it moves to data with the adapter skills.

**Checkpoint**: The infrastructure compiles. No tool has changed yet.

---

## Phase 3: User Story 1 — one device interface (Priority: P1) 🎯 MVP · PR A

**Goal**: Four tools describe, read, set and act on any device. 78 tools are removed.

**Independent test**: quickstart § Part A.

### Tests for User Story 1

- [X] T010 [P] [US1] Add `tests/Nota.SmokeTest/DeviceInterfaceTests.cs`. It covers describe, state, set and one-undo on Phaser (values), EQ-8 (`part: "band"`), Arp (MIDI, part `step`), Keys (instrument), an instrument-rack chain device (raw only) and the master. It checks that a mixed valid and invalid `set_device_params` changes nothing and lists every invalid entry, that `run_device_action` `match` on Level returns what `level_match` returned, and that a wrong `device` names the field
- [X] T011 [P] [US1] Add `tests/Nota.SmokeTest/DeviceParityTests.cs`. For every fixture in `Fixtures/device-parity/`, `get_device_state` → `readouts` equals the recorded answer with the same volatile fields ignored (T002). Every row of [contracts/migration.md](contracts/migration.md) is either covered by a fixture or listed as a raw-parameter replacement checked by describe/set equality — Merged into T010/T002 (`EveryProfile`).
- [X] T012 [P] [US1] Add `tests/Nota.SmokeTest/McpToolListBudgetTests.cs`. It serializes the server's tool list through the same `McpServerTool.Create` path `Assistant/ToolCatalog` uses, asserts the count is below 407, asserts the size is within `McpToolListBudget.Bytes`, and prints both values — Count in `DeviceInterfaceTests.Catalog`, bytes in `McpToolsetTests` (`ToolListBudgetBytes`).

### Implementation for User Story 1

- [X] T013 [US1] Add `src/managed/Nota.Mcp/Tools/DeviceInterfaceTools.cs` with `describe_device`, `get_device_state` (Read), `set_device_params` and `run_device_action` (Change), per [contracts/device-tools.md](contracts/device-tools.md). `set_device_params` runs inside one `history.BeginGroup/EndGroup`, takes a raw snapshot first, and restores it if the profile setter throws (FR-004). Add the class to the `devices`, `instruments` and `plugins` groups in `src/managed/Nota.Mcp/McpToolsets.cs`
- [X] T014 [US1] Convert the 32 removed reader and setter tools in `src/managed/Nota.Mcp/Tools/DeviceTools.cs` to profile methods. Replace `[McpServerTool…]` with `[ProfileRead]`, `[ProfileSet]` or `[ProfilePart]` for kinds 0, 1, 4, 6, 7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 18, 19, 22, 23, 24 and 25, make the methods `internal`, and keep the bodies unchanged. Move the per-kind command documentation from `DeviceGuides.cs` into `[ProfileAction]` methods that call `SendAudioEffectAction` with the same ids. `level_match` becomes `[ProfileAction("match")]`
- [X] T015 [US1] Remove `get_device_params`, `set_device_param`, `get_device_text` and `device_action` from `src/managed/Nota.Mcp/Tools/DeviceTools.cs`. Their behaviour is covered by `RawParameters` and the `summary` / `reading` fields of `get_device_state`
- [X] T016 [P] [US1] Convert `read_physical`, `read_pendulum`, `set_pendulum`, `read_keys` and `set_keys` to instrument-family profile methods. Remove `get_instrument_params`, `set_instrument_param` and `set_instrument_param_by_id`. File: `src/managed/Nota.Mcp/Tools/InstrumentTools.cs`
- [X] T017 [P] [US1] Convert the Arp, Chord, Scale, Length, Velocity and Random readers and setters to MIDI-family profile methods. `set_arp_lane`, `set_arp_step`, `set_chord_shift` and `set_scale_note` become `[ProfilePart]`; `restart_arp` becomes `[ProfileAction("restart")]`. Remove `get_midi_fx_params` and `set_midi_fx_param`. File: `src/managed/Nota.Mcp/Tools/MidiFxTools.cs`
- [X] T018 [P] [US1] Convert `read_sampler` / `set_sampler` (`src/managed/Nota.Mcp/Tools/SampleTools.cs`), `read_mosaic` / `set_mosaic` (`src/managed/Nota.Mcp/Tools/MosaicTools.cs`) and `read_twin` (`src/managed/Nota.Mcp/Tools/TwinTools.cs`) to instrument profile methods
- [X] T019 [P] [US1] Remove `get_plugin_params` and `set_plugin_param` from `src/managed/Nota.Mcp/Tools/PluginTools.cs`. `RawParameters` with `AdapterProfile` covers them, including the named-control edit: `raw: [{id: "<control name>"}]` resolves through `AdapterProfile.Resolve`
- [X] T020 [P] [US1] Remove the 8 rack-chain parameter tools from `src/managed/Nota.Mcp/Tools/RackTools.cs`, `EffectRackTools.cs` and `MidiRackTools.cs` (rows 71–78 of the migration table)
- [X] T021 [US1] Port every smoke test that calls a removed tool to the new tools, keeping each test's assertions: `tests/Nota.SmokeTest/AssistantToolTests.cs`, `EqLabelTests.cs`, `InstrumentBypassTests.cs`, `ParamSectionUndoTests.cs`, `PluginProfileTests.cs`, `HostedPluginTests.cs`, `McpToolsetTests.cs`, `ToolSafetyTests.cs`, and any other file `grep` finds. Update `ToolSafetyTests` expectations for the new tools — The ported tests keep calling the same methods, which stay public behind the profile attributes; tests that asserted tool names now assert the new ones.
- [X] T022 [US1] Update tool descriptions that point at removed tools to point at the new ones: `nota://devices/{kind}` guide text in `src/managed/Nota.Mcp/DeviceGuides.cs`, and descriptions in `DeviceTools.cs`, `RackTools.cs`, `AutomationTools.cs` and `PresetTools.cs` that mention `get_device_params`, `get_instrument_params`, `get_plugin_params` or `read_*` — Also the instrument models' parameter guides and the localization allow list.
- [X] T023 [US1] Set `McpToolListBudget.Bytes` to the measured size plus 2 % in `tests/Nota.SmokeTest/McpToolListBudgetTests.cs` (research R9) — 175,142 bytes + 2 % = 178,645.

**Checkpoint**: PR A is complete. Run the closing tasks, then open the PR.

---

## Phase 4: User Story 2 — find and read skills (Priority: P1) · PR B

**Goal**: Built-in device skills, embedded and searchable offline, with a name check.

**Independent test**: quickstart § Part B.

- [X] T024 [P] [US2] Add `tests/Nota.SmokeTest/SkillParserTests.cs` (done in `SkillTests.cs`, with T025). It covers valid front matter; missing `name`, `kind` or `license`; a bad id ("`^[a-z0-9][a-z0-9-]{1,62}$`"); a disallowed file type; a file over 256 KB; and `targets` that do not match `kind`
- [X] T025 [P] [US2] Add `tests/Nota.SmokeTest/DeviceSkillNameTests.cs` (done in `SkillTests.cs`). Every embedded device skill's backticked value, part, readout and action names resolve against `DeviceProfiles` for its `targets.device`, and the test reports skill + token on failure (SC-004)
- [X] T026 [US2] Add `SkillParser` in `src/managed/Nota.Mcp/Skills/SkillParser.cs`: a YAML-subset front-matter reader with no dependency (research R5), and validation per [contracts/skill-format.md](contracts/skill-format.md)
- [X] T027 [US2] Add `SkillLibrary` in `src/managed/Nota.Mcp/Skills/SkillLibrary.cs`: built-in skills from embedded `Devices/Skills/**`, installed skills from `<data>/skills/`, precedence per data-model § Skill, and BM25 search through `Assistant/Bm25Index`
- [X] T028 [US2] Write one `SKILL.md` per profile slug in `src/managed/Nota.Mcp/Devices/Skills/<slug>/SKILL.md` (32 skills, plus Reverb, Delay, Chamber and Fusion, whose guide text had no other home), starting from the `DeviceGuides` text and the reader and setter descriptions. Each skill has the sections *What it is for*, *Signal flow*, *Parameters that matter*, *Recipes*, *Common mistakes* and *What to check*. Add the `EmbeddedResource` glob to `src/managed/Nota.Mcp/Nota.Mcp.csproj`
- [X] T029 [US2] Add `src/managed/Nota.Mcp/Tools/SkillTools.cs` (`list_skills`, `search_skills`, `get_skill`, Read) and `nota://skills/{id}` resources, per [contracts/skill-tools.md](contracts/skill-tools.md). Add the reference-material notice (FR-018). Set `describe_device` → `skill` and the out-of-date flag
- [X] T030 [US2] Retire `src/managed/Nota.Mcp/DeviceGuides.cs` (`nota://devices/{kind}`) in favour of the device skills, and update the tests that read it

---

## Phase 5: User Story 3 — install skills from the registry (Priority: P2) · PR C

**Independent test**: quickstart § Part C, steps 1–2 (skills).

- [X] T031 [P] [US3] Add `tests/Nota.SmokeTest/SkillStoreTests.cs`, which runs against a local index (`NOTA_SKILL_REGISTRY`). It covers list with installed and update status, install with checksum verification, mismatch refusal, update, remove restoring the built-in skill, and offline stale-index answers
- [X] T032 [P] [US3] Add `tests/Nota.SmokeTest/InstallApprovalTests.cs` (written as the approval cases in `SkillStoreTests.cs`) with a scripted `IInstallApproval`. It covers approve, partial, deny, cancel, disconnect, and a queued second request (SC-006)
- [X] T033 [US3] Add `IInstallApproval` and `InstallItem` to `src/managed/Nota.Mcp/Abstractions.cs`, plus a denying default for windowless runs
- [X] T034 [US3] Add `SkillStore` in `src/managed/Nota.Infrastructure/SkillStore/SkillStore.cs`, reusing `RegistryClient` and `ArchiveUnpacker` with the allow-list from research R5 and R7, and `installed.json`
- [X] T035 [US3] Add `list_registry_skills` (Read) and `install_skills` / `remove_skills` (Destroy) in `src/managed/Nota.Mcp/Tools/SkillStoreTools.cs` (published as `list_downloads` / `install_downloads` / `remove_downloads` with `source: skills`, `DownloadTools.cs`, to stay inside the R9 budget). Every call goes through `IInstallApproval` first, and the answer gives one outcome per item
- [X] T036 [US3] Load adapter profiles from installed plug-in skills (`adapter.json`), with the embedded ones as fallback, in `src/managed/Nota.Mcp/Devices/AdapterProfile.cs`
- [X] T037 [US3] Implement `IInstallApproval` in `src/managed/Nota.App/Mcp/InstallApprovalPrompt.cs`. It is one modal prompt per call with a checkbox list (name, kind, size, licence, source), Approve / Deny, a queue for concurrent requests, and withdrawal on cancellation; it follows `DESIGN.md` and the `nota-design` skill. Register it in the composition root, and skip the Assistant's own confirmation card for these tools
- [X] T038 [US3] Add a Skills section to Settings → Downloads that lists installed and registry skills with update and remove, in `src/managed/Nota.App` (Downloads page), and wire install jobs into `DownloadJobs.Shared`

## Phase 6: User Story 4 — install store items (Priority: P2) · PR C

**Independent test**: quickstart § Part C, step 2 (store items).

- [X] T039 [US4] Add `list_store_items` (Read) and `install_store_items` / `remove_store_items` (Destroy) in `src/managed/Nota.Mcp/Tools/StoreTools.cs` (published through the same three download tools, `source: plugins | packs`), over `IPluginStore` and `ISampleStore`. They go through `IInstallApproval`, rescan the catalog and return `pluginIds` after a plug-in install, and answer `not in Nota's store` with a `vendorUrl` from an installed plug-in skill (FR-019–FR-023)
- [X] T040 [US4] Extend `tests/Nota.SmokeTest/InstallApprovalTests.cs` (written as `StoreToolsTests.cs`, over fake stores) for store items: an approved plug-in install returns `pluginIds`; a pack install appears in the Downloads folder; an unknown id answers `failed`

---

## Phase 7: User Story 5 — registry format, checks and first skills (Priority: P2) · Registry PR

(nota-daw/nota-skill-registry)

- [X] T041 [US5] Add `README.md`, `CONTRIBUTING.md` (the PR flow, CC-BY-4.0 / CC0), `CODEOWNERS` and `LICENSE` (CC-BY-4.0) to the registry root
- [X] T042 [US5] Add the `check` workflow (`.github/workflows/check.yml`) and the script `tools/check.py`. They validate the format, licence, author, allowed files and sizes, and reject hand edits under `devices/`. Names in plug-in skills are resolved against `adapter.json`
- [X] T043 [US5] Add the `publish` workflow (`.github/workflows/publish.yml`). On `main` only, it builds a zip per skill version, the release assets and `index.json`, and deploys Pages (FR-018a) — registry PR #11
- [X] T044 [P] [US5] Write the workflow skills: `workflow/gain-staging`, `workflow/mixing-order`, `workflow/bus-processing`, `workflow/mastering-for-streaming` and `workflow/stem-preparation`, each a `SKILL.md` — registry PR #11
- [X] T045 [P] [US5] Write the genre skills `genres/deep-house` and `genres/lo-fi-hip-hop`, each with a palette built from Nota built-ins whose names resolve against the device interface
- [ ] T046 [P] [US5] Write the plug-in skills `plugins/serum-2` (`adapter.json` moved from Nota's embedded copy) and `plugins/surge-xt` (`adapter.json` verified against the store build, plus a store install note) — registry PR #11: Serum 2 done; Surge XT has no `adapter.json` yet (needs checking against the store build)
- [ ] T047 [US5] Turn on branch protection for `main` (required review from CODEOWNERS, required `check`) — a repository-settings step for a maintainer
- [X] T055 [US5] Publish device skills with each release (R6): `Devices/Profiles/*.json` with their smoke test (`tests/Nota.SmokeTest/DeviceProfileFiles.cs`), `scripts/publish-device-skills.py` with tests, and `.github/workflows/publish-skills.yml`

---

## Phase 8: Polish & closing tasks (run for each PR)

- [ ] T048 Run `scripts/build-win.ps1` (or `scripts/build.sh` / `scripts/build-linux.sh`) until native + managed + smoke test are green
- [X] T049 AGPL-3.0-only SPDX two-line header on every new source file (see CONTRIBUTING.md) — PR A: done.
- [X] T050 New dependency: none (N/A)
- [X] T051 `CHANGELOG.md` `[Unreleased]`: per part. PR A carries a **Removed** entry with the migration table from [contracts/migration.md](contracts/migration.md) and an **Added** entry for the four tools — PR A: done (Added + Removed).
- [X] T052 FEATURES.md via the `nota-features` skill; MCP pages in ../nota-docs via `nota-docs` (EN + RU); shortcuts: N/A — PR A: FEATURES.md done; ../nota-docs has no MCP tool names, nothing to change.
- [ ] T053 Smoke test extended: Phase 3, 4 and 5 tests
- [ ] T054 Run the quickstart validation for the part being shipped

---

## Dependencies & Execution Order

- **Setup (Phase 1).** T002 must run on the code *before* T014–T020 change it; it records the
  baseline.
- **Foundational (Phase 2).** It blocks US1. T003–T005 can run in parallel; T006 → T007; T008
  and T009 can run in parallel with T006 and T007.
- **US1 (Phase 3).**
  - Tests T010–T012 are written first.
  - T013 depends on Phase 2.
  - T014 and T015 run in sequence on the same file. T016–T020 can run in parallel (different
    files).
  - T021–T023 come after all of them.
- **US2 (Phase 4).** It depends on US1, since skills use its names. US3 depends on US2.
  US4 depends on T033 and T037 (the approval port) from US3.
- **US5 (Phase 7).** It depends on the format (T026) and can otherwise run in parallel with
  US3 and US4.

### Parallel example (US1)

```text
T016 InstrumentTools.cs · T017 MidiFxTools.cs · T018 SampleTools/MosaicTools/TwinTools.cs
T019 PluginTools.cs · T020 RackTools/EffectRackTools/MidiRackTools.cs
```

## Implementation strategy

1. **MVP = PR A** (Phases 1–3 + closing). It ships one device interface on its own; agents
   lose nothing, since every removed tool has a replacement.
2. **PR B.** Skills offline.
3. **PR C.** Installs.
4. **Registry PR.** It is reviewed in nota-skill-registry, then content follows in
   nota-skill-registry#1 and #2.
