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
versioned, text-based (diff-friendly). A tool patch is lowered to the script IR and run by
`ScriptHost`, so "Show as script" is that IR printed (FR-020). A device patch is lowered to
the DSP IR of [R15](#r15) and compiled to a device program like a DSP script.

Limits per custom device: 512 blocks and 2,048 wires (patches); 64 parameters; 1 MiB of
state and buffers per instance (for instruments, per voice × voices); 64 voices; the cost
bounds of [R22](#r22).

## R13 — Engine: verify, swap, retire {#r13}

**Decision**:

- **Compile (managed).** `Nota.Scripting/Dsp` compiles a DSP script or a lowered patch into
  device-program bytes ([contracts/device-program.md](contracts/device-program.md)) on a
  worker thread. Errors carry line and column (scripts) or block and wire (patches).
- **Load (engine, message thread).** `nota_engine_custom_program_load(bytes)` checks the
  format version, then **verifies** the program before anything else: every opcode known,
  every register and memory index in range, every intrinsic id in the registry with the
  right arity and state size, jumps forward only except the bounded-loop instruction,
  entry points present for the device kind, static cost under the bounds of [R22](#r22).
  On success it allocates the frame, state and buffers for one instance (for instruments,
  `voices` instances of the voice frame) and returns an immutable `CustomProgram`.
- **Swap.** `nota_engine_custom_set(track, chain, device, program)` posts the program
  through the command queue (AR-4). The host keeps `current` and `next`. Audio cross-fades
  10 ms; MIDI effects send note-offs for notes the old program holds; instruments release
  the old program's voices with a 10 ms fade (FR-023). Parameter values carry over by
  parameter id.
- **Retire.** The replaced program goes back through the existing retire queue to the
  message thread for destruction (AR-6).
- **State.** The device's `getState()` returns the source id, the parameter values and the
  program fingerprint. The source itself (script text or patch JSON) is a file in the bundle
  (`custom/<id>.js` or `custom/<id>.patch.json`), referenced from `DeviceDto.State`, like
  plug-in states. On load the managed side compiles the source and hands the program over;
  a device whose source is missing, untrusted or no longer compiles loads bypassed and
  marked.

**Rationale**: it reuses the snapshot and retire machinery and the device-state
persistence the engine already has. Keeping the compiler managed gives the editor and the
Assistant fast checks without the engine; keeping the verifier native keeps the engine safe
from any compiler bug.

**Alternatives**: compile in the engine (C++ parser for a JavaScript subset: duplicates
Acornima and needs error reporting across the C ABI per keystroke); run a JavaScript engine
(QuickJS) on the audio thread (GC and allocation: rejected, constitution I).

## R14 — Faults: non-finite output and dropouts {#r14}

**Decision**:

- **Non-finite output.** After `process`, the host checks the block's output (a running OR of
  `!isfinite` over a stride, then a full check only when the stride trips). On a hit it zeroes
  the block, sets an atomic `fault = NonFinite` and stays silent until reset from the UI.
  `ScopedNoDenormals` (`math`) wraps `process`.
- **Over-run of a call (FR-038).** If the interpreter's backstop counter trips (it cannot
  when the verifier's bound holds; it guards against a verifier bug), the host zeroes the
  block, sets `fault = Overrun` with the source line of the instruction it stopped at, and
  stays silent until reset.
- **Dropouts.** Custom device hosts force `DeviceTelemetry` on (always-timed). When the engine records
  an xrun for a block (the existing M7-8 counter), it compares the block's overrun with each
  custom device's time in that block. A device whose time ≥ the overrun is a candidate, and the
  largest candidate gets `fault = Dropout` and bypasses from the next block. With parallel
  render (`AudioThreadPool`), the overrun is compared with each device's time on its own
  render thread. Offline render skips this rule (FR-026, edge case).
- **UI.** It polls `nota_engine_custom_fault` and shows the card's fault row (mockup § 4).

**Rationale**: FR-026 as clarified: no budget, only proven blame. All checks are atomics and
arithmetic on the audio thread.

## R15 — DSP script language {#r15}

**Decision**: a strict subset of JavaScript ([contracts/dsp-script.md](contracts/dsp-script.md)),
parsed by Acornima, checked and typed by `DspChecker`/`DspBinder`, lowered by
`DspLowering`, emitted by `ProgramEmitter`.

- **Values.** Numbers are `double` (FR-035); booleans; **event records** (a note, a CC, the
  current note of a voice) as fixed-shape value types the engine defines — `{ ...n, pitch:
  n.pitch + 7 }` copies one with changes, which is the only object syntax allowed; tuples
  only as the return of `process` (`return [l, r]`).
- **State.** Top-level `let` is device state, reset by `init()`. In an instrument, `let`
  inside `voice: { … }` is per-voice state, reset on each `noteOn`. Every call site of a
  **stateful intrinsic** (`lowpass(x, f)`, `saw(f)`, `adsr(gate, …)`, `delay.read`) owns
  hidden state for that call site, as in gen~ and Faust, so the user writes no state for
  filters or oscillators. Buffers and tables are declared at top level with `buffer(s)` /
  `table(n)` and sized when the program is loaded.
- **Functions.** Functions declared in the script are inlined at each call; recursion is
  refused. `for` loops need a bound the compiler can prove (a constant or a `const` derived
  from constants, ≤ 256) and are unrolled or emitted as the bounded-loop instruction.
- **Refused** (FR-036): objects other than event records, strings (except in `name` and
  parameter declarations), closures, arrays made at run time, `new`, `class`, `try`/`throw`,
  `while`/`do`, unbounded `for`, `eval`, `import`/`require`, `this`, getters, any global
  not in the library. Each refusal has a fixed message, line and column.
- **Errors at run time cannot happen**: division by zero gives 0, buffer indices wrap or
  clamp, `sqrt`/`log` of invalid input give 0, non-finite results are left to the host's
  check (FR-026).
- **Formula boxes** in device patches are snippets of the same language over the box's
  inlets, outlets and state (FR-029); the old formula grammar is dropped.

**Rationale**: users already write JavaScript in Level 1 and the Assistant writes it well;
one language for scripts, devices and formula boxes; the subset is decided by syntax so the
checker can explain every refusal.

**Alternatives**: a separate expression language (the earlier plan: a second syntax for
users to learn); Faust or Cmajor (another language, a large compiler, a licence review);
AssemblyScript to WebAssembly (needs a toolchain and a wasm runtime in the engine).

## R16 — Intrinsics and blocks for Level 3 {#r16}

**Decision**: an `IntrinsicRegistry` in the engine (OOP registry, no `switch` factory). An
intrinsic has a name, a signature (inputs, outputs), a per-call-site state size, a rate
(sample, event, block) and a kernel. Each family is one file. The managed compiler reads the
catalogue with `nota_engine_custom_intrinsics_json` (names, signatures, state sizes,
descriptions), so completion, checking and the engine always agree, and so does
`list_dsp_library` for the Assistant.

- **Step 4, audio**: math (`sin … tanh`, `clamp`, `mix`, `wrap`, `fold`), conversions
  (`dbToGain`, `gainToDb`, `midiToHz`, `hzToMidi`, `cents2ratio`), smoothing (`onePole`,
  `smooth`), filters (`lowpass`, `highpass`, `bandpass`, `svf`, `ladder`, `biquad`,
  `allpass`), oscillators (`sine`, `saw`, `square`, `tri`, `phasor`, band-limited where the
  `dsp` primitives are), `noise`, `delay` lines over `buffer`, `envelopeFollower`, `lfo`,
  sample-and-hold, transport (`bpm`, `beat`, `playing`, `sr`), and scope/meter taps.
- **Step 5, MIDI**: `send`, note-value timing (`noteValue` → samples at the current tempo),
  scale and chord helpers, `random` with a seed, step counters.
- **Step 6, instrument**: the voice's `note` record (pitch in Hz and MIDI, velocity, gate,
  MPE bend, pressure, slide), `adsr`, sample playback over a loaded buffer.

**Patch blocks** are the same intrinsics drawn as boxes, plus the wiring-only blocks (in,
out, parameter, value, formula). A patch is lowered to the same IR, so Code and Patch give
the same program (FR-037).

The kernels wrap the existing `dsp/primitives` (`SvfFilter`, `LadderFilter`, `DelayLine`,
`Oscillator`, `Envelope`) and `poly/PolyVoiceManager` for voices and stealing (FR-028).

## R17 — Parameters and the card {#r17}

**Decision**: each declared parameter (a `params` entry in a DSP script, a `parameter`
block in a patch) has a stable id and a slot (0–63) assigned on creation and never reused
while the device exists; the slot map is kept beside the source. `paramCount()` = the
highest slot + 1, and empty slots are hidden. Automation, MIDI learn and macros address
slots through the existing `DeviceParam` path. A renamed or removed parameter keeps its slot
reserved while automation still points at it (spec § Edge Cases). The card is built by
`CustomDeviceCard` through `BuildCardShell` (name · preset menu · "Custom · audio effect"
tag and **Edit** · power): from the device's `card` layout using the existing kit controls
(`Knob`, `SliderTrack`, `Switch`, `Segments`, `DragNumber`) plus scope and meter views fed
by `nota_engine_custom_tap_read`; with no layout, parameters are listed as 24-px knob rows.
Size 700 × 260. A DSP script may declare its layout with `card: { … }`; the Patch view's
card layout mode writes the same structure.

## R18 — Project format v38 {#r18}

**Decision**: `ProjectDocument.Scripting` (null in older files) lists the embedded items:
id, kind, file, fingerprint, enabled, and per listener `OnStop`. The files live in the bundle
under `scripting/` (`<id>.js`, `<id>.tool.json`, `<id>.patch.json`). Device patches use
`DeviceDto.State`. A migration from v37 → v38 adds nothing. Older builds refuse v38 by the
existing format check, so scripts are never dropped silently.

## R19 — Assistant authoring (FR-011a, FR-021a) {#r19}

**Decision**: `ScriptTools` in `Nota.Mcp`:

- `list_user_tools`, `read_user_tool` (Read); `draft_user_tool`, `draft_tool_patch`
  (Change) — step 1 and 3.
- Custom devices (step 4 on): `list_dsp_library` (the intrinsic catalogue and the language
  summary), `read_custom_device` (`{ track, device }` or `{ id }` → kind, source kind,
  script or patch, params, card), `check_dsp` (`{ kind, script }` or `{ patch }` → errors,
  nothing saved), `draft_custom_device` (a new device added bypassed as a draft, or a draft
  for an existing one; code or patch) — Read for the first three, Change for the last.
  `list_patch_blocks` and `check_patch` stay as aliases for patch work in step 7.

A draft is stored beside the allowed version and appears with the **draft** tag and the diff
bar in the Scripts panel or the device editor window. No tool can allow, delete or change
trust. The Assistant sees what is open through `AssistantFocus` ([R21](#r21)), so "fix
this" targets the right item.

## R20 — The device editor window {#r20}

**Decision**: `DeviceEditorWindow`, one per custom device instance, owned by the main
window, opened from the card's **Edit** button (and the device's right-click menu and the
palette), brought to front if already open. Layout: a header (track · device name, kind
tag, Apply, Undo state, CPU chip from device telemetry, fault state), a segment **Code |
Patch**, the view, and an **Assistant** pane on the right that can be shown or hidden
(remembered per window). The Code view is the same `CodeEditor` control as the Scripts
panel with the DSP completion source (intrinsics, parameters, entry points); the Patch view
is the `PatchEditor` control (step 7 for devices). **Apply** (Ctrl+S) compiles, hands over
the program and records one undo step "Edit custom device" holding the previous and new
source (a managed undo record linked into the engine history through the existing
device-state gesture path). Unapplied text is kept per device in memory and in the
project's autosave as a draft. The window follows the device when it moves and closes when
it is deleted or the project closes.

**Rationale**: matches how plug-in editors open in Nota (`PluginEditorWindow`) and keeps
the main window's layout untouched.

## R21 — Scripts beside the Assistant {#r21}

**Decision**: the right-hand area of `MainWindow.axaml` (today the Assistant column) becomes
a two-row dock: Scripts on top, a horizontal `GridSplitter`, the Assistant below. Each is
toggled independently from the title-bar toggles (a new Scripts toggle beside the Assistant
toggle), the palette and the View menu; with one open it takes the full height; the split
ratio and the column width are kept in settings. The Scripts panel gets a narrow layout:
the item list collapses into a picker above the editor, the inspector becomes a section
under it, and the console stays at the bottom. The Scripts tab in the bottom detail panel
is removed.

`AssistantView` stays one class; the device editor window's Assistant pane is a second
`AssistantView` over the same `Conversation` store, so both show the same chats.
`AssistantFocus` (app service) knows the last focused script (Scripts panel) or device
(editor window) and adds one short context line to the Assistant's request ("Open: user
tool *Double tempo* (draft), line 12 selected") and lets `read_user_tool` /
`read_custom_device` default to it.

**Rationale**: FR-005a; the Assistant is the main author of scripts for many users, so the
two must be visible together.

## R22 — Interpreter performance {#r22}

**Decision**: a register interpreter over `double` registers with a dispatch table
(computed goto where the compiler supports it, a function-pointer table otherwise).

- **Bounds.** The verifier computes each entry point's worst-case instruction count (loops
  are bounded, no recursion); a program over 4,096 per sample call or 65,536 per event call
  is refused at load. A per-call counter in the interpreter is a backstop for FR-038.
- **Speed.** Fused instructions for the common shapes (multiply-add, compare-select,
  `x * gain` into an output), constant folding and dead-code removal in the managed
  compiler, intrinsics doing the heavy work natively (a filter is one instruction), and
  block-rate hoisting of anything that depends only on parameters and transport (computed
  once per block, not per sample).
- **Later.** Compiling programs to machine code is out of scope (spec § Assumptions); the
  format keeps it possible.

**Rationale**: SC-012 (≤ 3× a built-in for a 30-line effect) is reachable with an
interpreter when the heavy DSP sits in intrinsics and parameter maths is hoisted; measured
by the perf cases in step 4 before the audio effect ships.

