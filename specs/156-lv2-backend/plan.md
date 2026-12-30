<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Implementation plan — LV2 hosting

**Refs** [#74](https://github.com/nota-daw/nota/issues/74) · [Specification](spec.md)

## Approach

Register `LV2` in both existing registries (`PluginFormatKind::Lv2` and the format key already exist).
Add `backends/lv2/` under `pluginscanner` and `pluginhost` as private targets with no JUCE link.
Implement `IPluginFormatBackend`, `IPluginHostBackend` and `IHostedPluginInstance`. No C ABI or
project schema change is expected.

## Dependencies

lilv with serd, sord, sratom, zix and the LV2 headers, pinned by URL and hash through CPM and built as
static targets. Confirm each licence (expected ISC) and add rows to `LICENSES/third-party.md`, notices
and `nix/nix-deps.json`.

## Sequence

1. Dependencies and a test bundle (one instrument, one effect); Linux first.
2. Scanner: discover bundle folders, read metadata through lilv in the worker.
3. Host: instantiate, connect ports, convert MIDI and transport to atoms, run the worker extension.
4. Parameters and state, keyed by port symbol.
5. Native UI (X11 first, then Win32 and Cocoa): embed, idle, resize, port events both directions, clean teardown.
6. Docs (FEATURES, ARCHITECTURE, BUILD, CHANGELOG), smoke coverage and the Linux build gate.

## Risks

- lilv builds with Meson upstream, so the static CMake targets must be maintained by Nota.
- A plug-in UI runs in process and can crash the app.
- UI and DSP communicate across threads; use preallocated lock-free queues.
- Restoring state while audio runs needs the instance withdrawn unless it declares thread-safe restore.
