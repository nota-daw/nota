# Bug Verification: Free LFOs sound different in the export than in playback

- **Slug**: issue-1187
- **Tested**: 2026-12-05
- **Assessment**: ./assessment.md
- **Fix**: ./fix.md
- **Result**: partial

## Summary

The symptom no longer reproduces. Every affected device renders the same with all three starts:
- from bar 1;
- after other playing or a stop/play;
- in an 8192-frame export, from the start and from beat 5.

The same checks fail on every case before the fix. The full smoke run could not finish on the Windows test machine (8 GB RAM), which runs out of memory in the drum-kit tests. Develop without this change runs out in the same place, so the result is `partial`: the regression suite past that point was not run locally.

## Checks Performed

| Check | Command / Action | Result | Notes |
|-------|------------------|--------|-------|
| Reproduction (post-fix) | `Nota.SmokeTest --lfo-export` (renders from the assessment's reproduction) | pass | 17/17 cases. Before the fix: 17/17 fail. |
| New / updated tests | `Nota.SmokeTest --lfo-export` | pass | Auto Filter (sine, free S&H, synced S&H, Retrig), Orbit (sine, S&H), Chorus, Phaser, Flanger, Forge, Vintage (wow/flutter, noise streams), Shutter, Volt and Aurora (sine, S&H) |
| Neighbouring LFO suite | `Nota.SmokeTest --synth-lfo-sync` | pass | Synced Volt/Aurora LFOs (#676) unchanged |
| Build | `scripts/build-win.ps1` (MSVC 14.44, .NET 10) | pass | Native and managed builds clean; no new warnings in changed files |
| Regression suite | `scripts/build-win.ps1` → full smoke | inconclusive | 3066 checks passed, 0 failed, then `Out of memory` in the drum-kit tests (process peaked at 7–10 GB on an 8 GB machine). The same build of develop without this change also runs out of memory there (peak 9.0 GB), so the crash is not caused by this fix. |
| Existing restart checks | full smoke (part reached) | pass | Device action 0 restarts the LFO (Auto Pan, Chorus, Phaser, Flanger); Forge/Vintage reset; Orbit "free run: cycles run" |
| Format | `clang-format -i` (19.1.5, root `.clang-format`) on all changed C++ files | pass | |

## Output Excerpts

```
[PASS] Auto Filter, free sine: playback and export match after any history and from any start (worst 2.7E-010 of the level)
[PASS] Auto Filter, free sine with Retrig: ... (worst 2.5E-002 of the level)
[PASS] Vintage, hiss, crackle and flutter wander: playback and export match after any history (worst 1.7E-004 of the level)
[PASS] Aurora, free S&H LFO: the level moves alike in playback and export, after any history and from any start (worst 0.006, swing 3.02)
```

Full smoke on this branch: `3066 pass, 0 fail` before `Out of memory.` (develop baseline: the same crash in the same section).

## Residual Risks

- The smoke tests after the drum-kit section did not run locally. They run on CI on macOS, Linux and Windows.
- The song position is `beat · spb`. It is exact at a steady tempo; under a tempo map a free LFO re-anchors to the block's own tempo, so it can sit at a different phase than it would after free-running through tempo changes. The export and playback still agree, because both use the same rule.
- Auto Filter's Retrig now also restarts the LFO on a jump while playing. This is a small behaviour change, listed in the CHANGELOG.

## Recommendation

Merge once CI's full smoke passes on all three platforms; the bug is verified by the new test. The out-of-memory crash in the drum-kit smoke tests exists on develop too and deserves its own issue.
