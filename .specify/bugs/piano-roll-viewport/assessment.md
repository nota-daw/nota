# Piano roll viewport assessment

- Slug — piano-roll-viewport
- Created — 2026-12-03
- Source — [#1160](https://github.com/nota-daw/nota/issues/1160)
- Verdict — valid
- Severity — medium. Blank pitch space affects editing and navigation without changing project data.

## Symptom and reproduction

Open a MIDI clip, zoom out vertically, and resize or hide the Event Lane. The keyboard and grid can end above the lane. Test the same sequence in the docked and detached editor, including at both scroll limits.

## Root cause

The star-sized row in PianoRollView already ends at the Event Lane. Its ScrollViewer hosts both pitch surfaces, but the row height uses fixed zoom limits, so the pitch extent can be smaller than the viewport. Layout rounding can also change the physical extent independently of the coordinates used for drawing and hit-testing. Confidence is high from inspection of the layout and zoom paths.

## Remediation

Use the body's measured viewport and active pitch row count to derive the zoom floor and control the shared extent. Retain the ScrollViewer for scroll limits and scrollbar synchronization. Preserve pitch anchors when the viewport changes, including when restoring a saved view. Keep the existing Event Lane layout and account for folded pitch maps and fitted drum pads.

Update PianoRollView and its Fold partial. Add focused headless layout checks to the existing UI test harness for fractional layout, viewport changes, and scroll bounds. Verify the docked and detached hosts where available.
