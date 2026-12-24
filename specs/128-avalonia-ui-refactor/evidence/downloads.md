# 023 · Scope plugin scan completion and download listeners to their owners

Base 8be97d66a, implementation 36fb67fbb. macOS 26.6.2 arm64, Apple M4 Max, .NET 10.0.100.

The former PluginScan awaited the worker and refreshed the browser in the same method.
PreferencesWindow subscribed and unsubscribed both callbacks by hand. The scan button
and store installs use the same scan path. The scan worker, polling, localization and
control updates remain in App.

- SC-001 · DownloadsTests.ScanPublishesOnceOnlyOnSuccess uses a pending scan, an empty
  successful result, a missing worker and an exception. Only completion refreshes the list.
  ReopeningReplacesBothListeners exercises list and progress events before close, between
  windows and after reopening. A second disposal leaves the new listeners alone.
- SC-002 · PluginRescan owns completion and DownloadSubscription uses BindingSet for
  both events. DownloadJobs owns progress and cancellation. MainWindow keeps its separate
  window bindings. The store and sample panes render those jobs. Sample folder edits
  only change library roots. Language downloads and updates have independent lifetimes.
  Plugin management already detaches its catalogue listener with the section.

The scratch scan-scale and default-path checks still exercise worker integration.
The new xUnit cases cover callback counts without a live network or third-party plugin.

The local macOS arm64 platform build and smoke suite passed. [Additional CI checks](https://github.com/nota-daw/nota/actions/runs/50819572429) are in progress.

All 91 native and 302 managed tests passed locally, including the headless and scan fixtures. An earlier local smoke run exceeded the overload timing budget. The universal base build failed in FLAC NEON for x86_64. Concurrent builds also exceeded the Fusion timing budget. No timing limits changed.

The changed-file architecture check passed. No duplicate inline runner scenario
was removed. Source headers checked. No new dependencies, user-facing changes,
saved data, native engine or ABI changes.
