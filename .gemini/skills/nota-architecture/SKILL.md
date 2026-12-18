---
name: nota-architecture
description: Run a full local audit of Nota desktop architecture across all production managed projects when requested. For ordinary pull requests use nota-pr.
user-invocable: true
disable-model-invocation: true
---

# Audit desktop architecture

Run from the repository root on the requested revision. Record HEAD and local changes.
Read ARCHITECTURE.md under Desktop architecture checks for the project boundaries and limits.

```sh
dotnet build Nota.sln -c Release
dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --self-test
dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --check
```

Check each exit status. Preserve stdout from the last command as JSON in a temporary file
outside the checkout and inspect stderr for errors, deltas and totals. The full audit covers
all eight managed production projects and the desktop review inventory. By default it uses
HEAD as the reference. Append `--base <ref>` for a requested comparison. Use `--final`
only for an explicit integrated closeout.

Report the revision, test status, counts by DEP, SIZE, FLOW and COPY, and inventory errors.
Separate existing debt within the baseline from new violations and expired exceptions.
Give paths, lines and concrete remediation for the highest priority findings. If compilation
or collection failed, say which step prevented a complete audit. Leave sources, limits,
exceptions and review records untouched unless the user requests fixes.
