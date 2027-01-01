# Building Nota (dev)

Everything for building Nota from source: per-platform prerequisites, the build scripts,
manual step-by-step builds, and packaging the installers, AppImages and RPMs. Just want to use
Nota? Grab a ready build from [Releases](https://github.com/nota-daw/nota/releases/latest).

## Requirements (macOS)

- macOS 26+, Xcode 26+ (clang, CoreAudio SDK).
- CMake 3.24+ and Ninja — `brew install cmake ninja`.
- .NET SDK 10.
- Node.js 22 (or 20.19+) — `brew install node`. The build uses it to build the Nota Remote
  phone page (`src/web/remote`) into `src/managed/Nota.Remote/wwwroot`, which is build output
  and not committed. To build without Node, pass `-p:NotaSkipWebBuild=true`; the phone then
  gets a "not built" page.
- Avalonia templates, only if you are scaffolding new projects —
  `dotnet new install Avalonia.Templates`.

## Source dependencies (CPM)

All native third-party code (JUCE included) is fetched by CPM into the build
dir — nothing is vendored or submoduled, so a plain `git clone` is enough.
See "CMake dependencies (CPM)" below for the cache story.

The LV2 scanner and host build lilv and its libraries from pinned sources (`cmake/lv2.cmake`);
nothing needs to be installed for them (on Linux, beyond the X11 headers).

The CLAP scanner, host and `nota-clap-probe` test plug-in use the pinned MIT headers
from free-audio/clap 1.2.11. Build the probe with `NOTA_BUILD_RENDER_PROBE=ON` (default).
The platform build scripts scan it from `nota-clap-probe_artefacts/Release/CLAP` in a
temporary profile and check audio, delay compensation and project recall.

## CMake dependencies (CPM)

Small header-only libs are fetched by [CPM](https://github.com/cpm-cmake/CPM.cmake) into the build dir (`_deps`)
from pinned URLs — never vendored. A fresh configure needs network. To reuse downloads
across builds, export `CPM_SOURCE_CACHE=~/.cache/CPM`; for an air-gapped build, override
a package with `-DFETCHCONTENT_SOURCE_DIR_<NAME>=<dir>`.

## Quick start

```bash
./scripts/build.sh
```

The script detects macOS or Linux and runs `scripts/build.macos.sh` or `scripts/build-linux.sh`.
Both scripts build the native engine and managed solution, then run the smoke and scanner
checks. The macOS engine is a universal arm64 + x86_64 binary.

The desktop build uses Python 3 and the local Git history to generate the **About Nota**
contributor list automatically. The build embeds the names in the app and keeps the
generated file under `obj/`. MSBuild looks for `python3` on macOS and Linux and
`python` on Windows. Set `-p:NotaPython=/path/to/python` to use another executable.
If Python or full Git history is unavailable, the build hides the contributor section.
Release packaging installs Python and checks out the full history on each platform.

Contributors appear in descending order of distinct commits, with alphabetical ties.
The build matches Git names and GitHub logins against [AUTHORS](AUTHORS) for
public display names. New contributors appear from Git even before an AUTHORS
entry is added. For spelling exceptions, add a Git name and its preferred display
name to `ALIASES` at the top of [scripts/about_contributors.py](scripts/about_contributors.py).
These pairs take precedence. Shared email addresses also connect names. Each
person gets one credit per commit, including co-authored commits.

## Programs for Generate audio

The models behind **Generate audio** run in separate programs, `am-server` and `ace-server`, that the app
downloads with a model. `.github/workflows/generators.yml` builds them from pinned commits for
macOS arm64, Linux x64 and Windows x64; they are not part of a Nota build. To use your own build, put
the programs in one folder and start Nota with `NOTA_GENERATOR_DIR` set to it.

## Using `Nota.Engine` in a C# tool

Add a .NET 10 project reference to `src/managed/Nota.Engine/Nota.Engine.csproj`. Deploy the
matching native `nota_engine` library (`.dylib`, `.so`, or `.dll`) and its sibling libraries
from the same build beside your executable. Include the matching `nota-scanworker` when
using plug-in scanning. The files must match the target OS and process architecture.

## Running the app

Once you have built the native engine, launch the managed app in Release configuration.
The scripts pass their arguments to Nota.

```bash
./scripts/run.sh      # macOS or Linux
pwsh scripts/run.ps1  # Windows
```

### GitHub connection for community theme submissions

Enable device flow on the Nota GitHub OAuth app and pass its public client ID via
`-p:NotaGitHubClientId=…` or set `NOTA_GITHUB_CLIENT_ID` in the environment when building
or publishing Nota; the release workflow takes it from the repository variable
`NOTA_GITHUB_CLIENT_ID`. A build without it still reads `NOTA_GITHUB_CLIENT_ID` from the
running app's environment, which is handy for local development. The app asks for
`public_repo` access and saves the token in the system's password store (Windows
Credential Manager, the macOS keychain, or the Secret Service through `secret-tool` on
Linux). Without a store, the connection lasts for the session only.

The theme catalog is the registry's published `index.json` and needs no OAuth client ID.
Set `NOTA_THEME_REGISTRY` to another index (a URL or a local file) to test a registry build.

## Performance gate

`scripts/perf-gate.sh` checks that an engine change does not make Nota slower. It builds
the engine at two commits, renders the same scenarios with both and compares the CPU
instructions each render does, counted by Valgrind across every engine thread:

- each built-in instrument on one track, and each built-in effect (its own share, eight
  instances on a Synth track) — new devices are picked up automatically;
- busy mixes of 1, 4, 8, 16 and 32 tracks (Volt + EQ-8 + Compressor + Auto Filter);
- a sparse session (32 tracks, one in four playing) and a silent one (32 tracks, no clips).

Instruction counts repeat exactly from run to run, unlike timings on shared CI machines,
so any scenario more than 1% above the base fails. Some slowdowns add no instructions
(denormals, cache misses, threads waiting on each other: EQ-8 in #212 ran 35% fewer
instructions yet took 38% longer), so wall-clock time is checked too. Base and change are
timed back to back over 5 rounds, and the fastest round of each is compared. A scenario
more than 15% slower is re-timed with 10 more rounds, and fails only if it is still
slower. A scenario that renders sound on the base but silence with the change fails too. `tests/perf/nota_idle_cpu` separately checks that an idle engine (created,
transport stopped) stays under 5% of one core; it runs on macOS, Windows and Linux. Until #223 (idle
worker threads spinning) is fixed, it reports a failure as a warning instead of failing CI.

Linux only (Valgrind), with the Linux build requirements plus `valgrind` (and `ccache`
to speed up the second build):

```bash
scripts/perf-gate.sh develop          # your working tree against develop
scripts/perf-gate.sh 82babfe 64250a5  # any two commits
```

The report lands in `build/perf/report.md`. Knobs: `PERF_LIMIT_PCT` (default 1),
`PERF_TIME_LIMIT_PCT` (default 15), `PERF_ROUNDS` (5), `PERF_CONFIRM_ROUNDS` (10),
`PERF_SECONDS` (audio per scenario, default 1). The scenario harness is
`tests/perf/nota_perf.cpp`; it uses only the public C ABI and is always taken from the
newer commit, so both engines run the same scenarios.

## Stress test

`scripts/stress-test.py` measures how much DSP headroom the engine has as a project
grows: it ramps from 1 to 80 tracks — each with the Volt instrument plus EQ-8,
Compressor and Auto Filter — recording DSP load and process CPU at every step while
the transport plays. Each completed run overwrites `scripts/stress-test-results.csv` locally.

It drives the app through MCP, so Nota must be running first with the MCP server
enabled (Preferences → Appearance → AI control; `127.0.0.1:3900`):

```bash
dotnet run --project src/managed/Nota.App
python3 scripts/stress-test.py
```

The script uses only the Python standard library. Each step settles for a few seconds
before measuring, so a full run takes several minutes.

## Layout

```
src/native/nota.engine/        # Modular C++20 engine + optional C ABI (libnota_engine.*)
  cmake/                       # shared module helpers (NotaModuleHelpers.cmake) & CPM deps
  modules/
    core/                      # config file I/O, editor key queue (`nota_core`)
    math/                      # FastMath, SIMD, FFT, windowing (`nota_math`)
    media/                     # samples, warp, codecs, streaming, offline import (`nota_media`)
    dsp/                       # DSP building blocks, RT primitives, device contracts (`nota_dsp`)
    devices/                   # effects, instruments, MIDI FX, racks, DeviceIds (`nota_devices`)
    plugins/                   # catalog, discovery, PluginSystem, and in-process host (`nota_plugins`)
    pluginscanner/             # JUCE-free scan coordinator (`nota_pluginscanner`), separate nota-scanworker
    io/                        # audio, MIDI, MPE, ASIO session, gamepad drivers (`nota_io`)
    engine/                    # Engine core, render, transport, session, OOP C++ API (`nota_engine_core`)
    c_abi/                     # optional pure-C P/Invoke wrapper (`nota_engine`, NOTA_BUILD_C_ABI=ON)
      include/nota/nota_engine.h  # the public C ABI contract
  tests/                       # per-module CTest suites, header-compile checks, C++ OOP & C ABI tests
src/managed/Nota.Application/  # ports (interfaces) and use cases
src/managed/Nota.Infrastructure/  # App adapters, .nota persistence, device services
src/managed/Nota.Engine/       # standalone managed engine API and C ABI bindings
src/managed/Nota.Presentation/ # view-models
src/managed/Nota.UI.Core/      # theme files, accent and text-size rules (no Avalonia)
src/managed/Nota.UI/           # colour themes, styles and shared controls
src/managed/Nota.App/          # Avalonia application
src/managed/Nota.Mcp/          # MCP server
tests/Nota.SmokeTest/          # end-to-end check: C# -> C ABI -> engine -> audio device
showcase/                      # Nota.UI.Showcase.sln: the gallery of Nota.UI
```

See [`ARCHITECTURE.md`](ARCHITECTURE.md) for how these fit together and the rules that
govern the boundary between them. Native convention: every module publishes self-contained
headers under `modules/<name>/include/` and keeps private implementation details
under `modules/<name>/src/` with hidden symbol visibility, explicit export macros (`AGPL`
SPDX two-line header on every file), and CMake-generated symbol export filters
(`NotaModuleHelpers.cmake`). JUCE is private to `plugins/src/` and `pluginscanner/src/worker/probes/JuceProbe.cpp` (`nota-scanworker`).
The two libraries and worker export zero JUCE symbols.

Rebuild C++ clients and deploy all siblings together when upgrading from a build with
`nota_pluginhost`. Its replacement is `nota_plugins`. Use a clean staging directory to avoid
packaging stale binaries. Link `nota::engine` for default construction or `nota::engine_runtime`
when supplying an explicit host. The C ABI and existing project files require no changes.

## The Nota.UI Showcase

The gallery shows the themes, type, icons and every shared control of `Nota.UI`. It has its
own solution and needs only the .NET SDK, not the engine:

```bash
dotnet run --project showcase/Nota.UI.Showcase.Desktop -c Release
```

Its checks open every page in every theme and load every code example. Give them a folder to
also save pictures of the pages:

```bash
dotnet run --project showcase/Nota.UI.Showcase.Tests -c Release -- <folder>
```

The same gallery as a web page needs the WebAssembly tools once (`dotnet workload install
wasm-tools`). Without them the project compiles, but publishing it fails. The result is plain
files for any web server; `index.html#meters` opens a page directly:

```bash
dotnet publish showcase/Nota.UI.Showcase.Browser -c Release -o out   # the site is in out/wwwroot
```

The Android and iOS galleries are not in the solution, so that it builds without their tools.
Android needs the Android SDK and `dotnet workload install android`; iOS needs a Mac with Xcode
and `dotnet workload install ios`:

```bash
dotnet publish showcase/Nota.UI.Showcase.Android -c Release -o out   # out/*-Signed.apk
dotnet build showcase/Nota.UI.Showcase.iOS -c Release -r iossimulator-arm64
```

With an emulator or a simulator running, this opens every page there, turns the phone and saves
pictures. On Android it also drags a knob and the page with a finger:

```bash
node showcase/check-phone.mjs android out/*-Signed.apk <folder>
node showcase/check-phone.mjs ios <the .app from bin/> <folder>
```

This makes the `Nota.UI` package in `dist/nota-ui/`, checks its contents and tries it in an empty
app that follows the package's README. It publishes nothing:

```bash
scripts/pack-nota-ui.sh
```

CI runs the gallery's checks when the library or the gallery changes (`showcase.yml`). With each
release, and on a manual run, it also builds the desktop, web, Android and iOS galleries and the
package. It opens every page in Chrome, Edge, Firefox and Safari's engine, on an Android emulator
and on an iOS simulator. The iOS build is for the simulator: a real iPhone needs an app signed
with an Apple developer account.

## Building the parts by hand

```bash
# native (all modules + C ABI)
cmake -G Ninja -S src/native/nota.engine -B src/native/nota.engine/build \
  -DCMAKE_BUILD_TYPE=Release
cmake --build src/native/nota.engine/build

# managed
dotnet build Nota.sln -c Release
```

The managed projects copy the native shared libraries (`libnota_*.dylib` + `nota-scanworker`
on macOS, `nota_*.dll` + `nota-scanworker.exe` on Windows, or `libnota_*.so` +
`nota-scanworker` on Linux) out of the CMake build directory next to the app binary. Override
the paths with `-p:NotaNativeDir=...`, `-p:NotaEngineLib=...`, or `-p:NotaScanWorker=...`.

On memory-constrained machines and containers, cap parallelism so the large JUCE
translation units are not OOM-killed: `export CMAKE_BUILD_PARALLEL_LEVEL=2`.

## Building on Windows (x64)

### Requirements

- Windows 10/11 x64 (the arm64 installer cross-builds from an x64 host).
- Visual Studio 2022 (Desktop C++ workload: MSVC v143 + Windows SDK); for ARM64 also the
  **"MSVC v143 - ARM64 build tools"** component.
- CMake 3.24+ and Ninja (both ship with the VS 2022 "C++ CMake tools", or
  `winget install Ninja-build.Ninja`).
- .NET SDK 10.
- Node.js 22 (or 20.19+), for the Nota Remote phone page — see the macOS requirements.
- For the installer, Inno Setup **6.3+** (`winget install JRSoftware.InnoSetup`).
- PowerShell 7.3+ for running build scripts.

### Quick start

Run from a **"Developer PowerShell for VS 2022"** so `cl` and `ninja` are on PATH:

```powershell
pwsh scripts/build-win.ps1            # native (x64/WASAPI) + managed + smoke
pwsh scripts/package-win.ps1 x64      # installer dist/Nota-Setup-<ver>-x64.exe
pwsh scripts/package-win.ps1 arm64    # installer dist/Nota-Setup-<ver>-arm64.exe (cross-built)
```

`package-win.ps1` uses the VS generator (`-A x64|ARM64`), so both architectures build from
a single x64 host. An ARM64 build cannot be run on x64 — the smoke test is x64 only.

### Platform details

- Audio is **WASAPI** through miniaudio, or **ASIO** (Preferences → Audio → Audio system).
  Both are fetched by CPM; the Steinberg ASIO SDK 2.3.4 is used for its headers only,
  under its GPLv3 option (`LICENSES/third-party.md`, note 8). With no audio interface at
  hand, install [FlexASIO](https://github.com/dechamps/FlexASIO) to test the ASIO path; the
  device-free part is covered by the smoke test's fake-driver self-test on every platform.
- MIDI input is **WinMM** through RtMidi (fetched by CPM).
- Plugin hosting is **VST3** (AU is macOS-only).
- Settings, logs and projects are written to `%APPDATA%\Nota` (the counterpart of
  `~/Library/Application Support/Nota`).
- The engine builds as `nota_engine.dll`; the C ABI is exported via
  `__declspec(dllexport)`.

## Building on Linux

### Requirements

- `build-essential`, CMake 3.24+, Ninja, .NET SDK 10.
- Node.js 22 (or 20.19+), for the Nota Remote phone page — see the macOS requirements.
- Native dev packages:

```bash
sudo apt install build-essential cmake ninja-build libasound2-dev libx11-dev \
  libxext-dev libxrandr-dev libxinerama-dev libxcursor-dev libfreetype6-dev \
  libfontconfig1-dev
```

### Quick start

```bash
./scripts/build.sh        # native (PulseAudio/ALSA + RtMidi/ALSA) + managed + smoke
scripts/package-linux.sh  # portable AppImage in dist/
```

### Platform details

- Audio is **PulseAudio/ALSA** through miniaudio, which `dlopen`s them at runtime — so
  `libpulse` and `libasound` are not needed at link time, only `libasound2-dev` for
  RtMidi.
- JUCE (plugin hosting) is what pulls in the X11, freetype and fontconfig libraries.
- The AppImage is built for the host architecture. To produce a Linux build from
  macOS or Windows, run the build inside a Linux container — see
  [Building a Linux AppImage from macOS/Windows](#building-a-linux-appimage-from-macoswindows).

### NixOS and Nix

The flake (`flake.nix`, x86_64 and aarch64 Linux) has three entry points:

```bash
nix develop            # or `devenv shell`: CMake, Ninja, .NET 10, Node and the native libs
nix build              # the Nota package in ./result (bin/nota)
nix run .#dev          # build this working tree and run it (engine rebuilt incrementally)
```

`nix build` runs in the Nix sandbox with no network, so every download the normal build
makes is pinned in `nix/`: the CPM sources (`nix/nix-deps.json`, with the npm hash of the
Remote page), and the NuGet packages (`nix/nuget-deps.json`). When `cmake/dependencies.cmake`,
a `.csproj` package or `src/web/remote/package-lock.json` changes, run
`scripts/update-nix-deps.sh` (needs Nix) and commit the two files with the change; a stale
pin fails `nix build` with a hash or restore error.

## Packaging (installers, AppImages and RPMs)

All scripts write to `dist/`.

**macOS** — `.app` and one `.dmg` per arch (an Apple Silicon host builds both):
```bash
scripts/bundle-mac.sh              # -> /Applications/Nota.app (ad-hoc signed)
scripts/package-dmg.sh arm64       # -> dist/Nota-<version>-arm64.dmg
scripts/package-dmg.sh x86_64      # -> dist/Nota-<version>-x86_64.dmg
```
The installer window's background comes from `assets/macos/dmg-background.png`
(660×400) and its `@2x` (1320×800); both are required.

**Windows** — Inno Setup installer (x64 / arm64; one x64 host cross-builds both):
```powershell
pwsh scripts/package-win.ps1 x64     # -> dist/Nota-Setup-<version>-x64.exe
pwsh scripts/package-win.ps1 arm64   # -> dist/Nota-Setup-<version>-arm64.exe
```

**Linux** — portable AppImage (built for the host arch; `appimagetool` auto-downloaded):
```bash
scripts/package-linux.sh       # -> dist/Nota-<version>-<arch>.AppImage
```

**Fedora, RHEL and openSUSE** — an RPM of the files the AppImage script left in
`dist/Nota.AppDir`, so run that one first (needs `rpmbuild`: `dnf install rpm-build`, or
`apt install rpm`):
```bash
scripts/package-rpm.sh         # -> dist/Nota-<version>-<arch>.rpm
```
The package and its command are `nota-daw`, because KDE's Nota editor uses `nota`. It
installs to `/usr/lib64/nota-daw`.

### Building a Linux AppImage from macOS/Windows

The native `.so` can't be cross-compiled off Linux, so build it inside a Linux
container. The AppImage is built for the container's architecture: on Apple Silicon,
Docker runs an **arm64** container by default, so `--platform linux/amd64` is what
forces an **x86_64** build (via QEMU emulation — correct but noticeably slower).

Keep each command on one line when copying — line-continuation backslashes get
dropped by some terminals and break the `apt-get` package list.

**x86_64 (linux-x64)** → `dist/Nota-<version>-x86_64.AppImage`:

```bash
docker run --rm --platform linux/amd64 -e CMAKE_BUILD_PARALLEL_LEVEL=2 -v "$PWD":/src -w /src mcr.microsoft.com/dotnet/sdk:10.0 bash -c 'apt-get update -qq && apt-get install -y --no-install-recommends curl ca-certificates gnupg && curl -fsSL https://deb.nodesource.com/setup_22.x | bash - && apt-get install -y --no-install-recommends nodejs cmake ninja-build build-essential curl ca-certificates file squashfs-tools libasound2-dev libx11-dev libxext-dev libxrandr-dev libxinerama-dev libxcursor-dev libfreetype6-dev libfontconfig1-dev && scripts/package-linux.sh'
```

**arm64 (linux-arm64)** → `dist/Nota-<version>-aarch64.AppImage` (drop `--platform`; native on Apple Silicon, fast):

```bash
docker run --rm -e CMAKE_BUILD_PARALLEL_LEVEL=2 -v "$PWD":/src -w /src mcr.microsoft.com/dotnet/sdk:10.0 bash -c 'apt-get update -qq && apt-get install -y --no-install-recommends curl ca-certificates gnupg && curl -fsSL https://deb.nodesource.com/setup_22.x | bash - && apt-get install -y --no-install-recommends nodejs cmake ninja-build build-essential curl ca-certificates file squashfs-tools libasound2-dev libx11-dev libxext-dev libxrandr-dev libxinerama-dev libxcursor-dev libfreetype6-dev libfontconfig1-dev && scripts/package-linux.sh'
```
