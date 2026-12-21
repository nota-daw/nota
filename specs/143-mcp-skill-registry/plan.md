# Implementation Plan: MCP device interface, skill registry and store installs

**Branch**: `feat/143-mcp-skill-registry` | **Date**: 2026-12-21 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/143-mcp-skill-registry/spec.md` (issue
[#1377](https://github.com/nota-daw/nota/issues/1377))

## Summary

Nota's MCP server gets one way to work with any device and a skill layer on top of it.

- **Part A.** Four tools (`describe_device`, `get_device_state`, `set_device_params`,
  `run_device_action`) replace 78 per-device and per-family tools.
  - The unit-mapping code those tools contain moves, unchanged, into *device profiles*
    registered by kind. That keeps behaviour identical.
  - Devices without a profile, and every hosted plug-in, are described from raw engine
    parameters, refined by data-driven adapter profiles (R1–R4).
- **Part B.** Adds skills in the Agent Skills format.
  - Device skills live next to their profiles and are embedded in Nota.
  - A build-time check resolves every name a device skill uses.
- **Part C.** Adds the registry client, store installs over MCP, and one confirmation prompt
  inside Nota per request.
- **The registry repository** gets the format, its checks, the workflow skills and four
  example skills.

The work lands as four pull requests ([research.md](research.md) R10). Part A is the first.

## Nota: Read Before Planning

Consulted for this plan:

- [`ARCHITECTURE.md`](../../ARCHITECTURE.md) — the managed engine interop rules. Parts A–C stay in
  managed code and use the existing `Nota.Engine` public capabilities (`DeviceEditTarget`, track
  and device accessors). No C ABI change.
- [`CONTRIBUTING.md`](../../CONTRIBUTING.md) — the dependency policy. The plan adds no dependency:
  the YAML front-matter subset is parsed by hand (R5).
- [`DESIGN.md`](../../DESIGN.md) and the `nota-design` skill — the install prompt (part C) and the
  Skills section in Settings → Downloads.
- [`specs/124-assistant-model`](../124-assistant-model/spec.md) — tool safety and the Assistant's
  confirmation card; [`specs/127`](../127-scripting-visual-programming/spec.md) — toolsets and
  experimental gating; [`specs/129`](../129-managed-engine-library/plan.md) — capabilities passed
  to features.

## Technical Context

**Language/Version**: C# / .NET 10 (`Nota.Mcp`, `Nota.Infrastructure`, `Nota.App`). No C++
changes.

**Primary Dependencies**: Existing only: `ModelContextProtocol` (MCP server), ASP.NET Core
(loopback transport), Avalonia (prompt). No new packages.

**Storage**:
- Embedded resources in `Nota.Mcp.dll`: device skills and adapter profiles.
- `<data>/skills/`: installed skills and `installed.json`.
- The registry index cache next to the plug-in and sample caches.
- Project files are unchanged.

**Audio-Thread Impact**: None. All work runs on the engine's control thread through the
existing `IEngineDispatch` (reads and mutations) or on worker threads (downloads). The moved
profile code makes the same engine calls the removed tools made. No new data crosses into the
audio thread.

**Testing**: `tests/Nota.SmokeTest`, the custom smoke harness run by `scripts/build*.sh`, with
its MCP test support (`McpTestSupport.cs`).

**Target Platform**: Windows, macOS, Linux (desktop Nota).

**Project Type**: Desktop application, with an in-process MCP server.

**Performance Goals**:
- `describe_device` and `get_device_state` take under 10 ms on a built-in device, the same
  order as the removed tools.
- The MCP tool list shrinks from 407 to about 333 tools after part A, and the serialized
  `tools/list` shrinks with it.

**Constraints**:
- **Parity.** Behaviour is identical for every removed tool's replacement (SC-003).
- **Approval.** No install without the musician's approval in Nota (SC-006).
- **Skill content.** Skills are text and data only (FR-011).

**Scale/Scope**:
- Part A: about 30 profiled device kinds, 78 tools removed, 4 added.
- Part B: one skill per profiled kind.
- Part C: 7 tools added.
- Registry: format, checks, 5 workflow skills and 4 examples.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Status | Note |
|---|---|---|
| 0. Issue first | ✅ | #1377 (foundation); content is tracked in nota-skill-registry#1 and #2; analysis is in #434 |
| I. Real-time audio safety | ✅ | No audio-thread code. Moved code keeps its control-thread dispatch |
| II. Boundary discipline | ✅ | No ABI change. Engine use goes through `Nota.Engine` public types. No P/Invoke outside `Nota.Engine/Interop` |
| III. Licensing hygiene | ✅ | No new dependency. New files carry SPDX headers. Skill content is CC-BY-4.0 / CC0 (registry) |
| IV. Verification gate | ✅ | New smoke tests per part (quickstart). `scripts/build-win.ps1` green before each PR |
| V. One logical change per PR | ✅ | Four PRs (R10) |
| VI. Docs in sync | ✅ | CHANGELOG (with the migration table), FEATURES.md and the nota-docs MCP pages per part |
| VII. Spec first | ✅ | This spec, clarified 2026-12-21 |
| VIII. Rules not weakened | ✅ | — |
| IX. Native gates | n/a | No native code |

**Post-design re-check (Phase 1)**: unchanged. The design adds no native code and no
dependency. It keeps every capability behind `IEngineDispatch` and gives the composition root
one new port, `IInstallApproval`.

## Project Structure

### Documentation (this feature)

```text
specs/143-mcp-skill-registry/
├── spec.md
├── plan.md                    # this file
├── research.md                # R1–R10
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── device-tools.md        # part A
│   ├── migration.md           # the 78 removed tools
│   ├── skill-format.md        # part B + registry
│   └── skill-tools.md         # parts B, C
├── checklists/requirements.md
└── tasks.md                   # /speckit-tasks
```

### Source Code (repository root)

```text
src/managed/Nota.Mcp/
├── Devices/                         # part A (new)
│   ├── DeviceAddress.cs             # the `device` object, resolver → ResolvedDevice
│   ├── ProfileAttributes.cs         # [ProfileRead] [ProfileSet] [ProfilePart] [ProfileAction]
│   ├── DeviceProfile.cs             # one kind's profile: ValueSpec / PartSpec / ReadoutSpec / ActionSpec + invokers
│   ├── DeviceProfiles.cs            # registry by (family, kind), built by reflection over the tool classes
│   ├── RawParameters.cs             # describe / snapshot / set from DeviceEditTarget and plug-in accessors
│   ├── AdapterProfile.cs            # data adapter profiles (replaces Tools/PluginProfiles.cs)
│   └── Adapters/serum-2.json        # embedded until part C
├── Tools/DeviceInterfaceTools.cs    # the 4 tools (new)
├── Tools/DeviceTools.cs             # the 36 removed tools become profile methods (attributes swapped)
├── Tools/InstrumentTools.cs, MidiFxTools.cs, PluginTools.cs, SampleTools.cs,
│   MosaicTools.cs, TwinTools.cs, RackTools.cs, EffectRackTools.cs, MidiRackTools.cs
│                                    # lose their removed tools
├── Skills/                          # part B (new): SkillParser, SkillLibrary, SkillTools
├── Store/                           # part C (new): SkillStore, StoreTools
├── Abstractions.cs                  # + IInstallApproval (part C)
└── McpToolsets.cs                   # + the device tools in devices / instruments / plugins

src/managed/Nota.Mcp/Devices/Skills/<slug>/SKILL.md  # part B: device skills, one per profile slug
src/managed/Nota.Infrastructure/PluginStore/RegistryClient.cs   # reused by SkillStore (part C)
src/managed/Nota.App/Mcp/InstallApprovalPrompt.cs                # part C: the prompt

tests/Nota.SmokeTest/
├── DeviceInterfaceTests.cs          # part A
├── DeviceParityTests.cs             # part A (SC-003)
├── McpToolListBudgetTests.cs        # part A (SC-002, FR-025)
├── (existing tests that call removed tools are ported to the new tools)
├── SkillParserTests.cs, SkillLibraryTests.cs, DeviceSkillNameTests.cs   # part B
└── SkillStoreTests.cs, InstallApprovalTests.cs                          # part C
```

**Structure Decision**: Everything is managed code in the existing projects.

- **Part A.** Profile methods stay where they are (R1). Their attributes change and they become
  `internal`. The new infrastructure lives in `Nota.Mcp/Devices/`, one concern per file.
- **Part B.** The device skill folders go to `Nota.Mcp/Devices/Skills/<slug>/`, keyed by the
  profile's slug, next to that infrastructure.

## Complexity Tracking

No constitution violations to justify.

One trade-off is recorded in R1: unit mappings stay as moved C# code rather than declarative
data, for guaranteed parity.
