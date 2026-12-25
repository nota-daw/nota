# 044 · Warp and trim against the source audio

Base 939e8203 (043 on 042 and 041). Windows 10 Pro 19045 x64, 4 logical processors, 8 GB, .NET SDK
10.0.404, Release, disposable headless fixtures. Local runs use a native engine built from
7fa18370. The native changes merged since then are covered by CI only.

## SC-001 and SC-002 · cases and ownership

| Decision | Before | Owner |
|---|---|---|
| The clip's markers, the shown ones, and what an edit may do to them | lists and arithmetic in the drawing view | WarpMarkers |
| The played part, the held bracket and its limits, in frames or beats | two sets of fields in the view | TrimWindow |
| When a drag ends because the clip changed | nowhere | WarpMarkers.Holds, TrimWindow.Load |
| Where the live markers put the drawn peaks | WarpRemap | WarpRemap, unchanged |
| Pixels | the view and WaveformPainter | unchanged |

1. **Alignment.** WaveformOwnerChecks drives the real editor on an engine clip. Trimming leaves the
   markers alone, a moved marker keeps its source frame, both also on a reversed clip where it
   applies. The exported part equals the source between the brackets, reversed or not.
2. **Replacement and Undo.** A drag ends without a commit when its markers, bounds, Warp or sample
   change. The same clip read again, for example after a gain change, leaves the drag running. Undo
   restores the markers, the trim and the source region.

## Defects, fixed in their own commit

22 of the first 31 cases in WaveformOwnerChecks fail on the base:

- **Stale handles.** A marker, segment tempo, Erase or bracket drag went on after the clip changed.
  The release then wrote the old bounds over the new ones or moved another marker. With fewer markers
  the next move threw.
- **Dropped drags.** Esc did nothing for a bracket drag, and nothing for an Erase sweep. After the
  pointer was lost, the bracket followed the hovering pointer, and the next release committed it.
- **Refresh during a drag.** Any reload, for example after a gain change, put the marker or bracket
  back under the pointer, and a release without another move committed nothing new.
- **Tempo field.** Esc in a segment's tempo field applied the typed value, because hiding the field
  took its focus first, and losing the focus commits. Enter committed twice for the same reason. The
  field also stayed open over other markers and changed whichever segment had the number.
- **Picked marker.** After a reload the pick stayed on the index, not on the marker.

## Retained

The start bracket of an unwarped clip moves the played part and keeps its length, as it has since
the first import, while the end bracket changes the length. A trimmed, warped clip is exported in
proportion to the warp, as ClipAudioExport documents, not through its markers. An Erase sweep whose
pointer is lost still commits what it took, as one step. Hit testing, drawing, the ruler, zoom, the
envelope and ADSR modes stay in the view. Their own rules already had owners and tests.

## Timing

A temporary harness, not committed, shows a 16-second clip with 17 warp markers in an 1100×380
editor. Its 120-frame cycle drags a marker for 60 frames, which re-times the drawn wave, then the start
bracket for 60 frames. 30 s warm-up and 60 s measured, base and candidate alternating. Interval is the
time from frame to frame, p50/p95/p99 in ms. Every run made 45 commits.

| Pair | Base | Candidate | p95 | Bytes base / candidate | Xruns |
|---|---|---|---:|---:|---:|
| stop 1 | 52.095/59.565/83.617 | 51.884/56.548/63.616 | -5.1% | 142594360 / 142742512 | 0 / 0 |
| stop 2 | 52.145/56.400/63.859 | 51.593/56.150/63.622 | -0.4% | 142584528 / 142619304 | 0 / 0 |
| stop 3 | 54.378/57.616/65.359 | 50.992/53.859/59.252 | -6.5% | 142537408 / 142532912 | 0 / 0 |
| play 1 | 52.959/55.487/58.712 | 52.923/55.478/59.565 | 0.0% | 152831816 / 152817296 | 0 / 0 |
| play 2 | 52.892/55.528/60.335 | 55.805/61.861/99.453 | +11.4% | 152818472 / 152910400 | 0 / 0 |
| play 3 | 53.891/60.929/68.435 | 53.868/60.474/66.485 | -0.7% | 152847136 / 152842904 | 0 / 0 |

One of the three playing pairs passes 10%, with a p99 spike that the other two do not show. The limit
is two of three pairs or a repeated spike, so it does not count as a regression. Allocations are the
same within 0.1%. The tempo field's reset moved from Reload to an event after this run.

## Verification

Local Windows build on top of 043. 615 unit tests, the 28 headless routes of scripts/build-win.ps1
and the localization check passed. The changed-file architecture check reports 6 keys, 0 above
candidate limits. The ceilings fall for WaveformView from 1144 to 1101 lines, its OnPointerPressed
from 55 to 41, Render from 46 to 44 and DrawLocalRuler from 28 to 27. The full smoke run was not
repeated locally, because it runs out of memory on this 8 GB machine. The pull request's CI runs the
platform builds with it, and the package merges only after they pass.

No file-format change. No new dependencies or native edits.

## Review follow-up

When the clip's bounds changed during a marker, segment tempo or Erase drag, the drag went on and wrote
its markers over the new bounds, which a shorter warp cuts or resets. Such a change now ends the drag.
The three new cases fail without the fix. The unit tests (616) and --clip-shape (103 cases) passed again.

## Second review follow-up

- **Release after a lost pointer.** macOS can take the pointer away just before the button-up. The marker,
  bracket and trim drags were dropped at once, so the release found nothing to commit. They now wait for
  the next dispatcher pass, as the envelope and ADSR drags do. Package 042 had put the same mistake into
  the expression lane, already on develop. It is fixed here too.
- **Close markers.** A marker dragged between two neighbours less than 0.002 beats apart landed on or past
  the next one. It now keeps a smaller gap there.
- **Markers under a trim drag.** A trim drag went on when the markers changed and the bounds did not.

Five new cases in WaveformOwnerChecks and ExpressionOwnerChecks fail without the fix. The order is replayed
by raising the events, because the headless platform and Windows deliver the release first. It was not
tried on a Mac. After the fix: 618 unit tests, `--clip-shape` 107 cases, `--piano-roll-bend-draw` 51.
