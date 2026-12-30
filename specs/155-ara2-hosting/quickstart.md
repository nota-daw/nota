# Quickstart: checking ARA2 hosting

## Automatic

```powershell
pwsh scripts/build-win.ps1
```

Builds the ARA test plug-in with the engine and runs every check. The parts for this feature:

| Check | Proves |
|---|---|
| native `[ara]` tests | the saved edits, whole and damaged |
| `Nota.SmokeTest -- --ara` | document, rendering, clip changes and links through the C ABI, project save and reopen with and without the plug-in |
| `Nota.ModularUiTest -- --ara` | card sizes, menu, clip marks, a missing plug-in |
| `Nota.ModularUiTest -- --ara-window` (Windows, real windows; not part of the script) | the editor in the card, in the panel (`NOTA_ARA_PROBE_EDITOR=1100x600`) and in its own window; undo; twenty open and close cycles |

The test plug-in passes audio unchanged until it is told to invert an edited version, so a wrong region, copy or restore shows up as a wrong sign.

## By hand

With an ARA plug-in installed, for example Melodyne:

1. Right-click an audio clip → **Edit in** → the plug-in. It is first in the chain and opens in ARA2.
2. Play during analysis: the clip sounds as recorded, then switches.
3. Change a note. Move, split and copy the clip, undoing each step.
4. Scroll the chain, open a menu over the plug-in, press Space in it.
5. Save, reopen, export, and compare.
6. Open the project without the plug-in, save it, and open it again with the plug-in.
7. Repeat with a plug-in that needs more than 229 px of height.
