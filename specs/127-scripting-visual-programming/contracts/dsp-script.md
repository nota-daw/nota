# Contract: the DSP script

The text source of a custom device, and of formula boxes in device patches. A strict subset
of JavaScript, checked and compiled by `Nota.Scripting/Dsp` into a device program
([device-program.md](device-program.md)); decisions in [research R15](../research.md#r15).

## Shape

```js
export default device({
  kind: "audio",                       // "audio" | "midi" | "instrument"
  name: "Soft drive",
  params: { drive: percent(30), tone: hz(4000, 200, 16000) },
  inputs: { sidechain: false },        // audio: declare a sidechain input
  latency: 0,                          // samples, a constant or a const expression
  card: { /* optional layout, patch-format.md § card */ },

  init() { lp = 0; },                  // load, sample-rate change, reset
  process(l, r) { …; return [l, r]; }, // audio: per sample
});
```

| Kind | Entry points the engine calls |
|---|---|
| `audio` | `init()`, `process(l, r)` → `[l, r]` (or one number for mono-to-both); with a sidechain, `process(l, r, sl, sr)`; optional `block()` once per block before the samples |
| `midi` | `init()`, `onNote(n)`, `onNoteOff(n)`, `onTick(t)` (once per block, with `t.from`/`t.to` in beats); output with `send(note)`. `onCC(c)` is refused until controllers reach the MIDI-effect chain (T155) |
| `instrument` | `init()`, `voices: 1–64`, `voice: { noteOn(), noteOff(), process() → number or [l, r] }`; the voice sees `note` |

Missing optional entry points mean pass-through (audio, MIDI) or nothing. A MIDI effect
without `onNoteOff` releases what `onNote` started for a note when that note ends, each
note as late as it started.

## Values and state

- **Numbers** are 64-bit; booleans; no strings at run time.
- **Device state**: identifiers assigned without a declaration in `init`, and top-level
  `let`, persist across calls; they are listed in the editor's margin. **Voice state**:
  identifiers assigned in `voice.noteOn` without a declaration, one copy per voice, from 0
  at every new note (as built in step 6: `voice` is an object of entry points, so it holds
  no `let`). Each voice also has its own copy of every stateful call's state, cleared
  when a note starts its voice (a steal or retrigger too).
- **`const`** at top level must be computable at load time (constants, `sr`, other consts).
- **Buffers and tables**: `const d = buffer(2.0)` (seconds, per channel as declared),
  `const t = table(1024, i => sin(tau * i / 1024))` (filled at load). Index reads
  interpolate (`d.read(ms(250))`, `t.at(x)`); writes `d.write(x)`, `t[i] = x`; indices wrap.
- **Event records** (read-only fields; copy with changes using spread):
  - note: `pitch` (0–127), `velocity` (0–1), `channel`, `at` (samples into the block),
    `id`; `send({ ...n, pitch: n.pitch + 7, at: n.at + beats(delay) })`. A copy changes
    `pitch`, `velocity` and `at`; `channel` and `id` are read only and a sent note keeps
    those of the note it came from. `noteOn(pitch, velocity = 1, at = 0)` and
    `noteOff(pitch, at = 0)` make a note (in `onTick`, say); `beats(b)` is b beats in
    samples at the current tempo. A note sent late waits in a queue of 512; past that it
    is dropped and counted. Records never leave the entry that made them.
  - CC: `number`, `value` (0–1), `channel`, `at`.
  - voice `note`: `pitch`, `hz` (with MPE bend), `velocity`, `gate`, `pressure`, `slide`.
    Read only, in the voice's entries only.
- **Samples** (instruments, step 6): `const s = sample()` at top level declares one of up
  to 8 slots; the user loads a sound into it on the card (mono, up to 10 minutes). In the
  voice: `s.play(speed = 1, loop = 0)` plays it from the start of the note (one value, or
  two with `const [l, r] = s.play(…)`); `s.read(position, channel)` reads a frame
  (interpolated); `s.length` (frames) and `s.rate` (its own rate) anywhere. An empty slot
  plays silence.
- **Stateful library calls** keep their own state per call site: `lowpass(x, cutoff)`,
  `saw(f)`, `adsr(note.gate, a, d, s, r)`, `smooth(param)`.

## Parameters

`percent(def)`, `db(def, min, max)`, `hz(def, min, max)`, `ms(def, min, max)`,
`cents(def)`, `noteValue("1/16")`, `number(def, min, max, unit)`, `int(def, min, max)`,
`choice(["Soft", "Hard"], def)`, `toggle(def)`; `.describe("…")`. Inside entry points a
parameter reads as its current value in display units except `percent` (0–1) and `db`
(dB); `smooth(p)` gives a click-free value.

## Library

Read from the engine's intrinsic catalogue ([research R16](../research.md#r16)); the
editor completes it and `list_dsp_library` returns it. Constants: `sr`, `pi`, `tau`, `e`,
`bpm`, `beat`, `playing`.

## Refused at check time (FR-036)

Each with line, column and this message (or a close one naming the construct):

| Construct | Message |
|---|---|
| object literal (not an event copy), `new`, `class` | "Objects cannot be created in a device." |
| string outside `name`, `choice` and `.describe` | "Text is only allowed in names and labels." |
| array literal (not `return [l, r]`), `.push`, closures | "Lists cannot be created while the device runs." |
| `while`, `do`, `for` without a provable bound ≤ 256 | "This loop has no fixed bound." |
| a function calling itself, directly or not | "Recursion is not allowed." |
| `try`, `throw`, `async`, `await`, `yield`, `this` | "… is not available in a device." |
| `import`, `require`, `eval`, `Function`, unknown global | "Unknown name "x"." |

## Run-time rules

Division by zero is 0; `sqrt`/`log` of invalid input is 0; indices wrap; a non-finite
output is silenced by the host (FR-026). A call can never exceed its static cost bound
([R22](../research.md#r22)); the backstop marks the device "stopped at line N" (FR-038).

## Formula boxes

A formula box's text is a body of statements over its inlets (read-only names), outlets
(assign to them) and box state (`let` at the top of the text). It runs per sample in audio
paths and per event in MIDI paths. Errors read `Line L, col C: message`; the box keeps its
last working version (FR-029).
