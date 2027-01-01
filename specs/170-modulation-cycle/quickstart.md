# Quickstart

```powershell
scripts\build-win.ps1          # build + every test
```

1. `test_engine_cpp "[modulation]"`: summing in any order, loops, the clock, warps, random, steps.
2. `Nota.SmokeTest`: the C ABI end to end, save and reopen, migration, two equal exports.
3. In the app: Modular → Track view. Add LFO, Random and Steps from the browser.
   - Drag Random's CV out onto LFO's Rate row: the row hatches the range it can travel.
   - Drag Macro onto the diamond of the LFO's cable.
   - Click a cable, pick Draw and add a point.
   - Click LFO in the header → Steps: every cable stays; Undo brings LFO back.
4. Compare each state with [mockup.html](mockup.html) in Studio Dark and Studio Light.
