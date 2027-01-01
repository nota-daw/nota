<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Data ownership and lifetime

No stored type or wire version changes. Use [the boundary contract](contracts/boundaries.md) for call and build rules.

## Ownership

| Object | Owner and lifetime | Invariant |
|---|---|---|
| Application services | One lazy owner in the shared composition library | C and C++ calls share a catalogue even with zero active engines. Resolve configured data paths before first read. |
| Catalogue | Services hold it strongly. Scanner writes through the existing coordinated API. Host holds a read-only view. | Descriptors are copied under the existing lock, never borrowed across updates. No lookup during rendering. |
| Engine runtime | Strong reference to the injected host, acquired before constructing dependants | Stop device callbacks and release dependent operations before releasing the host. One engine's destruction cannot tear down the application's loader. |
| Rack restore context | Bound to each rack and propagated through recreation and nested restores | Use the originating host even after another engine starts. No references back to an owning engine, no callbacks in saved state. |
| Probe job | Coordinator owns format ID, candidate, deadlines and progress. Child owns transient SDK resources. | Workers never mutate catalogue files. Results cross the process boundary as descriptors only. |

Use the current shared loader for real instances. A fake host must have its own load counters and queue. During shutdown stop scheduling, let in-flight scans finish or reach their current deadlines, join workers and retain the catalogue until its consumers are gone. Detach the owning audio workgroup before the backend stops. Test teardown of an idle second engine while another remains live. Preserve main-thread editor and message-pump requirements.

## Identity and persistence

- A candidate is a format plus a file, bundle or registry ID. It may yield zero, one or several descriptors. The catalogue index is a transient position. Save and resolve stable identifiers.
- Preserve `LV2:<URI>` and `CLAP:<descriptor-id>` exact matching. For legacy IDs keep exact match first, then format, name and current or deprecated UID matching. Retain the existing VST2 shell IDs and JUCE strings.
- Round-trip names, vendor, version, paths, format, category, instrument flag, main channel counts, both UIDs, container and ARA flags, timestamp and opaque backend XML according to existing per-format rules.
- Keep `plugins.xml`, `scan-failed.txt`, VST3 `scanpaths.txt` and `scanpaths-removed.txt`, plus `scanpaths-<format>.txt` and `scanpaths-<format>-removed.txt` for other formats. Preserve precedence of configured roots, candidate timestamps, default-path backfill and explicit removals.
- Reconcile CLAP/LV2 products as a batch for answered bundles. Preserve priority by configured root and the path tie-breaker. Keep the existing per-descriptor path for other formats.

## Scan transitions

1. Validate worker input and load the catalogue, paths and failure history as today. An unavailable executable returns before retry flags clear failure history.
2. Serialize scans. Reset progress, enter scanning, apply the retry flag, remove stale entries, filter by folder and format, skip registry formats on folder-only scans and schedule unknown candidates.
3. Preserve current worker bounds (up to four), first timeout (30 s) and final timeout (120 s). A single job starts with the final timeout. Tests use short injected deadlines.
4. Retry first-pass timeout or no answer serially, unless stopped. Increase total when retries are queued. Count completed attempts, including retries. Stop prevents new work without redefining cancellation of in-flight jobs.
5. On non-empty success forget failure. A final empty result marks failure except on launch failure. A complete frame with invalid XML currently yields an empty result under `Ok`. Characterize this separately from a missing response. Any change in that policy needs separate review.
6. Reconcile answered bundles, persist catalogue and failures, return total known products and clear the busy flag. Preserve the previous result for all failure and stop scenarios, including how empty answered bundles affect prior entries.
