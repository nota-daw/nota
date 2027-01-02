# C ABI additions (`nota_engine.h`)

- `NotaModulatorSettings` grows at its end by the fields 19–34 of [data-model.md](../data-model.md).
- `NotaCvRouteInfo` grows at its end by `number`.
- `target_kind` 3 and 4, object kind 6 (cable) in `NotaCvPortAddress`.

| Function | Does |
|---|---|
| `nota_track_modulator_shape` / `_set_shape` | read or write points, warps and steps; the write also says where each warp came from, so cables into its amount follow |
| `nota_track_replace_modulator` | change the kind, keep id and cables; returns how many cables went, −1 when refused |
| `nota_track_modulator_preview` | the graph, with the first N warps |
| `nota_track_modulator_cycle` | place in the cycle now |
| `nota_track_modulator_set_table` / `_table_info` / `_table_read` | wavetable: bank or `NotaAuroraTable` |
| `nota_routing_cv_curve` / `_set_cv_curve` | response curve |
| `nota_routing_cv_live` | depth and source now, and what the source can reach |
| `nota_routing_cv_target` | own value, reachable range and value now of any target, 0–1 |
| `nota_routing_clear_cv_target` | remove every cable of a target in one step |

Every function accepts a null engine or an unknown id and then returns its "nothing" value.
