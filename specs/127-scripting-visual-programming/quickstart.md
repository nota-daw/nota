# Quickstart: validating scripting, patches and custom devices

How to check that each delivery step works end to end. The details live in
[contracts/](contracts/) and [data-model.md](data-model.md).

## Prerequisites

- A build: `scripts/build-win.ps1` (Windows) or `scripts/build.sh` (macOS) /
  `scripts/build-linux.sh`. Each runs the smoke test.
- For the MCP checks: Settings › AI control (MCP) on, and an MCP client (Claude Code or Claude
  Desktop) connected to the loopback URL it shows.
- Tests use `NOTA_DATA_DIR` pointed at a temporary folder, so the library and trust store
  start empty.

## Step 1 — runtime, user tools, safety

| # | Do | Expect |
|---|---|---|
| 1 | Two MIDI clips. Scripts › New, `for (const c of nota.get_overview().tracks[0].clips) nota.set_clip_notes(…+12…)`, Run. | Notes up an octave; one Undo restores both clips (US1-1, FR-004). |
| 2 | Add `nota.nope()` on line 7 and run. | Console: `Line 7: …`; the project is unchanged; no undo entry (US1-2). |
| 3 | `while (true) {}` and run. | Stopped within 2.5 s; the UI keeps responding; playback has no xrun (SC-004). |
| 4 | Make the user tool "Double tempo" (`can: "change"`), save. | It appears in the palette, under Preferences › Shortcuts › Your tools and in the client's `tools/list` as `user_double_tempo` within 2 s (SC-003). |
| 5 | Declare `can: "read"` and call `nota.set_tempo` inside. | `NotaError` naming the ceiling; nothing changed (US4-5). |
| 6 | Ask the Assistant "make a tool that humanizes the selected notes". | A **draft** item with the diff bar; it is not in `tools/list` until Allow (US2-7). |
| 7 | Save a project with an embedded script, change the `.js` in the bundle outside Nota, reopen. | Trust bar; that script is off and Review shows the changed lines; the others run (US4-2). |
| 8 | Smoke test: `ScriptingTests` | Catalogue parity sample (one call per tool group, SC-002), limits, cancel/undo, trust and the safety ceiling all pass. |

## Step 2 — events

| # | Do | Expect |
|---|---|---|
| 1 | `on("bar", ({bar}) => log(bar))`, play 8 bars. | 1…8 logged, each within one UI frame of the bar line. |
| 2 | A Chorus section listener raises a send with On stop: Restore; play through, stop. | The send is back at its old value; the undo history has no entries from it (US3-5). |
| 3 | A handler that throws, three bars in a row. | Turns itself off with a console line (US3-3). |
| 4 | 20 listeners on `beat` at 140 BPM for 10 minutes (smoke perf variant). | Zero xruns attributed (SC-005). |

## Step 3 — tool patches

Build "Alternate mute" (mockup § 3) and enable it. Track 1 mutes on odd bars. Show as script
prints the equivalent JavaScript. Undo and redo every editor edit (US5).

## Steps 4–7 — device patches

| # | Do | Expect |
|---|---|---|
| 1 | MIDI patch "fifth up, half velocity, 1/16 later", one note at 120 BPM (offline render). | Two notes; the second starts exactly 0.125 s × sr samples later (SC-008). |
| 2 | Edit a box while a held note plays. | The new version within 1 s; no hanging note (US6-2). |
| 3 | Tremolo (patch-format example) on a track; automate Depth. | The render matches the reference within −90 dBFS; automation is followed (US7). |
| 4 | Formula typo `phas`. | Line 3, col 33 error on the box; the sound continues (US7-5). |
| 5 | Formula `out = 1/0`. | The device is silenced in that block and marked "non-finite"; other tracks are unaffected (FR-026). |
| 6 | `PatchDeviceTests.DropoutBlame`: a test block that spins for longer than the period. | One xrun, the device bypassed from the next block and marked; no bypass in offline render. |
| 7 | `tests/perf`: the 50-block patch vs a comparable built-in. | Ratio ≤ 2.0 (SC-009). |
| 8 | Patch instrument with 8 voices, an 8-note chord, then a 9th note. | Stealing as the built-ins do; MPE pitch per note (US8). |

## Step 8 — sharing

Export a device patch, import it with an empty `NOTA_DATA_DIR`: it is untrusted until allowed,
then plays the same. A project that embeds it opens with no library copy (SC-011).
