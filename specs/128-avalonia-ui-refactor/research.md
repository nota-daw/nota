# Design decisions and measurements · #1247

Baseline [8cda905e](https://github.com/nota-daw/nota/tree/8cda905e). The [inventory](inventory.tsv) assigns 508 C# and three AXAML paths to 16 initial review areas. Assignments start review. They do not assert that mixed files already have one responsibility.

## 1. Measure logical types and decision density

**Decision.** Use the SDK compiler's C# syntax trees. The planning probe parsed all 508 tracked files without syntax errors with .NET SDK 10.0.100, default symbols, no generated output. It grouped type declarations by project, namespace, containing types, name and arity, then counted distinct token-start lines within each declaration, excluding nested types. [Quality rules](contracts/quality.md) specify the permanent checker and its extra safeguards.

| Measure | Population | Median | p90 | p95 | p99 | Proposed limit | Above limit |
|---|---:|---:|---:|---:|---:|---:|---:|
| Own token lines per type | 773 | 49 | 363 | 528 | 2,154 | 500 | 43 |
| Decision score per method or property family member | 9,528 | 2 | 9 | 14 | 36 | 20 | 251 |

Nearest-rank percentiles. The second population includes constructors, operators, indexers and explicit events. The score includes local functions and lambdas. It measures review effort across an enclosing member, not the number of executable paths.

| Logical type | Own lines | First seam |
|---|---:|---|
| MainWindow | 8,432 | Detail decisions and feature-owned event subscriptions |
| ArrangementView | 6,488 | Track projections, selection, automation and operation rules |
| PreferencesWindow | 5,453 | Appearance and repeated settings synchronization |
| ModularView | 3,514 | Graph state vs drawing and input |
| RackCardView | 3,273 | Rack selection, path resolution and card construction |
| PianoRollView | 2,584 | Clip and note ownership |
| ArrangementView.LaneControl | 2,281 | Group movement and trim sessions |
| PianoRollView.NoteGrid | 1,449 | Stretch geometry vs pointer mechanics |

**Rationale.** A 500-line trigger is close to the existing 95th percentile. Score 20 is above p95 and below p99. Both surface concentrated outliers without making ordinary controls a migration project. MosaicInstrumentCard.Build scores 351, Aurora 239 and Twin 224. Inspect local builders before introducing additional classes. The physical file counts in the audit include comments and nested classes, so they answer a different question.

**Alternatives.** Per-file limits reward splitting partials. Immediate absolute enforcement would fail the current branch. A single global debt budget would allow unrelated regressions to cancel out.

## 2. Detect repeated behavior conservatively

**Decision.** The probe found 150 distinct repeated 20-line token windows across 27 files. Overlapping windows describe the same block. They are neither 150 independent defects nor a percentage of the codebase. Start with Ceiling / Auto Filter. Later inspect Valve / Vintage, Grain / Bass and their neighbors.

**Rationale.** Keeping literals and identifiers distinguishes different device parameters. The first automated pass intentionally misses renamed clones. During feature review compare workflows too, including repeated save and attach/detach logic. Prefer a small shared operation when the invariants match.

**Alternatives.** Normalizing every literal conflates similar layouts with different parameter semantics. A universal device-card base class would couple independent devices. Existing DeviceCardKit.Segments and DeviceCardContext already cover part of the problem.

## 3. Choose architectural seams

**Decision.** Keep the existing assemblies, CommunityToolkit.Mvvm and compiled bindings. Mirror the split between TrackArming and TrackArm. Pass values to pure rules and use small ports only for effects. Give Avalonia-specific lifetime work to adapters in App. Keep cross-screen decisions in Presentation. Share editing rules with other clients through Application only when the semantics are actually common.

**Rationale.** MainWindow.Detail.cs currently reads Content types, buttons and editor references. BrowserViewModel combines independent operations with different completion order requirements. PreferencesWindow discards the supplied settings model. Replacing these with another root view model would concentrate the same decisions. Presentation already targets Application alone.

**Alternatives.** A full AXAML conversion would disturb custom rendering. Assembly-per-feature and a global event bus would increase indirection. No new UI framework or native contract is needed.

## 4. Verification and tooling

**Decision.** Use xUnit v3 for managed unit tests and a separate executable for architecture diagnostics. Reference compiler assemblies from the selected SDK for the architecture tool only. Validate that reference layout on all build platforms. Preserve SmokeTest and ModularUiTest.

**Rationale.** The local probe built using the SDK's Roslyn binaries. Existing smoke assertions already inspect emitted assembly references. They cannot see unused declared dependencies or which App symbol accesses Infrastructure. Check all three levels. xUnit discovers tests without a hand-maintained registry and supports filtering through dotnet test and IDE test explorers.

**Alternatives.** A grep-only layer check misses aliases and qualified names. Building the solution alone does not execute the checks. New packages require the dependency review in CONTRIBUTING.md before introduction. Existing headless checks are valuable for input mechanics. An additional screenshot platform is outside this scope.
