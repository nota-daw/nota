<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Architecture

Nota is a cross-platform DAW split into two halves that meet at a single, narrow
boundary:

- a **portable C++20 audio engine** that owns all audio, MIDI, and DSP;
- a **.NET / Avalonia application** that owns the UI, project files, and everything
  a user interacts with.

They communicate over a **pure C ABI** — nothing else. That constraint is what keeps the
engine embeddable and the UI replaceable.

```
+--------------------- managed (.NET 10, C#) -------------------------+
|  Nota.App             Avalonia views, windows, input, device cards  |
|  Nota.UI              colour themes, styles, shared controls        |
|  Nota.UI.Core         theme files, accent, text size (no Avalonia)  |
|  Nota.Presentation    view-models                                   |
|  Nota.Mcp             MCP server (AI drives the app)                |
|  Nota.Infrastructure  app adapters, .nota persistence, services    |
|  Nota.Application     ports (interfaces), use cases                 |
|  Nota.Engine          standalone C# API and engine bindings        |
+-------------------------------+-------------------------------------+
                                |  C ABI  (nota/nota_engine.h)
+-------------------------------+-------------------------------------+
|  nota.engine (C++20)                                                |
|    Engine, Transport, Graph, Track, devices, instruments            |
|    audio backends - MIDI backends - warp / stretch                  |
|    plugins (catalog + host)    pluginscanner -> nota-scanworker     |
+---------------------------------------------------------------------+
```

## Repository layout

| Path | What lives there |
|---|---|
| `src/managed/Nota.Application` | Ports (interfaces) and use cases. Has no project dependencies. |
| `src/managed/Nota.Infrastructure` | App adapters, `.nota` project persistence, device services. |
| `src/managed/Nota.Engine` | Standalone C# engine API, handle ownership and C ABI bindings. |
| `src/managed/Nota.Presentation` | View-models. |
| `src/managed/Nota.UI.Core` | Theme files, accent and text-size rules. No Avalonia and no Nota dependencies. |
| `src/managed/Nota.UI` | Colour themes, styles and shared Avalonia controls that any app can use. Depends on `Nota.UI.Core` only. |
| `src/managed/Nota.App` | Avalonia views, windows, device cards, input handling. Composition root. |
| `src/managed/Nota.Mcp` | MCP server so an AI agent can drive the app. Off unless enabled in Preferences. |
| `src/native/nota.engine/modules/core` | Process-wide non-DSP runtime support (config file I/O, data directory resolution, editor key forwarding queue) (`nota_core`). |
| `src/native/nota.engine/modules/math` | SIMD vector ops, FastMath, complex/FFT, windowing (`nota_math`). |
| `src/native/nota.engine/modules/media` | Sample buffers, streaming playback, tempo/warp, codecs (`FLAC`, `LAME`), import (`nota_media`). |
| `src/native/nota.engine/modules/dsp` | Shared C++20 DSP primitives, filters, voices, RT utilities, device & plugin contracts (`nota_dsp`). |
| `src/native/nota.engine/modules/devices` | Built-in effects, instruments, MIDI FX, racks, and `DeviceIds` registry (`nota_devices`). |
| `src/native/nota.engine/modules/customdevice` | User-defined devices: the device-program verifier, the interpreter, the intrinsic registry and the Custom device hosts; depends on `dsp` only (`nota_customdevice`). |
| `src/native/nota.engine/modules/plugins` | Unified plug-in domain module (`nota_plugins`): catalog, format discovery, format registries, `PluginSystem`, and in-process hosting (CLAP, LV2, VST2, VST3, macOS AU, play-head, editors, ARA). |
| `src/native/nota.engine/modules/pluginscanner` | JUCE-free scan coordinator and wire codec (`nota_pluginscanner`), plus the separate `nota-scanworker` executable with private format probes. |
| `src/native/nota.engine/modules/io` | Audio, MIDI, MPE, ASIO session, and gamepad hardware drivers (`nota_io`). |
| `src/native/nota.engine/modules/engine` | Engine graph/transport/render/mixer/session/recording domain services + OOP C++20 API (`nota_engine_core`). |
| `src/native/nota.engine/modules/c_abi` | Optional `nota_*` C ABI wrapper (`nota_engine`) and its public interop header (`include/nota/nota_engine.h`). |
| `src/native/nota.engine/vendor` | Vendored third-party sources (see `LICENSES/third-party.md`). |
| `tests/Nota.SmokeTest` | End-to-end smoke test driven through the C ABI. |
| `showcase` | `Nota.UI.Showcase.sln`: the gallery app of Nota.UI for the desktop and the web, and its checks. `Nota.UI.Showcase.Android` and `.iOS` are the same gallery for phones, outside the solution because they need their own tools. `Nota.UI.EmptyApp` tries the `Nota.UI` package. Not part of `Nota.sln`. |
| `scripts` | Per-platform build and packaging scripts. |

`Nota.App` composes Application, Presentation, Infrastructure, MCP, Remote and Engine.
Presentation, Infrastructure, MCP and Remote each reference Application and Engine.
Application references Engine for engine-driven use cases. Infrastructure implements the
application ports for persistence and desktop services. The standalone Engine library has no
managed Nota project dependencies.

`Nota.UI` and `Nota.UI.Core` know nothing of the engine, projects or devices, so they can be
used outside Nota. Application references `Nota.UI.Core` for its theme rules, and `Nota.App`
references `Nota.UI`. The classic look, the online theme catalogue and every device-specific
control stay in `Nota.App`. The library speaks English by itself; Nota gives it its own
translations through `UiText.Lookup`. Its value controls derive from `ValueControl`, which reports
the start and end of a change; the App binds them to parameters, automation and undo
(`InstrumentControls`, `ParamFields`, `TrackMixKeys`). Its meters take plain levels (`MeterReadings`
gives them the engine's), and a filter graph reads its spectrum from an `ISpectrumSource`.

## Architecture rules (AR-*)

Source comments cite these rule IDs. They are load-bearing — read them before changing
engine internals.

| Rule | Statement |
|---|---|
| **AR-4** | Message-to-audio-thread communication goes through a **lock-free SPSC ring buffer** (`CommandQueue.h`). Commands are plain PODs written into a pre-allocated ring and drained at the top of each audio block. |
| **AR-5** | The audio graph is an **immutable snapshot** (`Graph.h`). Structural edits happen on the message thread and *publish a new graph*; the audio thread reads the current snapshot once per block. This is also what makes undo/redo cheap. |
| **AR-6** | The audio thread is **real-time safe**: no allocation, no locks, no I/O, ever. This applies to every DSP class and every backend callback. |
| **AR-7** | The managed/native boundary is a **pure C ABI**: `extern "C"`, opaque handles as pointers, UTF-8 strings, plain structs, integer result codes. No C++ types and no exceptions cross the line. |
| **AR-8** | MIDI is resolved to **sample-accurate events per block**. Clips are immutable once scheduled. |
| **AR-9** | `Transport` is the **single source of musical time**. Nothing else derives tempo or position independently. |

## The C ABI boundary

`src/native/nota.engine/modules/c_abi/include/nota/nota_engine.h` is the entire contract. The managed
side reaches it through `Nota.Engine/Interop`. Native entry
points are grouped by concern in `nota_engine_core.cpp`, `_audio`, `_track`, `_device`,
`_rack`, `_session`, `_automation`, and `_modulation`.

The standalone `Nota.Engine` library groups its public C# API by engine capability. P/Invoke,
native wire layouts and opaque handle ownership stay internal. The desktop composition root owns
the live engine and passes focused capabilities or engine entities to features. Multi-capability
workflows that take the root are named in the smoke boundary check. Device editors use
`DeviceEditTarget` to bind a device to its owner and project generation. Project and preset
persistence map their document types to public capabilities. Sample provenance belongs to the
project workflow. The smoke harnesses own their engine instances and exercise the same API.
Run `dotnet run --project tests/Nota.SmokeTest -- --engine-boundary` to check retired
symbols, dependency direction and ABI import placement.
See the [managed API contract](specs/129-managed-engine-library/contracts/managed-engine.md)
for identity, threading and native runtime requirements. Platform interop stays with its owning service.

CMake generates the linker filters that expose the `nota_*` C ABI on macOS and Linux.
Restricting exports keeps the dynamic loader from coalescing visible weak symbols with
those in hosted plugins, which can cause heap corruption when a plugin opens its editor.

## Audio engine

`Engine` owns the transport, an immutable graph of audio and instrument tracks, the
mixer, sends and return buses, the metronome, file playback, recording, and
sample-accurate MIDI. Its internals are organized into domain directories under
`modules/engine/src/` (`core/`, `model/`, `render/`, `tracks/`, `clips/`, `devices/`,
`session/`, `recording/`, `automation/`, `io/`), wrapped by OOP C++20 handles under
`modules/engine/include/nota/engine/` (`NotaEngine.h`) and exposed to C/P/Invoke via
`modules/c_abi/`. Rendering dispatches Pass 1 leaf
tracks in parallel over the lock-free `AudioThreadPool` (per-worker scratch
buffers) and sums leaves/groups/returns with the SIMD mixer; per-device silence
is propagated down every chain (see the auto-sleep convention below).

Device I/O lives in `modules/io/` behind `IAudioDriver` / `IMidiDriver` / `IGamepadDriver`:
| Platform | Audio | MIDI |
|---|---|---|
| macOS | CoreAudio (`CoreAudioDriver`) | CoreMIDI |
| Windows | WASAPI via miniaudio, or ASIO (`modules/io/include/nota/io/audio/asio/`) | WinMM via RtMidi |
| Linux | PulseAudio / ALSA via miniaudio | ALSA via RtMidi |

miniaudio runtime-links PulseAudio/ALSA with `dlopen`, so those libraries are not needed
at link time.

ASIO (specs/049) is one duplex driver with one callback, while the engine opens output
and capture streams separately over one process-wide `AsioSession`, which owns the driver:
each buffer switch converts the chosen input pair, hands it to the input rings, renders,
converts the result to the chosen output pair and zeroes every other output. The session
lives in `modules/io/` and builds on every platform — it reaches the driver through
`AsioDriverApi`, so `FakeAsioDriver` tests it cleanly; only the registry list, the
COM adapter (its own STA control thread, with timeouts) and the Windows glue are Windows-only.
Driver resets reach the app as a polled device event and go through the normal apply path;
a driver that won't start falls back to WASAPI. Backends report device latency
(`inputLatencyFrames` / `outputLatencyFrames`), which moves recorded takes earlier.

### Native module, readability, and formatting gates

The native codebase (`src/native/nota.engine/`) enforces modular boundaries, file readability, and strict C++20 checks across `modules/{math,media,dsp,devices,customdevice,plugins,pluginscanner,io,engine,c_abi}`:

- **Module DAG & header isolation**: every module exposes only `include/` as `PUBLIC` and keeps `src/` `PRIVATE` (`cmake/NotaModuleHelpers.cmake`). Public headers (`modules/*/include/nota/**`) must stay cycle-free, compile standalone (`test_headers_compile`), and never include third-party SDK headers (`dr_*`, `FLAC`, `lame`, `juce`, `miniaudio`, `rtmidi`, `signalsmith`, `nlohmann`) or OS framework headers. Objective-C++ bridges live exclusively in `*_mac.mm` files (never override `.cpp` language to `OBJCXX`). Central OOP registries (`AudioCodecRegistry`, `DeviceRegistry`, `PluginFormatRegistry`, `AudioDriverRegistry`, `MidiDriverRegistry`) replace monolithic `switch` factories.
- **File size & decomposition**: public `Engine::*` domain headers under `modules/engine/include/nota/engine/` stay concise (`< 180` lines each). Engine internals are decomposed by domain (`core/`, `model/`, `render/`, `tracks/`, `clips/`, `devices/`, `session/`, `recording/`, `automation/`, `io/`), and larger built-in devices (`> 400` lines) split into focused `Params` / `Dsp` / `Device` files so no `> 1,000`-line monolithic device or engine TU blocks comprehension.
- **Modern C++20 & strict verification**: modular libraries use RAII ownership (zero raw `new`/`delete` inside `modules/*` domain/API code outside C ABI handle boundaries), `[[nodiscard]]`, `explicit` single-argument constructors, and `std::span`/`std::string_view`/`std::bit_cast`. All modules and native tests must build cleanly with `NOTA_STRICT_WARNINGS_AS_ERRORS=ON` (`-Werror`, `-Wconversion`, `-Wsign-conversion`, `-Wold-style-cast`, `-Wshadow`, `-Wnon-virtual-dtor`), pass `dev-asan` (ASan + UBSan) and `test_headers_compile`, and produce zero `clangd` missing/unused-include diagnostics under root `.clangd`.
- **Mandatory `clang-format`**: before concluding any edit to native engine, perf, or benchmark code (`src/native/nota.engine/`, `tests/perf/`, `scripts/bench/`), unconditionally run `clang-format -i` (using root `.clang-format`) on every modified C/C++/ObjC++ file.

### Warping

Warped clips are **not** stretched on the audio thread. When a clip is warped, its played
window is rendered **once, offline** into a device-rate buffer stretched to the target
musical length (Signalsmith Stretch); the audio thread then just copies from that cache.
Changing tempo rebuilds the caches. See `Warp.h`, `WarpStream.cpp`, `Engine_Tracks.cpp`.

Resize semantics differ by clip type: a warped clip **trims** its played window, while an
unwarped clip's source region moves — which is what lets a short one-shot be dragged out
to a whole bar.

### Sample analysis (smart samples)

`SampleAnalysis.cpp` measures a decoded sample off the audio path: tempo (`TempoDetect`),
key (a chroma of spectral peaks correlated with the Krumhansl–Kessler profiles), the
envelope facts that tell a loop from a one-shot, and a 16-value timbre fingerprint.
`nota_sample_analyze_file` decodes only a file's head (`AudioImportJob` with a seconds
cap), so a long file in the library costs what it analyses, not its length. On the managed
side `ISampleIndex` (`Infrastructure/SampleStore/SampleLibraryIndex.cs`) scans the Samples
folder on a few below-normal threads and persists the raw measurements in
`<data>/sample-index/index.bin`, keyed by path and invalidated by size and date.
`SampleClassifier` (Application) turns those measurements and the file's name
(`SampleNameHints`: "Loop_124_Am", a "One Shots" folder) into what the browser shows. It
runs again on load, so classifier changes need no re-analysis. Names win over the
analysis, and a loop's tempo is refined from its length.

## Devices and instruments

Built-in instruments, audio effects, and MIDI effects are registered by an integer
**kind**. Adding one means touching the C++ class, the kind registration, the ABI, the
interop layer, and the device-card UI — the chain is deliberately explicit.

Racks (`devices/racks/RackCore.h`, `RackInstrument.h`, `RackDevice.h`, `DrumRack.h`) are container
devices holding N parallel chains plus 8 macros with parameter mappings. A Drum Rack is
an Instrument Rack whose chains are pads gated by a trigger note.

### Native DSP file conventions

Every built-in device lives in its own subdirectory under `modules/devices/src/` —
`effects/<name>/` (audio effects), `instruments/<name>/` (instruments), `midi_fx/<name>/`
(MIDI effects), and `racks/` (rack containers) — registered via `DeviceRegistry` in
`modules/devices/src/Registration.cpp` (no duplicated `switch` factories). Shared DSP lives in
`modules/dsp/`, math/SIMD in `modules/math/`, and engine services in `modules/engine/`.
Conventions:

- Every new file carries the AGPL SPDX two-line header; Device/Instrument subclasses split into
  focused declaration headers plus implementation TUs (with larger devices `> 400` lines split
  into `*Params.h`, `*Dsp.*`, `*Device.*` files, avoiding `> 1,000`-line monoliths), so touching
  one device's `.cpp` recompiles only that TU.
- Keep public headers concise/self-contained and run `clang-format -i` (root `.clang-format`)
  before finishing any native edit.
- Control-rate math stays `std`-exact; `FastMath` approximations apply only to
  downstream/published sample values.
- Auto-sleep via `hasTail()` / `isIdle()` / `wake()` (`Device.h`): a tail-less
  device sleeps while its input is silent; frozen loops never sleep; the engine
  never skips a device's `process()` — each device's own skip advances its
  phases so it resumes phase-continuously.

## Plugin hosting

Each engine retains its injected `dsp::IPluginHost`. Rack restore and cloning carry the
same host through nested chains. The runtime target `nota::engine_runtime` links without
either plug-in library. C++ clients using `nota::engine` get the default host at the call
site. The C ABI uses the same process-wide host and catalog, whichever service starts first.

`nota_plugins` owns the catalog, format discovery (unified `FileFormatDiscovery` for CLAP/LV2/VST2 and headless JUCE discovery for VST3/AU), and the live host, supplying a read-only `IPluginLookup` to the host.
`nota_pluginscanner` is JUCE-free and links to `nota_plugins` for catalog and format services. It starts workers, handles timeouts and retries,
and updates the catalog. Only `nota-scanworker` probes candidates. It links its own
private format probes (`modules/pluginscanner/src/worker/probes/`) and wire codec and can run without either library. A missing worker
fails the scan. Live playback still runs in the application process.

JUCE stays in `modules/plugins/` (private `src/` only) and `modules/pluginscanner/src/worker/probes/JuceProbe.cpp` (`nota-scanworker` only) for
VST3 and macOS AU. Public headers expose no JUCE types. Hidden visibility and export
filters keep JUCE symbols private to each binary.

**ARA 2** (specs/155) splits the same way. `dsp/AraContracts.h` describes a track's clips in plain
C++ (`IAraPlayer`, `AraVersion`, `AraRegion`). `engine/src/ara/AraOps` turns a published track into
regions on the message thread, and `RenderAraClips.cpp` applies clip gain and mixes clips the
plug-in can't play yet. The ARA document, its archives and the embedded editor are in
`plugins/src/ara/` and `plugins/src/hosting/EmbeddedEditor`. The first capable device of an audio track gets
the document before anything else is asked of its instance. Edits belong to a clip's *version* (its
audio plus the edits), which split parts share. In the app `PluginEditorSlot` hosts the editor's
native window, which lies over everything Nota draws in the same window.

The LV2 worker probe and host share the private `nota_lv2_model` target with static lilv
and the inspection rules in `modules/plugins/src/backends/lv2/Lv2Model.h`. The catalog key is `LV2:<plug-in URI>`.

CLAP has independent scanner and host backends. The worker enumerates each factory and
records one product per descriptor ID. The catalog key is `CLAP:<descriptor-id>` and the
file path is only a location. The host resolves the same ID through the factory and shares
a module lease across instances. Each instance owns its event buffers and state stream.
CLAP editors use native Cocoa, Win32 or X11 parents, with floating editors where supported.
The regular plug-in service handles main-thread requests even when no editor is open.

A JUCE-hosted plugin is found by its JUCE identifier, `<format>-<name>-<path hash>-<uid>`. When no
catalog entry matches exactly, the lookup falls back to format + name + uid, so a project
still finds a plugin that lives at another path on this machine.

Default scan folders are provided per plugin format (`PluginCatalogImpl::defaultScanPathsFor`,
keyed by the registered format ID): the provider reads the format's own
standard locations at runtime, so the Settings → Plug-ins listing can never drift from
what the scan searches. The persisted list (`scanpaths.txt`) is backfilled with missing
defaults once, on load — except paths the user removed (`scanpaths-removed.txt`),
which stay removed until "Restore defaults" (or an explicit re-add) clears them.
"Restore defaults" re-adds the missing ones without touching user-added
folders. Each format provides its own defaults and shares the same removal and restore logic.

**Downloads** (Settings → Downloads, formerly Get Plug-ins; `IPluginStore` →
`Infrastructure/PluginStore/`) installs open-source VST3, CLAP, LV2 and VST2 plugins listed in the
[plugin registry](https://github.com/nota-daw/nota-plugins-registry). The registry is one
static `index-2.json` on GitHub Pages (`index.json` there is the VST3-only list of Nota 0.64
and older), and the repo's README documents its manifest. A release asset downloads straight from the plugin's GitHub release and must
match the size and sha256 pinned in the index. `ArchiveUnpacker` then unpacks it:
zip / tar / dmg / pkg-payload / deb, and no installer ever runs. The listed bundles are
copied into `<data>/plugins/<format>/<id>/`; each format folder is registered as a scan path. Set
`NOTA_PLUGIN_REGISTRY` to point Nota at another index (a URL or a local file). Set
`NOTA_DATA_DIR` to relocate the data dir, including the native catalog and scan paths, for
tests.

Community themes (`IThemeRegistry` → `Infrastructure/ThemeStore/`) follow the same shape:
the [theme registry](https://github.com/nota-daw/nota-themes-registry) validates every
theme in CI and publishes one `index.json` on GitHub Pages when a pull request merges into
`main`. Nota validates each theme again before showing it and installs it into the user
themes folder (`NOTA_THEME_REGISTRY` overrides the index). Submitting a theme goes through
the GitHub API under the user's account (`Nota.App/Theme/GitHubThemeRegistry*`); the token
is kept by `SecretStore` in the OS password store, never in settings.

This module is also the reason Nota's open build is AGPL — see
[`LICENSES/README.md`](LICENSES/README.md#why-agpl-and-not-gpl).

## Automation

A lane binds one target to a breakpoint envelope. Automation is **structural data**: it
lives in the immutable graph (on a `Track`, or per clip) and is copied by `cloneTrack`,
so undo/redo comes for free. Plugin-parameter automation is applied block-rate on the
audio thread by `Engine::applyAutomation`.

## Project format

A `.nota` project is a **bundle directory**, and **C# owns serialization** — the engine
never touches the file. Saving queries live engine state into a `ProjectDocument`, copies
referenced samples into `samples/` and plugin state blobs into `plugin-states/`, then
writes `project.json` atomically (temp file + rename) with an auto-backup. Loading
replays the document through the same structural-edit operations the UI uses.

The binaries are **content-addressed** (`BundleContent`): `samples/<hash>.wav` and
`plugin-states/<hash>.bin`, where `<hash>` is the first 128 bits of a SHA-256 of the
content. Identical content shares one file, a save skips files already on disk (new ones
are written temp + rename), names stay stable across sessions, and after the manifest is
replaced the files it no longer references are deleted. Hashing a sample reads its whole
buffer, so hashes are cached per engine sample id and seeded from the file names on load.
The dirty check captures with session names instead (`contentNames: false`) and reads no
audio. Older bundles (`sample-N.wav`, `state-N.bin`) load as is and migrate on their next
save.

**Version history** (`ProjectHistory`, port `IProjectHistory`) lives in `.history/` inside
the bundle. A version is the bundle's top-level files — the manifest and its sidecars —
stored by content hash in `.history/objects/` (Brotli), plus the list of binaries its
manifest references. Binaries are not copied: being content-named, they stay in
`samples/` / `plugin-states/` and are shared by every version that uses them.
`.history/versions.json` holds the tree (parent links, head, labels, notes, stars).
Checking a version out writes its top-level files back (manifest last) and moves the head;
the next save on top of an older version branches. A save's prune keeps every binary some
version references, and prunes nothing if the history can't be read. Deleting a version
re-parents its children and collects objects and binaries nothing needs any more.
Each version also stores what it changed against its parent (`VersionDiff`, from the two
manifests: tracks added / removed / renamed, tempo, meter, and per track arrangement, sound
or mix), which the History tab words via `VersionSummary`.

`analysis/` holds a cache of imported audio — each file's waveform overview (min/max per
512 frames) and detected tempo, as `<content fingerprint>.npk` — so re-importing a file
is instant. It is disposable: delete it and entries are rebuilt on the next import. While
a project is unsaved the entries are staged in the per-user data folder and copied in on
the first save (`AudioAnalysisCache`).

See `Nota.Infrastructure/Persistence/ProjectService.cs`.

## UI

Avalonia, with a view-model layer in `Nota.Presentation`. The main window hosts the
arrangement, session view, piano roll, clip editors, device chain, browser, and mixer.
UI state is driven from engine polls on a UI clock rather than engine callbacks, which
keeps the audio thread free of UI concerns.

### Desktop architecture checks

Keep controls that any app could use in Nota.UI, interaction and rendering in Nota.App, presentation state in Nota.Presentation,
application rules and ports in Nota.Application, and concrete adapters in
Nota.Infrastructure. Wire services in the composition root. Use explicit inputs for new
features. The [quality contract](specs/128-avalonia-ui-refactor/contracts/quality.md)
defines the project matrix and the DEP, SIZE, FLOW and COPY measurements.

Run architecture checks locally from the repository root after a Release solution
build. Platform builds and CI run tests and smoke without enforcing the
[snapshot](tests/Nota.ArchitectureTests/Baseline.json).

- `nota-pr` runs `git fetch origin develop` and then
  `dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --changed origin/develop`.
  This checks added and modified App and Presentation sources and managed project files since the merge base,
  including local edits and untracked files. Partial types use all declarations and
  duplicate detection compares against existing code. Only touched paths report findings.
- Invoke `$nota-architecture` for the full inventory, self-tests and all managed projects.
  The full command is `dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --check`.
  It compares against HEAD offline. Append `--base <ref>` to select another revision.

- Existing debt may remain within its exact key and ceiling. New or increased findings
  fail. Lower the affected ceiling in the same change when a metric improves. Remove
  the key once the finding disappears. For a reviewed rename record From, To and
  Reviewer in Renames, preserving the rule, target and original upper bound.
- Update the [review inventory](tests/Nota.ArchitectureTests/Inventory) when moving,
  adding or retiring desktop paths. Ordinary checks permit documented pending entries.
  Reserve `--final` for integrated closeout after the temporary debt has been removed.
- Request review for a temporary SIZE, FLOW or COPY exception in
  [Exceptions.json](tests/Nota.ArchitectureTests/Exceptions.json). Include Rule,
  exact Key, Bound, Reason, Issue, Reviewer, UTC Expires date and SourceHash from
  [BaselinePolicy.SourceHash](tests/Nota.ArchitectureTests/BaselinePolicy.cs) over
  all contributing paths. An edit to a covered file or reaching the expiry date
  requires renewed review. Remove unused exceptions. DEP cannot be waived.
  Keep any approved composition adapters scoped to named members and assemblies.

## Build

The native engine is built by CMake + Ninja, separately from the managed app; the app's
project copies the resulting `libnota_*.{dylib,so}` / `nota_*.dll` shared libraries plus
`nota-scanworker` next to the managed binary for P/Invoke. See [`README.md`](README.md)
for commands and [`BUILD.md`](BUILD.md) for details.

## Updates

The welcome screen asks GitHub for the latest published release (`IAppUpdater` →
`Infrastructure/Update/AppUpdater.cs`) and picks the asset `release.yml` builds for this OS
and architecture. **Update** downloads it into `<data>/updates/` and checks its size and the
sha256 `digest` GitHub reports for the asset. On macOS the `.dmg` is mounted and its
`Nota.app` copied out and version-checked. Nothing touches the installed app while Nota runs.
On exit (`desktop.Exit` in `App`) `RunPendingInstall` starts a small detached script. It
waits for the process to end, then puts the new build in place: it swaps the `.app` bundle
on macOS (rolling back on failure) or renames over the AppImage on Linux. On Windows it runs
the Inno Setup installer with `/SILENT`, and `/relaunch=1` makes the installer start Nota
again as the original user. **Restart now** quits through the normal close path, with the
relaunch flag set.

Only a packaged install in a writable location updates in place: an `.app` that isn't
translocated or running off the disk image, an Inno install folder, or `$APPIMAGE`. Dev
builds and everything else get the old **Download** button, which opens the release page.
`NOTA_UPDATE_API` points the check at another release JSON (a URL or a local file).
