# Quickstart: validating graphics rendering preferences

Prerequisites: a build of this branch (`scripts/build-win.ps1`, `scripts/build.sh` or
`scripts/build-linux.sh`). Run the checks with a throwaway data folder:

```powershell
$env:NOTA_DATA_DIR = "$env:TEMP\nota-gfx-test"
```

## Automated

1. Run the build script: it runs the smoke test. The graphics checks cover:
   - `GraphicsChoice.Resolve` on empty, valid, malformed and foreign-OS values;
   - the safe switch;
   - the fallback lists (`Software` always last, no duplicates);
   - the marker lifecycle on a temp folder.

## Manual (Windows first; macOS and Linux where available)

| # | Steps | Expected |
|---|---|---|
| 1 | Fresh data folder; start Nota; open Preferences → Graphics | All options read Automatic; In use reads ANGLE (Direct3D) and the card (today's behaviour) |
| 2 | Set Rendering to CPU; press Restart | Nota restarts; In use reads CPU |
| 3 | Set Rendering to OpenGL; restart | In use reads OpenGL; Graphics card is disabled |
| 4 | Set Rendering to Vulkan; restart | Vulkan in use, or a fallback to the next method shown in In use; never a blank window |
| 5 | On a two-GPU laptop: Rendering Automatic, Graphics card High performance; restart | In use names the dedicated card |
| 6 | Frame presentation Low latency; restart; play a project | Nota draws normally; playhead and meters move |
| 7 | Start with `--safe-graphics` (or `NOTA_SAFE_GRAPHICS=1`) | In use reads CPU · safe graphics mode; saved options unchanged in settings.json |
| 8 | With Rendering set to OpenGL, start Nota and kill the process before the splash appears (or create `graphics-start.pending` by hand), then start again | Nota starts on Automatic, the options read Automatic, and a one-time "Graphics settings were reset" notice appears; the next start shows no notice |
| 9 | Put `"GraphicsRendering": "metal"` and `"GraphicsCard": "banana"` in settings.json on Windows | Nota starts normally on Automatic; no error dialog |
| 10 | Change an option and press Restart with an unsaved project; cancel the prompt | Nota does not restart |
