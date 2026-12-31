# Third-party dependency register

Every dependency Nota ships or links must be recorded here, with its license. Nota is
distributed under `AGPL-3.0-only`; a dependency qualifies if its license is permissive,
public domain, or AGPL-compatible copyleft.

**Rule:** before adding a dependency, add its row here and confirm the license.

## Register

About Nota reads the dependency and license columns of the tables below. Group
related packages with the same license under a single display name. Keep package
IDs and any version differences in the other columns. List exceptions separately.
Build tools and optional downloads have their own sections.

### Desktop

| Dependency | Version | Purpose | License | Status |
|---|---|---|---|---|
| .NET | 10 | Managed runtime and ASP.NET Core. Related NuGet libraries include System.Numerics.Tensors and the test dependencies Microsoft.Bcl.AsyncInterfaces, Microsoft.Win32.Registry and System.Security.AccessControl. | MIT | ✅ in use |
| Acornima | 1.9.1 | JavaScript parser, Jint's dependency (specs/127) | **BSD-3-Clause** | ✅ in use — NuGet (transitive), package license expression checked |
| ANGLE | 2.1.27548.20260419 | Windows graphics backend (`Avalonia.Angle.Windows.Natives`, bundled LICENSE) | BSD-3-Clause | NuGet |
| Avalonia | 12.2.2 | UI framework, Avalonia.Desktop, Avalonia.Browser, Avalonia.Android and Avalonia.iOS (Nota.UI Showcase only), Themes.Fluent, Wayland, Win32, X11, FreeDesktop, FreeDesktop.AtSpi, Native, Remote.Protocol, Skia and HarfBuzz. Includes Avalonia.AvaloniaEdit 12.0.0 (Scripts), BuildServices 12.0.0, Avalonia.Headless, Markup.Xaml.Loader and Fonts.Inter (tests). | MIT | ✅ in use — includes Avalonia.Wayland on Linux |
| CommunityToolkit.Mvvm | 8.4.0 | View models | MIT | NuGet |
| Geist and Geist Mono | 1.7.2 | UI typefaces by Vercel. Geist Mono displays values under the classic look (`assets/fonts`). | **SIL OFL 1.1** | ✅ in use — see note 5 |
| HarfBuzzSharp | 8.3.1.3 | Text shaping, including NativeAssets packages | MIT | NuGet |
| Jint | 4.18.2 | JavaScript runtime for user scripts and tools (specs/127) | **BSD-2-Clause** | ✅ in use — NuGet, package license expression checked |
| Markdig | 1.6.0 | Markdown parsing for Assistant replies and the About register | BSD-2-Clause | ✅ in use — NuGet |
| MicroCom | 0.11.7 | MicroCom.Runtime interop | MIT | NuGet |
| Microsoft.Extensions | 10.x | DependencyInjection, AI, Caching, Configuration, Diagnostics, FileProviders, Hosting and Logging abstractions, Options and Primitives | MIT | NuGet |
| Model Context Protocol | 2.1.0 | ModelContextProtocol, ModelContextProtocol.Core and ModelContextProtocol.AspNetCore | Apache-2.0 | NuGet |
| NWayland | 0.11.0 | Wayland bindings via Avalonia.Wayland | MIT | ✅ in use — package license expression checked |
| ONNX Runtime | 1.23.2 | Runs AI models via `Microsoft.ML.OnnxRuntime.Managed` and the native library | MIT | ✅ managed API included, native library downloaded with the first model — see note 6 |
| QR Code Generator | 3.2.1 | Net.Codecrete.QrCodeGenerator for pairing a phone | MIT | NuGet |
| RecyclableMemoryStream | 3.0.1 | Microsoft.IO.RecyclableMemoryStream for pooled buffers | MIT | NuGet |
| SkiaSharp | 3.119.4 | Rendering, including NativeAssets packages | MIT | NuGet |
| Tmds.DBus | 0.94.1 | Tmds.DBus.Protocol for Linux integration | MIT | NuGet |

### Audio engine

| Dependency | Version | Purpose | License | Status |
|---|---|---|---|---|
| Apple system frameworks | system | CoreAudio, CoreMIDI, AudioToolbox, AudioUnit, CoreAudioKit and GameController on macOS | Apple SDK terms | ✅ in use |
| Celemony ARA SDK | 2.3.0 (ARA_API `65ec5c4`, ARA_Library `d18a6a5`) | Plug-ins that work on audio clips (ARA 2) | **Apache-2.0** | ✅ in use — CPM pinned tarballs, fetched to build dir — see note 11 |
| dr_libs | headers wav 0.14.6 / flac 0.13.4 / mp3 0.7.4 (byte-identical to former snapshot) | dr_wav, dr_flac and dr_mp3 for WAV / FLAC / MP3 decoding | Unlicense **or** MIT-0 | ✅ in use — CPM pinned tarball, fetched to build dir — see note 3 |
| Freeverb | — | Built-in reverb algorithm | public domain | ✅ Nota's [implementation of the Jezar algorithm](../src/native/nota.engine/modules/devices/src/effects/reverb/Reverb.h) |
| HIIR | 1.50 (bump ex 1.40; snapshot unavailable upstream — null-gated, see note 4) | Oversampling with Laurent de Soras’s polyphase halfband IIR | WTFPL | ✅ in use — CPM URL+HASH zip, fetched to build dir — see note 4 |
| JUCE | 8.0.14 | Plugin hosting (VST3 / AU) | **AGPL-3.0** | ✅ in use — CPM release tarball — see note 1 |
| LAME | 3.100 (sources byte-identical to former snapshot; wrapper moved to `cmake/lame/`) | MP3 encoding (export) | **LGPL-2.0-or-later** | ⚠️ cleared with a condition — see note 7 |
| libFLAC | 1.5.0 | FLAC encoding on export (Xiph) | BSD-3-Clause | ✅ in use — CPM release tarball, fetched to build dir |
| miniaudio | 0.11.25 | Audio device I/O (WASAPI / PulseAudio / ALSA) | Unlicense **or** MIT-0 | ✅ in use — CPM release tarball, fetched to build dir |
| nlohmann/json | 3.12.0 | `audio.json` / `midi.json` device config (engine) | MIT | ✅ in use — CPM release tarball, fetched to build dir |
| PFFFT | v1.3.0 | SIMD FFT on Linux and Windows | BSD-3-Clause | CPM pinned tarball; see THIRD-PARTY-NOTICES.md |
| RtMidi | 6.0.0 (byte-identical to former snapshot) | MIDI I/O (WinMM / ALSA) | MIT-like (RtMidi) | ✅ in use — CPM pinned tarball, fetched to build dir |
| Signalsmith Linear and Stretch | fft.h and Stretch v1.3.2 | signalsmith-linear for FFT and linear DSP primitives, signalsmith-stretch for clip warping and pitch shift | MIT | ✅ CPM pinned tarballs, byte-identical to former snapshot |
| Steinberg ASIO SDK | 2.3.4 (2025-10-15) | ASIO driver I/O (Windows). Uses the GPLv3 option of the proprietary / GPLv3 dual license. | **GPL-3.0** | ✅ in use — CPM pinned zip, headers only, Windows only — see note 8 |
| Steinberg VST3 SDK | bundled with JUCE 8 | VST3 hosting | MIT | ✅ in use — see note 2 |
| [CLAP](https://github.com/free-audio/clap/tree/1.2.11) | 1.2.11 | Native CLAP scanner, host and test probe | **MIT** | CPM, headers only. [Notice](clap-MIT.txt) |
| [lilv](https://github.com/lv2/lilv/tree/v0.24.26) | 0.24.26 | LV2 plug-in discovery and hosting | **ISC** | CPM, static. [Notice](lv2-ISC.txt) |
| [lv2](https://github.com/lv2/lv2/tree/v1.18.10) | 1.18.10 | LV2 specification headers | **ISC** | CPM, static. [Notice](lv2-ISC.txt) |
| [serd](https://github.com/drobilla/serd/tree/v0.32.4) | 0.32.4 | Turtle reading for lilv | **ISC** | CPM, static. [Notice](lv2-ISC.txt) |
| [sord](https://github.com/drobilla/sord/tree/v0.16.18) | 0.16.18 | RDF store for lilv | **ISC** | CPM, static. [Notice](lv2-ISC.txt) |
| [sratom](https://github.com/lv2/sratom/tree/v0.6.18) | 0.6.18 | LV2 state serialisation | **ISC** | CPM, static. [Notice](lv2-ISC.txt) |
| [zix](https://github.com/drobilla/zix/tree/v0.6.2) | 0.6.2 | Data structures for lilv | **ISC** | CPM, static. [Notice](lv2-ISC.txt) |
| Xaymar vst2sdk | v0.4.0 (2025-08-18; commit `339d4f3`) | Clean-room VST 2.x interface headers | **BSD-3-Clause** | ✅ in use — CPM release tarball, headers only — see note 9 |

### Nota Remote

| Dependency | Version | Purpose | License | Status |
|---|---|---|---|---|
| aria-query and axobject-query | 5.3.1 and 4.1.0 | Accessibility checks for Svelte | Apache-2.0 | npm · [lockfile](../src/web/remote/package-lock.json) |
| detect-libc | 2.1.2 | Native package selection | Apache-2.0 | npm · [lockfile](../src/web/remote/package-lock.json) |
| Lightning CSS | 1.33.0 | CSS processing (`lightningcss` and platform binaries) | MPL-2.0 | npm · [lockfile](../src/web/remote/package-lock.json) |
| picocolors | 1.1.1 | Terminal colors | ISC | npm · [lockfile](../src/web/remote/package-lock.json) |
| Rolldown | 1.2.12 | Bundler, including @rolldown bindings, pluginutils and @oxc-project/types | MIT | npm · [lockfile](../src/web/remote/package-lock.json) |
| source-map-js | 1.2.2 | Source maps | BSD-3-Clause | npm · [lockfile](../src/web/remote/package-lock.json) |
| Svelte | 5.57.1 | Phone interface, svelte-check 4.7.6, @sveltejs/vite-plugin-svelte 7.3.1 and the MIT packages listed below | MIT | npm · [lockfile](../src/web/remote/package-lock.json) |
| TypeScript | 6.0.3 | Type checks | Apache-2.0 | npm · [lockfile](../src/web/remote/package-lock.json) |
| Vite | 8.3.2 | Build and development tools with the MIT packages listed below | MIT | npm · [lockfile](../src/web/remote/package-lock.json) |

The Svelte and Vite entries include these MIT dependencies of the phone build
from the [lockfile](../src/web/remote/package-lock.json).

- **Svelte** includes @sveltejs/acorn-typescript, @sveltejs/load-config, @types/estree,
  @jridgewell/gen-mapping, @jridgewell/remapping, @jridgewell/resolve-uri,
  @jridgewell/sourcemap-codec, @jridgewell/trace-mapping, acorn, chokidar, clsx,
  deepmerge, devalue, esm-env, esrap, is-reference, locate-character, magic-string,
  mri, obug, readdirp, sade, vitefu and zimmerframe.
- **Vite** includes fdir, fsevents, nanoid, picomatch, postcss and tinyglobby.

### Optional models

| Dependency | Version | Purpose | License | Status |
|---|---|---|---|---|
| ACE Music V1 Flash | GGUF commit ecafd84 | Generate audio's default model by ACE Music (TimeDomain, Inc.) | ACE Music v1 Flash Community License | ⚠️ downloaded, not bundled, after the user accepts its terms — see note 10 |
| ACE-Step 1.5 (sft) | GGUF commit 666ac70 | Generate audio's other model by ACE Studio and StepFun | MIT | ✅ downloaded, not bundled — see note 10 |
| acemusic.cpp (`am-server`) | commit 53bc029 | Runs ACE Music V1 Flash in its own process, with ggml | MIT | ✅ downloaded, not bundled — see note 10 |
| acestep.cpp (`ace-server`) | commit dea01b4 | Runs ACE-Step 1.5 in its own process, with ggml | MIT | ✅ downloaded, not bundled — see note 10 |
| basic-pitch | 0.4.0 | Convert Melody / Harmony model by Spotify | Apache-2.0 | ✅ downloaded, not bundled — see note 6 |
| htdemucs | v4 weights, ONNX export | Separate Stems model (Demucs v4 by Meta) | MIT | ✅ downloaded, not bundled — see note 6 |
| multilingual-e5-small | HF commit 761b726 | Assistant manual search (intfloat model, int8 ONNX export by Xenova) | MIT | ✅ downloaded, not bundled — see note 6 |

### Build and test

| Dependency | Version | Purpose | License | Status |
|---|---|---|---|---|
| AvaloniaUI.DiagnosticsSupport | 2.2.3 | Developer tools bridge | Not specified | Debug only. The package metadata has no license field. |
| Catch2 | v3.16.1 | C++ unit testing framework (test only) | **BSL-1.0** | ✅ in use — CMake dependency via CPM |
| CPM.cmake | v0.43.2 | CMake package manager (build-time only, not linked) | MIT | ✅ in use — downloaded at configure time, never vendored |
| Microsoft Test Platform | 18.13.0 | Microsoft.NET.Test.Sdk, Microsoft.CodeCoverage, Microsoft.TestPlatform.ObjectModel and TestHost for managed tests | MIT | ✅ test only, NuGet license checked |
| AndroidX bindings (Xamarin.AndroidX.AppCompat, DocumentFile, Window) | 1.7.1.3, 1.1.0.3, 1.5.1.2 | Come with Avalonia.Android (Android Nota.UI Showcase only) | MIT; the AndroidX libraries are Apache-2.0 | ✅ not part of Nota |
| Playwright | 1.66.1 | Opens the web Nota.UI Showcase in four browsers (CI only) | Apache-2.0 | ✅ CI only, npm license checked |
| [Roslyn](https://github.com/dotnet/roslyn/blob/main/License.txt) | .NET 10 SDK | Microsoft.CodeAnalysis and Microsoft.CodeAnalysis.CSharp (architecture tests only) | MIT | ✅ SDK compiler assemblies, excluded from desktop distribution |
| xUnit.net | 4.0.4 | Managed tests with xunit.v3.mtp-off, xunit.runner.visualstudio 4.0.2, analyzers, assertions, core, extensibility and runners | Apache-2.0 | ✅ test only, NuGet license checked |

Status key: ✅ cleared · ⚠️ cleared with a condition · ⏳ planned · ❌ rejected (incompatible).

## Notes

**1 — JUCE is AGPL, and it sets the terms for the whole build.**
JUCE 8 is used here under the **AGPLv3**. It is statically linked into `nota_plugins`
and `nota-scanworker`,
so the build is distributed under `AGPL-3.0-only` — this is why Nota's outbound license is
AGPL and not GPL. The AGPL's §13 network clause applies to the combined work. The core
engine and `nota_pluginscanner` are deliberately JUCE-free (see `ARCHITECTURE.md`); JUCE stays in `nota_plugins` and the scan worker probe.

**2 — VST3 SDK is MIT since 2025.**
Steinberg relicensed the VST3 SDK to MIT; the copy bundled with JUCE 8 carries an MIT
notice (`Copyright (c) 2025, Steinberg Media Technologies GmbH`). The *code* imposes no
copyleft. Separately, Steinberg's **VST trademark guidelines** govern use of the "VST"
name and logo in marketing and UI — review them before using the mark.

**3 — MP3 patents.**
The core MP3 patents expired in 2017, so MP3 decoding (`dr_mp3`) and encoding (LAME,
note 7) are generally considered patent-free. Re-confirm if targeting a jurisdiction
with unusual patent terms.

**4 — WTFPL is not accepted everywhere.**
HIIR is released under the WTFPL, which some corporate legal reviews reject (it carries
no warranty disclaimer and its enforceability is debated). It is fine for the AGPL build.

**5 — Geist and Geist Mono ship as bundled font files under the SIL Open Font License.** OFL 1.1
allows embedding and redistributing the fonts with any software, including AGPL software,
provided the fonts are not sold on their own and the license travels with them
(`LICENSES/OFL-1.1-Geist.txt`). The four static weights we use (Regular, Medium,
SemiBold, Bold) are copied unmodified from the `geist` npm package; "Geist" is a Reserved
Font Name, so a subset or other modification must be renamed. Numbers use Geist's own
tabular figures (the `tnum` feature), turned on at shaping time rather than cut into the
files. Geist Mono (same package, same licence, same four weights, unmodified) was dropped
by the style guide (spec 038) and came back with the classic look (spec 091), which sets
values and readouts in it as 0.59 did.
They replace Inter, which came in through the `Avalonia.Fonts.Inter` package.

**6 — The AI models and their runtime are downloaded, not shipped.**
Only ONNX Runtime's managed API (MIT) is in the installer. The native ONNX Runtime library
(Microsoft's build from the signed `Microsoft.ML.OnnxRuntime` NuGet package, mirrored on
`nota-daw/nota-models` releases with its `LICENSE` and `ThirdPartyNotices.txt`),
htdemucs (MIT; exported to ONNX by `nota-daw/nota-models`) and basic-pitch (Apache-2.0,
from Spotify's repository) are fetched by Settings → Downloads → AI Models into Nota's data
folder, each pinned to a size and sha256 in `ModelCatalog.cs`. All three licenses permit
use and redistribution with AGPL software. Nota's STFT, segmenting and note-decoding code
around the models are its own ports of the reference Python (`src/managed/Nota.Infrastructure/Ai`).

**7 — LAME is LGPL-2.0-or-later, statically compiled into the engine.**
LAME 3.100 (upstream tarball pinned by URL+HASH, encoder-only sources identical
to the former snapshot) is the MP3 encoder for export.
LGPL-2.0+ is one-way compatible with AGPL-3.0-only via the "or later" upgrade clause, so it
qualifies as AGPL-compatible copyleft under this register's rule — the maintainer accepted
it as an *accounted* copyleft dependency (specs/001-mp3-flac-export). Conditions: the
complete corresponding source is pinned and fetchable (upstream tarball URL+HASH),
the LGPL text ships in LICENSES/, the register carries this row and note, and the
combined work stays AGPL-3.0-only. No LAME symbol leaves the dylib (the `nota_*` export
lists hide it, same as JUCE in note 1).

**8 — The ASIO SDK is used under its GPLv3 option.**
Steinberg's ASIO SDK 2.3.4 is dual-licensed: the proprietary Steinberg ASIO License, or
the GNU GPL version 3 (SDK `LICENSE.txt`; steinberg.net/developers/asiosdk-open). Nota
uses it under **GPLv3**. GPLv3 §13 and AGPLv3 §13 explicitly allow combining a GPLv3
work with an AGPLv3 work: each part keeps its own license and the combined build is
conveyed under AGPLv3 terms for Nota's part, with full source — which the AGPL release
process already provides. Accepted as an *accounted* copyleft dependency
(specs/049-asio-backend). Scope: Windows builds only; only the headers `common/asio.h`,
`common/iasiodrv.h` and `common/asiosys.h` are compiled against (no SDK `.cpp`), fetched
by CPM from Steinberg's own URL pinned by SHA256. The GPLv3 text ships as
`GPL-3.0-only.txt`. **Trademark:** "ASIO" is a trademark of Steinberg Media Technologies
GmbH, governed by Steinberg's usage guidelines rather than the GPL; Nota uses the word only
as the name of the driver type (Preferences → Audio) and ships no ASIO logo.

**9 — Xaymar vst2sdk is clean-room BSD-3-Clause, headers only.**
`Xaymar/vst2sdk` (`v0.4.0`, commit `339d4f31590bf77c0d0d248e09a380ac6285e069`) provides
independently written C/C++ interface definitions for VST 2.x (`include/vst.h`) under
**BSD-3-Clause**, compatible with `AGPL-3.0-only`. It contains no Steinberg SDK source or
headers. Fetched at build time by CPM with pinned tarball hash and `DOWNLOAD_ONLY YES`;
included privately only by `modules/pluginscanner/src/worker/probes/` and
`modules/plugins/src/backends/vst2/` (never exposed in public `include/` headers or
shared-library exports). **Trademark:** "VST" is a registered trademark of Steinberg Media
Technologies GmbH; Nota uses the term solely to identify plug-in format compatibility.

## Locally supplied LILT models

Local builds can read the supplied LILT v5 kit's Vibrato v1 and Expression v2 ONNX
graphs. The kit does not specify a redistribution license for the weights. Published
packages exclude them. The CPU inference backend is ONNX Runtime (note 6).

The kit credits the isolated violin pitch estimates to [TinySOL v4.0](https://doi.org/10.5281/zenodo.3659365)
(2020), Carmine-Emanuele Cella, Daniele Ghisi, Vincent Lostanlen, Fabien Lévy,
Joshua Fineberg and Yan Maresz, under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
Processing included pitch extraction, screening, filtering and training. No source
recordings are included.

**10 — Generate audio's models and programs are downloaded, not shipped.**
The user picks one in the panel or in Settings → Downloads → AI models; each file is pinned to a
size and sha256 in `GeneratorCatalog.cs`. The programs are built by `.github/workflows/generators.yml`
from the pinned commits of acemusic.cpp and acestep.cpp (both MIT, on ggml, MIT) and published on
`nota-daw/nota-models` releases with their licenses. Nota starts them as separate processes and talks
to them over HTTP on this computer; no model code or weights are linked into Nota.
ACE-Step 1.5 is MIT. **ACE Music V1 Flash is not open source**: its Community License allows commercial
use of the results, asks companies earning over USD 500,000 a year for their own agreement,
forbids training other models on the results, and asks products that offer it to link to
[ACE Music](https://acemusic.ai). Nota shows the terms and downloads the model only after the user
accepts them, keeps the full text readable, and carries the link in the panel, About Nota, the
README and the manual. Nothing under that license is part of Nota's own source or builds.

**11 — The ARA SDK is Apache-2.0, on the host side only.**
`Celemony/ARA_API` (interface headers) and `Celemony/ARA_Library` (the dispatch code JUCE's ARA
hosting classes need) are pinned by commit and SHA256 and compiled into `nota_plugins` and the
plug-in scanning binaries. Apache-2.0 is one-way compatible with AGPL-3.0-only. The text ships as
`Apache-2.0.txt`. **Trademark:** ARA Audio Random Access is a trademark of Celemony Software
GmbH; Nota uses "ARA2" only to name what a plug-in supports.

## Not shipped

JUCE is fetched at build time by CPM (into the build dir) and
is **not** redistributed in this repository's own source tree. Binary releases that
statically link it do redistribute it, under AGPLv3.
