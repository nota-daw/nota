<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# Quickstart: checking the MIDI Map tab

Build as in [`BUILD.md`](../../BUILD.md), then:

```sh
dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --midi-map
dotnet run --project tests/Nota.ModularUiTest -c Release --no-build -- --midi-map --shots <folder>
```

The first ends without `FAIL`. The second also writes the tab at three widths, in four themes, empty
and during a drag, to compare with [`mockup.html`](mockup.html).

By hand, with a controller: turn on MIDI, map a knob to a filter cutoff, set Max to 60 % and check
that full travel stops there; turn on Invert and check the direction; save, reopen, check again.
