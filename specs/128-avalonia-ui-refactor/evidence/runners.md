# Verification · 001-runners

[Baseline and environment](baseline.md) · [Local requirements](../slices/001-runners/spec.md)

## AC1 · Named checks

Run from the root after a Release build. Each line below is a separate command.

~~~sh
dotnet test tests/Nota.UnitTests -c Release --no-build --list-tests
dotnet test tests/Nota.UnitTests -c Release --no-build --filter FullyQualifiedName=Nota.UnitTests.PianoRowMapTests.FoldKeepsUsedPitch
dotnet test tests/Nota.UnitTests -c Release --no-build
dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --self-test
~~~

| Check | Observed exit and evidence |
|---|---|
| Unit discovery | 0, FoldKeepsUsedPitch and TiePrefersHigherPitch discovered by xUnit v3 |
| Exact case and complete suite | 0, one and two passes respectively |
| Empty selection (`--filter FullyQualifiedName=Missing`) | 1, enforced by UnitTests.runsettings |
| Deliberate failing assertion | 1, one failed and one passed. A disposable source copy changed the expected folded count from two to three. No mutation in the checkout. |
| Compiler self-test | 0, SDK Roslyn 5.0.0.0 resolved two partial declarations as one symbol |
| Architecture runner without arguments, invalid switch, conflicting or excess arguments | 2 each |
| Architecture --check at this stage | 1, unavailable until the input loader and policy are implemented in 002. No false pass. |

## AC2 · Inventory reconciliation

Compared the immutable seed and ownership table to tracked App and Presentation C# and AXAML paths. All 511 seed paths remain. The scripting merge adds 14 paths, with no removals. The [live registry](../../../tests/Nota.ArchitectureTests/Inventory/README.md) covers exactly 525 paths, 1,083 distinct path/scope keys and 16 areas. All entries are unreviewed. Verified unique keys, package existence, original review assignments, new-path flags and equality to the tracked path set.

## AC3 · Isolation and build

Built Nota.sln in Release into an empty artifacts directory using .NET SDK 10.0.100. Zero errors, 38 warnings as on the base. Ran both executables from the clean output. No Avalonia or native engine libraries in either runner output, and no runner dependency in the shipping projects. Only the test project references the SDK compiler assemblies. The MIT license is recorded in LICENSES/third-party.md. No user-facing changes, manual edits, shortcuts or ABI changes.

## Platform run and convergence

The xUnit revision on top of `016b601c` passed `NOTA_UNIVERSAL_BINARY=OFF bash scripts/build.sh` on macOS arm64 with SDK 10.0.100. CTest passed 59/59. Both xUnit tests ran before the full smoke suite, followed by the scan scale and path checks. The solution-level class filter also ran both tests. The managed build reported 37 warnings and zero errors. Linux and Windows still require CI verification.

Candidate `061198d5f8d1cec8d0e215015ad0eae51806c1bd` passed the macOS host build with native CTest 59/59, scanner self-test, full smoke, scan scale, default scan paths and upgrade checks. Repeated the six focused checks from the baseline, with identical assertion counts. Compared compiler diagnostics to the base, with no new warnings. Windows and Linux were not run locally.

Converged for 001-runners only. Checked two functional requirements, three acceptance scenarios, two success criteria, four design decisions (independent runners, project references, SDK compiler and live registry), seven tasks and the ten constitution principles. No remaining gaps. This does not certify the architecture policy or the rest of the program.
