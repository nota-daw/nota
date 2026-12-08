# Sampler interface

The existing kind (`1`) and first 30 parameter indices/IDs remain invariant. New modulation and filter drive parameters append after index 29 (`envexp`) and default to neutral (`0` depth / `0` drive / `0` spread) on older blobs.

Structural settings travel as versioned program data (`SLC1` legacy / `SLC2` extended) through the existing `getState` / `setState` / `editState` / `setEditState` C ABI paths (`GetPluginState`, `SetInstrumentStateUndoable`, `RackDevGetChainInstrumentState`, `RackDevSetChainInstrumentStateUndoable`).

## UI Surface (`700 × 260` card)
- **Tabs**: `Sample · Pitch · Env · Filter · Mod`
- **Sample**: `Slice` switch, `Repitch | Stretch | Sync` segments, Warp algorithm selector + `Formants` when `Stretch`/`Sync`, `BPM` `DragNumber` + `Detect` + `÷2` / `×2`, `Rev` toggle; zoomed interactive waveform (`SamplerWaveView` with optional Warp Markers in `Stretch`/`Sync`, `SamplerSliceWave` with region cuts/fades); bottom row with `Transients | Beats | Regions | Manual`, adaptive amount `Knob`, `Fade In` / `Fade Out` / `Gain` knobs, `Trigger | Gate | Thru` + `Slice Loop` toggle, `First note` stepper, `Create MIDI clip` & `Slice to Drum Rack`.
- **Mod**: LFO graph/visualizer (`Rate`, `Sync`, `Shape`, `Retrig`, `→ Pitch`, `→ Cutoff`, `→ Vol`, `→ Pan`), Pitch Envelope (`Attack`, `Decay`, `Amount`), `Filter Drive` (also or linked on Filter/Mod without duplicating param controls — one home per param!), `Stereo Spread`, `Pan Random`.
- **Voices rail**: `Poly` / `Mono` / `Choke`, `Voices` cap stepper/knob (`1–16`), `Level`, `Pan`, `Glide`, `Volume`, `Vel → Vol`.
