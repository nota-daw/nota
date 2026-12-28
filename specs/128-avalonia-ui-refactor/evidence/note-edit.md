# 043 · Note editing across clips, and audition

Base 32665a79 (042 on 041 and 040). Windows 10 Pro 19045 x64, 4 logical processors, 8 GB, .NET SDK
10.0.404, Release, disposable headless fixtures. Local runs use a native engine built from
7fa18370. The native changes merged since then are covered by CI only.

## SC-001 and SC-002 · cases and ownership

| Decision | Before | Owner |
|---|---|---|
| What cancelling a drag puts back, also after a reload | two lists in the grid, as they were at the press | NotePress |
| Which notes a sweep or a drag addresses after a reload | their indices | HeldNotes, from 042 |
| When an index drag is stale | NoteDragTargets | NoteDragTargets, unchanged |
| Which notes a lasso takes | inside the grid | LassoLoop |
| Rows and folding | PianoRowMap | PianoRowMap, its pure cases now in xUnit |

1. **Owner and active clip.** NoteOwnerChecks drives the real grid on two engine clips. A cancelled
   move leaves every note in its clip and the active clip as it was. A note moved into the next clip
   belongs to that clip, and Undo returns it to its own.
2. **Focus loss.** The note being heard gets one note-off, and the preview is cancelled with nothing
   committed. G3, the stretch cases, was repeated: `--piano-roll-stretch` passes with 22 checks.

## Defects, fixed in their own commit

12 of the 20 cases in NoteOwnerChecks fail on the base:

- **Draw.** Pressing on empty grid and dragging removed the new note, with nothing arriving
  meanwhile. The check from #617 compared the index of the added note with the notes at the press.
- **Sweeps.** Erase and Mute kept indices over a reload, so they removed or muted the note that had
  taken the index.
- **Strokes.** Paint and Line wrote back the clip as it was at the press. A note recorded meanwhile
  was lost.
- **Cancelled drags.** When a take landed during a move or a trim, the drag ended by writing the notes
  of the press to the engine. The recorded note was lost, without an undo step.
- **Moves.** When the notes were replaced and their number stayed the same, the drag went on with
  another note. The same happened when a note crossed into the next clip, which renumbers both clips.

One expectation of the #617 regression case changed. An edit removes the held note during a move. The
case expected the cancelled drag to put that note back, which undid the other edit outside Undo. The
note now stays removed. The rest of the case is as it was: no exception, nothing committed, drag over.

## Retained

Pointer routing, hit testing, drawing, auto-scroll, the keys column and audition stay in the view.
Follow Playhead and the viewport limits are unchanged. A move, trim or duplicate still ends when the
number of notes changes, and a velocity or stretch drag still carries on over a take. The follow and
viewport scenarios moved from Program.cs to PianoRollFollowChecks and PianoRollViewportChecks as they
were. FoldTests keeps the 2,000-note budget, the pad and the persistence cases.


## Timing

A temporary harness, not committed, shows a 640×380 Piano Roll with two 16-beat clips of 64 notes
each. Its 120-frame cycle drags a note from the first clip into the next and back for 60 frames, with
two recording refreshes, then follows the playhead zoomed in for 60 frames. 30 s warm-up and 60 s
measured, base and candidate alternating. Interval is the time from frame to frame, p50/p95/p99 in ms.
Both versions committed the same 23 moves in every run.

| Pair | Base | Candidate | p95 | Bytes base / candidate | Xruns |
|---|---|---|---:|---:|---:|
| stop 1 | 48.924/52.509/56.377 | 49.756/55.747/60.859 | +6.2% | 383630288 / 382808080 | 0 / 0 |
| stop 2 | 49.262/52.212/54.488 | 49.353/52.483/55.192 | +0.5% | 383922568 / 382986032 | 0 / 0 |
| stop 3 | 49.011/52.402/55.100 | 48.852/52.483/55.083 | +0.2% | 383488608 / 382258680 | 0 / 0 |
| play 1 | 50.313/57.783/69.023 | 50.223/56.645/63.668 | -2.0% | 393103712 / 392357432 | 0 / 0 |
| play 2 | 50.293/56.515/64.247 | 50.068/56.213/62.539 | -0.5% | 392688744 / 392426984 | 0 / 0 |
| play 3 | 49.868/54.001/61.936 | 49.900/53.867/56.714 | -0.2% | 392726808 / 392024112 | 0 / 0 |

No pair passes 10%, and allocations fall by 0.1% to 0.3%.

## Verification

Local Windows build on top of 042. 595 unit tests, the 28 headless routes of scripts/build-win.ps1
and the localization check passed. The changed-file architecture check reports 12 keys, 0 above
candidate limits. The ceilings fall for the grid's OnPointerPressed from 72 to 71, NoteGrid from 1431
to 1426 lines and PianoRollView from 2992 to 2990. The full smoke run was not repeated locally,
because it runs out of memory on this 8 GB machine. Its `--piano-fold` part passed. The pull request's
CI runs the platform builds with the full smoke, and the package merges only after they pass.

No file-format change. No new dependencies or native edits.

## Review follow-up

Three more defects came up in review, all reproduced in NoteOwnerChecks:

- A recording's refresh ended a Draw drag, because the added note made the count differ from the
  press. Draw now goes on over refreshes and takes, also when the engine has not heard of the new note
  yet.
- When the held note was gone, the drag stayed half alive, and the next refresh threw on the UI
  thread. It now ends at once, over the notes as they were loaded.
- From the second refresh on, dropping a Draw drag could duplicate another note, also in the next
  clip. The drawn note was told from the others by its index, and a refresh sorts it in among them.
  NotePress now keeps which notes the drag placed.

For the first two, seven of the 24 cases fail without the fix. 597 unit tests, the piano-roll routes,
--editor-regressions, --layout and --commands passed again. The architecture check reports 16 keys, 0
above candidate limits. The timing was not repeated: the change is read on a reload during a drag, and
the timed drags were moves, whose path is the same.

For the third, two of its three new cases and its unit test fail without the fix. 598 unit tests,
--piano-roll-viewport (27 owner cases), --piano-roll-follow, --piano-roll-lanes, --bend-draw and
--editor-regressions passed after it, with 12 architecture keys, 0 above candidate limits.

A fourth came up later: a drawn chord. The drag played its root before the chord's other notes had
followed it, so the engine held a chord that the next refresh did not recognise. The drag ended there,
with a half-changed chord left in the clip and no undo step. The chord now follows its root before it is
played. Both new cases (length and pitch, over refreshes and a take) fail without the fix.
