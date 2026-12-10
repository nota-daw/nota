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
| 8 | Open Scripts and the Assistant from the title bar; open "Double tempo"; ask the Assistant "add a parameter for the factor". | Both visible, split top and bottom; the draft appears in the open editor with its diff (FR-005a, SC-015). |
| 9 | Smoke test: `ScriptingTests` | Catalogue parity sample (one call per tool group, SC-002), limits, cancel/undo, trust and the safety ceiling all pass. |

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

## Steps 4–7 — custom devices

| # | Step | Do | Expect |
|---|---|---|---|
| 1 | 4 | Drag Custom audio effect onto a track, press Edit. | Starter script with one Gain parameter; the card shows it; the window is titled track · device (US10-1, US10-2). |
| 2 | 4 | Write the Soft drive script (spec US7), Ctrl+S. | Heard within 1 s; one Undo restores the previous script (US10-3, US10-4). |
| 3 | 4 | Typo `tanhh` on line 5, apply. | `Line 5, col …: Unknown name "tanhh"`; the last version keeps playing. |
| 4 | 4 | `while (true) {}` in `process`; `let o = {}`; a recursive function. | Each refused at check time with its message (FR-036, SC-014). |
| 5 | 4 | `process(l, r) { return [1 / 0, 0]; }` applied. | Silent in that block, marked non-finite; other tracks unaffected (FR-026). |
| 6 | 4 | Tremolo script vs reference render; automate Depth; export. | Within −90 dBFS; automation followed; export equals real time (US7, FR-027). |
| 7 | 4 | `CustomDeviceTests.DropoutBlame` (a test intrinsic that spins). | One xrun, bypassed from the next block and marked; no bypass offline. |
| 8 | 4 | `tests/perf`: Soft drive and tremolo vs built-ins. | Ratio ≤ 3.0 (SC-012). |
| 9 | 4 | Ask the Assistant in the editor window's pane: "make it a tremolo with rate and depth". | A draft with a diff; silent until Allow (US7-7). |
| 10 | 5 | Fifth-echo MIDI script (spec US6), one note at 120 BPM offline. | Two notes; the second exactly 0.125 s × sr later, at half velocity (SC-008). |
| 11 | 5 | Apply a change while a note is held. | No hanging note; the new version within 1 s (US6-2). |
| 12 | 6 | Two-saw instrument (spec US8), 8 voices, an 8-note chord, then a 9th note. | Stealing as the built-ins do; MPE pitch per note; 16 voices with no dropout in the perf case (US8, SC-013). |
| 13 | 7 | Switch the tremolo to Patch. | One script box with its parameters; wire a built-in filter after it; the render matches the code + filter version (US10-6, FR-039). |
| 14 | 7 | Build the tremolo as a patch with a formula box; compare with the script render. | Equal within −120 dBFS (SC-012). |

## Step 8 — sharing

Export a device patch, import it with an empty `NOTA_DATA_DIR`: it is untrusted until allowed,
then plays the same. A project that embeds it opens with no library copy (SC-011).
