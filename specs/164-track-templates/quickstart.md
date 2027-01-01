<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Validate track templates after implementation

Use a disposable user data directory and test recordings. Install the platform prerequisites in [BUILD.md](../../BUILD.md). From the repository root on Windows in PowerShell run the following.

~~~powershell
$env:NOTA_DATA_DIR = Join-Path $env:TEMP ([guid]::NewGuid().ToString())
pwsh scripts/build-win.ps1
dotnet build Nota.sln -c Release
dotnet test tests/Nota.UnitTests -c Release --no-build
dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --self-test
dotnet run --project tests/Nota.ArchitectureTests -c Release --no-build -- --check
dotnet run --project tests/Nota.SmokeTest -c Release --no-build -- --engine-boundary
dotnet run --project src/managed/Nota.App
~~~

Use scripts/build.sh on macOS and Linux. Require green smoke and architecture checks. Apply the native gates in the [constitution](../../.specify/memory/constitution.md), including clang-format -i on changed native files, strict warnings across presets, standalone headers, clangd, export and performance checks.

## Verification matrix

On 2027-01-01 the contributor agreed to split acceptance testing by behaviour. The scenarios below describe expected results. The matrix replaces the earlier requirement to repeat every scenario manually in every theme.

| Coverage | Method | Evidence |
|---|---|---|
| Track settings, independent copies, routing, rendered audio, undo, rollback and saved projects | Unit and engine tests independent of theme | The December 31 Windows build passed, including 867 unit tests and full smoke. The January 1 focused run passed 80 checks. |
| Media options, cancellation, partial insertion and missing sources | Engine tests with real audio fixtures | All four content and copy combinations passed. The two new unsaved-take checks are detailed below. |
| Nested names, keyboard navigation, menu and drop placement, selection, dialog defaults, folder actions and prompt layout | Headless UI in Studio Dark, Studio Light, Ember Graphite and Ember Paper | The December 19 local harness passed 122 checks, including 32 insertion cases. The December 31 committed arrangement suite passed 105 checks. |
| Application restart, physical Browser drag, both insertion menus, Explorer and deletion | Manual Windows checks | The contributor confirmed these workflows and exercised the four themes. The headless drop handler and store reopen tests supplement this evidence. |

The manual checks are complete under this plan. No claim is made that each combination ran interactively. Render tests check the resulting audio and graph changes. They do not guarantee uninterrupted sound while devices load. Strict native and ASan verification remain separate under T065.

Run `dotnet run --project tests/Nota.SmokeTest -c Release -- --track-templates` after building the engine. In `TrackTemplateMediaTests.UnsavedTake`, the test loads a short take and removes the temporary WAV before saving, leaving no source or project bundle. Saving without content succeeds. A reference-only replacement with content enabled fails with guidance to enable copying and leaves the old revision available. Retrying with copying enabled restores one take with 11,025 sample frames in a fresh project. This simulates the storage condition without a recording device.

## Acceptance runs

1. **SC-001/002** Create two grouped rhythm guitars, bass, sampled drums and vocals plus an unselected guide. Add a nested group, edited presets, a recorded take, MIDI, automation and a Session clip. Save the group and a selected child together with the remaining band. Restart and insert after a guide in another song. Check order, no duplicate child, device state against Duplicate, no song content and unchanged guide. Repeat with vocals alone.
2. **SC-003/005** Route guitars to an included bus and send to an external Reverb return. Insert twice during playback. Verify separate buses, independent edits and one undo/redo per set. Repeat with zero, one and two matching returns, a same-name audio track and reordered return slots. Only one matching return restores sends and their automation. Check warnings and master fallback for absent outputs.
3. **SC-004** Cancel replacement, corrupt a disposable revision and simulate a failed device restore after the first track. In smoke tests assert zero intermediate publications, unchanged undo and redo, no orphan samples and no changes to existing tracks. Confirm the previous revision survives a failed save.
4. **SC-006** Save Rhythm under Guitars/Electric and Guitars/Acoustic. Restart and insert each via both menus and Browser drag. Verify all six paths, including empty space with a prior selection and the last child of a group. Test keyboard navigation and all four themes.
5. **SC-007** Save all four checkbox combinations with file-backed drum and vocal sources. Close Nota and move the originals aside. Copied templates retain drums and only the content-enabled one retains vocals. Referenced templates list missing files. Cancel and verify no changes. Continue and verify available tracks, devices and clips survive in one undo step. Restore originals and retry. Check the save error directs the user to copy media when a take has no persistent source.
6. **FR-006** Save the destination, replace the copied template, close and reopen the song. Verify original inserted sounds and routes survive. Check that new templates never alter existing project-open, Duplicate or Paste behaviour.

## Implementation environment

On 2026-12-16 the Windows checkout lacked pwsh, the .NET SDK and the native compiler toolchain. The fallback used a .NET 10 Linux SDK container, Release CMake and Ninja, plus Node 22 for the Remote page. The baseline architecture limits at HEAD were 6575 for ArrangementView, 8752 for MainWindow and 1044 for BrowserViewModel. Run the track template regression cases directly with the built native libraries on the loader path.

~~~sh
dotnet tests/Nota.SmokeTest/bin/Release/net10.0/Nota.SmokeTest.dll --track-templates
~~~

## Verification on 2026-12-17

The Linux Release build passed 156 unit tests, architecture and managed engine boundary checks. Native CTest reported 58 passes and two skips. All 31 focused checks passed, including the four content and media combinations, Session clips, takes, volume automation, reordered sends, abort, undo, redo and project reopen. Nota deliberately refuses send automation lanes.

The headless save dialog passed focus, folder population and checkbox default checks in all four themes. Interactive drag and drop, keyboard navigation and Windows playback remain unverified. The Windows build script requires a Windows toolchain.

The initial full smoke run passed. The follow-up passed 8,649 checks and failed one render CPU assertion during a concurrent build. The isolated performance suite then passed, measuring 16.1% of a core against 17.5% with one thread. Strict compilation of the four edited native translation units produced identical diagnostics before and after the changes after normalizing source paths and line numbers. Three units still fail under warnings as errors. Full strict preset verification remains open.


### Browser management verification

Right-click a saved template in Presets and compare the menu with a saved effect preset. Reveal should select the revision folder on Windows. Cancel deletion and verify the item remains. Confirm deletion and check the Browser and both Add track menus. Already inserted tracks and same-name entries in other folders must remain.

The headless menu and both events passed under all four themes. All 33 focused checks passed, including stale and failed removal. Native Explorer selection and the confirmation dialog still require an interactive check.

Verify that the library heading opens its directory without offering deletion. Right-click a nested folder to reveal it, then cancel and confirm recursive deletion on a disposable test folder. The four-theme headless checks exercised the menu events. All 38 focused checks passed, including migration, stale confirmation and refusal to remove unrelated files.

### Phase 9 verification on 2026-12-17

On Windows, the separate strict MSVC presets (`dev`, `dev-cpp`, `dev-asan` and `release`) all stopped compiling EngineHistory.cpp. The first warning promoted to an error was C4251 for the DLL interface of `EditorPreview::jpeg` in the unchanged EditorPreview.h line 17. ASan runtime tests could not start. The standard Windows build below ran with the repository defaults.

All 62 hosted render checks passed, including aborting a pending VST3 insertion and restoring a saved parameter. The four strict presets failed while compiling EngineHistory.cpp with warnings treated as errors. The first conversion diagnostic was in MidiNoteBook.h line 27 for dev, dev-cpp and release, and MidiInputFilter.h line 34 for dev-asan. The sanitizer runtime tests remain blocked. Neither header was changed for track templates.

The isolated Linux checkout passed `scripts/build-linux.sh`, including architecture, headless UI, full smoke and scanner checks. Native CTest passed 58 cases and skipped two optional backends. The overload guard recorded zero late blocks in its 50 ms window.

On Windows, the xwin engine and scanner passed the native insertion and scanner probes. The .NET 10.0.405 Release solution build passed with web rebuilding disabled. The Windows runs passed 159 unit tests, 78 focused template and insertion checks, 51 engine boundary checks and 96 arrangement UI checks. The native probe measured zero publications on abort and one on commit. The smoke tests also exercised stale placement during missing-media confirmation, malformed rack state, Session capacity and isolated MIDI and sidechain playback after redo and reopen.

The Windows headless suite reopened the library with fresh engine and Browser instances. Both Rhythm paths selected the expected revisions in both menus across Studio Dark, Studio Light, Ember Graphite and Ember Paper. Header insertion stayed in the group, empty-space insertion appended at root, and failed insertion kept the guide selected. A separate headless probe verified save defaults, Tab to the folder chooser, Escape to cancel, missing-file list sizing and folder menu events in all four themes.

The contributor reported manual testing on Windows. Four screenshots show the selected Rhythm group's save command, the save dialog with Guitars selected, the Browser and matching Guitars submenu on empty track-list space, and the missing-media prompt with Cancel and Continue. The contributor confirmed restarting Nota, dragging templates from the Browser, using both insertion menus, testing Show in Explorer and deletion, and exercising all four themes.

After installing Visual Studio 2026 Community and PowerShell 7.7.1, the complete `scripts/build-win.ps1` run passed in an isolated copy of the feature branch. MSVC 19.52 built the native engine. All 60 native tests, the scanner self-test, 159 managed unit tests, architecture checks, headless UI suites, full smoke test and scan checks passed. Separate runs against those Windows binaries passed 78 template checks and 54 engine boundary checks. The build reused the existing Nota Remote web assets because Node.js was unavailable.

### Phase 8 verification on 2026-12-17

The full `scripts/build-linux.sh` run passed in an isolated Linux checkout, including smoke tests and plug-in scans. The first run had two timing failures during overlapping checks. Scripting passed in isolation and again in the full rerun. The overloaded render pool recorded two late blocks within 50 ms on the rerun, below the limit of four.

The Linux Release run passed 159 unit tests, the architecture checks and 72 focused checks with `--track-templates`. The focused suite compares a vocal chain with Duplicate, renders the sampler and vocal under all four media options, reopens a sampled rack after template replacement, and exercises routing, failed restores and stale saves. The routing policy tests live in `TemplatePolicyTests.cs`. Master fallback and cycle rejection run with the engine smoke tests. The separate `--hosted-render-pool` run passed 62 checks, including real VST3 state restoration.

The two-minute stereo fixture yielded before completion and allocated 6,864 bytes on the calling thread before cancellation in the final focused run. This measures managed caller allocations only. A project reset during copying preserved the previous revision. A retained reader finished after the source project closed.

All four headless themes passed the save dialog, template and folder menu events, root reveal and missing-media prompt checks. The Windows results below supersede the earlier manual coverage notes.

Native CTest passed 58 checks and skipped the optional CLAP and VST2 cases. The standalone header target passed. The Linux host and scanner exported no JUCE symbols. clangd 18 reported no missing or unused includes across the eight changed files, though its refactoring and URI checks reported errors. All four strict presets stopped on existing compilation diagnostics, including sign conversion in `MidiNoteBook.h`. With Clang 18 and warnings promoted to errors, each of the five changed translation units produced the same diagnostic messages as its pre-feature counterpart. The strict ASan run could not reach runtime tests. The Windows cross-build does not cover `scripts/build-win.ps1`.

## Integrated Windows verification on 2026-12-17

After integrating develop at d389ca80, scripts/build-win.ps1 passed in an isolated Windows checkout with the updated tests and architecture inventory. The build reused existing Nota Remote web assets because Node was unavailable. All 60 native tests and 187 managed unit tests passed. Desktop architecture, headless UI, full smoke (8,889 passing checks) and scanner checks passed. The focused track template and engine boundary runs passed 78 and 54 checks respectively.

Headless keyboard input opened Guitars/Electric/Rhythm in all four themes. Unit tests cover the empty catalogue, identical names under different parents and isolated replacement. The contributor confirmed the Windows interactions listed above. At this stage the manual matrix was incomplete. The verification matrix above records the subsequent agreement.

Three Linux Release benchmark runs compared d389ca80 with 8b95b59a on a Ryzen AI 7 350 under WSL2. Nota was open in the background. Idle CPU was zero in both builds. Median playback CPU for eight audio tracks was 10.7% and 10.2% of one core respectively. Median offline milliseconds per second of audio went from 24.6 to 23.9 for audio, 13.5 to 13.3 for synths, 33.5 to 33.3 for sidechains and 14.3 to 14.2 for racks. These small differences do not establish a speedup.

The standard build does not clear the separate strict preset failures described above. Between 18b57523 and d389ca80 only VERSION changed under src/native/nota.engine. Strict compilation and ASan runtime verification remain open.

## Headless Windows follow-up on 2026-12-19

The focused engine suite passed all 78 checks, including all four media settings, missing-file cancellation and continuation, preserved available media, grouped routing, independent copies, rollback, undo/redo and reopening saved projects. The managed unit suite passed all 187 tests. These suites exercise shared behaviour independently of appearance.

A local Avalonia Headless harness passed 122 checks using disposable data. Studio Dark, Studio Light, Ember Graphite and Ember Paper each passed the following checks.

- Reopen the library with a fresh engine and navigate to Electric/Rhythm by keyboard.
- Insert both Electric/Rhythm and Acoustic/Rhythm via the main window drop handler and the header, empty-space and group menu commands. Check identity, placement and selection for all eight insertions per theme.
- Replace one Rhythm entry and reopen the store. Insert both entries and verify that only the intended one changed.
- Reject blank names, save at the root with non-default options and verify both checkbox defaults on reopening the dialog.
- Exercise template and folder menu events, root reveal and long missing-file prompt layout.

The supplementary harness ran locally outside the committed suite. It supplied the template store directly to the controller and invoked the drop handler without an OS drag gesture. Reopening a store does not simulate a full application restart. The contributor separately confirmed restart, Browser dragging, both menus, Explorer and deletion. These results supplement the manual record and do not certify every interactive scenario in every theme.

## Rebase on 2026-12-31

On develop ee2fe7bc the Windows Release engine built and all 867 unit tests, 78 focused template checks, 62 engine boundary checks and 105 headless arrangement checks passed. The build reused existing Nota Remote web assets. The full architecture inventory check reported the same 13 errors on the branch and an isolated checkout of ee2fe7bc.

The scoped architecture check against origin/develop passed with 39 keys and no excesses. The BrowserViewModel limit now reflects its 940 measured lines. BuildSlimRow retains its limit of 27 after the MiniFader and MeterBar namespace moves in c284e5cd and 2162f95e.

## Strict Windows comparison on 2027-01-01

After merging develop at 6e257682, all 171 standard native tests passed. With MSVC 14.52 and warnings treated as errors, dev, dev-cpp, dev-asan and release each stopped while compiling EngineHistory.cpp. The first warning was C4251 at modules/dsp/include/nota/dsp/EditorPreview.h line 17 for EditorPreview::jpeg. MSVC reported C2220 and did not produce the object. ASan runtime checks remain blocked.

For each preset, I replayed the compile command from compile_commands.json against the unmodified modules archived from 6e257682, redirecting object and PDB output to a scratch directory. After normalizing the checkout paths, each pair had identical sets of 125 distinct warning and error messages for this translation unit. No warning flags changed. This comparison does not establish that the rest of the strict build would pass.

To reproduce from a Visual Studio developer shell in src/native/nota.engine, run the following on each checkout.

~~~powershell
foreach ($preset in 'dev', 'dev-cpp', 'dev-asan', 'release') {
    cmake --preset $preset
    cmake --build --preset $preset --target modules/engine/CMakeFiles/nota_engine_core.dir/src/core/EngineHistory.cpp.obj
}
~~~
