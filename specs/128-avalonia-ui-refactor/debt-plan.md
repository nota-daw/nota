# Bring the architecture baseline to zero · #1247

Agreed 2026-12-29. Continues the [delivery map](tasks.md) after package 063.

Packages 001–063 gave each editing rule an owner and froze the remaining debt. Parent task T001 needs an empty [baseline](../../tests/Nota.ArchitectureTests/Baseline.json). It holds 1,468 entries: 947 forbidden dependencies, 250 complex members, 228 copied blocks and 43 oversized types. These packages remove them, and #1247 stays open until 130 lands.

[debt.tsv](debt.tsv) assigns every entry to the package that removes it. It was taken from package 063 (73b8f320). When develop changes the baseline, regenerate the assignment before starting the next package.

## Rules

- One package per PR, under the [shared PR checks](delivery.md). Behaviour, saved files, shortcuts and labels stay the same. A confirmed defect gets its own commit with a regression test.
- No native, audio-thread or C ABI edits.
- Removing an entry means fixing its cause. Do not add exceptions, raise a limit or change a threshold to reach zero. DEP cannot be waived.
- Contracts go to Nota.Application. Their adapters go to the assembly that owns the machine access (Infrastructure, Remote, Mcp or Scripting), all of which already reference Application. App wires them in OnFrameworkInitializationCompleted, the one approved member. No new approved adapters are planned.
- Splitting a type into more partial files does not count: the checker adds them up. A part moves out only as a type with its own state and explicit inputs.
- A type spread over several packages lowers its ceiling in each one, and its key goes with the last.
- Time drawing, meter and pointer paths before and after on a quiet machine.
- Each package gets its own directory in `slices/` with spec, plan and tasks when it starts, so that it describes the code as it is then.

## Order

Dependencies come first (064–074), because the views split later need explicit inputs. Shared card code (075–076) comes before the cards (077–090). MainWindow comes last, once the views it hosts have stable inputs. 064–074 and 075–090 touch mostly different files, so one of each can run at the same time.

## Packages

| Package | Needs | Entries removed | Approach |
|---|---|---|---|
| **064** Move the MCP contracts the app implements into Application | 063 | 72 DEP | Dispatch, refresh, project-version and tool-catalogue contracts move to Nota.Application. Nota.Mcp consumes them. App classes stop naming Nota.Mcp. |
| **065** Take the phone host contract out of MainWindow | 064 | 63 DEP | IRemoteHost and its data move to Nota.Application. A host object with explicit inputs replaces the implementation on MainWindow. |
| **066** Give phone connection screens a port | 065 | 83 DEP | Connection state for the service, Connect phone, the Preferences pane and MIDI Learn comes through a port implemented in Nota.Remote. |
| **067** Show scripts through a presentation model | 064 | 156 DEP, 1 SIZE | A script library port in Application, implemented in Nota.Scripting. ScriptsPanel binds to a view model. |
| **068** Edit tools and patches through the script port | 067 | 114 DEP, 1 FLOW | Same port for ToolInspector, PatchEditor and the code editor. |
| **069** Run user tools without scripting types in the window | 067, 068 | 111 DEP, 1 FLOW | Run, trust and argument forms use Application models. Closes the scripting edge. |
| **070** Put Lilt, WAV and sampler helpers behind ports | 063 | 80 DEP | Model loading and file writing stay in Infrastructure behind ports in Application. Lilt settings, takes, seeds and other pure calculations move to Application with their tests. |
| **071** Put language downloads behind a port | 063 | 56 DEP, 1 FLOW | One port for installed and offered languages. The language picker is split at the same time. |
| **072** Close the remaining infrastructure edge | 070, 071 | 83 DEP | Conversion, import decoding, theme registry, secrets and paths are injected as ports. |
| **073** Give MainWindow explicit inputs | 065, 069, 072 | 60 DEP | Every App.Services lookup in MainWindow becomes a constructor input wired in App. |
| **074** Give every other view explicit inputs | 073 | 69 DEP | Preferences, racks, device chain and dialogs. DEP reaches zero here. |
| **075** Share repeated effect-card and curve code | 063 | 109 COPY | Extract each repeated block once, with the before/after card checks. |
| **076** Share repeated instrument-card and rack code | 075 | 119 COPY | Same for instruments and for the two rack access classes. COPY reaches zero here. |
| **077** Split the Mosaic card | 076 | 3 FLOW, 1 SIZE | Sections with their own refresh, as in every card package below. |
| **078** Split the Aurora card | 076 | 1 FLOW, 1 SIZE | |
| **079** Split the Twin card | 076 | 2 FLOW, 1 SIZE | |
| **080** Split the Consort and Pentad cards | 076 | 3 FLOW, 1 SIZE | |
| **081** Split the Volt and Operator cards | 076 | 3 FLOW, 2 SIZE | |
| **082** Split the Rhythm, Keys, Synth, Monolith and Flux cards | 076 | 6 FLOW, 1 SIZE | |
| **083** Split the Bass, Grain, Physical, Pendulum and Forge cards | 076 | 9 FLOW | |
| **084** Split the Sampler card and its wave views | 076 | 9 FLOW, 2 SIZE | |
| **085** Split the dynamics and colour cards | 075 | 11 FLOW | |
| **086** Split the equalizer cards and curves | 075 | 17 FLOW, 3 SIZE | Curve drawing is timed before and after. |
| **087** Split the Prism, Shutter, Strata and Auto Shift cards | 075 | 6 FLOW, 4 SIZE | |
| **088** Split the space and utility cards | 075 | 15 FLOW | Chamber, Reverb, Delay, Vocoder and Utility. |
| **089** Split the modulation and filter cards | 075 | 8 FLOW, 1 SIZE | Auto Filter, Auto Pan, Chorus, Flanger, Phaser, Crush and Beat Repeat. |
| **090** Split the MIDI effect cards | 075 | 12 FLOW | |
| **091** Take clipboard, drag and grouping out of the device chain | 074 | – | |
| **092** Split the device card shell | 091 | 10 FLOW, 2 SIZE | Closes DeviceChainView, DeviceCardKit and DeviceInsertService. |
| **093** Give drum pads their own view | 092 | – | |
| **094** Give chains, zones and macros their own views | 093 | 8 FLOW, 1 SIZE | Closes RackCardView. |
| **095** Take the global graph out of the Modular view | 074 | – | |
| **096** Take cards, scope and picker out of the Modular view | 095 | – | |
| **097** Separate Modular editing from node drawing | 096 | 10 FLOW, 1 SIZE | Closes ModularView. |
| **098** Separate browser rows from browser activation | 074 | – | |
| **099** Split browser state by content source | 098 | 5 FLOW, 2 SIZE | Closes BrowserView and BrowserViewModel. |
| **100** Split Mixer strips and meters | 074 | 1 FLOW, 1 SIZE | Meter refresh is timed before and after. |
| **101** Take the Session inspector, mixer and toolbar out | 100 | – | |
| **102** Split the Session grid | 101 | 7 FLOW, 1 SIZE | Closes SessionView. |
| **103** Split the waveform editor and preview player | 074 | 6 FLOW, 3 SIZE | |
| **104** Split Pattern, clip properties, track inspector and articulations | 074 | 4 FLOW, 4 SIZE | |
| **105** Split the note grid | 074 | 7 FLOW, 1 SIZE | Pointer gestures become separate operations. Drawing is timed. |
| **106** Split the Piano Roll lanes | 105 | 4 FLOW, 2 SIZE | |
| **107** Take tools and expression editing out of the Piano Roll | 106 | – | |
| **108** Split Piano Roll loading and field editing | 107 | 7 FLOW, 1 SIZE | Closes PianoRollView. |
| **109** Take clip gestures out of the arrangement lane | 074 | – | |
| **110** Split arrangement lane drawing and menus | 109 | 8 FLOW, 1 SIZE | Closes LaneControl. Drawing is timed. |
| **111** Give automation lanes and sections their own owner | 110 | 3 FLOW | |
| **112** Take track headers and sizing out of the arrangement | 111 | – | |
| **113** Take takes, groups, links and imports out of the arrangement | 112 | – | |
| **114** Split arrangement refresh and track menus | 113 | 6 FLOW, 1 SIZE | Closes ArrangementView. |
| **115** Split controller dispatch and mapping | 074 | 15 FLOW, 2 SIZE | |
| **116** Give audio, outputs and controller preferences their own panes | 074 | – | |
| **117** Give plugins, samples and downloads their own panes | 116 | – | |
| **118** Give Assistant, phone, MCP and shortcuts their own panes | 117 | – | |
| **119** Give appearance, themes and graphics their own panes | 118 | 13 FLOW, 1 SIZE | Closes PreferencesWindow. |
| **120** Split the remaining small controls and dialogs | 074 | 13 FLOW | |
| **121** Take the detail area out of MainWindow | 092, 108, 114 | – | MainWindow.Detail alone is 1,770 lines, the largest part. |
| **122** Take keyboard, gamepad and menus out of MainWindow | 121 | – | |
| **123** Take project files, recovery and history out of MainWindow | 122 | – | |
| **124** Take import, conversion and stems out of MainWindow | 123 | – | |
| **125** Take freeze and audio rendering out of MainWindow | 124 | – | |
| **126** Take transport and metronome out of MainWindow | 125 | – | |
| **127** Take browser, palette and drag and drop out of MainWindow | 126 | – | |
| **128** Leave MainWindow with composition only | 127 | 15 FLOW, 1 SIZE | Assistant, scripts, updates and the remaining wiring. SIZE and FLOW reach zero here. |
| **129** Verify the remaining inventory rows | 128 | – | 331 rows were pending on 2026-12-29. Each needs an owner, a case and evidence. |
| **130** Close the program | 129 | – | Parent tasks T001–T012: empty baseline, --check --final on three platforms, evidence/acceptance.md, convergence. |

## Types spread over several packages

| Type | Lines now | Limit | Packages |
|---|---:|---:|---|
| MainWindow | 8,487 | 500 | 121–128 |
| ArrangementView | 6,325 | 500 | 111–114 |
| PreferencesWindow | 5,131 | 500 | 116–119 |
| RackCardView | 3,479 | 500 | 093–094 |
| ModularView | 3,413 | 500 | 095–097 |
| PianoRollView | 2,990 | 500 | 107–108 |
| SessionView | 2,187 | 500 | 101–102 |
| ArrangementView.LaneControl | 2,172 | 500 | 109–110 |
| DeviceChainView | 2,124 | 500 | 091–092 |
| BrowserView | 1,662 | 500 | 098–099 |

The other 33 oversized types each close within one package.

## Risks

- Other work edits the same large views. Merge develop before each package and regenerate the assignment. New code must meet the limits already, so the list should not grow.
- Later packages will be adjusted by what earlier ones find. A package that proves too large is split under the next free number, and its entries move with it.
- Package 129 can start early for areas that no later package touches.
