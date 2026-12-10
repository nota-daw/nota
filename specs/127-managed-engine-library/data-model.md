<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Ownership and data model

| Object or data | Owner and meaning |
| --- | --- |
| `Engine` | Owns one native engine and a managed project generation. Starts at creation and invalidates project references at reset or disposal. |
| Capability objects | Borrow the owning `Engine`. The owner decides when native resources are released. Root capabilities such as `Transport` can be reused after reset. |
| `Track` | Identifies a track by engine, project generation and track ID. Mutations address the existing track by ID and fail safely if its ID is absent. |
| Retained audio effect | Identifies an audio effect by engine, generation, track and native effect ID. Resolve its current index within the same chain immediately before each operation on the serialized authoring thread. If resolution fails, report it as unavailable. |
| Positional entities | Clips, scenes, slots, and device/rack positions without a verified retained-handle contract are addressed by explicit collection position at call time. Snapshots from those collections are values. A snapshot never becomes an implicit edit target. |
| Import, audition and encoder resources | Each owns its own native handle. Native operation leases prevent release during use. Parent-owned native resources are drained before parent disposal. Detached jobs follow their own ABI contract. |
| Managed snapshots and value types | Values observed from the engine are copied or marshaled immediately. The ABI structs stay internal. Preserve note expression ID, articulation and mute, transport snapshots, units and optional fields through adapter conversions. |
| Application documents | `.nota` and preset contracts retain the same keys, kinds, values and defaults. Keep serialized formats in persistence, including `MeterMarker` shape. |

Explicit disposal and reset invalidate the applicable references before any ID can be reused. A failed operation preserves the app’s current error behavior through the compatibility adapter. The library treats C ABI numeric IDs as opaque and uses native queries as the authority for current state. Undo can make a previously deleted engine ID addressable again within the same project generation if the ABI restores that identity.
