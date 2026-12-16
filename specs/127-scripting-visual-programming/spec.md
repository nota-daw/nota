# Feature Specification: Scripting, patches and custom devices

**Feature Branch**: `feat/scripting-127` (proposed)

**Created**: 2026-12-09

**Status**: Draft

**Input**: User description: "Scripting and visual programming in Nota, in three levels. Level 1 (P1): user scripts in JavaScript (embedded Jint, sandboxed: no CLR access, time/memory/statement limits) that call the same operations the MCP server exposes (bindings generated from the [McpServerTool] catalogue, honouring ToolSafety), run on the control/UI thread, one undo step per run; users can declare their own tools (name, parameters, description) which appear in the command palette, can be bound to shortcuts / MIDI controls, react to events (note in, bar start, macro change, transport), and are also published through the MCP server so the AI assistant can call them. Scripts live in the user library and can be embedded in a project. Level 2 (P2): a node-graph visual editor (Avalonia, Nota design language) that authors the same control-level logic as Level 1 — nodes are tools, events, values, logic — saved in the project with undo; a graph is another way to build a user tool, executed by the same runtime. Level 3 (P3): user-defined real-time devices like Max for Live — MIDI effects first, then audio effects and instruments — built from a graph of native prebuilt DSP/MIDI primitives (and/or a small DSL compiled to bytecode) executed inside the C++ engine on the audio thread with no allocation, locks or GC; they behave like built-in devices (parameters, automation, macros, presets, custom card panel), are protected from NaN/denormals/runaway CPU, and fail safe. Context: discussion chose JavaScript via Jint over Lua/Roslyn C#/Python for sandboxing, JSON-native fit with MCP, no native deps, and LLM authorship. The user explicitly waived the GitHub-issue requirement for this spec."

**Issue**: none. The user waived constitution principle 0 for this specification. A pull
request that implements any part of it still needs an issue to reference.

## Clarifications

### Session 2026-12-16

- Q: How does a user keep a custom device they made? → A: From the card's right-click
  menu, in a section of its own: **Save** keeps the device in the library under its name
  (saving again replaces that copy), **Save as…** asks for a new name, renames the device
  and keeps it as a new library device (FR-030).
- Q: Where does the browser list saved devices? → A: In a section of their own, **Patch**,
  after the built-in devices and the plug-ins, on the tab of the device's kind
  (instruments, audio effects, MIDI effects); devices written in code are listed there too.
- Q: Are user tools and tool patches listed in the browser as well? → A: No: they stay in
  the Scripts panel's Library list, where they are run and edited; the browser lists what
  goes on a track.

### Session 2026-12-09

- Q: How do users author device patches (Level 3) — graph of building blocks only, graph
  plus a small text language in formula boxes, or the text language only? → A: Graph plus
  formula boxes (FR-029). Formula boxes ship after the graph itself (delivery step 5).
- Q: How is undo handled for edits that event listeners make during playback? → A: Like
  automation: listener edits are performance, not project edits, and never enter the undo
  history; on transport stop each listener either keeps the values or restores those from
  before the start, as set per listener (FR-013a).
- Q: Can the AI (Assistant or an MCP client) create and edit user tools? → A: Yes, as
  drafts: a tool the AI creates or changes does not run and is not published until the
  user has seen the code or patch with its changes and pressed Allow (FR-011a).
- Q: When is a custom device too heavy and switched off? → A: No fixed per-device
  budget: only when the engine actually misses a block deadline (an audible dropout) and
  that custom device caused it (FR-026).
- Q: What counts as trusted code, and when does Nota ask again? → A: Trust is tied to the
  content of the code: Nota keeps a fingerprint of every allowed script, patch and device;
  code that changed outside this Nota (a file, git, another person) asks again and shows
  what changed; the user's own edits here keep trust (FR-014).
- Q: Can the AI build and edit custom devices (Level 3) too? → A: Yes, under the same
  draft rule as user tools: the user sees the patch with its changes and presses Allow;
  until then the previous version keeps playing (FR-021a).

### Session 2026-12-14

- Q: A note's `at` is in samples, a `noteValue` in beats: how does a script delay a note by
  a note value? → A: `beats(b)` gives b beats in samples at the current tempo, so the echo
  is `at: n.at + beats(delay)` (FR-035).
- Q: Controllers do not travel through the engine's MIDI-effect chain (notes do; CC and
  expression take their own path): what does `onCC` do in step 5? → A: It is refused with
  "Controllers do not reach MIDI effects yet"; CC in MIDI effects follows with the engine
  path for it (T155).
- Q: Which parts of a sent note can a script change? → A: `pitch`, `velocity` and `at`; a
  sent note keeps the channel and note id of the note it came from (`channel` and `id` are
  read only). `noteOn(pitch, velocity, at)` and `noteOff(pitch, at)` make notes in `onTick`.

### Session 2026-12-11

- Q: How does this much new functionality reach users? → A: Behind an experimental feature
  flag. Settings gets an **Experimental** page of feature flags for new, large features;
  Scripting is the first and is off by default (FR-040).

### Session 2026-12-10

- Q: Where does a user make and edit a custom device? → A: On a track, like any device:
  the user adds a custom MIDI effect, audio effect or instrument from the browser; it gets
  a device card in the chain, and the card's **Edit** button opens the device's own editor
  window, the way a plug-in opens its editor, with two views of the same device: **Code**
  and **Patch** (User Story 10, FR-034).
- Q: Can audio effects and instruments be written as code, not only drawn? → A: Yes. All
  three kinds — MIDI effects, audio effects and instruments — can be written as a **DSP
  script**: a strict subset of JavaScript (same editor, same syntax) that is checked and
  compiled off the audio thread into a program the engine runs on the audio thread with
  no allocation, locking or garbage collection (FR-035–FR-039). General JavaScript (Level 1)
  still never runs on the audio thread. A patch compiles to the same program, and formula
  boxes are snippets of the same language (FR-029).
- Q: Where does the Scripts panel live, and how does it sit next to the Assistant? → A: In
  the right-hand side area where the Assistant is, not in the bottom detail panel. Scripts
  and Assistant open independently; when both are open they share that area, one above the
  other with a splitter, so the user can ask the Assistant about the script they are
  editing while seeing both. A device's editor window has its own Assistant pane (the same
  conversations as the main window) for the same reason (FR-005a).

## Nota Context *(fill in — drives plan and tasks)*

**Feature area** *(pick the main one)*:

- [x] Engine (C++, `src/native/nota.engine`) — real-time audio rules apply, see `ARCHITECTURE.md` AR table *(Level 3 only)*
- [x] Managed app (C#, `src/managed/*`) — domain, application, infrastructure, presentation
- [x] UI (Avalonia, `src/managed/Nota.Presentation`) — follow `DESIGN.md` (Studio)
- [ ] Plugin hosting (`pluginhost/`) — the only place JUCE is allowed
- [ ] Build / packaging / CI (`scripts/`, `.github/`) — see `BUILD.md`
- [ ] Docs only

**Nota docs to keep in mind** *(links relative to `specs/<slug>/`, where this file lands)*:
[`ARCHITECTURE.md`](../../ARCHITECTURE.md) (AR rules),
[`CONTRIBUTING.md`](../../CONTRIBUTING.md) (licensing, dependency policy, PR
expectations), [`BUILD.md`](../../BUILD.md), [`DESIGN.md`](../../DESIGN.md),
[`FEATURES.md`](../../FEATURES.md).

**Mockup**: [`mockup.html`](mockup.html) — the Scripts panel with an Assistant draft
(to be redrawn in the right-hand area beside the Assistant, FR-005a, and with a device
editor window with Code, Patch and Assistant panes, FR-034), the trust bar, a user tool in the command palette, a tool patch, and a device patch with a
formula box and its card (Studio Dark and Studio Light).

**Three levels, one idea.** Nota already describes nearly everything it can do as a
catalogue of operations, each with a name, a description, typed parameters and a safety
class (read / change / destroy). The MCP server and the in-app Assistant both use that
catalogue. This feature lets the user use the same catalogue and add to it:

| Level | What the user makes | Where it runs | Affects sound in real time? |
|---|---|---|---|
| 1 — Scripts | **Scripts** and **user tools**, written as text | control side of the app | no: it edits the project, like a fast user |
| 2 — Tool patches | the same user tools, drawn as a node graph | the same runtime as Level 1 | no |
| 3 — Custom devices | **custom devices**: MIDI effects, audio effects, instruments, written as a **DSP script** or drawn as a **device patch** | inside the audio engine | yes |

Levels 1 and 2 never run on the audio thread. Level 3 never runs general JavaScript on
the audio thread: a DSP script is a checked subset of JavaScript compiled off the audio
thread into a program for the engine's own real-time interpreter, and a device patch
compiles to the same program from building blocks that ship with Nota (constitution I
and VIII). Users cannot load native code.

**Delivery.** One spec, delivered as separate pull requests (constitution V), each usable
on its own:

1. **Script runtime and user tools**: User Stories 1, 2 and 4.
2. **Events**: User Story 3.
3. **Patch editor for tools**: User Story 5.
4. **Custom devices and DSP scripts, audio effects**: User Stories 10 and 7 — the device
   kind on a track, its card and editor window (Code view), the DSP script language, its
   compiler and the engine's real-time interpreter.
5. **Custom MIDI effects**: User Story 6, in DSP script.
6. **Custom instruments**: User Story 8, in DSP script (voices, polyphony, MPE).
7. **Device patches**: the Patch view of the editor window for all three kinds, compiling
   to the same program, with formula boxes (FR-029).
8. **Sharing**: User Story 9 (can land with 1 for scripts and grow with each later step).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Write and run a script (Priority: P1)

A producer opens the **Scripts** panel, writes a few lines that do what Nota already
offers as operations ("for every MIDI clip on the selected track, transpose the notes up
an octave and set velocity to 100"), and runs it. The project changes as if the user had
done it by hand. One Undo takes back the whole run. Messages the script prints, and any
error with the line it happened on, appear in the panel's console.

**Why this priority**: Every other level stands on a runtime that can call Nota's
operations safely. On its own it already lets users automate repetitive edits.

**Independent Test**: Open a project with two MIDI clips, run a script that transposes
both by +12, check the notes moved, press Undo once and check both clips are back.

**Acceptance Scenarios**:

1. **Given** a project with MIDI clips, **When** the user runs a script that edits them
   through Nota's operations, **Then** the edits appear in the UI right away and one Undo
   reverts all of them.
2. **Given** a script with an error on line 7, **When** it runs, **Then** the console shows
   the message and line 7, the edits made before the error are reverted, and the project
   is as it was before the run.
3. **Given** a script stuck in an endless loop, **When** it runs, **Then** Nota stops it
   within the time limit, says why in the console, reverts its edits, and the app stays
   responsive with playback unaffected.
4. **Given** any operation the MCP server offers, **When** a script calls it with the same
   parameters, **Then** it does the same thing and returns the same data.

---

### User Story 2 - Make your own tool (Priority: P1)

The user turns a script into a **user tool**: it gets a name, a short description and
typed parameters ("Humanize: amount 0–100 %, keep downbeats yes/no"). The tool then lives
alongside Nota's own commands:

- in the **command palette**, where picking it asks for its parameters;
- on a **keyboard shortcut** set in Preferences › Shortcuts;
- on a **MIDI control** through MIDI learn (a button runs it; a knob or fader sends its
  value as the tool's first number parameter);
- in the **MCP server** and the **in-app Assistant**, with its description and parameters,
  so the AI can find and call it like any built-in operation.

**Why this priority**: This is the "MCP, but with my own tools" the feature is for. The
user extends Nota's vocabulary once, and every way of driving Nota (keys, controller,
palette, AI) gets the new word.

**Independent Test**: Make a user tool "Double tempo" with no parameters; run it from the
palette, from a shortcut and from an MCP client listing tools; check all three change the
tempo and the MCP listing shows its description.

**Acceptance Scenarios**:

1. **Given** a saved user tool, **When** the user opens the command palette and types its
   name, **Then** it is listed, and picking it asks for its parameters with their defaults.
2. **Given** a user tool bound to a key, **When** the key is pressed, **Then** the tool
   runs with its default parameters.
3. **Given** a user tool with a number parameter mapped to a MIDI knob, **When** the knob
   moves, **Then** the tool runs with the knob's value scaled to the parameter's range,
   at most once per UI frame, and the edits merge into one undo step per gesture.
4. **Given** the MCP server is on, **When** an MCP client lists tools, **Then** each user
   tool appears with a name that cannot clash with a built-in operation, its description
   and its parameter schema, and calling it runs it.
5. **Given** a user tool that only reads, **When** the Assistant calls it, **Then** no
   confirmation is asked. **Given** one that can change or delete, **Then** the Assistant
   asks as it does for built-in operations of that class.
6. **Given** the user edits and saves a user tool, **When** the MCP client lists tools
   again, **Then** it sees the new description and parameters without restarting Nota.
7. **Given** the user asks the Assistant "make me a tool that humanizes the selected
   notes", **When** the Assistant writes it, **Then** the tool appears as a draft with its
   code, it is not callable until the user presses Allow, and after Allow it runs from the
   palette and MCP like any user tool.

---

### User Story 3 - Scripts that react (Priority: P2)

A user tool or script can listen for **events** and run when they happen: transport starts
or stops, the playhead crosses a bar or a section, a macro or device parameter changes, a
MIDI note or CC arrives at a track, the selection changes, a clip launches in Session
view. Example: "when the chorus section starts, raise the reverb send of the lead by
3 dB; when it ends, put it back".

**Why this priority**: It turns tools into live behaviour, which is the next most common
Max for Live use after one-shot tools. It needs the runtime from Stories 1–2.

**Independent Test**: A script that listens for bar starts and writes the bar number to
the console prints bars 1–8 while eight bars play, then stops printing when the user
turns the listener off.

**Acceptance Scenarios**:

1. **Given** an enabled listener for bar starts, **When** playback crosses a bar line,
   **Then** the handler runs once for that bar, late by no more than one UI frame.
2. **Given** a listener for incoming MIDI notes, **When** notes arrive, **Then** the handler
   receives pitch, velocity and channel. The notes still sound as they do today: a
   listener observes, it does not delay or filter them (that is Story 6).
3. **Given** a handler that throws or runs past its limit, **When** the event fires,
   **Then** that one run is reverted and reported, and after three failures in a row the
   listener turns itself off and says so.
4. **Given** listeners saved in a project, **When** the project opens and its scripts are
   trusted (FR-014), **Then** they start listening.
5. **Given** a listener that raised a send during playback with **On stop: Restore**,
   **When** the transport stops, **Then** the send is back at its value from before the
   start and the undo history has no entries from the listener.

---

### User Story 4 - Safe by default (Priority: P1)

A user downloads a project or a tool someone else made. Nothing in it can read their
files, reach the network, start programs or touch anything outside the open project and
Nota's own operations. A project that carries scripts asks once before any of them run.

**Why this priority**: Without this, sharing scripts (the point of a community around the
feature) is a security hole. It must ship with Story 1, not after.

**Independent Test**: Open a project with an embedded script from another user; check that
no script runs until the user allows it, and that a script trying to read a file gets an
error, not the file.

**Acceptance Scenarios**:

1. **Given** a project with embedded scripts that this user has not trusted, **When** it
   opens, **Then** no script, listener or tool from it runs, and a bar names how many
   scripts it carries with **Allow** and **Keep off**.
2. **Given** a project the user allowed yesterday, **When** a collaborator changes one of
   its scripts and the user pulls the change from git, **Then** that one script is off
   again and the prompt shows the changed lines; the unchanged scripts keep running.
3. **Given** any script, **When** it tries to use files, network, processes, the clipboard
   or the host system, **Then** that ability does not exist in its environment.
4. **Given** a script over its time, memory or recursion limit, **When** the limit is
   reached, **Then** the run is stopped and reverted and the console names the limit.
5. **Given** a user tool marked as only reading, **When** it calls an operation that
   changes the project, **Then** the call fails: a tool's declared safety class is an
   upper bound on what it may do.

---

### User Story 5 - Draw a tool as a patch (Priority: P2)

A user who does not want to write code opens the **Patch editor** and builds the same kind
of user tool from boxes and wires: an event box ("On bar start"), operation boxes (every
operation in Nota's catalogue, with its parameters as inputs and its result as outputs),
values, math, comparisons, "if", "for each", lists, random. The patch saves like a script
tool and shows up in the palette, on shortcuts, on MIDI and in MCP the same way.

**Why this priority**: It opens Level 1 to people who do not code. It reuses the runtime
and only adds an editor, so it comes after the runtime is solid.

**Independent Test**: Build a patch "On bar start → if bar is odd → set track 1 mute on,
else off", enable it, play eight bars and watch track 1 alternate.

**Acceptance Scenarios**:

1. **Given** the Patch editor, **When** the user searches the box browser for an
   operation, **Then** every operation from the catalogue and every user tool is there with
   its description, and dropping it shows its parameters as typed inputs.
2. **Given** a wire between an output and an input of an incompatible type, **When** the
   user tries to connect them, **Then** the connection is refused and the reason shown.
3. **Given** a running tool patch, **When** a box fails, **Then** that box is highlighted
   with the error and the run is reverted as for a script.
4. **Given** any edit in the Patch editor, **When** the user presses Undo, **Then** the edit
   is undone.
5. **Given** a tool patch, **When** the user picks **Show as script**, **Then** a read-only
   script equivalent is shown, so patches and scripts can be compared and learned from.

---

### User Story 10 - A custom device on a track (Priority: P3)

A user adds a **custom device** to a track the way they add any device: from the browser
(**Custom MIDI effect**, **Custom audio effect**, **Custom instrument**, or one of their own
from the library) or the command palette. It appears in the device chain with a device
card. The card's **Edit** button opens the device's **editor window** — a separate window,
like a plug-in's editor — with two views of the same device: **Code** (its DSP script) and
**Patch** (its graph). The user edits, hears the change, closes the window, and the device
stays on the track like a built-in one.

**Why this priority**: It is the frame every custom device lives in (Stories 6–8), and it
is how users expect a device to work: it lives where the sound is, not in a global panel.

**Independent Test**: Add a Custom audio effect to an audio track; press Edit; in the Code
view change the gain line; close the window; check the card shows the new parameter, the
track plays through it, and Undo restores the previous code.

**Acceptance Scenarios**:

1. **Given** the browser, **When** the user drags Custom audio effect onto a track,
   **Then** a device with a starter script (pass-through with one Gain parameter) is
   inserted and its card shows that parameter.
2. **Given** a custom device's card, **When** the user presses **Edit**, **Then** its
   editor window opens (or comes to the front if already open) titled with the track and
   device name, on the Code view the user last used for it.
3. **Given** the editor window, **When** the user saves a change (Ctrl+S or **Apply**),
   **Then** the device plays the new version within a second (FR-023); a compile error
   shows its line and column in the editor and the device keeps playing its last working
   version.
4. **Given** a saved change, **When** the user presses Undo in Nota, **Then** the device
   goes back to its previous version: each applied version is one undo step.
5. **Given** the same device on two tracks, **When** one is edited, **Then** only that one
   changes; **Save** (or **Save as…**) in the card's menu stores it as a reusable
   device that the browser lists in its **Patch** section.
6. **Given** a device written in Code, **When** the user switches to Patch, **Then** the
   Patch view shows the code as one formula box with its inlets, outlets and parameters,
   which the user can wire into other boxes; a device built in Patch shows in Code as the
   equivalent read-only script, until the user chooses **Convert to code**.
7. **Given** the track or device is deleted, or the project closes, **When** its editor
   window is open, **Then** the window closes; unapplied text is kept as a draft of that
   device, not lost.

---

### User Story 6 - Build a MIDI effect (Priority: P3)

A user builds a **custom MIDI effect** — in its editor window, as a DSP script that
handles notes and controllers, or as a patch from MIDI building blocks (note in/out,
filter by pitch or velocity, transpose, scale quantize, chord, delay by note value,
repeat, random, counter, step sequence, clock and transport position, CC in/out, control
LFO, math) — and uses it on a track like any MIDI effect. It processes notes in real
time, in time with the engine, while the user plays or the clip plays.

```js
export default device({
  kind: "midi",
  name: "Fifth echo",
  params: { delay: noteValue("1/16"), level: percent(50) },
  onNote(n) {
    send(n);
    send({ ...n, pitch: n.pitch + 7, velocity: n.velocity * level, at: n.at + beats(delay) });
  },
});
```

**Why this priority**: MIDI is the smallest real-time case and needs no DSP; it follows
the audio effect only because the language and its interpreter land with that.

**Independent Test**: Write "every note also plays a fifth up, at half velocity, one
sixteenth later"; play a note on a keyboard and check two notes sound with that offset
and velocity, sample-accurately at 120 BPM. Build the same in Patch and check both give
the same events.

**Acceptance Scenarios**:

1. **Given** a custom MIDI effect on a track, **When** notes arrive, **Then** its output
   is the same as the script or patch describes, timed to the sample within the block,
   with no extra latency beyond what it asks for.
2. **Given** the device is edited while it plays, **When** the user applies a change,
   **Then** the new version takes over within a second without hanging notes: notes
   started by the old version are released.
3. **Given** inputs the user marked as **parameters**, **When** the device is on a track,
   **Then** each one is automatable, MIDI-learnable, macro-mappable and saved in presets,
   like a built-in device parameter.
4. **Given** the device card, **When** it is shown, **Then** it has the parameters laid out
   as the user arranged them (knobs, sliders, toggles, menus, an XY pad), in the Nota
   design language.

---

### User Story 7 - Build an audio effect (Priority: P3)

A user builds a **custom audio effect** — as a DSP script that processes samples, or as a
patch from audio building blocks (gain, mix, pan, math, filters, delay line, all-pass,
waveshaper, envelope follower, LFO, sample-and-hold, noise, oscillators, feedback through
a one-sample delay, meters and a scope for the card) — and uses it on any track, return or
the master.

```js
export default device({
  kind: "audio",
  name: "Soft drive",
  params: { drive: percent(30), tone: hz(4000, 200, 16000) },
  init() { lp = 0; },
  process(l, r) {
    const g = 1 + drive * 9;
    const x = tanh((l + r) * 0.5 * g) / g;
    lp += (x - lp) * onePole(tone);
    return [lp, lp];
  },
});
```

**Why this priority**: Most of what people build in Max for Live is audio effects, but
they need the most care: CPU cost, stability and clicks. They come first among devices
because the DSP script language, its compiler and the engine's interpreter land with them.

**Independent Test**: Write a tremolo (an LFO into gain, with rate and depth as
parameters) as a DSP script; put it on a track; check the sound against a reference
render and check automation of depth works. Build the same in Patch and check both
renders match.

**Acceptance Scenarios**:

1. **Given** a custom audio effect, **When** it produces non-finite values, **Then** its
   output is muted within the same block, the device card is marked as faulted, and no
   other track is affected.
2. **Given** a heavy custom audio effect that never makes the engine miss a block,
   **When** it plays, **Then** it keeps running, however much CPU it uses. **Given** one
   that makes the engine miss a block, **When** that happens, **Then** it is bypassed and
   marked from the next block on, so it causes at most one dropout.
3. **Given** a patch whose blocks introduce latency (a look-ahead), **When** it is on a
   track, **Then** it reports that latency to the engine's delay compensation.
4. **Given** a project with the effect, **When** it is exported to audio, **Then** the
   render matches real-time playback.
5. **Given** a DSP script (or a formula box) with `out = tanh(in * drive)`, **When** the
   user applies it, **Then** it is heard within a second; **Given** a typo, **Then** the
   editor shows the error with line and column and the device keeps playing its last
   working version.
6. **Given** a DSP script with a loop that never ends, **When** it is applied, **Then** the
   interpreter stops it within the block (FR-038), the device is silenced and marked, and
   playback of every other track continues.
7. **Given** the user asks the Assistant for "a tremolo with rate and depth", **When** the
   Assistant writes it, **Then** it appears as a draft, makes no sound until the user
   presses Allow, and after Allow plays like a device the user made.

---

### User Story 8 - Build an instrument (Priority: P3)

A user builds a **custom instrument**: a **voice** — written as a DSP script or drawn as a
voice patch (oscillators, sample players, envelopes, filters) — that Nota plays
polyphonically with a voice count the user sets, including MPE per-note pitch, pressure
and slide. The user writes one voice; Nota starts, steals and releases voices.

```js
export default device({
  kind: "instrument",
  name: "Two saw",
  voices: 8,
  params: { detune: cents(7), cutoff: hz(2000), release: ms(300) },
  voice: {
    process() {
      const f = note.hz;                       // follows MPE pitch bend
      const x = saw(f) + saw(f * cents2ratio(detune));
      const env = adsr(note.gate, 5, 200, 0.7, release);
      return lowpass(x, cutoff) * env * note.velocity;
    },
  },
});
```

**Why this priority**: The largest Level 3 piece (voices, polyphony, MPE); it builds on
everything in Story 7.

**Independent Test**: Write a two-oscillator subtractive voice with an envelope; play an
eight-note chord with 8 voices and check eight notes sound and release correctly; build
the same as a voice patch and check the renders match.

**Acceptance Scenarios**:

1. **Given** a custom instrument with N voices, **When** more than N notes are held,
   **Then** voices are stolen by the same rule built-in instruments use.
2. **Given** an MPE controller, **When** a note's pitch or pressure changes, **Then** only
   that note's voice follows.
3. **Given** a voice patch with a sample player, **When** the user loads a sample into it,
   **Then** the sample is loaded off the audio thread and saved with the project.

---

### User Story 9 - Keep and share (Priority: P3)

User tools, tool patches and custom devices live in the user library, show up in the
browser, and can be **embedded** in a project so it opens the same on another computer.
Each can be exported to one file and imported from one, with a name, author, version and
description.

**Why this priority**: Sharing is what grows an ecosystem, but each level is useful
locally first.

**Independent Test**: Export a custom MIDI effect, import it on a second machine, put it
on a track and check it plays the same; open a project that embeds it on a machine
without it in the library and check it still works.

**Acceptance Scenarios**:

1. **Given** a project using a library tool or device, **When** it is saved, **Then** a
   copy is embedded so the project does not depend on the library.
2. **Given** an embedded item newer or different from the library's copy of the same
   item, **When** the project opens, **Then** the project uses its embedded copy and offers
   to update either side; it never changes silently.
3. **Given** an exported file, **When** it is imported, **Then** it lands in the library
   and is untrusted until the user allows it, as for projects (FR-014).

### Edge Cases

- A script calls an operation that the MCP server marks as destroying (deleting a version,
  removing tracks): allowed only if the tool is declared as destroying; the Assistant
  still asks before calling such a tool.
- A user tool has the same name as a built-in operation or another user tool: saving is
  refused until the name is unique.
- A user tool calls another user tool, which calls the first: the call depth limit stops it
  and the run is reverted.
- A script runs while the user is dragging something in the UI: runs wait for the gesture
  to end, so the two never interleave in one undo step.
- An operation is renamed or removed in a later Nota version: scripts calling it get a
  clear "operation not found" error naming it; the catalogue keeps renamed operations
  callable under their old name for at least one release.
- A MIDI knob sends values faster than a tool can run: runs are coalesced to the latest
  value; none queue up without bound.
- A listener's event fires while a run of the same listener is still going: the new event
  waits; if more than one is waiting only the latest is kept.
- The user opens a project whose custom device uses a building block this Nota version does
  not have: the device loads bypassed and marked, naming the missing block; the project
  still opens.
- A device patch with a feedback loop and no delay in it: the editor refuses the wire and
  says a delay is needed.
- Sample rate or block size changes while custom devices run: they are rebuilt off the
  audio thread and keep their parameter state.
- A DSP script reads a buffer past its end or divides by zero: indices wrap or clamp and
  division by zero gives zero, so a script cannot crash the engine; non-finite results
  are silenced by FR-026.
- A device's parameters change between versions (renamed, removed, new): values of
  parameters with the same name are kept, automation of a removed parameter stays in the
  project, marked, until the user deletes it or the parameter returns.
- A device editor window is open when its device is moved to another track or into a rack:
  the window follows the device and updates its title.
- Offline render (export, freeze, bounce): custom devices run the same code path, faster
  than real time. Offline render has no block deadline, so the dropout rule of FR-026 never
  bypasses a device there; non-finite output is still silenced.
- A script is running when the project closes or Nota quits: it is stopped and reverted
  before the project closes.

## Requirements *(mandatory)*

### Functional Requirements

**Runtime and catalogue (Level 1)**

- **FR-001**: Users MUST be able to write scripts in JavaScript and run them inside Nota.
- **FR-002**: Every operation in Nota's operation catalogue (the operations the MCP server
  offers) MUST be callable from scripts with the same name, parameters, defaults,
  validation and result, without a hand-written binding per operation; an operation added
  to the catalogue becomes callable from scripts with no extra work.
- **FR-003**: Scripts MUST run outside the audio thread and MUST NOT be able to make the
  audio thread wait for them.
- **FR-004**: A run the user starts (Run, palette, shortcut, MIDI control, MCP, Assistant)
  MUST be one undo step; a run that fails or is stopped MUST leave the project as it was
  before the run. Listener runs follow FR-013a instead.
- **FR-005**: The Scripts panel MUST offer an editor with syntax highlighting, completion
  for operation names and parameters taken from the catalogue, a Run and a Stop control,
  and a console for output and errors with line numbers.
- **FR-005a**: The Scripts panel MUST open in the main window's right-hand side area, the
  one the Assistant uses, from a toolbar toggle, the palette and the View menu. Scripts and
  Assistant are shown independently: with both open, the area is split top (Scripts) and
  bottom (Assistant) by a splitter whose position is remembered; with one open, it takes
  the whole height. The Assistant knows which script is open in the Scripts panel or which
  device is open in a device editor window, so "fix this" or "add a parameter" refers to
  it; its edits arrive as drafts (FR-011a, FR-021a) shown in the same editor. Each device
  editor window (FR-034) MUST offer an **Assistant** pane beside its views, showing the
  same conversations as the main window's Assistant.
- **FR-006**: Each run MUST be limited in wall time (default 2 s for a one-shot run and
  50 ms for an event handler), memory, statements and call depth; reaching a limit stops
  and reverts the run and names the limit.

**User tools (Level 1)**

- **FR-007**: Users MUST be able to declare a user tool with a unique name, a description,
  a safety class (reads / changes / destroys) and typed parameters (number with range and
  default, whole number, yes/no, text, choice from a list, track, clip, device).
- **FR-008**: User tools MUST appear in the command palette, be bindable to shortcuts
  through the key-action catalogue, and be mappable to MIDI controls through MIDI learn.
- **FR-009**: User tools MUST be published through the MCP server and the in-app Assistant
  with their description and parameter schema, under a name that marks them as user tools,
  and the published list MUST update when a tool is added, edited or removed.
- **FR-010**: A user tool's declared safety class MUST be enforced: a tool may not call an
  operation of a higher class; the Assistant's confirmation rules apply by that class.
- **FR-011**: User tools MUST be able to call other user tools.
- **FR-011a**: The operation catalogue MUST offer operations to list, read, create and
  edit user tools and tool patches, so the AI can write them. Anything the AI creates or
  changes MUST land as a **draft**: it does not run, listen or get published until the user
  reviews it — new code, or a diff against the current version, in the Scripts panel or
  Patch editor — and presses **Allow**. Until then the previous allowed version (if any)
  keeps working. The AI cannot allow its own drafts, delete user tools, or change their
  trust.

**Events (Level 1)**

- **FR-012**: Scripts and tools MUST be able to listen for: transport start/stop, bar and
  beat crossings, section changes, tempo change, macro and device-parameter changes, MIDI
  note and CC arriving at a track, selection change, clip and scene launch.
- **FR-013**: Listeners MUST run at control rate, late by no more than one UI frame, and
  MUST NOT change what the audio engine plays in real time except through the project
  edits their handlers make.
- **FR-013a**: Edits made by listener runs MUST NOT enter the undo history; they behave
  like automation playback. Each listener MUST have a **On stop** setting — *Keep* (the
  values stay when the transport stops) or *Restore* (default; the values listeners
  touched go back to what they were when the transport started). A manual edit of a value
  a listener also changes is a normal undoable edit and becomes the new value to restore
  to. A failed listener run still reverts its own partial edits (FR-006).

**Safety and trust**

- **FR-014**: Trust MUST be tied to the content of the code. Nota keeps, on this machine
  only, a fingerprint of every script, tool patch and device patch the user allowed or
  saved here. Any code whose fingerprint is not in that record — from a project, an
  imported file, git, or an edit made outside this Nota — MUST stay off (no runs,
  listeners, publishing or audio processing) until the user allows it. When an item had an
  allowed earlier version, the prompt MUST show what changed. Saving an edit in this Nota
  records the new fingerprint, so the user's own edits keep trust. AI drafts follow
  FR-011a. A device patch that is not trusted loads bypassed and marked.
- **FR-015**: Scripts MUST have no access to the file system, network, processes, the
  clipboard, environment or the host runtime; their only reach is Nota's operation
  catalogue and their own console.

**Tool patches (Level 2)**

- **FR-016**: The Patch editor MUST let users build user tools from boxes and wires: events,
  every catalogue operation and user tool, values, math, comparison, logic, branching,
  loops over lists, random, and a console print.
- **FR-017**: The editor MUST check wire types as the user connects and refuse connections
  that cannot work, saying why.
- **FR-018**: Tool patches MUST run in the same runtime as scripts, under the same limits,
  undo and trust rules, and MUST be published the same way (FR-008, FR-009).
- **FR-019**: Every edit in the Patch editor MUST be undoable.
- **FR-020**: A tool patch MUST be viewable as an equivalent read-only script.

**Custom devices (Level 3)**

- **FR-021**: Users MUST be able to make custom MIDI effects, audio effects and
  instruments, each either as a DSP script (FR-035) or as a device patch from building
  blocks that ship with Nota; users MUST NOT be able to load their own native code.
- **FR-021a**: The operation catalogue MUST offer operations to read and edit custom
  devices — read and write the DSP script, list the building blocks, add, remove and
  connect boxes, set formula text, mark parameters, lay out the card — so the AI can build
  custom devices. AI edits follow the draft rule of FR-011a: a new device does not process
  audio or MIDI, and a changed one keeps playing its previous allowed version, until the
  user reviews the code or patch with its changes and presses **Allow**.
- **FR-022**: Custom devices MUST run inside the audio engine under the real-time rules: no
  allocation, locking or I/O on the audio thread; a device's program is prepared off the
  audio thread and handed over as a new snapshot.
- **FR-023**: Editing a custom device while it plays MUST take effect within one second,
  without clicks (audio: the old and new versions cross-fade) and without hanging notes
  (MIDI and instruments: notes started by the old version are released), keeping
  parameter values whose names did not change.
- **FR-024**: Inputs a user marks as parameters MUST behave like built-in device
  parameters: automation, MIDI learn, macros and rack mappings, presets, MCP access,
  undo.
- **FR-025**: A custom device MUST have a device card laid out by the user from a set of
  controls (knob, slider, toggle, menu, number box, XY pad, meter, scope, text label),
  following `DESIGN.md`; with no layout, the card lists the parameters.
- **FR-026**: A custom device that produces non-finite values MUST be silenced within the
  block and marked; denormals MUST be flushed so they cannot slow it down. Custom devices
  have no fixed CPU budget: a custom device MUST be bypassed and marked only when the
  engine misses a block deadline (a dropout) and that device caused it — its own time in
  that block was at least the amount the block ran over; if several qualify, the one that
  took the most time. The mark names the reason and the user can turn the device back on.
  Neither fault may affect other devices.
- **FR-027**: Custom devices MUST report their latency for delay compensation and MUST
  give the same result in offline render as in real time.
- **FR-028**: Custom instruments MUST support a user-set voice count, the engine's voice
  stealing rule and MPE per-note expression.
- **FR-029**: Device patches MUST be built as a graph of building blocks, and the graph
  MUST offer **formula boxes**: a box whose behaviour is a snippet of DSP script (FR-035)
  over the box's inlets, outlets, state and parameters by name. A formula box:
  - is checked and compiled off the audio thread when the user confirms the text; an error
    names the line and column and the box keeps its last working version;
  - runs under the same real-time rules as built-in blocks (FR-022, FR-036);
  - runs per sample in audio patches and per event in MIDI and control paths;
  - is covered by the fault protection of FR-026 like any other block.

**Device on a track and its editor window (Level 3)**

- **FR-034**: Custom devices MUST be added, moved, copied, deleted, grouped in racks,
  saved as presets and undone like built-in devices of their kind. Each has a device card
  in the chain (FR-025) with an **Edit** button that opens the device's own **editor
  window**: a separate, resizable window, one per device, titled with track and device
  name, with a **Code** view (the DSP script editor: highlighting, completion for the
  language's functions and the device's parameters, errors at their line and column) and a
  **Patch** view (the Patch editor for that device), and an Assistant pane that can be shown
beside either view (FR-005a). Applying a change in either view is
  one undo step. Closing the window never loses unapplied text: it stays as that device's
  unapplied draft until applied or discarded.

**DSP script (Level 3)**

- **FR-035**: A **DSP script** MUST be written in a strict subset of JavaScript: the same
  syntax, editor and highlighting as Level 1 scripts, declared with
  `export default device({ kind, name, params, ... })`. It offers:
  - numbers (64-bit internally), booleans, `const`/`let` and device-level state, `if`/
    `else`, the conditional operator, arithmetic, comparison and logical operators,
    functions declared in the script (no recursion), and `for` loops whose bound is known
    when the program is prepared;
  - fixed-size buffers and tables declared once (`buffer(seconds)`, `table(n)`), read and
    written by index with interpolation and wrap-around;
  - a standard library: math (`sin`, `tanh`, `exp`, `pow`, `clamp`, `mix`…), conversions
    (`dbToGain`, `midiToHz`, `cents2ratio`…), filters, envelopes, oscillators, delay reads,
    noise and smoothing, and the transport (tempo, position, playing);
  - parameter declarations (`percent`, `db`, `hz`, `ms`, `noteValue`, `choice`, `toggle`…)
    with range, default and unit, which become device parameters (FR-024);
  - per kind, the entry points the engine calls: `process(l, r)` per sample for audio
    effects (with sidechain input when declared); `onNote`, `onNoteOff` and `onTick` for
    MIDI effects (`onCC` once controllers reach the MIDI-effect chain), sending notes with
    `send()` at a sample position, `beats(b)` converting beats to samples at the tempo;
    `voice.noteOn`, `voice.noteOff` and `voice.process()` per voice for instruments, with
    the note's pitch, velocity and MPE expression; and `init()` when the device is prepared
    or the sample rate changes.
- **FR-036**: Anything outside the subset MUST be refused when the script is checked,
  with the line, the column and a reason the user can act on ("objects cannot be created
  in process", "this loop has no fixed bound", "recursion is not allowed"): no objects,
  strings, closures, arrays created at run time, `new`, exceptions, `eval`, imports, or
  access to anything but the device's own state, buffers, parameters and inputs. The only
  objects are the event records the engine passes in (a note, a controller, the voice's
  note), which a script may copy with changes (`{ ...n, pitch: n.pitch + 7 }`).
- **FR-037**: A DSP script MUST be checked and compiled off the audio thread into a
  program the engine runs on the audio thread without allocation, locking, I/O or garbage
  collection; all of its memory is reserved when the program is prepared. A device patch
  MUST compile to the same kind of program, so Code and Patch are two views of one device
  and give the same sound.
- **FR-038**: Every program MUST be bounded per call: the engine stops a call that runs
  past its bound, silences the device for that block and marks it with the line where it
  stopped (FR-026 then applies); no user program can hang the audio thread.
- **FR-039**: A DSP script and the device patch of the same device MUST stay in step: a
  code-written device shows in Patch as one formula box with its parameters and inputs; a
  patch-built device shows in Code as an equivalent read-only script until the user
  chooses **Convert to code**, after which the code is the source.

**Library and sharing**

- **FR-030**: User tools, tool patches and custom devices MUST be stored in the user
  library. Custom devices are saved from the card's menu (**Save**, **Save as…**) and
  listed in the browser's **Patch** section on the tab of their kind, where they are added
  to a track like any device; tools and tool patches are listed in the Scripts panel.
- **FR-031**: Projects MUST embed every tool, patch and device they use, and MUST open with
  the embedded copy when the library copy differs, offering (never forcing) an update.
- **FR-032**: Each item MUST export to one file and import from one, carrying name, author,
  version and description; imported items are untrusted until allowed (FR-014).
- **FR-033**: The format of scripts, patches and devices MUST carry a version so later
  Nota versions can open older ones.

- **FR-040**: All of this feature MUST sit behind one experimental feature flag,
  **Scripting**, in a new **Settings › Experimental** page that lists Nota's experimental
  features, each with a switch and one line on what it adds. The flag is off by default and
  is read when Nota starts, so a change applies at the next start; the page says so. With
  it off nothing of this feature is offered: no Scripts panel, its key or menu items, no user
  tools in the palette, Shortcuts or MCP server, no listeners, no scripting or custom-device
  MCP operations, no Custom devices in the browser or palette, and no Edit on a custom
  device. A project that already holds scripts or custom devices still opens, plays its
  custom devices as before (trust rules unchanged) and keeps them when saved.

### Key Entities

- **Operation**: an entry in Nota's catalogue — name, description, typed parameters, result,
  safety class. Built-in ones come from the MCP layer; user tools add to them.
- **Script**: JavaScript source with an optional tool declaration and listeners.
- **User tool**: an operation made by the user — from a script or a tool patch — with a
  unique name, description, safety class, parameters, and its bindings (shortcut, MIDI);
  it has an allowed version and, while one is pending, a draft (FR-011a).
- **Listener**: an event kind plus the handler to run; enabled or not.
- **Patch**: boxes, wires and their layout. A *tool patch* compiles to the same form as a
  script; a *device patch* compiles to a real-time processing graph.
- **Building block**: a box that ships with Nota — MIDI, control or audio — with typed
  inlets/outlets and optional state.
- **Custom device**: a device on a track with its kind (MIDI effect, audio effect,
  instrument), its source (a DSP script or a device patch), parameters, card layout, voice
  count (instruments), latency, an allowed version and, while one is pending, a draft.
- **DSP script**: the text source of a custom device, in the JavaScript subset of FR-035.
- **Device program**: what a DSP script or device patch compiles to; prepared off the
  audio thread, run by the engine on the audio thread, replaced as a whole on each edit.
- **Device editor window**: the per-device window with the Code and Patch views.
- **Trust record**: on this machine only, the fingerprints of code the user allowed or saved here; an item is trusted when its current fingerprint is in the record.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A user who knows basic JavaScript writes, runs and undoes a "transpose all
  notes on the selected track" script in under 5 minutes using only the in-app
  completion and examples.
- **SC-002**: 100 % of the operations the MCP server offers are callable from scripts, and
  the smoke test checks a sample from each tool group.
- **SC-003**: A user tool saved in Nota is visible to a connected MCP client within
  2 seconds, without restarting either side.
- **SC-004**: An endless-loop script is stopped within its limit plus 0.5 s; during that
  time the UI keeps responding and playback has zero dropouts.
- **SC-005**: Over a 10-minute session with 20 listeners firing on every beat at 140 BPM,
  playback has zero dropouts attributable to Level 1–2 code.
- **SC-006**: Before the user allows them, 0 scripts from an untrusted project or file
  run.
- **SC-007**: A non-programmer builds the "alternate mute every bar" tool patch in under
  10 minutes in a moderated test.
- **SC-008**: A custom MIDI effect adds no timing error: its notes land on the same sample
  as the equivalent built-in MIDI effect's.
- **SC-009**: A custom audio effect of about 50 building blocks costs no more than twice
  the CPU of a comparable built-in effect (e.g. the tremolo in Story 7 vs. a built-in
  modulation effect at the same settings).
- **SC-010**: Editing a playing device patch is heard within 1 second with no click
  measurable above −90 dBFS at the swap.
- **SC-011**: A project with embedded tools and custom devices opens and plays the same on
  a second machine with an empty user library.
- **SC-012**: A DSP-script audio effect of about 30 lines (the Soft drive or the tremolo of
  Story 7) costs no more than three times the CPU of a comparable built-in effect, and the
  same device built as a patch renders the same audio to within −120 dBFS.
- **SC-013**: A custom instrument written as a DSP script plays 16 voices at 48 kHz on the
  reference machine with zero dropouts.
- **SC-014**: 100 % of the language features FR-036 refuses are reported when the script is
  checked, never on the audio thread; a fuzz run of 10 000 generated scripts causes zero
  crashes, hangs or allocations on the audio thread.
- **SC-015**: A user can have the Scripts panel and the Assistant open at once and, in a
  moderated test, get the Assistant to change the open script or device and allow the
  draft without closing either, in under 3 minutes.

## Assumptions

- The JavaScript engine is Jint (pure .NET, BSD-2-Clause): no native dependency, isolated
  from the .NET runtime by default, with built-in limits on time, memory, statements and
  recursion. The plan confirms the licence check and adds the `LICENSES/third-party.md`
  row (constitution III).
- The catalogue is generated from the existing MCP tool classes (`src/managed/Nota.Mcp/
  Tools/*`, their `[McpServerTool]` descriptions and `ToolSafety`), so the MCP server, the
  Assistant and scripts share one source; calls go through the same UI-thread dispatch and
  undo the MCP tools use today.
- Event handlers are not a real-time MIDI path: changing the notes themselves in real time
  is Level 3's job (Story 6).
- Level 3 building blocks and the DSP program interpreter are new native code in the
  engine behind the C ABI (constitution II). DSP scripts are parsed and checked on the
  managed side (the same JavaScript parser Level 1 uses) and compiled there into a compact
  program; the engine validates the program again before accepting it, prepares its memory
  off the audio thread and runs it on the audio thread. A patch compiles to the same
  program. The managed side never runs on the audio thread. An interpreter comes first;
  compiling programs to machine code is a later optimisation, not part of this spec.
- The Patch editor is one editor for both patch kinds; the box browser shows only the
  blocks valid for the kind being edited.
- Not in this feature: a step debugger with breakpoints (console and error lines only;
  for DSP scripts, value probes shown in the editor's margin are a later improvement),
  general JavaScript on the audio thread,
  hosting plug-ins inside a patch, video or graphics programming, networking (OSC), a
  public online gallery for sharing.
- Script and patch formats are text-based (diff-friendly) and live under the existing
  user-library folder.

## Nota Compliance Checklist *(review before implementation; re-check in tasks.md)*

- [ ] Every new source file will carry the AGPL-3.0-only SPDX header (two lines, see CONTRIBUTING.md)
- [ ] No new dependency — or: license checked, AGPL-compatible, `LICENSES/third-party.md` row planned *(Jint)*
- [ ] Audio-thread impact considered: no alloc / lock / I/O on the audio thread (AR-6), command queue for data in (AR-4), immutable snapshots for structural edits (AR-5) *(Level 3)*
- [ ] Managed/native crossings go through the pure C ABI in `src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` only (AR-7); JUCE confined to `modules/pluginhost/` and `modules/pluginscanner/src/backends/juce/` (`0` dynamic exports)
- [ ] Engine readability & architecture gates (when touching native code): `PUBLIC include/` vs `PRIVATE src/` isolation (`test_headers_compile`), `< 180`-line self-contained `Engine::*` headers, split `> 400`-line devices / no `> 1,000`-line monoliths, `*_mac.mm` for ObjC++, strict C++20 (`NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, `dev-asan`), clean `.clangd`, and mandatory `clang-format -i` on all modified C/C++/ObjC++ files before finishing
- [ ] Smoke-test impact assessed: engine behaviour change → extend `tests/Nota.SmokeTest`
- [ ] User-visible change → `CHANGELOG.md` `[Unreleased]` entry planned (and FEATURES.md / user docs via the nota-features / nota-docs skills when working with an agent that has them)
- [ ] UI change → follows `DESIGN.md` (Studio design language)
