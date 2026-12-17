# Contract: what a script sees

The global environment of every run. Nothing else exists: no `require`, `fetch`, `XMLHttpRequest`,
timers, file system, `process` or CLR access ([research R1](../research.md#r1), FR-015).

## `nota` — the operation catalogue

```js
const t = nota.get_transport();                 // every catalogue operation, by its MCP name
nota.set_tempo({ bpm: 128 });                   // one object argument, as the MCP schema
nota.user_humanize({ amount: 30 });             // user tools too
```

- **Calls are synchronous.** Each returns the tool's result as plain JSON values (objects,
  arrays, numbers, strings, booleans, `null`).
- **Errors.** Wrong arguments, a refusal (recording in progress) or a tool error throw a
  `NotaError` with the tool's English message and `.tool`.
- **Safety ceiling.** Calling an operation above the run's ceiling throws
  `NotaError("…needs 'destroy', this tool can 'change'")` (FR-010). The ceiling is the tool's
  `can`. A plain script run from the panel has the ceiling `destroy` and asks once per run
  before its first destroying call, as the Assistant does.
- **Bound names.** `nota.list()` returns `[{ name, description, safety }]`.
  `nota.describe(name)` returns the schema.

## `tool(declaration)` — make the script a user tool

```js
export default tool({
  name: "Humanize",
  description: "Nudge timing and velocity of the selected notes",
  can: "change",                                   // read | change | destroy
  params: {
    amount: percent(20),                           // number 0–100, default 20, unit %
    timing: ms(0, 50, 10),
    keepDownbeats: yesNo(true),
    track: track(),                                // a track picker in the palette form
    mode: choice(["Light", "Heavy"], "Light"),
  },
  run({ amount, timing, keepDownbeats, track, mode }) { /* … */ return { changed: 112 }; },
});
```

Parameter helpers: `number(min, max, def, unit?)`, `int(min, max, def)`, `percent(def)`,
`ms(min, max, def)`, `yesNo(def)`, `text(def)`, `choice(options, def)`, `track()`, `clip()`,
`device()`. Each accepts `.describe("…")`. The declaration is evaluated when the item is
saved (with `run` not called), with the same limits as a run.

A script without `tool(...)` is run from the panel's **Run** only.

## `on(event, handler, options?)` — listeners (step 2)

```js
on("section", ({ name, entering }) => {
  if (name === "Chorus") nota.set_send({ track: 3, send: 0, value: entering ? 0.7 : 0.4 });
}, { onStop: "restore" });                         // restore (default) | keep
```

| Event | Payload |
|---|---|
| `transportStart` / `transportStop` | `{ beat }` |
| `bar` / `beat` | `{ bar, beat }` (1-based bar) |
| `section` | `{ name, index, entering }` |
| `tempo` | `{ bpm }` |
| `macro` / `param` | `{ track, device, param, value }` (filter by `{ track, device, param }`) |
| `midiNote` | `{ track, pitch, velocity, channel, on }` |
| `midiCc` | `{ track, cc, value, channel }` |
| `selection` | `{ tracks, clips }` |
| `clipLaunch` / `sceneLaunch` | `{ track, scene }` / `{ scene }` |

Handlers run one at a time per listener. If events queue up, only the latest is kept (spec
§ Edge Cases). Their edits are not undo steps (FR-013a): the engine's history is suspended
around each changing call. A listener can call read and change operations, never destroy
ones (there is no one to ask during playback). Every option other than `onStop` is a filter:
each key must equal the payload's (`section` matches the section's `name`). Restore keeps one
journal per script, so two of its listeners on one target restore the value from before the
start; a failed handler run puts back its own partial edits. The top level runs once when
the script starts listening; `on(...)` in a one-shot run only checks its arguments.

## Console and helpers

`log(...values)` and `warn(...values)` write to the console. Helpers: `clamp(v, lo, hi)`,
`jitter(range)` (a uniform value in ±range) and `seed(n)` (makes `jitter` repeatable). There is
no `sleep` or timer: a run is not a timeline. Timing comes from listeners.

## Limits

[Research R6](../research.md#r6). When a limit is reached, the run throws an uncatchable
`LimitError` naming the limit, and the run is reverted (FR-006).
