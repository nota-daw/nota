# Implementation Plan: Scripting, patches and custom devices

**Branch**: `develop`, one branch per delivery step (CLAUDE.md) | **Date**: 2026-12-09, revised 2026-12-10 (custom devices on a track, DSP script, Scripts beside the Assistant) | **Spec**: [spec.md](spec.md)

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
  same runtime form as scripts. The Scripts panel lives in the right-hand area and shares it
  with the Assistant, split top and bottom ([R21](research.md#r21)).
- **Level 3 (managed compiler, native runtime).** A custom device's source is a **DSP
  script** (a checked JavaScript subset) or a **device patch**. Both compile on the managed
  side into one **device program**: a compact, versioned register bytecode with a static
  cost bound ([contracts/device-program.md](contracts/device-program.md)). The DSP script
  is parsed by Acornima (already shipped with Jint), checked against the subset, typed and
  lowered by `Nota.Scripting/Dsp`; a device patch is lowered to the same IR, a formula box
  being a DSP script snippet ([R15](research.md#r15)). A new native module
  `modules/customdevice` **verifies** the program (it never trusts the managed compiler),
  allocates all of its memory off the audio thread, and runs it in an allocation-free
  interpreter inside three host devices — Custom MIDI effect, Custom audio effect, Custom
  instrument — swapping programs through the existing snapshot path. Stateful library
  functions (filters, oscillators, envelopes, delays) are native **intrinsics** from an OOP
  registry; the managed compiler reads their catalogue from the engine, so the two cannot
  drift ([R16](research.md#r16)). A device is edited in its own **editor window** (Code,
  Patch and Assistant panes) opened from the card's Edit button ([R20](research.md#r20)).

## Nota: Read Before Planning

- **Engine work** → [`ARCHITECTURE.md`](../../ARCHITECTURE.md): AR-4, AR-5, AR-6, AR-7 and AR-9 bind
  the Level 3 module, together with the module gates (public `include/` vs `src/`, headers under
  180 lines, devices over 400 lines split into `Params`/`Dsp`/`Device`, registries rather than
  `switch` factories, RAII, `clang-format -i`).
- **UI work** → [`DESIGN.md`](../../DESIGN.md) and the `nota-design` skill;
  [mockup.html](mockup.html).
- **New device kinds** → the `nota-instrument` skill: the kind registration checklist
  across C++ and C#.
- **Anything** → [`CONTRIBUTING.md`](../../CONTRIBUTING.md): Jint is a new dependency
  (already added in step 1, with Acornima and AvaloniaEdit). Level 3 adds none.

## Technical Context

**Language/Version**: C# / .NET 10 (Levels 1–2, cards, editors); C++20 (Level 3 engine module).

**Primary Dependencies**: Jint 4.18.2 with Acornima 1.9.1 (BSD-2/BSD-3; added in step 1, [R1](research.md#r1)), AvaloniaEdit 12.0.0 (MIT, [R9](research.md#r9)), ModelContextProtocol 2.1.0, Avalonia 12 (existing). The DSP script compiler reuses Acornima's parser. The engine gets no new dependency: no LLVM, no Faust, no JIT.

**Storage**: user library under `NotaPaths.SubDir("scripting")`; embedded copies inside the `.nota` bundle (`scripting/` folder, format v38); trust record `scripting/trust.json` in the data folder, never in a project ([data-model.md](data-model.md)).

**Audio-Thread Impact**: Levels 1–2: none — scripts run on a worker thread and reach the engine only through catalogue calls marshalled to the UI thread. Level 3: three new device kinds on the audio thread. Each runs a device program compiled on the managed side, verified and allocated by the engine on the message thread, handed over as an immutable object through the command queue (AR-4/AR-5) and retired off the audio thread. The interpreter has no allocation, locks, I/O, exceptions or unbounded loops; every call has a cost bound proven by the verifier plus a cheap instruction-count backstop (FR-038). No JavaScript engine is linked into the engine. Musical time comes only from `TransportInfo` (AR-9).

**Testing**: `tests/Nota.SmokeTest` (`ScriptingTests`, new `DspScriptTests` for the managed checker and compiler, `CustomDeviceTests` for the devices end to end); native self-tests in `modules/customdevice` (verifier, interpreter, intrinsics, run by the engine's `SelfTests`); perf cases in `tests/perf/nota_perf.cpp` for SC-009, SC-012 and SC-013; a fuzz harness for SC-014 (generated scripts and random program bytes into the verifier).

**Target Platform**: Windows, macOS and Linux, as the app.

**Project Type**: desktop app (engine + managed shell).

**Performance Goals**: script start ≤ 20 ms warm; a catalogue call costs the same as an MCP call; listener latency ≤ 1 UI frame (SC-005); a 50-block audio patch ≤ 2× a comparable built-in (SC-009); a ~30-line DSP-script effect ≤ 3× (SC-012); 16 voices of a DSP-script instrument at 48 kHz with no dropout (SC-013); a device swap is heard within 1 s with no click (SC-010); a DSP script checks and compiles in ≤ 50 ms for 300 lines.

**Constraints**: AR-4…AR-7, AR-9; Jint limits per run (FR-006); a custom device can use at most 64 parameters, 512 blocks (patches), 1 MiB of state and buffers per instance (voices × voice state for instruments), 64 voices, and a static cost of 4,096 instructions per sample call and 65,536 per event call ([R12](research.md#r12), [R22](research.md#r22)).

**Scale/Scope**: about 400 catalogue operations; tens of user tools per user; patches of up to a few hundred blocks.

## Constitution Check

*Gate before Phase 0; re-checked after Phase 1 (bottom of this section).*

| Principle | Status | How this plan meets it |
|---|---|---|
| 0 Issue first | **Waived for the spec only** | The user waived it in chat for writing the spec. Every delivery step opens or references an issue before its pull request. |
| I Real-time safety | Pass | Levels 1–2 never touch the audio thread. Level 3: compile on the message thread, swap through the queue, retire off-thread; fault and dropout checks are atomics read in `process` ([R13](research.md#r13), [R14](research.md#r14)). |
| II Boundary discipline | Pass | New C ABI functions only ([contracts/c-abi.md](contracts/c-abi.md)); a new module `modules/customdevice` with public `include/` and private `src/`; no JUCE. |
| III Licensing | Pass with action | Jint (BSD-2-Clause) gets a row in `LICENSES/third-party.md`, and the PR says so. The editor control follows the same steps if R9 picks a package. |
| IV Verification gate | Pass | Smoke test extended in each step; native self-tests for the compiler and VM. |
| V One change per PR | Pass | Eight delivery steps, each its own pull request (spec § Delivery). |
| VI Docs in sync | Pass | Each step: `CHANGELOG.md`, `nota-features`, `nota-docs`; `nota-shortcuts` for step 1 (user tools as key actions). |
| VII Spec first | Pass | This spec and plan; tasks next. |
| VIII Rules not bent | Pass | No JavaScript engine on the audio thread. DSP scripts and patches become verified, bounded bytecode; the engine re-verifies every program, so a faulty managed compiler cannot break the audio thread. |
| IX Native gates | Pass with care | `modules/customdevice` splits format, verifier, interpreter and intrinsics into small files; host devices follow the `Params`/`Dsp`/`Device` split; intrinsics are added through a registry; opcode dispatch is a table, not a `switch` factory of objects. |

**After Phase 1:** no change. The design adds two C ABI groups (undo, custom devices) and
one module, and needs no exceptions. Revised 2026-12-10: the device compiler moved to the
managed side and the engine became a verifier plus interpreter; the gates are unchanged. The one design-language question (a code face) is resolved in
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
│   ├── dsp-script.md        # the DSP script subset, entry points, library (formula boxes too)
│   ├── device-program.md    # the bytecode the managed compiler emits and the engine verifies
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
│   ├── Patches/ToolPatchCompiler.cs   # step 3: tool patch → script IR
│   ├── Dsp/                           # step 4: DSP script → device program
│   │   ├── DspChecker.cs              #   Acornima AST → subset check, errors with line/col
│   │   ├── DspBinder.cs · DspTypes.cs #   names, state, params, entry points, types
│   │   ├── DspLowering.cs             #   inline functions, unroll bounds, SSA-ish IR
│   │   ├── ProgramEmitter.cs          #   IR → registers → device-program bytes
│   │   ├── Intrinsics.cs              #   catalogue read from the engine (signatures, state)
│   │   └── DspPrinter.cs              #   IR → read-only script (Patch → Code view)
│   ├── Patches/DevicePatchCompiler.cs # step 7: device patch → the same IR
│   └── Devices/CustomDeviceService.cs # sources, drafts, trust, compile, hand-over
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
    ├── MainWindow.Scripts.cs          # Scripts panel in the right-hand area, split with the Assistant
    ├── Scripting/ScriptsPanel*.cs     # list, editor, console, inspector (narrow layout)
    ├── Scripting/TrustBar.cs
    ├── Scripting/PatchEditor*.cs      # one patch editor control: tool patches (window) and device Patch view
    ├── Assistant/AssistantFocus.cs    # what is open (script, device) for "fix this"
    ├── CustomDevices/DeviceEditorWindow*.cs  # per-device window: Code | Patch + Assistant pane
    ├── CustomDevices/CustomDeviceCard.cs     # the card, Edit button, fault row
    └── MidiLearn.cs                   # MidiTargetKind.UserTool (appended)

src/native/nota.engine/modules/
├── customdevice/                      # NEW (step 4)
│   ├── include/nota/customdevice/CustomDeviceApi.h  # load + program handle (small, public)
│   └── src/
│       ├── program/                   # Format (header, sections), Verifier, Program (memory)
│       ├── vm/                        # Interpreter (dispatch table), Frame, cost counter
│       ├── intrinsics/                # IntrinsicRegistry + one file per family:
│       │                              #   math, filters, oscillators, envelopes, delay, noise,
│       │                              #   smoothing, transport, midi (5), voice (6)
│       └── devices/                   # CustomAudioEffect (4), CustomMidiEffect (5),
│                                      # CustomInstrument (6), each Params/Dsp/Device
├── devices/src/Registration.cpp       # registers the three Custom kinds
└── c_abi/                             # nota_engine_custom_* (contracts/c-abi.md)

tests/Nota.SmokeTest/                  # ScriptingTests, DspScriptTests, CustomDeviceTests
tests/perf/nota_perf.cpp               # custom vs built-in cases (SC-009, SC-012, SC-013)
```

**Structure Decision**: Level 1–2 logic goes in a new `Nota.Scripting` project so the
runtime can be tested without UI and stays out of the MCP assembly. It references
`Nota.Mcp` for the catalogue. `Nota.Mcp` defines `IUserToolSource` so there is no cycle.
Views go in `Nota.App`, beside the other panels. The DSP compiler is managed because the
parser, the error reporting and the editor already live there and the Assistant needs
`check` without an engine round-trip per keystroke; the engine keeps the authority through
its verifier. Level 3 is one new native module that depends on `dsp` only. `devices`
registers the kinds, the same way it registers every built-in.

## Delivery and dependencies

| Step | Spec stories | Needs | Main parts |
|---|---|---|---|
| 1 Runtime, user tools, safety | US1, US2, US4, FR-005a, FR-011a (tools), US9 (scripts) | — | Nota.Scripting runtime, IUserToolSource, ScriptTools, Scripts panel beside the Assistant, Assistant focus, trust bar, palette/keys/MIDI, format v38 |
| 2 Events | US3 | 1 | EventHub, listener runs, history suspend ABI, On stop |
| 3 Tool patches | US5 | 1 | PatchEditor control (tool mode), ToolPatchCompiler, Show as script |
| 4 Custom devices, DSP script, audio effects | US10, US7, FR-021a (code) | 1 | Dsp compiler, device-program format, modules/customdevice (verifier, interpreter, audio intrinsics), Custom audio effect kind, card, editor window (Code + Assistant), faults, latency, C ABI |
| 5 MIDI effects | US6 | 4 | event entry points, `send()`, MIDI and transport intrinsics, Custom MIDI effect kind |
| 6 Instruments | US8 | 4 | voice entry points, PolyVoiceManager, MPE, sample buffers, Custom instrument kind |
| 7 Device patches | US6–US8 Patch view, FR-029, FR-039 | 3 (editor), 4 (5, 6 for those kinds) | DevicePatchCompiler to the same IR, formula boxes, Patch view in the editor window, card layout editor, Convert to code |
| 8 Sharing | US9 (devices) | 4 | export/import of devices, library browser entries |

Steps 5 and 6 are independent of each other once step 4 lands.

## Complexity Tracking

No constitution violations to justify. Principle 0 was waived by the user for the spec. It
is not waived for implementation.
