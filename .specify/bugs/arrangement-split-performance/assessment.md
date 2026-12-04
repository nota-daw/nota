# Arrangement split performance assessment

- Scope [#1162](https://github.com/nota-daw/nota/issues/1162)
- Source [engine benchmark](https://github.com/nota-daw/nota/actions/runs/47153212860/job/144420287620)
- Verdict valid

The eight-split and undo benchmark exceeded the instruction budget by 1.16%. The first fix skipped redundant timeline-index sorts on ordered tracks, but this benchmark peaks at nine clips and the index is built only above sixteen clips, so the result remained unchanged.

Each warped split creates two views of the original stretch. These share the cached audio samples, but each allocates and copies the unchanged marker list. Reuse the original cache's marker list for the flat views while keeping their individual played windows.
