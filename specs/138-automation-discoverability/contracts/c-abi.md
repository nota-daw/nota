<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# C ABI additions (`nota_engine.h`, automation write / record block)

All three run on the control thread, like the existing `nota_engine_reenable_automation`.
They read or change the engine's override list (`EngineRuntime::overrides_`); none touches the
audio thread beyond the existing per-lane `suppressRead` flag.

```c
/* How many lanes are hand-overridden right now (0 = none). */
NOTA_API int32_t nota_engine_automation_override_count(const NotaEngine* engine);

/* The index-th overridden lane: its track id and lane index. Returns 0 when index is out
 * of range (the list may change between calls on the control thread only). */
NOTA_API int32_t nota_engine_automation_override_at(
    const NotaEngine* engine, int32_t index, int32_t* out_track_id, int32_t* out_lane_index);

/* Hand one overridden lane back to playback; other overrides stay. Returns 1 if the lane
 * was overridden, 0 otherwise (no-op). */
NOTA_API int32_t nota_track_reenable_automation_lane(
    NotaEngine* engine, int32_t track_id, int32_t lane_index);
```

Behaviour change, no signature change:

- `nota_track_remove_automation_lane` also drops that lane's override and shifts the override
  indices of later lanes on the same track down by one.

Engine API (`nota/engine/Automation.h`, stays < 180 lines):

```cpp
static int32_t overrideCount(const Engine& engine);
static bool overrideAt(const Engine& engine, int32_t index, int32_t* trackId, int32_t* laneIndex);
static bool reenableLane(Engine& engine, int32_t trackId, int32_t laneIndex);
```

Managed (`Nota.Engine`, imports in `Interop/NativeMethods.Automation.cs` only):

```csharp
// AutomationController
public IReadOnlyList<(int TrackId, int LaneIndex)> Overrides { get; }   // snapshot
// AutomationLanes (per track)
public bool IsOverridden(int laneIndex);
public bool Reenable(int laneIndex);
```

Self-test: `nota_engine_automation_write_selftest` gains cases for per-lane re-enable and
lane removal; the smoke test calls the new functions directly.
