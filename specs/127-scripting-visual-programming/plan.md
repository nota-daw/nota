# Implementation Plan: Scripting, patches and custom devices

**Branch**: `develop`, one branch per delivery step (CLAUDE.md) | **Date**: 2026-12-09 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/127-scripting-visual-programming/spec.md`

**Issue**: none yet. The user waived it for the spec; each delivery step's pull request
still references one (constitution 0).

## Summary

Nota already publishes its abilities as one catalogue: the `[McpServerTool]` methods in
`Nota.Mcp/Tools/*`, with names, JSON schemas and a `[ToolSafety]` class. The in-app
Assistant builds a `ToolCatalog` from the same methods and calls them through `AIFunction`s.
This feature adds a third caller and a way to extend the catalogue.

- **Levels 1–2 (managed only).** A new `Nota.Scripting` project hosts Jint. A script calls
  `nota.<tool>(args)`, which goes through the same `ToolCatalog` call path as the Assistant:
  JSON in, JSON out, the UI-thread dispatch, undo groups. User tools are published back
  through `IUserToolSource`, a new seam in `Nota.Mcp` that the MCP server, the Assistant's
  catalogue, the palette, key actions and MIDI learn all read. Tool patches compile to the
  same runtime form as scripts.
- **Level 3 (engine).** A new native module `modules/patch` compiles a device patch
  (blocks, wires, formula boxes) into a flat, preallocated program off the audio thread. Three
  host devices — Patch MIDI effect, Patch audio effect, Patch instrument — run the program
  and swap in a new one through the existing snapshot path. The managed side sends the patch
  as JSON through a small C ABI and never runs on the audio thread.

## Nota: Read Before Planning

- **Engine work** → [`ARCHITECTURE.md`](../../ARCHITECTURE.md): AR-4, AR-5, AR-6, AR-7 and AR-9 bind
  the Level 3 module, together with the module gates (public `include/` vs `src/`, headers under
  180 lines, devices over 400 lines split into `Params`/`Dsp`/`Device`, registries rather than
  `switch` factories, RAII, `clang-format -i`).
- **UI work** → [`DESIGN.md`](../../DESIGN.md) and the `nota-design` skill;
  [mockup.html](mockup.html).
- **New device kinds** → the `nota-instrument` skill: the kind registration checklist
  across C++ and C#.
- **Anything** → [`CONTRIBUTING.md`](../../CONTRIBUTING.md): Jint is a new dependency.

## Technical Context

**Language/Version**: C# / .NET 10 (Levels 1–2, cards, editors); C++20 (Level 3 engine module).

**Primary Dependencies**: Jint 4.x (BSD-2-Clause; new, see [research R1](research.md#r1)), ModelContextProtocol 2.1.0 (existing), Avalonia 12 (existing). The code editor is built on the editor control decided in [R9](research.md#r9). The engine gets no new dependency.

**Storage**: user library under `NotaPaths.SubDir("scripting")`; embedded copies inside the `.nota` bundle (`scripting/` folder, format v38); trust record `scripting/trust.json` in the data folder, never in a project ([data-model.md](data-model.md)).

**Audio-Thread Impact**: Levels 1–2: none — scripts run on a worker thread and reach the engine only through catalogue calls marshalled to the UI thread. Level 3: new devices on the audio thread. Each runs a program compiled and allocated on the message thread, handed over as an immutable object through the command queue (AR-4/AR-5) and retired off the audio thread. No allocation, locks or I/O in `process` (AR-6). Musical time comes only from `TransportInfo` (AR-9).

**Testing**: `tests/Nota.SmokeTest` (new `ScriptingTests`, `PatchDeviceTests`); native self-tests in `modules/patch` (compiler and VM, run by the engine's `SelfTests`); a perf case in `tests/perf/nota_perf.cpp` for SC-009.

**Target Platform**: Windows, macOS and Linux, as the app.

**Project Type**: desktop app (engine + managed shell).

**Performance Goals**: script start ≤ 20 ms warm; a catalogue call costs the same as an MCP call; listener latency ≤ 1 UI frame (SC-005); a 50-block audio patch ≤ 2× a comparable built-in (SC-009); a patch swap is heard within 1 s with no click (SC-010).

**Constraints**: AR-4…AR-7, AR-9; Jint limits per run (FR-006); a patch can use at most 64 parameters, 512 blocks and 1 MiB of state ([R12](research.md#r12)).

**Scale/Scope**: about 400 catalogue operations; tens of user tools per user; patches of up to a few hundred blocks.

## Constitution Check

*Gate before Phase 0; re-checked after Phase 1 (bottom of this section).*

| Principle | Status | How this plan meets it |
|---|---|---|
| 0 Issue first | **Waived for the spec only** | The user waived it in chat for writing the spec. Every delivery step opens or references an issue before its pull request. |
| I Real-time safety | Pass | Levels 1–2 never touch the audio thread. Level 3: compile on the message thread, swap through the queue, retire off-thread; fault and dropout checks are atomics read in `process` ([R13](research.md#r13), [R14](research.md#r14)). |
| II Boundary discipline | Pass | New C ABI functions only ([contracts/c-abi.md](contracts/c-abi.md)); a new module `modules/patch` with public `include/` and private `src/`; no JUCE. |
| III Licensing | Pass with action | Jint (BSD-2-Clause) gets a row in `LICENSES/third-party.md`, and the PR says so. The editor control follows the same steps if R9 picks a package. |
| IV Verification gate | Pass | Smoke test extended in each step; native self-tests for the compiler and VM. |
| V One change per PR | Pass | Eight delivery steps, each its own pull request (spec § Delivery). |
| VI Docs in sync | Pass | Each step: `CHANGELOG.md`, `nota-features`, `nota-docs`; `nota-shortcuts` for step 1 (user tools as key actions). |
| VII Spec first | Pass | This spec and plan; tasks next. |
| VIII Rules not bent | Pass | No user code on the audio thread; formula boxes are compiled to a bounded VM, not run as JavaScript. |
| IX Native gates | Pass with care | `modules/patch` splits compiler, blocks and VM into small files; host devices follow the `Params`/`Dsp`/`Device` split; blocks are added through a registry. |

**After Phase 1:** no change. The design adds three C ABI groups and one module, and needs
no exceptions. The one design-language question (a code face) is resolved in
[R10](research.md#r10) as an accepted exception to record in `DESIGN.md`. It is not a
constitution matter.

## Project Structure

### Documentation (this feature)

```text
specs/127-scripting-visual-programming/
├── spec.md · mockup.html
├── plan.md              # this file
├── research.md          # Phase 0
├── data-model.md        # Phase 1
├── quickstart.md        # Phase 1
├── contracts/
│   ├── script-api.md        # what a script sees (nota.*, tool(), on(), log)
│   ├── user-tools-mcp.md    # how user tools and drafts appear in MCP and the Assistant
│   ├── patch-format.md      # the patch document (tool and device patches)
│   ├── formula-language.md  # the formula box grammar and limits
│   └── c-abi.md             # new nota_engine_* functions
└── tasks.md             # /speckit-tasks
```

### Source Code (repository root)

```text
src/managed/
├── Nota.Scripting/                    # NEW (step 1): runtime, no UI
│   ├── Runtime/ScriptHost.cs          # Jint engine per run, limits, worker thread
│   ├── Runtime/CatalogBridge.cs       # nota.* → ToolCatalog AIFunction, safety ceiling
│   ├── Runtime/RunTransaction.cs      # undo group, cancel, EditJournal
│   ├── Runtime/EditJournal.cs         # pre-values for setters undo does not cover; Restore on stop
│   ├── Tools/UserToolRegistry.cs      # implements Nota.Mcp.IUserToolSource
│   ├── Tools/UserToolDeclaration.cs   # tool({...}) parsing and validation
│   ├── Events/EventHub.cs             # step 2: transport, bar, section, MIDI, selection…
│   ├── Trust/TrustStore.cs            # fingerprints (FR-014)
│   ├── Library/ScriptLibrary.cs       # user library + embedded copies, import/export
│   └── Patches/ToolPatchCompiler.cs   # step 3: tool patch → script IR
├── Nota.Mcp/
│   ├── IUserToolSource.cs             # NEW seam: list, schema, invoke, Changed
│   ├── NotaMcpServer.cs               # publishes user tools, list_changed
│   ├── Assistant/ToolCatalog.cs       # merges user tools
│   └── Tools/ScriptTools.cs           # NEW: list/read/draft user tools and patches (FR-011a, FR-021a)
├── Nota.Application/
│   ├── Palette/CommandRegistry.cs     # runtime Register/Unregister for user.* commands
│   └── Input/KeyActionCatalog.cs      # user tool key actions
├── Nota.Infrastructure/Persistence/   # ProjectModel v38 (Scripting manifest), BundleContent
└── Nota.App/
    ├── Scripting/ScriptsPanel*.cs     # the Scripts tab (list, editor, console, inspector)
    ├── Scripting/TrustBar.cs
    ├── Scripting/PatchEditorWindow*.cs # one editor, tool and device patches
    ├── Scripting/PatchDeviceCard.cs   # the card from the patch layout
    └── MidiLearn.cs                   # MidiTargetKind.UserTool (appended)

src/native/nota.engine/modules/
├── patch/                             # NEW (step 4)
│   ├── include/nota/patch/PatchApi.h  # compile + program handle (small, public)
│   └── src/
│       ├── compiler/                  # parse JSON, type-check, schedule, lower
│       ├── formula/                   # step 5: lexer, parser, bytecode
│       ├── vm/                        # Program, block kernels, per-sample regions
│       ├── blocks/                    # BlockRegistry + one file per block family
│       └── devices/                   # PatchMidiEffect, PatchAudioEffect (6), PatchInstrument (7)
├── devices/src/Registration.cpp       # registers the three Patch kinds
└── c_abi/                             # nota_engine_patch_* (contracts/c-abi.md)

tests/Nota.SmokeTest/                  # ScriptingTests.cs, PatchDeviceTests.cs
tests/perf/nota_perf.cpp               # patch vs built-in case
```

**Structure Decision**: Level 1–2 logic goes in a new `Nota.Scripting` project so the
runtime can be tested without UI and stays out of the MCP assembly. It references
`Nota.Mcp` for the catalogue. `Nota.Mcp` defines `IUserToolSource` so there is no cycle.
Views go in `Nota.App`, beside the other panels. Level 3 is one new native module that
depends on `dsp` only. `devices` registers the kinds, the same way it registers every
built-in.

## Delivery and dependencies

| Step | Spec stories | Needs | Main parts |
|---|---|---|---|
| 1 Runtime, user tools, safety | US1, US2, US4, FR-011a (tools), US9 (scripts) | — | Nota.Scripting runtime, IUserToolSource, ScriptTools, Scripts panel, trust bar, palette/keys/MIDI, format v38 |
| 2 Events | US3 | 1 | EventHub, listener runs, history suspend ABI, On stop |
| 3 Tool patches | US5 | 1 | Patch editor (tool mode), ToolPatchCompiler, Show as script |
| 4 MIDI device patches | US6, FR-021a | 3 (editor) | modules/patch, Patch MIDI effect kind, card, C ABI |
| 5 Formula boxes | FR-029 | 4 | formula compiler and VM |
| 6 Audio device patches | US7 | 4 (5 for formulas in audio) | audio blocks, Patch audio effect, latency, NaN, dropout rule, scope taps |
| 7 Instruments | US8 | 6 | voice patch, PolyVoiceManager, MPE |
| 8 Sharing | US9 (devices) | 4 | export/import of patches, library browser entries |

## Complexity Tracking

No constitution violations to justify. Principle 0 was waived by the user for the spec. It
is not waived for implementation.
