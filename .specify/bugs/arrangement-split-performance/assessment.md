# Arrangement split performance assessment

- Scope [#1162](https://github.com/nota-daw/nota/issues/1162)
- Source [engine benchmark](https://github.com/nota-daw/nota/actions/runs/47121511981/job/144306494801)
- Verdict valid

The eight-split and undo benchmark exceeded the instruction budget by 1.16%. Each split republishes the track and rebuilds its audio timeline index. The builder sorts the start-ordered list and its original-order permutation even when the input clips are already in timeline order. Detect ordered input during the existing scan and build the identity permutation directly. Keep the sorts for unsorted tracks.
