# 010 · Note stretch

[Spec](../slices/010-stretch/spec.md) · [Tasks](../slices/010-stretch/tasks.md) · [Timing](stretch-timing.md) · [Issue #1247](https://github.com/nota-daw/nota/issues/1247)

## Before the change on 088058ef

An Alt press on a selected note's edge in the Piano Roll starts a stretch (`NoteGrid.BeginStretch`). It records each selected note's start, length and clip (`_orig`) and a copy of all notes (`_preDrag`). It then computes, in the grid control's fields:

- the anchor and the moving edge. A press on the first note-on anchors at the last note-on, and a press elsewhere anchors at the first. Notes that share one start use the end of the longest note;
- the direction. A left-edge press on a middle note moves the edge against the pointer;
- the scale bounds. No note may get shorter than the minimum length, start before its clip or end after it. When clips grow to fit, only the earliest Arrangement beat bounds a note.

Each pointer move (`UpdateStretch`) turns the pointer into an edge, snaps it unless Shift is held and computes one scale. When the snapped edge is out of bounds, it searches the meter-aware grid within the widest step for the nearest line inside them. When no line fits, the edge stays where it started. Each note is rewritten from its original start and length. Release commits the notes in one `CommitClips` call, which the host writes as one undo group. Esc, focus loss and pointer capture loss all restore `_preDrag` and the original owners. A clip reload that is not a recording refresh drops the preview.

The [headless check](../../../tests/Nota.ModularUiTest/StretchChecks.cs) ran against this base first. It drives the real `PianoRollView` with Alt pointer presses on three notes that two clips own. Its host writes each commit to the engine inside one undo group, as `MainWindow.Detail` does. All 13 cases passed on the base, so the change carries no fix commit.

| Case | Check | Base result |
|---|---|---|
| G3 | Fixture: clips at beats 0 and 4 own three notes | Passed |
| G3 | One beat right: starts and lengths scale by 1.25 from the first note-on, and each note keeps its clip | Passed |
| G3 | Far past the clip end, snapped: the scale stops on the last grid line that keeps every note in its clip (1.375) | Passed |
| G3 | Same, with Shift: the scale stops exactly at the second clip's end (1.4) | Passed |
| G3 | Back to one beat: the first preview repeats, computed from the original notes | Passed |
| G3 | Shift stretches off the grid; without it the edge snaps | Passed |
| AC1 | Release commits the last preview once | Passed |
| AC1 | Both clips hold the stretched notes in their own beats | Passed |
| AC1 | One undo restores both clips and leaves nothing to undo | Passed |
| AC1 | Esc: positions, lengths and owners return, no commit, nothing to undo | Passed |
| AC2 | Focus moves to another control mid-stretch: the same | Passed |
| AC2 | Pointer capture lost before release: the same | Passed |
| AC1 | The editor gets another project's clips mid-stretch: the stretch is dropped, nothing is committed to either project | Passed |

A broken policy that always returns scale 1 fails 7 of the 13 cases and exits with status 1.

## SC-001 · Outcomes after the change

| Acceptance | Checks | Result |
|---|---|---|
| 1 · cancel, commit, undo | [StretchTests](../../../tests/Nota.UnitTests/Piano/StretchTests.cs) (13 cases); headless AC1 cases | Cancelling returns positions, lengths and clip ownership. The commit equals the last preview, and one undo restores both clips. |
| 2 · release, focus, timing | Headless focus loss and capture loss; [timing](stretch-timing.md) in three matched pairs, stopped and playing | A normal release commits, and focus or capture loss cancels. |

The xUnit cases cover both edges, the middle-note direction, shared starts, empty and zero-span selections, the tightest of several clips, the minimum length, free and snapped input, a press without movement, the last line inside the limit, a meter change, no legal grid line and repeated previews.

The macOS release order cannot be reproduced on Windows or in the headless platform, which delivers the release before the capture loss. The Piano Roll has always cancelled a note drag on capture loss and committed it on release. This change leaves `OnPointerReleased`, `OnPointerCaptureLost`, the focus handler and `CancelActiveDrag` as they were. The new `--piano-roll-stretch` check runs in all three platform scripts, so macOS and Linux CI run it too.

## SC-002 · Ownership

[StretchPolicy](../../../src/managed/Nota.Presentation/Piano/StretchPolicy.cs) owns the stretch. `Begin` takes the original notes as `StretchNote` values (start, length, and the floor and ceiling of each note's clip), the grabbed note's start, the edge, the press beat and the minimum length. It returns the anchor, edge, direction and scale bounds, or null when the notes span no time. `Scale` takes the pointer beat and an optional `IStretchGrid` and returns one scale. `StartOf` and `LengthOf` rewrite a note from its original values.

The policy has no Avalonia or engine types. The grid control keeps pointer capture, autoscroll, the preview written into the note list, live playback and cancellation. A small adapter, `PianoRollView.StretchGrid`, reads the current snap step, meter grid and grid lines on each move; it is made once per view. A move allocates no note collection: the loop writes each note back into the view's list.

- **xUnit:** 13 cases in `StretchTests`.
- **Headless runner:** `--piano-roll-stretch` prints its case count, fails when any case fails and fails when none ran.
- **Detail (T007):** after the change, `--detail-selection` passes all 26 checks, D1–D6 included. An edit after selection changes still reaches the clip it was meant for. `--piano-roll-recording-drags` still passes all 4 checks, including the stretch that survives a recording reload.
- **Architecture:** the inventory rows for `BeginStretch` and `UpdateStretch` point at `StretchPolicy`, and three rows name the policy.

Reproduce with:

- `dotnet test tests/Nota.UnitTests -c Release --filter FullyQualifiedName~Piano.StretchTests`
- `dotnet run --project tests/Nota.ModularUiTest -c Release -- --piano-roll-stretch`

## Verification

- `7ac06e7e` on Windows x64. `scripts/build-win.ps1` passed the native build, scanner self-test, 121 xUnit cases, the architecture self-tests and the strict check (1,832 keys, none above limits), and the Detail (26 of 26), similar-search, Appearance, device-tab, Arrangement clip copy and `--piano-roll-stretch` (13 of 13) suites. The first full run failed one native media check (`Offline reads while slots are pinned`, 1 of 20,000 reads). A rerun passed it but failed one wall-clock guard in the smoke test, `servicing loads never blocks on the binary` (3.6 s, plug-in isolation). Neither check touches the Piano Roll, and this change has no native edits. Rerunning the smoke step and everything after it passed all 8,622 smoke checks, the piano roll viewport and controller redraw checks and the three scan checks. CI covers macOS and Linux.
- No user-visible change, so CHANGELOG and the user guide need no update. No new dependency, string, layout, shortcut, saved data, engine, ABI or audio-thread change. New sources carry the two-line SPDX header.
- Converged for 010 with no convergence tasks.
