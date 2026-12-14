# 004 · Enforcing desktop architecture limits

Refs #1247. The candidate `409b1594dbdfddaafeaa8ccb2f8f0f078e64af79` builds on package 003 at `3daec57c3bdad533795afcc4377cd5cd0692d976`. This is a separate promotion for review after #1264. No runtime files, dependencies or public behavior changed.

## Entry checks

The [003 platform results](report.md) contain clean comparisons for all three OS images on SDK 10.0.100. All three reports matched the integrated `22e98e36` snapshot comparison after newline normalization. Each contains 1,902 keys. The controlled diagnostics, missing reference and increased limit checks passed. The [003 PR run](https://github.com/nota-daw/nota/actions/runs/49300625598) uses the proposed merge tree with `22e98e36` as target and merge base.

## AC1 · Identical inputs across the transition

Only Mode changed in Baseline.json. The 1,902 limits, allowed adapters and empty exception list are unchanged. The [same temporary C# fixture as 003](report.md#ac2--observed-outcomes) produced identical parsed JSON in each run below. All three reported 1,930 keys, 28 above limits (1 DEP, 1 SIZE, 20 FLOW and 6 COPY).

| Trusted mode | Candidate mode | Executable | Exit |
|---|---|---|---:|
| Report | Report | 003 | 0 |
| Report | Enforce | 004, `--check --base 3daec57c` | 1 |
| Enforce | Enforce | 004, `--check --base 409b1594` | 1 |

In a clean source tree, replacing the candidate snapshot with the Report version against the strict reference also returned 1. The self-tests reject a 502 ceiling after a reduction to 501, accept the exact new ceiling and require deletion of resolved keys. Promotion cannot widen any limit or enter final validation. The obsolete bootstrap command was removed.

## AC2 · Shared guidance and verification

[AGENTS.md](../../../AGENTS.md) directs contributors to the [desktop checks](../../../ARCHITECTURE.md#desktop-architecture-checks) for boundary ownership, command lines, reductions and exception review. The [quality contract](../contracts/quality.md) defines measurement details. The three build entry points require a nonempty report, propagate failures and retain the existing smoke checks.

On macOS arm64 with .NET SDK 10.0.100, 66 checker controls, 60 CTest cases, both xUnit tests and six focused verification-guide commands passed. The first full smoke run failed the render-pool overload burst budget (8 late blocks in 50 ms, limit 4). The full retry with identical sources and thresholds recorded 3 and passed smoke, scanner and scan-path checks. Both builds used disposable data and `NOTA_UNIVERSAL_BINARY=OFF bash scripts/build.sh`. Bash syntax and actionlint passed.

## SC-001 and SC-002 · CI

[Run 49301035400](https://github.com/nota-daw/nota/actions/runs/49301035400) selected `3daec57c` as the explicit Report ancestor of `409b1594`. The strict candidate built and passed the managed controls, comparison and smoke on [Linux](https://github.com/nota-daw/nota/actions/runs/49301035400/job/151693099467), [Windows](https://github.com/nota-daw/nota/actions/runs/49301035400/job/151693098841) and [macOS](https://github.com/nota-daw/nota/actions/runs/49301035400/job/151693099542). All three downloaded artifacts matched the corresponding [003 reports](report.md#sc-001-and-sc-002--platform-results) byte for byte. Normalizing Windows line endings also produced the same local SHA-256 `041ec18a5210cccc1731628419440c14c370a110280932d41ebebfbdfe2a9f18`. Each report has 1,902 keys within limits. The separate #1264 Report PR completed all three platform jobs successfully.

Implementation convergence for package 004 at `409b1594` covered 4 tasks, 2 requirements, 2 acceptance scenarios, 2 success criteria, 3 plan decisions and 10 constitution principles. **Converged** with no implementation gaps. The mode change takes effect on develop only after review and integration of the separate promotion PR.

## Integration with develop after #1264

The merged Report revision `966fa9c3038086d6c917dd094741a03cb09efb59` includes #1259, which landed after the initial capture. The integration check at `479fbae0` exited 1 with two SIZE increases already present on the target branch. The candidate made no changes under src. All DEP, FLOW and COPY values remained within the original limits.

| Type | Stored ceiling | Measured | Source of change |
|---|---:|---:|---|
| Nota.App.ArrangementView | 6,588 | 6,630 | Playhead range extension, reset and overview synchronization |
| Nota.App.MainWindow | 8,870 | 8,871 | ResetFollowRange call during project replacement |

The Release solution build, all 66 checker controls and all six focused verification commands passed. The piano-roll follow harness includes the #1259 checks for timeline extension, recentering and tempo automation.

On 2026-12-14 ambertape approved two temporary SIZE exceptions for #1247 at exactly the measured values above. Each expires on 2027-01-14 UTC or on the next edit to any contributing file, whichever comes first. The source hashes cover 23 ArrangementView paths and 44 MainWindow paths. Keep the original 1,902 ceilings. Remove each exception when the class returns within its original limit. A changed target still above its limit requires fresh review.

[Integrated verification](https://github.com/nota-daw/nota/actions/runs/49312238927) compared `da281de1` against `966fa9c3` with SDK 10.0.100. Linux, Windows and macOS passed. The strict local comparison returned 0. Its JSON matched the report collected before applying the exceptions byte for byte. The two SIZE deltas remain visible. All downloaded reports match the local report after CRLF normalization. Raw SHA-256 was `caa387b585788e0056bfb5ceb4710ed06c7eb9245e955fb87194bf660a84a722` on Linux and macOS, and `bd70e8106572148ab9def4fe9c116f47379adee3cd57806236de13ca441c0de4` on Windows.

A standalone local smoke run failed two timing assertions (5 late blocks in 50 ms and 800 ms spectrum decay). The subsequent complete host build passed with unchanged thresholds (4 late blocks, 317 ms decay), 60 native tests, 2 xUnit tests, 66 checker controls, smoke and scanner checks. The nested rack cache assertion that failed on the [develop push](https://github.com/nota-daw/nota/actions/runs/49311332010) passed locally and on [macOS CI](https://github.com/nota-daw/nota/actions/runs/49312238927/job/151732628973), both with 23 hits. No audio code was changed. Package 004 convergence was rechecked against these integrated results with no remaining implementation gaps.
