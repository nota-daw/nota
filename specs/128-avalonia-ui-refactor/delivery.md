# Shared PR checks · #1247

One active child directory per logical change. Use the [selector](quickstart.md#select-one-package) and verify the resolved path before analysis, implementation and converge. The program requirements are a traceability reference. Only the selected child is evaluated for that PR. Use the umbrella only when all work is integrated. Preserve issue references, existing licensing and safety requirements throughout.

## Before changing behavior

- Record base SHA, test fixture and reproduction. Verify the failing case against the existing owner before changing it. Keep a confirmed fix and its regression test together in a dedicated commit. Preserve unconfirmed behavior.
- Commit no raw traces or personal projects. Record observed results and reviewer disposition in the relevant registry and PR evidence. For tooling use exit codes and fixture summaries. Keep registration, source-linked tests, reflection callers, localization and design checks current.
- Keep new dependencies subject to license review and LICENSES/third-party.md registration. Add the two-line AGPL header to all new sources. Keep application safety requirements intact.

## Existing test review

For every package from 005 onward, include this review in its characterization, test and acceptance tasks. The affected test files and their registrations are part of that package’s review boundary.

1. Find related labels, switches and helper suites in both legacy runners and check existing xUnit coverage. Run the relevant cases on the base. Record the old command or case ID and expected outcomes. If no legacy case exists, record the gap and add the missing coverage at the appropriate layer.
2. Apply the [placement rules](plan.md#test-migration-alongside-each-component). Extract the touched inline scenario from its runner into a feature file. Keep engine and headless setup, teardown, threading and scratch-data isolation intact. Coordinate edits to shared entry points. Keep mechanical extraction separate from behavior fixes.
3. Run the old and new checks on equivalent fixtures before deleting any redundant assertion. Compare normal, boundary and failure outcomes, including side effects. Verify discovery and a nonzero selected test count. Keep distinct integration assertions. If parity is uncertain, retain the original and document the unresolved case.
4. After cleanup rerun the full platform build, the affected focused switches and any affected default runner path. Confirm that failures still produce a nonzero exit. Preserve command names, argument handling, output consumed by scripts, linked sources, reflection entry points and CI coverage.

Use the package’s existing evidence file or PR verification section. For each affected case record the old suite and label, decision (move, split, retain or add), destination test ID or suite, reason and before/after results. Include any unresolved gap in the package tasks before convergence. Each rule should have one maintained set of unit assertions.

## Before each submission

Run the platform build with smoke and every check enabled at this stage. Use [the local nota-pr check](../../ARCHITECTURE.md#desktop-architecture-checks) for added and edited files. Reconcile the measurements and affected path mappings. Run the matched workload for any changed polling or high-frequency path. Resolve or revert regressions. Update CHANGELOG.md for visible changes and FEATURES.md, manual and shortcut guidance through the appropriate Nota skills when applicable.

Run speckit-converge on the active directory. Address its appended findings there until Converged. Keep that result and the exact revision with the test evidence. Record the merged revision and evidence link in the PR or parent closeout record. Do not execute final mode for an intermediate package. Every package is required before parent acceptance.
