# 025 · Separate live accent preview from saved display preferences

Base 8be97d66a, implementation c23ec808e. macOS 26.6.2 arm64, Apple M4 Max, .NET 10.0.100.

The custom flyout kept a nullable colour in its closure and decided what to save
on close. The graphics pane compared resolved settings inline.

- SC-001 · DisplayTests.OnlyCommitSavesTheLastAcceptedAccent observes two live
  applications without writes. Cancelling restores the opening accent. Accepting
  saves the last colour once. Both paths preserve the skin. The existing AppearanceTests
  A1 and A2 cover idempotent writes, external refresh and listener lifetime.
- SC-002 · AccentPreview owns accepted colours and rollback. The view retains
  contrast checks, hex input, focus and swatches. PickTheme remains the explicit
  skin commit path. Theme downloads, model downloads, layout and page navigation
  have independent owners. GraphicsRestartComparesEffectiveChoices checks an
  inapplicable adapter preference and a changed renderer. GraphicsRestart uses
  GraphicsChoice without changing startup, adapter enumeration or live diagnostics.

Retain --appearance and the smoke skin checks for resource and settings integration.
The xUnit cases exercise the flyout decision without requiring a GPU restart.

[Platform build and smoke](https://github.com/nota-daw/nota/actions/runs/50819608267) passed on Linux. At review time the remaining jobs were macOS queued, Windows in progress.

The local arm64 build passed native, unit and headless tests. Render-pool timing exceeded the local budget in the full smoke run. The isolated --perf rerun passed. The universal base build failed in FLAC NEON for x86_64. Concurrent builds also exceeded the Fusion timing budget. No timing limits changed.

The changed-file architecture check passed. No duplicate inline runner scenario
was removed. Source headers checked. No new dependencies, user-facing changes,
saved data, native engine or ABI changes.
