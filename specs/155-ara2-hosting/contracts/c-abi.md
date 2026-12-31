# Contract: C ABI

All functions are called on the message thread and return `nota_result_t` or a count, as the rest of `nota_engine.h` does. Imports are declared only in `Nota.Engine/Interop/NativeMethods.Ara.cs`.

| Function | Purpose |
|---|---|
| `nota_pluginhost_plugin_has_ara(index)` | the catalog entry supports ARA |
| `nota_ara_device(engine, track)` | index of the device that has the track's clips, or -1 |
| `nota_ara_info(engine, track, device, out)` | capable, has clips, plays them, can stretch, shares notes, clip count, clips still analysing |
| `nota_ara_clip_info(engine, track, clip, out)` | version, state, progress, stretched by the plug-in, played by it |
| `nota_ara_clip_notes(engine, track, clip, out, capacity)` | notes with edits, in clip beats |
| `nota_ara_pending(engine)` | clips still analysing in the whole project |
| `nota_ara_revision(engine)` | counts up when something the clips show changes |
| `nota_ara_show_clip(engine, track, clip)` | show this clip in the plug-in |
| `nota_ara_clip_version` / `nota_ara_restore_clip_version` | the saved link of a clip; restoring makes no undo step |
| `nota_ara_take_version` / `nota_ara_restore_take_version` | the same for a take |
| `nota_ara_editor_attach(engine, track, device, parent, width, height)` | open inside a native window; width and height come back as the editor took them |
| `nota_ara_editor_resize`, `nota_ara_editor_clip`, `nota_ara_editor_detach` | size, visible part, close |
| `nota_track_add_missing_effect_plugin(engine, track, id, name)` | a device for a plug-in that is not installed: it keeps its state |

Rules:

- The editor exists once per plug-in. Attaching closes its own window, and opening the window detaches it.
- `nota_ara_editor_attach` fails where a plug-in cannot be shown inside another window. The app then opens the plug-in's own window.
- Detach is safe to call twice, and removal of the device or project detaches first.
