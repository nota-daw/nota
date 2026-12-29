# Architecture and maintainability checks

Applies to FR-006, FR-008–012. Version the policy with the checker. Both local and CI runs use the repository root, same SDK and the same tracked inputs. Record SDK and policy version in every report.

## Boundaries

1. Validate evaluated project references as well as assembly references. Following #1258, Engine has no Nota project dependencies. Application may reference Engine. Presentation, Infrastructure, Mcp and Remote may reference Application and Engine. Scripting may also reference Mcp. App may reference these seven projects. Following [specs/157](../../157-nota-ui/spec.md), Nota.UI.Core has no Nota project dependencies and every project except Engine may reference it; Nota.UI references Nota.UI.Core only, and only App may reference Nota.UI. Direct or transitive Avalonia usage in Engine, Application, Presentation and Nota.UI.Core fails. Preserve the existing smoke checks.
2. In App permit concrete infrastructure, remote and MCP wiring at composition and explicitly named integration adapters only. Register actual symbols with their approved dependency in a reviewed manifest. No exemption for all of MainWindow or an entire folder. Resolve symbol origins through the compiler including aliases, static imports and fully qualified uses. Detect App.Services access outside assembly wiring. New features take explicit inputs. Track existing violations by member and referenced symbol, including occurrence count.
3. Feed the checker the evaluated compiler sources, defines, references and generated files via a test-only MSBuild target after compilation. Generated sources may resolve symbols but are excluded from size, complexity and duplication counts. Fail on missing inputs, unexpected diagnostics or unresolved inspected symbols. Restrict analysis to Nota projects. Do not execute the desktop entry point.
4. Compare the current tracked C# and AXAML list in App, Presentation and Nota.UI against the live review registry. Keep [the seed](../inventory.tsv) immutable as historical evidence. Add a disposition for moved, retired or new paths. Assets such as theme JSON and controller profiles are reviewed with their owning feature. Validate AXAML binding and resource references through the existing build, design and localization checks.

## Reproducible rules

| ID | Unit and trigger | Required evidence |
|---|---|---|
| DEP | Any forbidden project, assembly or symbol edge | Source, target, member and location |
| SIZE | More than 500 own token lines per logical type | Combined count, files and per-part contributions |
| FLOW | Decision score above 20 per member | Full signature, location, value and largest contributing branches |
| COPY | Two non-overlapping occurrences of an identical 20-line token window | Both ranges, fingerprint and all affected owners |

Use deterministic Release parsing for measurements. Also evaluate dependency rules with active platform symbols. Run compile and behavior checks on all three supported systems. Keep source order ordinal and normalize line endings.

- **SIZE.** Identify a type by project, namespace, containing types, name and generic arity. Include classes, records, structs and interfaces. Disambiguate file-local types by source path. Count distinct source lines on which a syntax token starts, summed over declarations, excluding trivia and nested type subtrees. Count braces and attributes. A multiline literal contributes its start line. Each nested type gets its own result.
- **FLOW.** Start at 1 per method, constructor, destructor, operator, conversion, property, indexer or explicit event. Add 1 per if, for, foreach, while, do, catch, case label except default, switch expression arm, ternary, logical AND or logical OR. Include local functions, accessors and lambdas in their enclosing member. This is a project decision score. Record containing type and overload signature.
- **COPY.** Within each file omit using directives, trivia and EOF. Group remaining token texts by start line. Compare consecutive windows of 20 nonempty groups using ordinal equality with length-delimited tokens and lines. Preserve identifiers and literal text. Require distinct files or disjoint intervals in one file. Hash normalized windows for indexing and verify equality. Collapse overlapping adjacent matches with the same offset when presenting results. Compare baseline occurrence counts per fingerprint and owner before grouping. This is an exact-copy check only.

## Enforcement and exceptions

The [CI protocol](ci.md) defines trusted inputs, initial activation and the stricter closing invocation. The seed contains program-wide paths. An individual slice needs evidence only for its decisions and cannot close unrelated entries.

1. In the bootstrap package generate a reviewed machine-readable snapshot from its clean develop base. Reconcile differences from the [planning probe](../research.md), including defines and new commits. Keep raw metrics separate from the seed path list. Initially run in reporting mode until the four negative fixtures and baseline comparison pass on all platforms. Switch to required checks before migrating production logic.
2. Compare against the approved target-branch snapshot. No new violation, increased above-limit measurement, added forbidden use or extra clone occurrence passes silently. Improvements lower the committed ceiling in the same PR. Renames require a reviewed old-to-new mapping. Splitting an existing type into more partial files retains its key. CI checks policy and baseline changes against the event-specific reference defined in the protocol. Fetch the base explicitly when checkout is shallow. A missing base or expanded baseline fails closed. Local snapshot validation must also work without network access.
3. An exception must name rule, exact target, measured upper bound or specific allowed edge, reason, issue, reviewer and review trigger (date or next change to that target, whichever occurs first). Reject broad wildcards, expired entries, unused entries and changes outside the bound. Require review on renewal. Exceptions cannot waive audio safety, licensing or required project boundaries.
4. Emit a readable summary and deterministic JSON. Exit nonzero on violations, malformed input or checker failure. Commit no per-run logs. At completion every original finding is resolved or explicitly reviewed under this policy. The temporary baseline must be empty.

## Required controls

Prove diagnostics with fixtures isolated from production. Check a forbidden alias and unused project reference, two partial declarations of 260 lines each, a separate nested type, scores 20 and 21, a 19-line near miss and a 20-line copy, plus a third occurrence. Verify a scoped exception suppresses only the named finding. Exercise expired, widened and deleted entries and a deliberate baseline increase. Fail the test if the diagnostic points to the wrong owner.
