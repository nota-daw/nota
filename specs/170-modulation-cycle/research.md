# Research: Modulation foundation and cycle modulators

## 1. Several sources on one target

- **Decision**: the render plan keeps cables to one target next to each other. For a target with own value `b`, each cable gives `v = mode(b, depth, curve(source))`; the target gets `clamp(b + Σ(v − b))`, summed in double. One active cable takes today's path, unchanged.
- **Rationale**: order does not matter, and a single cable stays bit-identical.
- **Migration**: the last cable of a target, in track order with the Master last, is the one heard before v45. The others get depth 0, and all get its own value.

## 2. Modulated modulators and loops

- **Decision**: in each control step every target inside the modulation system (a field, a depth) is worked out from the outputs of the step before, then every modulator runs. After a start or a seek the state is cleared and the same pass is repeated 8 times without moving the clock, so a chain is settled at the first sample.
- **Rationale**: needs no sorting and no cycle detection, and is independent of the order cables were made. The cost is 64 samples (1.3 ms) per link of a chain.
- **Rejected**: sorting by dependency. The place where a loop is cut would depend on the patch's history.
- Math and Scope inputs keep their order and their rule.

## 3. The cycle clock

- **Decision**: cycles = `anchor + (position − anchor position) × rate`. The anchor is 0 at 0 until the rate changes; then it moves to the last step's place. A start, seek or loop wrap puts it back (Song).
- **Rationale**: with an unchanged rate this is today's formula to the last bit; with a changing one it is an integral, so nothing jumps.
- **Off / Note**: cycles add up with time, also when the transport stands still. Note starts again at a note-on, and at play start. Off is only reset by an offline render.
- **Random values** are a hash of a saved seed and the step number, so they repeat between exports.

## 4. Ranges

- Rate runs on a log scale in both units (0.01–20 Hz; 48 beats to 1/64 triplet), so one cable acts alike at any speed and survives a change of unit. Every other field is linear. Sources: Min–Max × Amount for the three cycle kinds, 0–Amount for the envelope kinds and Macro, −1–1 for Math and Scope, 0–1 for a parameter. A curve maps that range onto itself.

## 5. Warps

- Phase warps (Bend, Skew, Mirror, Sync) change where the shape is read; value warps (Fold, Quantize) change what was read. They are worked out from the last to the first per sample. A chain with Smooth is drawn into a 512-point table up to the last Smooth, and drawn again only when something it depends on changes.

## 6. Wavetables

- The LFO holds a `WavetableAsset`, the one Nota Aurora uses. The four built-in banks are offered by number; imported tables are saved to `samples/`. The frame last heard is saved with the modulator and stands in when the file is missing.

## 7. Undo

- Cables, shape, steps, curve, replace and table publish a new snapshot: one undo step; a drag is an undo group. Knob moves use the existing value gestures with two new kinds.

## 8. Ids

- A cable gets a small number per track (like a modulator's id) so that another cable and the project file can name it.
