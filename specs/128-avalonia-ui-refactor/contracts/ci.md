> Historical rollout record. The [local skills](../../../ARCHITECTURE.md#desktop-architecture-checks) supersede CI enforcement and report uploads.

# CI activation and acceptance contract

Scope covers the architecture runner, three platform scripts and .github/workflows/ci.yml. The binding limits, exception schema and controls live in [quality.md](quality.md).

## One-way activation

| Mode | Entry and operation | Exit proof |
|---|---|---|
| Bootstrap | Only the reviewed first snapshot PR, before target policy exists. Run the candidate tool on a clean, pinned base source tree in a separate checkout. Use the candidate compiler-input target explicitly on that tree. Record SHA, SDK, policy version, normalized common metrics, platform deltas and checksums. No business edits. | Re-run twice per OS with identical sorted findings. Reconcile the planning probe. Require human review of the initial snapshot. Never regenerate it on a normal check. |
| Report | The trusted base now has the reviewed snapshot. Compare against it on all three platforms. Log debt changes without blocking solely on a metric delta. Missing or invalid inputs, checker errors, failed negative controls, unapproved snapshot growth and failed tests still block. | Show a passing clean comparison, controlled diagnostics for DEP, SIZE, FLOW and COPY, one missing-reference failure and one increase rejection on every OS. |
| Enforce | A separate reviewed promotion PR runs candidate checks strictly and stores the required mode. Reject any downgrade or re-entry to Bootstrap. Production migration starts after promotion lands. | Each PR passes comparison, test and inventory checks. Only reviewed mappings and bounded exceptions can depart from strict comparison. |

Derive the minimum mode from the trusted reference, never solely from candidate configuration. For the initial tooling checkout lacking policy, allow only an explicit, reviewed initialization with a known base SHA. A missing checkout or an unexpected missing baseline is an error. Keep CI read-only for fork contributions and do not expose secrets. Run comparison from the platform scripts after the Release build. Preserve existing smoke checks.

## Reference resolution

| Context | Trusted input | Failure behavior |
|---|---|---|
| pull_request | Fetch event base SHA and head SHA plus sufficient ancestry. Use their merge base for debt deltas, never the synthetic merge commit as its own reference. Also check policy, mode and baseline against the exact target tip so a stale branch cannot undo reductions. Run checks on the proposed merge tree. | Require a refresh if the older snapshot would reintroduce debt or policy drift. |
| push to develop/main | Compare the pushed tip against the event's before SHA. Fetch that exact commit. | If before is zero or unavailable require an explicit reviewed ancestor and fail until supplied. |
| workflow_dispatch | Require an explicit trusted comparison SHA, validate a distinct ancestor of the selected revision and use its snapshot. | Reject empty, same-tip, unrelated or unavailable references. |
| Local | Default --check uses the committed snapshot at HEAD and working inputs offline. Accept an explicit existing local base ref to reproduce CI. | Report missing history without implicit network access. Local output cannot substitute for platform promotion evidence. |

For shallow CI histories fetch the missing base and ancestry explicitly with read-only permissions. Refuse to fall back to candidate data. Keep the analyzer inputs and selected SDK identical within a pair. Print event, resolved SHAs, mode, version and finding totals. Test all four contexts, a stale PR, shallow history and a forbidden downgrade with local Git fixtures.

## Final validation

Normal --check permits documented pending rows during migration. It rejects lost paths and evidence-free rows marked verified. The explicit **--final** option extends --check in Enforce mode. Require exact reconciliation of tracked paths, every original path mapped or retired, each decision verified with owner and evidence, no pending rows, no temporary debt and only valid exceptions. Verify mixed types at symbol level by review. Do not infer completeness from filenames alone.

Exit 0 on success and nonzero on any blocking condition. Emit stable rule IDs and offending records. Self-tests must show the same pending row passes ordinary checks but fails final, as do unowned changes, missing evidence, residual debt and expired exceptions. A complete fixture passes both. Run --final on the closeout PR on all three platforms, retain it for subsequent builds after closeout. Child convergence before closeout uses ordinary checks only.
