# Research: Scripting, patches and custom devices

Phase 0 for [plan.md](plan.md). Each entry: decision, rationale, alternatives. Items marked
**verify** are facts to confirm in the first task of their step. They are not open design
questions.

## R1 — JavaScript engine: Jint {#r1}

**Decision**: Jint 4.x, pinned in `Nota.Scripting.csproj`, with a row in
`LICENSES/third-party.md` (BSD-2-Clause; **verify** the version's licence file before
adding it).

**Rationale**: pure .NET, so no native binary per platform. CLR interop is off unless
`AllowClr` is set, and we never set it. It has built-in `TimeoutInterval`, `MaxStatements`,
`LimitMemory`, `LimitRecursion` and cancellation. It supports modern ECMAScript (modules,
async functions). It parses into a reusable `Prepared<Script>`, so a tool is parsed once
and run many times.

**Verified (step 1, 2026-12-09)**: Jint 4.18.2 on nuget.org, licence expression
`BSD-2-Clause`, with `lib/net10.0`. Its one dependency, Acornima 1.9.1 (the parser), is
`BSD-3-Clause`. Both are in `LICENSES/third-party.md`. Modules are not used: a run is one
script, and `export default` before `tool(` is blanked so columns stay.

**Alternatives**: Lua through MoonSharp (unmaintained) or NLua (native library); Roslyn C#
scripting (can't be sandboxed in .NET Core: a script reaches the whole process); ClearScript
or V8 (native, large, needs a JIT on every platform); Python (needs a CPython install or the
stagnant IronPython).

## R2 — Where scripts run {#r2}

**Decision**: each run gets a fresh Jint `Engine` on a dedicated scripting worker thread, one
run at a time, in a FIFO queue. `nota.*` calls block the worker while
`IEngineDispatch.InvokeAsync` runs the tool on the UI thread, exactly as the Assistant's calls
do.

**Rationale**: the spec says an endless loop must not freeze the UI (SC-004). Running Jint on
the UI thread would freeze it for the whole timeout. The catalogue already marshals every read
and edit to the UI thread, so the worker never touches app state directly. One run at a time
keeps undo groups from interleaving.

**Alternatives**: running on the UI thread (simple, but it blocks the UI); a thread per run
(parallel runs would open overlapping undo groups).

## R3 — The catalogue bridge {#r3}

**Decision**: `CatalogBridge` exposes `nota` as a host object whose members are the
`ToolCatalog` entries, plus user tools. A call converts its argument with
`JSON.stringify` → `AIFunctionArguments` → `AIFunction.InvokeAsync`, and converts the result
with JSON → `JSON.parse`. Before each call it checks
`ToolSafety.Of(name) ≤ run.Ceiling` (FR-010). Assistant-style refusals (recording in
progress, schema mismatch) come back as a thrown `NotaError` with the same English reason.

**Rationale**: one path for MCP, Assistant and scripts guarantees FR-002 ("same name,
parameters, validation, result") by construction. `ToolCatalog.Build` already makes the
`AIFunction`s and schemas. No per-tool binding code exists to fall out of date.

**Alternatives**: binding `IAudioEngine` directly (about 1,800 lines of surface, no
validation, and it would bypass the tools' undo handling); generated typed wrappers (a
build step, and drift).

## R4 — One undo step, and revert on failure {#r4}

**Decision**: `RunTransaction` opens `nota_engine_undo_group_begin` on the UI thread before
the first change and closes it at the end, as `ToolExecutor` does for an Assistant request.
On failure or Stop it calls a new **`nota_engine_undo_group_cancel`**. Cancel closes the
group and restores the snapshot and values taken at its outermost begin, leaving no undo or
redo entry. Mute, solo, sends, bypass and transport are outside engine undo. For those the
`EditJournal` records the value before the first write in the run (the bridge knows the
catalogue's setter names, from a table in `EditJournal`) and writes it back on cancel.

**Rationale**: the engine restores structural state from retained graph snapshots and value
state from gesture records. Cancel reuses both and needs no new snapshot kind. The journal
covers the documented gaps ("Mute, solo, sends, bypass and the transport are not covered").

**Alternatives**: undo after a failed run (leaves a redo entry and fails when the run made no
step); record nothing and leave partial edits (breaks FR-004).

## R5 — Listener edits outside undo, Restore on stop {#r5}

**Decision**: listener runs bracket their edits with a new
**`nota_engine_history_suspend` / `_resume`** pair. While history is suspended, structural
edits update the engine's baseline snapshot instead of pushing a step. Plain value setters
already record nothing. The same `EditJournal` records, per listener, the first value it
touched after transport start. On transport stop with *Restore* it writes those values back,
also under suspend. A manual user edit to a journalled target replaces the journalled value
(FR-013a).

**Rationale**: this matches automation: values change during playback and history stays
clean. Moving the baseline means a later Undo of a user step does not resurrect pre-listener
structure.

**Risk**: listeners that make structural edits (add notes) while the user also edits
structurally. Undo then restores the user's previous step on top of the listener's changes,
which is the intended "performance is not history" behaviour. It goes in the user docs.

## R6 — Limits {#r6}

**Decision**: one-shot runs 2 s wall time, 10 M statements, 64 MB, recursion 256; listener
runs 50 ms, 500 k statements, 16 MB. The tool-call depth limit is 8 (FR-011). Time spent
inside catalogue calls counts toward wall time but not statements. All are constants in
`ScriptLimits`; Preferences can raise them in a later change.

**Rationale**: generous for edits over a whole project (about 400 calls), short enough to
keep the UI and listeners lively.

## R7 — Publishing user tools: `IUserToolSource` {#r7}

**Decision**: `Nota.Mcp` defines

```csharp
public interface IUserToolSource {
    IReadOnlyList<UserToolInfo> Tools { get; }          // allowed, enabled tools only
    Task<string> InvokeAsync(string name, JsonElement args, CancellationToken ct);   // JSON text
    event Action? Changed;
}
```

- **MCP server**: an `McpServerTool` subclass per user tool, added to and removed from
  `McpServerOptions.ToolCollection` when `Changed` fires. The SDK then sends
  `notifications/tools/list_changed` (**verify** with SDK 2.1.0; fall back to rebuilding the
  collection).
- **Assistant**: `ToolCatalog` gains a live view that merges `IUserToolSource.Tools` (group
  "User") into `All` and `Find`.
- **Names**: `user_<slug>`, where `<slug>` is lowercase `[a-z0-9_]`, unique, and never equal
  to a built-in name.
- **Safety**: the tool's declared class, published as `readOnlyHint` / `destructiveHint`
  like the built-ins.

**Verified (step 1)**: in SDK 2.1.0 `McpServerOptions.ToolCollection` is a
`McpServerPrimitiveCollection<McpServerTool>` whose `Changed` event is raised on add and
remove, and the server sends `notifications/tools/list_changed` from it. The smoke test
lists, edits and turns off a tool through a real client and sees each change.

**Rationale**: the server, Assistant and scripts see one list. No cyclic project reference.

## R8 — Palette, keys and MIDI {#r8}

**Decision**:

- **Palette**: `CommandRegistry` gets `Register(PaletteCommand)` and `Unregister(id)` for ids
  under `user.` only (the catalogue check for built-ins stays). `PaletteIndex` rebuilds its
  action set on `IUserToolSource.Changed`. A tool with parameters opens a parameter form in
  the palette (mockup § 2).
- **Keys**: `KeyActionCatalog` gets dynamic `user.<slug>` actions in category "Your tools".
  A binding is saved by id, so a renamed tool keeps its key through its stable id
  ([data-model](data-model.md)).
- **MIDI**: append `MidiTargetKind.UserTool`. `midimap.json` stores the tool's stable id as a
  string beside the int fields, so the mapping survives renames. A note or button fires the
  tool with defaults. A CC sends a value scaled into the tool's first number parameter, runs
  are coalesced to the latest value, and the edits of one gesture merge into one undo step
  (US2 scenario 3).

## R9 — Code editor control {#r9}

**Decision**: AvaloniaEdit (MIT) if a release supports Avalonia 12 (**verify** at the start
of step 1). Use its TextMate-free highlighter with a small JavaScript definition coloured by
weight and ink (R10), and its completion window fed from `ToolCatalog` (names, parameter
descriptions). Fallback: Nota's own editor on `TextBox` with an overlay for line numbers,
errors and diff lines, and completion through the existing popup.

**Verified (step 1)**: `Avalonia.AvaloniaEdit` 12.0.0, licence `MIT`, depends only on
Avalonia ≥ 12.0.0 (the app is on 12.1.4). Chosen; the row is in `LICENSES/third-party.md`.

**Rationale**: a real editor (undo, selection, folding) is weeks of work to build. AvaloniaEdit
is the standard one for Avalonia.

## R10 — Typeface and colour in the code editor {#r10}

**Decision**: code uses **Geist Mono**, which is already bundled (`LICENSES/third-party.md`,
the classic look's value face), as an accepted exception recorded in `DESIGN.md` § Accepted
exceptions: "code in the Scripts editor and formula boxes". Syntax is shown by weight and ink
step only: keywords 600 ink 1, catalogue calls 600 ink heading, strings ink muted, comments
ink 3. There is no orange and no chroma. Diff lines use `Success`/`Danger` washes. The
mockup's Geist rendering is superseded.

**Rationale**: aligned columns matter in code. The face is already shipped, so nothing new is
licensed. Orange's three jobs and the graph chroma rule stay intact.

## R11 — Trust {#r11}

**Decision**: the fingerprint is SHA-256 over the item's canonical content: for a script,
the UTF-8 source with normalised line ends plus the declaration JSON; for a patch, the
canonical JSON (sorted keys, no layout fields). `TrustStore` keeps
`{fingerprint → {allowedAt, itemId}}` in `<data>/scripting/trust.json`. Saving in this Nota
adds the new fingerprint. Items whose fingerprint is unknown load **off**. If the store knows
an older fingerprint for the same item id, the review dialog shows a diff against the last
allowed text, which `TrustStore` keeps in `<data>/scripting/allowed/<fingerprint>`.

**Rationale**: FR-014's "content, not location" rule. Layout fields are excluded so moving
boxes does not re-ask.

## R12 — The patch document and its limits {#r12}

**Decision**: one JSON format for both patch kinds ([contracts/patch-format.md](contracts/patch-format.md)),
versioned, text-based (diff-friendly). Limits: 512 blocks, 2,048 wires, 64 parameters, 1 MiB
total block state (delay lines included), 64 voices (instruments). A tool patch is lowered to
the script IR and run by `ScriptHost`, so "Show as script" is that IR printed (FR-020).

## R13 — Engine: compile, swap, retire {#r13}

**Decision**:

- **Compile.** `nota_engine_patch_compile(json)` → `PatchProgram` on the message thread. It
  parses, type-checks ports, finds feedback cycles (each must pass through a `delay` block),
  and splits the graph into block-rate regions and per-sample regions (cycles and stateful
  formula boxes). It then lowers each block to a kernel call with preassigned buffer slots and
  allocates every buffer and state.
- **Swap.** `nota_engine_patch_set(track, device, program)` posts the program through the
  command queue (AR-4). The host device keeps `current` and `next`. Audio crossfades 10 ms
  between them; MIDI sends note-offs for notes the old program holds (FR-023). Parameter
  values carry over by parameter id.
- **Retire.** The replaced program goes back through the existing retire queue to the message
  thread for destruction (AR-6).
- **State.** The device's `getState()` returns the patch JSON plus parameter values.
  `ProjectModel` stores it under the existing `DeviceDto.State` path as a file in the bundle
  (`patches/<id>.json`), like plug-in states.

**Rationale**: it reuses the snapshot and retire machinery and the device-state persistence
the engine already has.

## R14 — Faults: non-finite output and dropouts {#r14}

**Decision**:

- **Non-finite output.** After `process`, the host checks the block's output (a running OR of
  `!isfinite` over a stride, then a full check only when the stride trips). On a hit it zeroes
  the block, sets an atomic `fault = NonFinite` and stays silent until reset from the UI.
  `ScopedNoDenormals` (`math`) wraps `process`.
- **Dropouts.** Patch hosts force `DeviceTelemetry` on (always-timed). When the engine records
  an xrun for a block (the existing M7-8 counter), it compares the block's overrun with each
  patch device's time in that block. A device whose time ≥ the overrun is a candidate, and the
  largest candidate gets `fault = Dropout` and bypasses from the next block. With parallel
  render (`AudioThreadPool`), the overrun is compared with each device's time on its own
  render thread. Offline render skips this rule (FR-026, edge case).
- **UI.** It polls `nota_engine_patch_fault` and shows the card's fault row (mockup § 4).

**Rationale**: FR-026 as clarified: no budget, only proven blame. All checks are atomics and
arithmetic on the audio thread.

## R15 — Formula language {#r15}

**Decision**: a small expression language ([contracts/formula-language.md](contracts/formula-language.md))
compiled to a register bytecode by `modules/patch/src/formula`.

- **Language.** Static types are float, int and bool. It has `let`, `if/else`, `state`
  variables and bounded `for i in 0..N` with a constant N ≤ 64. There is no `while`, no
  recursion, no arrays beyond fixed `state` buffers of at most 4,096 samples, and no calls
  out.
- **Execution.** Stateless formulas run block-vectorised (each op over the block). Formulas
  with `state` run per sample inside their region.
- **Errors.** Line and column, with the last good program kept (FR-029).

**Rationale**: bounded by construction, so it is safe on the audio thread without a watchdog.
Block-vectorised execution amortises dispatch for SC-009.

**Alternatives**: JavaScript (GC, unbounded); Faust (a large dependency with its own
licensing review, and too big for one-line formulas); expression trees interpreted per sample
(slower).

## R16 — Blocks for Level 3 {#r16}

**Decision**: a `BlockRegistry` (OOP registry, no `switch` factory). Each block family is
one file that declares its ports, parameters, state size and kernels. The first set per step:

- **Step 4, MIDI**: note in/out, CC in/out, filter, transpose, scale, chord, delay (note
  value), repeat, random, counter, step sequence, clock/transport, LFO (control), math,
  compare, gate, value, parameter.
- **Step 6, audio**: in/out, gain, mix, pan, math, SVF filter, ladder filter, biquad, delay
  line, all-pass, waveshaper, envelope follower, LFO, oscillator, noise, sample and hold,
  `delay` (1 sample), meter tap, scope tap.
- **Step 7, instrument**: voice in (pitch, gate, velocity, MPE), envelope (ADSR), sample
  player, voice out.

The kernels wrap the existing `dsp/primitives` (`SvfFilter`, `LadderFilter`, `DelayLine`,
`Oscillator`, `Envelope`) and `poly/PolyVoiceManager` for voices and stealing (FR-028).

## R17 — Parameters and the card {#r17}

**Decision**: each `parameter` block has a stable id and a slot (0–63) assigned on creation
and never reused while the patch exists. `paramCount()` = the highest slot + 1, and empty
slots are hidden. Automation, MIDI learn and macros address slots through the existing
`DeviceParam` path, so nothing new is needed there. The card is built by `PatchDeviceCard`
from the patch's `card` section using the existing kit controls (`Knob`, `SliderTrack`,
`Switch`, `Segments`, `DragNumber`) plus scope and meter views fed by
`nota_engine_patch_tap_read`. Size 700 × 260; with no layout, parameters are listed as
24-px knob rows.

## R18 — Project format v38 {#r18}

**Decision**: `ProjectDocument.Scripting` (null in older files) lists the embedded items:
id, kind, file, fingerprint, enabled, and per listener `OnStop`. The files live in the bundle
under `scripting/` (`<id>.js`, `<id>.tool.json`, `<id>.patch.json`). Device patches use
`DeviceDto.State`. A migration from v37 → v38 adds nothing. Older builds refuse v38 by the
existing format check, so scripts are never dropped silently.

## R19 — Assistant authoring (FR-011a, FR-021a) {#r19}

**Decision**: new `ScriptTools` in `Nota.Mcp`:

- `list_user_tools`, `read_user_tool` (Read);
- `draft_user_tool` (source + declaration), `draft_tool_patch`, `read_device_patch`,
  `list_patch_blocks` (the block catalogue with ports), `check_patch` (Read: compile errors
  without saving), `draft_device_patch` (whole patch JSON) — the drafts are Change.

A draft is stored beside the allowed version and appears with the **draft** tag and the diff
bar (mockup § 1). No tool can allow, delete or change trust. Writing the whole patch (rather
than one box at a time) keeps validation in one place; `check_patch` gives the model a loop
to fix errors before drafting.
