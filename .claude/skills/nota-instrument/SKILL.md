---
name: nota-instrument
description: How to build a Nota built-in instrument, audio effect or MIDI effect end-to-end — the DSP class, the kind-registration checklist across the C++ engine and C# managed layers, and the device-card UI design approach (signal-chain panels, tabs, the shared gauge knob, interactive graphs, using the card space well). Use whenever adding or reworking a built-in synth / audio effect / MIDI effect or its editor. Reference implementations: Nota Volt (instrument), Nota Vintage / Auto Filter (audio effect), Nota Arp (MIDI effect).
user-invocable: true
---

# Building a Nota built-in instrument, effect or MIDI effect

This skill covers **all three built-in device families** — an **instrument**
(the track's sound source), an **audio effect** (an insert `Device`), and a
**MIDI effect** (a `MidiDevice` that transforms notes before the instrument).
The DSP conventions (§1) and card design (§3) are shared; only the base class,
the **registration path (§2)** and the **card interface (§3)** differ — effects
and MIDI effects register through a much lighter path than instruments.

The canonical example is **Nota Volt** (virtual-analog synth, kind 6):
`src/native/nota.engine/modules/devices/src/instruments/volt/VoltSynth.h` + `.cpp` (DSP) + `DeviceCards/Instruments/VoltInstrumentCard.cs` (UI).
Its editor is the reference build of the card layout — **read it first when designing
a synth UI, together with `DESIGN.md` § Device cards and the rendered specimens in
`DESIGN.html`.** Good
effect exemplars: **Auto Filter** and **Nota Vintage** (audio, `: public Device`),
**Nota Arp** (MIDI, `: public MidiDevice`). Also load the `nota-design` skill.

Built-in **instruments** (`kind()` ≥ 0): 0 Synth, 1 Sampler, 2 Physical (modal),
3 Instrument Rack, 4 Drum Rack, 5 Aurora (wavetable), 6 Volt, 7 Bass. **Audio
effects** (`builtinKind()`): 0 EQ, 1 Compressor, 2 Reverb, 3 Delay, 4 Utility,
5 Effect Rack, 6 Amp, 7 Auto Filter, 8 Vintage. **MIDI effects** (`midiKind()`):
0 Arp, + Chord / Scale / Note Length / Velocity / Random. **Grep the current
registration for the next free kind before picking one** — this list drifts.

## 1. DSP class (per-device folder in `modules/devices/`)

Put the device in its own subdirectory under `src/native/nota.engine/modules/devices/src/` —
`instruments/<name>/` (`final : public Instrument`), `effects/<name>/` (audio effect,
`: public Device`, in-place stereo `process(buf, frames)`), or `midi_fx/<name>/`
(`: public MidiDevice`, MIDI effect) — and add the `.cpp` sources to
`src/native/nota.engine/modules/devices/CMakeLists.txt` (`NOTA_DEVICES_SOURCES`). Split larger
devices (`> 400` lines) into focused `*Params.h`, `*Dsp.*`, and `*Device.*` files rather than
`> 1,000`-line monoliths. The header declares, the TU implements; keep public headers free of
third-party/OS headers (`nota/dsp/` contracts only), avoid raw `new`/`delete` in domain code,
pass `NOTA_STRICT_WARNINGS_AS_ERRORS=ON`, and unconditionally run `clang-format -i` (root
`.clang-format`) on modified native files before finishing.
**Every new file carries the AGPL SPDX two-line header. Allocation-free after
construction** (pre-size buffers). Rules:

- **Parameters via the plugin-param interface** (`pluginParamCount/Id/Name/Get/Set/
  IndexOfId`). Values are **normalized 0..1** in `std::atomic<float> pn_[N]`
  (audio-thread read). Denormalise inside `render()` to musical units
  (`expMap(v, lo, hi)` for time/cutoff/rate; bipolar = `(v-0.5)*2`; discrete =
  `round(v*(n-1))`). This gives **automation, persist and clone for free** — the
  engine already routes `PluginParam` + `deviceIndex<0` to `instrument->pluginParamSet`.
- **Param order = the persisted state layout — APPEND ONLY.** `getState`/`setState`
  serialize `N` little-endian floats; `setState` tolerates a shorter/longer blob.
  `clone()` copies `pn_` + sample rate. Ids are stable strings; names are display.
- **DSP conventions:** 16 voices, per-sample outer loop when modulation must stay
  smooth; recompute expensive filter coefficients at control rate (every ~16
  samples), not per sample — control-rate math stays `std`-exact, `FastMath`
  applies only to downstream/published sample values. Steal the quietest voice. polyBLEP saw/square if you
  care about aliasing (Volt/Aurora do); a TPT/Cytomic SVF gives LP/HP/BP/Notch
  from one filter (`dsp/primitives/` has the shared SVF, ladder, biquad, delay,
  oscillator, envelope, oversampler and convolution blocks — reuse them, don't
  re-implement). `kind()` returns the new integer; `displayName()` the label.
  Support auto-sleep (`hasTail()`/`isIdle()`/`wake()`): sleep only fully decayed
  blocks, never a frozen loop; the engine never skips `process()` — your own
  skip must advance phases so the device resumes seamlessly.

## 2. Registration checklist (mirror an existing kind)

Grep the exemplar and copy every site. **Instruments** carry the most sites
(they need their own track + C ABI); **audio/MIDI effects register through a much
lighter path — see the end of this section.**

### Instruments (`grep -rn VoltSynth` / `grep -rn Twin`)

**Native:** add the kind and slug to `modules/devices/include/nota/devices/DeviceIds.h` and
`modules/devices/src/DeviceIds.cpp`, register the factory in
`modules/devices/src/Registration.cpp` (`DeviceRegistry::instance()` replaces legacy switches —
no edits to `Engine` track creation or `RackCore` needed unless exposing a dedicated C ABI
helper in `modules/c_abi/src/nota_engine_track.cpp` and `modules/c_abi/include/nota/nota_engine.h`).

**Managed:** follow the [engine interop boundary](../../../ARCHITECTURE.md#the-c-abi-boundary).
Extend the `Nota.Engine` binding and its track or device API for migrated capabilities.
For capabilities awaiting migration, follow the existing `NativeMethods.Tracks.cs` and
`NotaEngine.Tracks.cs` path. Extend `IAudioEngine.cs` and its app adapter when the app needs
to call the operation through its port. Update `Nota.Application/Palette/BuiltinDeviceCatalog.cs`
(the one device list the browser and the command palette read: name, `Kind = N`, sub text **and
a semantic descriptor** — role, aliases, character, sound/source, genre, a one-line
description; the palette smoke test `--palette` fails without a role and aliases), and its
browser category in `Nota.Application/Palette/DeviceCategories.cs` (the category chip it is listed
under — Synths, Dynamics…; the `-- design: browser --` check fails until it has one);
`DeviceInsertService.CreateInstrumentTrack` in Nota.Presentation (`N => Engine.Add…` — the
one place drag & drop, the browser and the palette create the track);
`ProjectService.cs` (`{ Kind: N }`) + `PresetService.cs` (`N =>`); rack/drum
"add chain / add pad" menus in `DeviceCards/Rack/RackCardView.cs`
(`AddChainButton`, `ShowAddPadMenu`).

**Automation menu:** built-in instruments (`TrackInstrumentKind >= 0`) must list
their params *directly, grouped* via `BuildBuiltinInstrumentAutoMenu`
(`ArrangementView.Automation.cs`) — NOT the hosted-plugin "Choose parameter…/Learn"
picker (that path made empty-id lanes → "drew a curve, no effect").

### Audio effects (`grep -rn AutoFilter` / `grep -rn Vintage`) — much lighter

No track, no C ABI, no `Engine` method: effects are added generically by `kind` or `slug` via
`DeviceRegistry`. Only:
- **Native:** the `<Name>.h`/`.cpp` (or `Params`/`Dsp`/`Device`) files in
  `modules/devices/src/effects/<name>/` with `: public Device` and `builtinKind()` returning the
  kind, then add the enum/slug in `DeviceIds.{h,cpp}` and one `regFx(...)` entry in
  `modules/devices/src/Registration.cpp`. Params use the plain `Device` interface (`paramCount/paramName/
  paramMin/paramMax/getParam/setParam`); **prefer normalized 0..1** (mirror
  AutoFilter/Vintage, not the older raw-unit Amp/EQ). Persist / clone / automation
  are **generic** through the base `Device` (by `builtinKind()` + params) — no
  `getState`/`setState`, no per-kind managed persist code.
- **Managed:** `DeviceCardFactory` `[kind] = new NameDeviceBody()`; a
  `BuiltinDeviceCatalog.cs` entry (`AudioEffect`, kind N, with its semantic descriptor —
  role, aliases, character, source, task) and its category in `DeviceCategories.cs`. The add/drop path (`DeviceInsertService`) is
  already generic. Factory presets get their descriptor from their folder and name
  (`PresetDescriptors`); a new folder whose name isn't vocabulary goes into its folder map.

### MIDI effects (`grep -rn Arpeggiator` / `grep -rn MidiScale`)

Mirror an existing `MidiDevice` (e.g. `modules/devices/src/midi_fx/arpeggiator/Arpeggiator.h`) with `midiKind()`; add its enum/slug in `DeviceIds.{h,cpp}`, register `regMidi(...)` in `modules/devices/src/Registration.cpp`, and add `MidiDeviceCardFactory` `[kind]` + a `MidiEffect`
entry with its descriptor in `BuiltinDeviceCatalog.cs` (and its category in `DeviceCategories.cs`). Params/persist/clone are generic like audio effects. Cards sit
**before** the instrument in the chain.

### Every kind: controller pages (specs/051)

A hardware controller's eight knobs follow the selected device page by page. Give the new
kind a slug in `Nota.Application/Controllers/DevicePageCatalog.cs` (`Kinds`) and its pages in
`Nota.Application/Controllers/DevicePages.json` (`builtin:inst:<slug>` / `builtin:fx:<slug>` /
`builtin:midi:<slug>`: up to eight parameter **names** per page, exactly as the engine reports
them, the ones you play first). The smoke test (`--controllers`, "device pages") fails naming a
kind without pages and any name that does not resolve on a fresh device. Racks need nothing
(their macros).

## 3. Editor card architecture

Cards are **strategy classes under `src/managed/Nota.App/DeviceCards/`**, resolved by
a factory and handed a `DeviceCardContext` — `DeviceChainView` is a thin orchestrator
(row + registries + the 60 Hz `RefreshSynthLive` tick) and builds nothing itself.
To add an editor, write a class and register it — no `switch` to edit (open/closed):

- **Instrument** (kind ≥ 0, the track's instrument): `class NameInstrumentCard :
  IInstrumentCard` in `DeviceCards/Instruments/`, `Control Build(DeviceCardContext ctx)`;
  register `[kind] = new NameInstrumentCard()` in `InstrumentCardFactory`.
- **Audio effect** (device): `class NameDeviceBody : IDeviceBody` (`double Width`,
  optional `bool AutoWidth => true` to size the card to its content,
  `Control Build(ctx, deviceIndex)`) in `DeviceCards/Bodies/`; register in
  `DeviceCardFactory`. The shared device shell (bypass/reorder/remove) wraps it —
  the body has NO instrument live-follow; use `ctx.AddDeviceRefresher(a)` for the
  60 Hz visual and read/write params with `engine.DeviceGetParam/DeviceSetParam` +
  `BeginAutomationWrite/EndAutomationWrite` (see `AutoFilterDeviceBody`/`VintageDeviceBody`).
- **MIDI effect**: `class NameMidiBody : IMidiDeviceBody` in `DeviceCards/Midi/`;
  register in `MidiDeviceCardFactory`. The racks live in `DeviceCards/Rack/RackCardView.cs`.

Everything a card needs comes through **`ctx`** (never reach into the view): `ctx.Engine`,
`ctx.TrackId`; `ctx.AddDeviceRefresher(a)` for a 60 Hz visual; `ctx.AddInstFader(i,knob,val)`
+ `ctx.SetInstLiveViz(refresh)` for instrument live-follow; `ctx.NotifyChanged()` /
`ctx.RequestRebuild()` / `ctx.RequestPresetSave(i)`. Stateless strategies are singletons —
all per-rebuild state stays behind `ctx`. Shared builders: `DeviceParamControls` (param
faders + sidechain), `InstrumentControls.InstKnob`, `SamplerEditor`.

Follow the mockup language:

- **A device card is a fixed rectangle**, height `CardH` (260, shared by all cards)
  — content taller than that is clipped (`ClipToBounds`). **Gotcha:
  `SimpleCard(title, width, body)` — the 2nd arg is WIDTH; height is always CardH.**
- **Use the working space deliberately — no dead space, nothing overflowing.**
  Fill the card's width with content and don't leave a half-empty card or let
  panels spill past the edge. Size each panel to its own controls, then make the
  card track that: either set `Width` to the sum of the panels, or (audio effects)
  set `AutoWidth => true` so the card sizes to content exactly — the safest way to
  guarantee "it all fits". Lay bordered **islands** side by side and give a large
  interactive graph its **own** framed island next to the knob panels (Nota Vintage:
  CHARACTER / WEAR / SHAPE). If the content genuinely can't fit 260px tall at a sane
  width, **split into tabs** (below) rather than shrinking every control. Always
  do the visual check and trim leftover margins.
- **If there's more than one logical section, use tabs** inside the card — laid out
  as below (graph · knobs · tabs · output), not as a segmented toggle per panel.
- **Card layout with a graph (L) — DESIGN.md § Devices › Card layout: graph, tabs and
  output is binding; Nota Auto Filter (`AutoFilterDeviceBody`) is the reference.**
  - **One home per parameter.** Before building, list every param and give it exactly one
    control. No copies across tabs, no "context" switches that change with the tab. Only a
    graph handle / clickable graph title may edit a param that also has a control.
  - **Graph:** the centre panel's main control, stretching (`DockPanel`, graph last) to
    fill the panel minus its 20 tab bar, one knob column and the selector row (~430 × 150–190
    on a 700 card). In S (260): graph on top, one row of ≤ 4 knobs (main params + Dry/wet).
  - **Knobs by the graph:** only what the graph draws or drags — one column of ≤ 3 knobs
    (34) on the graph's **right** (`KnobColumn(K(Freq…), K(Res…), K(Morph…))`); type /
    slope / circuit chips and segments in one row under it.
  - **Tabs:** centre tabs are views (one graph each, the first is the main job). The right
    panel (186) has **no tab row**: it follows the centre tab (`ShowPanel(t)` swaps a
    `(head, body)` pair). Its 20 title bar (`Head(left, right)`) holds the section's on
    switch left, its mode right (Up / Down, Free / Sync); the body is `Rows(...)` of value
    bars stacked from the top (an even gap, not spread over the height), a `Rule()`, then
    routing (sidechain key). On the main tab the right panel is the
    cross-cutting summary (modulation target, amounts, smoothing, key). A shared setting
    shown in several views goes in the graph title with a chevron
    (`AfWindowBase.TitleClicked` → a small `Flyout` picker).
  - **Read-outs stay:** meter / detector / state boxes (sunken, `MeterGrid`, `InfoBox`) are
    information, not params — keep them in the right panel of the view they explain; short
    live lines go in the centre tab bar's extras.
  - **Output:** `OutputStrip()` docked at the bottom of the right panel on every tab, a
    1 px rule above: knobs, not value bars — **Dry/wet 44 in the middle**, Drive (pre)
    34 left, Gain (post, `bipolar`) 34 right, cells bottom-aligned. Never a tab of its own.
  - Verify in the headless harness (memory / `nota-design`): every tab, the panel fits
    260 tall with no clipped row, and grep that no param index is bound twice.
- **Card sizes (S / L) are views of ONE device, never two devices.** When a mockup gives a
  device a mini (S, 260) and a full (L) size (Nota Arp is the reference):
  - **Presets belong to the device, not to the size.** Both sizes show the same preset
    picker with the **full** preset list and the **same current preset** — pick a preset in
    L, flip to S, it is still selected there (and vice versa). S may edit fewer params, but
    a preset still sets all of them. Never swap the picker for another control in S; the
    shell's `ShellSpec.Compact` only narrows it (and hides the type badge).
  - Every value is shared; S just exposes a subset (e.g. 4 knobs). No per-size params.
  - The size itself is **editor state**: store it in an appended param (`View`, 0 = L,
    1 = S) so it persists with the project and clones, but keep it out of presets (in-place
    preset apply skips `View`), and out of the automation menu.
  - Plumbing (MIDI effects): `IMidiDeviceBody.WidthFor(engine, track, index)` returns 260/700
    from `View`; `HeaderAccessory(ctx, index)` puts the S/L toggle (and L-only extras) in the
    shell header; the toggle writes `View` and calls `ctx.RequestRebuild()`. Per-card UI
    state that should survive the rebuild (active tab, selected lane) lives in a static map
    keyed by (track, index), not in the singleton body.
  - Plumbing (instruments, Nota Synth is the reference): append a `"view"` plugin param to the
    DSP (its default in the constructor is the instrument's default size — Synth opens as S);
    `InstrumentView` (Nota.Application) finds/reads/writes it, and presets, A/B, the automation
    menu (by id) and the rack chain card (by the name "View") already skip it. The card implements
    `IInstrumentCard.WidthFor(engine, track)` + `HeaderAccessory(ctx)` with
    `MidiCardHeader.SizeToggle(ctx, isMini, setMini)`; the shell goes compact under 300px.
- **Lay panels as a signal chain**: bordered titled sections left→right with `▸`
  arrows (Osc → Noise → Filter → Amp). Each panel = `Border` (SurfaceCard fill,
  1px border, radius 7) with a bold section title.
- **Controls, in order of preference for space:**
  - The shared **gauge `Knob`** via `InstrumentControls.InstKnob(ctx, idx, id, name, refresh, size, cellW, arc)`
    — 270° groove + value arc + pointer; sizes 34 secondary / 36 regular / 44 main.
    **Modulation-depth** knobs (env/lfo/key amounts, velocity, vibrato) draw orange with
    a dashed arc (`ArcColor` marks them; DESIGN.md § Modulation). Double-click resets.
  - **`KnobGrid(cols, …)`** packs knobs into centered rows (2×2, or vertical for
    1 col) to shrink a panel; a partial last row stays centred.
  - **Interactive graphs are controls, not decoration**: a drag ADSR editor
    (`VoltEnv`) and a drag filter response (`VoltFilter`, X=cutoff / Y=reso, curve
    follows the type, with grid + fill + freq/dB axes + cutoff handle). They replace
    ~a dozen knobs and should FILL their panel via a `DockPanel` (header docked
    top, graph stretches).
  - **Selectors:** waveform = icon chips (`WaveIcon`), filter type = text chips,
    small A/B or Fil1/Fil2 = segmented `Seg` toggles. Not combo-boxes unless a list
    is long.
  - One font (Geist, tabular figures) for values; sentence-case labels (`KnobCell` /
    `NotaText.Label` convert the caps names in code).
- **Live follow:** call `ctx.SetInstLiveViz(Refresh)` and register knobs via
  `ctx.AddInstFader(...)` (InstKnob does this for you); `RefreshSynthLive()` (driven by
  the playhead tick) re-reads params so automation playback moves the UI. Keep a
  `readouts` list of `Action` for numeric captions / graphs and call them in `Refresh`.

Colours/tokens: never hardcode — reuse the `DeviceCardKit` brushes (`Card2`, `BorderDef`,
`Brass`, `Teal`, `Sunken`, `TextPrimary/Secondary/Tertiary`, `AccentBright`), in scope via
`using static Nota.App.DeviceCardKit;` — along with `SimpleCard`, `KnobCell`, `ChipRow`,
`Labeled`, `Glyph`, `Pct`, `NoteName`. See `nota-design`.

## 4. Presets & verification

- **Factory presets:** instruments use `Inst("<group>", N, "Name", ("paramid", v), …)`;
  audio/MIDI effects use `Fx(…)` / `Midi(…)` with **param NAMES** (not ids) in
  `FactoryPresetCatalog.cs` (values normalized 0..1 for the newer devices; bipolar
  knobs neutral at 0.5). ~6 covering the useful range.
- **Smoke test** (`tests/Nota.SmokeTest/Program.cs`): assert kind/`builtinKind`,
  name, param count, param round-trip, clone (duplicate the track), and that each
  mode renders audible + finite (RMS>0). Instruments add a track + note; effects
  do `AddBuiltinDevice(track, kind)` over an audio clip and check `DeviceName`/
  `DeviceGetParam`. Run `dotnet run --project tests/Nota.SmokeTest`.
- **Visual check** (no click automation on macOS — see `nota-ui-verify`): add a
  temporary `NOTA_DEBUG_SESSION`-guarded block at the end of
  `MainWindow.OnDataContextChanged` (a `DispatcherTimer` firing ~2.5 s). For an
  instrument add its track; for an effect add an **audio** track +
  `Engine.AddBuiltinDevice(t, kind)` (an audio track has no instrument card, so the
  effect card is first and not pushed off-screen); then `ShowDevices(t)`. Launch
  with the env var, `screencapture`, crop with `sips`, then **revert the hook and
  rebuild.** To shoot a non-default tab, briefly flip the tab's default `Content`.

Before finishing, unconditionally run `clang-format -i` (root `.clang-format`) on all modified
native C/C++/ObjC++ files, verify standalone header/strict builds (`cmake --build build --target
nota_devices nota_engine nota_header_check_nota_devices` / `NOTA_STRICT_WARNINGS_AS_ERRORS=ON` +
`clangd` include diagnostics clean), and build managed (`dotnet build src/managed/Nota.App`); the C ABI
is `_nota_*` wildcard-exported so a new `_nota_*` function needs no export-list edit.
