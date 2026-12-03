<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug assessment for Windows VST3 render-pool headroom

- Slug — `windows-vst3-render-pool`
- Created — 2026-12-02
- Source — [Nota issue #1155](https://github.com/nota-daw/nota/issues/1155)
- Source host — `github.com` (allowlisted)
- Verdict — valid
- Severity — medium. The Release smoke test fails repeatedly, and the workload has less headroom than expected. The measured 512-frame case had no missed deadlines.

## Report and reproduction

Build clean develop commit `3bb3b16d` in Release on Windows x64 and run the bundled VST3 fixture with `dotnet run --project tests/Nota.SmokeTest -c Release -- --hosted-render-pool`. On Windows 11 Pro with an AMD Ryzen 9 7900X, the median was 5.821 ms for the four-job session and 2.974 ms for the one-job session. The ratio of 1.96× exceeds the 1.6× limit. The four-job session had zero late blocks in 100 measured callbacks. The feature branch reproduced the ratio failure. The 128-frame hosted case on the same baseline had zero late parallel callbacks versus 100 late serial callbacks. Other platforms remain unverified.

## Suspected paths

- `tests/Nota.SmokeTest/HostedRenderPoolTests.cs` — the headroom test compares one probe job with helpers disabled against four independent jobs with up to four helpers configured. It records total helper CPU and callback timing, but reports no helper count per callback.
- `src/native/nota.engine/modules/engine/src/render/RenderGraphWaves.cpp` — the real-time dispatcher derives a helper count from recent task cost and buffer headroom. A configured helper limit permits the dispatcher to use fewer helpers.
- `src/native/nota.engine/modules/engine/src/core/AudioThreadPool.cpp` — the dispatcher hands tasks to the pool. Inspect job placement and wake latency if the dispatcher requests sufficient helpers.

## Root-cause hypothesis

Confidence is medium. A median close to two single-job renders and recorded helper CPU are consistent with two probe tasks sharing the callback's critical path. The existing measurements cannot distinguish a low helper request from late workers or uneven task assignment. The difference between the one-job and four-job sessions also prevents interpreting the ratio as a direct comparison of four versus one render threads on identical work.

## Proposed remediation

Measure requested helpers, active helpers and per-wave duration for the failing 512-frame case. Keep the existing threshold during diagnosis. If the dispatcher sizes the wave for deadline survival while leaving measurable headroom on the table, adjust its sizing for heavy independent hosted jobs. If a full set of helpers is already requested, inspect task placement and wake latency first.

Verify the existing headroom assertion, 128-frame hosted behavior, light-work parking, and sample-identical output. Compare repeated isolated runs against develop before claiming a fix and record separate results for the overloaded late-block checks.

## Related overload timing checks

Both the original fix and clean develop missed the late-block and burst limits in the 64-frame DSP overload test. The test drove callbacks on a 1.333 ms schedule but passed fractional-millisecond remainders to Thread.Sleep. The test could deliver callbacks earlier than scheduled. Correct the pacing and rerun the original assertions before changing engine scheduling for this workload.
