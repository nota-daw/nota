<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug test for drawn bends ignored by hosted VST3 instruments

- Slug — `drawn-bend-hosted-route`
- Source — issue #1343

## Test

`tests/Nota.UnitTests/Editing/BendRoutingTests.cs` (new, 6 cases):

- `StandardMidiIsTheDefaultPitchBendRoute` — decodes to `(1, 2, -1)`.
- `ABendWithoutARouteGetsTheStandardMidiRoute` — one route at beat 0, non-Bend points untouched.
- `AnExistingRouteIsKept` — an MPE route `(0, 48, -1)` is not replaced.
- `NoBendAddsNoRoute` — pressure alone gets no route.
- `AddCurveGivesANewBendTheStandardRoute` — adding a Bend curve stamps the route.
- `SortedWithRouteOrdersByDimension` — ensures the route and orders by dimension.

`tests/Nota.ModularUiTest/BendDrawChecks.cs` (`--piano-roll-bend-draw`, 19 cases):

1. The lane stroke check also asserts the committed note holds exactly one route, `(1, 2, -1)` decoded, at beat 0.
2. A note with its own MPE route `(0, 48, -1)` keeps it when a bend is drawn.
3. Erasing the bend removes the route and leaves the note `ExpressionId = 0`.
4. Manual vibrato (`GenerateVibrato`) stores one route `(1, 2, -1)`.

`tests/Nota.ModularUiTest/Program.cs` (`--lilt-editor`): bypass restoring an authored bend now expects the standard route instead of no route (not run locally, LILT models absent).

## Results

| Check | Result |
| --- | --- |
| `dotnet test tests/Nota.UnitTests -c Release` | PASS 254/254 (incl. 6 `BendRoutingTests`) |
| `dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --piano-roll-bend-draw` | PASS 19/19 |
| `--piano-roll-pitch` | PASS |
| `--piano-roll-lanes` / `--piano-roll-stretch` | PASS 17/17 / 13/13 |
| `Nota.ArchitectureTests --changed origin/develop` | 0 above candidate limits |
| VST3 render probe, route `(0, 48)` vs no route | mean 0.177 vs 0.0004 (bend reaches the plugin only with a route) |

Not run: `--lilt-editor` (LILT models not present locally), macOS/Linux builds.
