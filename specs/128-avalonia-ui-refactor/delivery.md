# Shared PR checks · #1247

One active child directory per logical change. Use the [selector](quickstart.md#select-one-package) and verify the resolved path before analysis, implementation and converge. The program requirements are a traceability reference. Only the selected child is evaluated for that PR. Use the umbrella only when all work is integrated. Preserve issue references, existing licensing and safety requirements throughout.

## Before changing behavior

- Record base SHA, test fixture and reproduction. Verify the failing case against the existing owner before changing it. Keep a confirmed fix and its regression test together in a dedicated commit. Preserve unconfirmed behavior.
- Commit no raw traces or personal projects. Record observed results and reviewer disposition in the relevant registry and PR evidence. For tooling use exit codes and fixture summaries. Keep registration, source-linked tests, reflection callers, localization and design checks current.
- Keep new dependencies subject to license review and LICENSES/third-party.md registration. Add the two-line AGPL header to all new sources. Keep application safety requirements intact.

## Before each submission

Run the platform build with smoke and every check enabled at this stage. Use [the CI protocol](contracts/ci.md) without imposing a later stage on an earlier PR. Reconcile the measurements and affected path mappings. Run the matched workload for any changed polling or high-frequency path. Resolve or revert regressions. Update CHANGELOG.md for visible changes and FEATURES.md, manual and shortcut guidance through the appropriate Nota skills when applicable.

Run speckit-converge on the active directory. Address its appended findings there until Converged. Keep that result and the exact revision with the test evidence. Record the merged revision and evidence link in the PR or parent closeout record. Do not execute final mode for an intermediate package. Every package is required before parent acceptance.
