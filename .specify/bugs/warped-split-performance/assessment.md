# Warped split performance assessment

- Scope [#1129](https://github.com/nota-daw/nota/issues/1129)
- Verdict valid
- Source [engine performance gate](https://github.com/nota-daw/nota/actions/runs/46423525535/job/141864738342)

The flat-tempo split edit and playback benchmarks execute 3.97% and 2.26% more instructions than develop. Publication now scans clips for tempo-warp caches even on ordinary flat-tempo graphs. The playback loop also lacks the earlier port's once-per-span bounds check for the unity-sustain body of a split fade.

Restore the publication guard and port the bounded contiguous mix loop. Verify split playback, retained timing, and the Linux instruction gate.
