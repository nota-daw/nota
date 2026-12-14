# 003 · Architecture comparisons in Report mode

Refs #1247. Checker revision `38529b38bcd9eca45915a6f688b7e6c3ef6e00e3` is based on the proposed snapshot in #1263 (`5708770de9b236afc73fcac1302a4bb053839528`). These measurements exercise the tooling before policy promotion. Only the test harness, build scripts and workflow changed.

## AC1 · Reference selection

The 57 checker controls include disposable Git histories. A depth-one clone failed to find a local ancestor without contacting its origin. The PR resolver fetched history from the local file origin and identified the two merge parents, their common ancestor and the target's lower limit. Restoring the common ancestor's higher limit failed. Missing snapshots, absent refs, zero push SHAs, mismatched PR parents, empty, unavailable, same-tip and unrelated manual inputs, and policy downgrades were rejected.

For a PR, the log shows changes relative to the common ancestor. Target policy, ceilings and inventory come from the exact event base. The checkout must be the proposed merge. Push uses the event's before SHA. Manual runs take a full `comparison_sha` identifying a distinct ancestor. Local `--check` reads HEAD, and `--check --base <ref>` uses an available revision offline. An event-driven run rejects a local override.

## AC2 · Observed outcomes

On macOS arm64, SDK 10.0.100, the full local Release build ran with a scratch data directory and `NOTA_UNIVERSAL_BINARY=OFF bash scripts/build.sh`. It exited 0. All 60 native tests and both xUnit tests passed. The checker ran before smoke, recorded 1,902 keys and zero growth, then the full smoke, scanner, scan-scale and default-path checks passed.

A second, disposable clone of the checker revision exercised the executable with simulated event metadata. The following results belong to that clone. No fixture source or inflated snapshot was committed to the product branch.

| Input | Result | Exit |
|---|---|---:|
| Proposed merge of the checker into the snapshot branch | 1,902 keys, zero above limits | 0 |
| PR with a local base override | Rejected | 1 |
| Manual selection of the current tip | Rejected | 1 |
| Push with before revision `91b028b8` lacking a snapshot | Rejected before compiler capture | 1 |
| Push adding a class with 20 repeated methods of 23 decisions each and one App.Services lookup | 28 new keys across DEP (1), SIZE (1), FLOW (20) and COPY (6) | 0 |
| Same source with the first COPY limit increased by one | Unapproved baseline increase | 1 |

To reproduce the positive delta, append a temporary class in App.axaml.cs in an isolated checkout. Give it an expression-bodied method returning App.Services and 20 differently named integer methods. Put each opening declaration, 23 identical conditional increment lines across methods, return statement and closing brace on separate lines. Compare against the unchanged parent. The measured type had 523 own lines and each method scored 24. The fixtures also verify all four diagnostics and their locations via `--self-test`.

## SC-001 and SC-002 · Platform results

[Manual comparison run](https://github.com/nota-daw/nota/actions/runs/49268545733) uses the explicit snapshot ancestor above. Each platform runs the controls and clean comparison, then retains the JSON report as an Actions artifact. The local file is `tests/Nota.ArchitectureTests/bin/Release/net10.0/architecture-report.json`. Inspect stderr for the selected revisions, mode, policy, SDK, deltas and above-limit locations. The JSON stays on stdout for direct CLI consumers.

The initial run passed on all three OS images but selected SDK 11.0.100. Installing .NET 10 alone left newer SDKs eligible. Revision `4088a929fbf47beb4b2d54b18c96e3953ff9d767` pins 10.0.100 in the CI checkout and checks the selected version before building. It leaves the local SDK selection unchanged.

[Verification run 49291351471](https://github.com/nota-daw/nota/actions/runs/49291351471) compared that revision against `5708770d`. Each job logged the missing-snapshot rejection, the four controlled rule diagnostics, rejection of a widened limit, 1,902 clean keys with no excess and successful smoke execution. The downloaded JSON reports matched the local bytes after normalizing CRLF to LF.

| Job | SDK | Controls, clean comparison and smoke | Raw report SHA-256 |
|---|---|---|---|
| [Linux](https://github.com/nota-daw/nota/actions/runs/49291351471/job/151659335736) | 10.0.100 | Pass | `041ec18a5210cccc1731628419440c14c370a110280932d41ebebfbdfe2a9f18` |
| [macOS](https://github.com/nota-daw/nota/actions/runs/49291351471/job/151659335632) | 10.0.100 | Pass | `041ec18a5210cccc1731628419440c14c370a110280932d41ebebfbdfe2a9f18` |
| [Windows](https://github.com/nota-daw/nota/actions/runs/49291351471/job/151659335587) | 10.0.100 | Pass | `2bf2ee01f920fa7bfe3bf06b8443460ff673432173aafd8e7b115d55199dcf28` |

All six focused checks in the verification guide passed locally, including localization and the headless UI regressions. Bash syntax checks and actionlint passed. No new project dependencies, user-visible changes or shipping code are involved. These manual runs were made on the dependent branch while #1263 was open.

Implementation convergence at `4088a929` covered 6 tasks, 2 functional requirements, 2 acceptance scenarios, 2 success criteria, 3 plan decisions and 10 constitution principles. **Converged** with no implementation gaps.

After #1263 merged, the rebased tree at `00e5dab4` matched `07eb09b5` exactly. All 57 controls passed again. The offline check against integrated develop `22e98e36` returned 0 with all 1,902 keys within limits and the same SHA-256 as the macOS report above.
