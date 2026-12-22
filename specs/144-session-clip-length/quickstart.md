# Quickstart: validate Session clip length

## Automated

```sh
dotnet test tests/Nota.UnitTests --filter SessionClipLength
dotnet run --project tests/Nota.ModularUiTest      # MIDI toolbar checks: switch hidden / shown
scripts/build.sh                                   # or build-windows / build-linux: build + smoke
```

## Manual (in the app)

1. Session view → an instrument track → right-click an empty slot → *Insert MIDI clip*
   (1 bar).
2. **Inspector**: select the clip. Double-click the Length well, type `3`, Enter → the slot
   reads *3 bars*, its loop end *4.1.1*. Type `1.1` → *5 beats* (4/4). Type `0`, `abc`,
   `999` → unchanged. Open ▾ → 32 and 64 bars are listed. Ctrl+Z → previous length.
3. **Slot menu**: right-click the clip → *Double length* → 2× length; *Halve length* → ½.
   At 64·4 = 256 bars, *Double length* is greyed out.
4. **Clip editor**: double-click the clip. No Notes | Envelopes switch in the toolbar. Hover
   the ruler's top edge at the clip end → ↔. Drag to bar 5 → the read-out shows the new
   length; release → the slot loops 4 bars, the Clip panel says the same, Ctrl+Z undoes it.
   Hold Alt while dragging → free position. Esc during a drag → no change. The clip start
   has no handle.
5. Open an **arrangement** MIDI clip → the Notes | Envelopes switch is there and works; both
   ruler edges still trim as before.
