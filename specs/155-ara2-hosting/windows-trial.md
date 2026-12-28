# Windows trial: a plug-in editor inside the device card

2026-12-28. Input for the plan. A throwaway program outside the repository, no Nota code: an Avalonia 12.2.2 window with a chain of 260 high cards, and a JUCE 8.0.14 VST3 host that puts the editor in the card through `NativeControlHost`. The slot under the card's header is 886 × 229.

Plug-ins, both built from source ([OpenVoxTuner](https://github.com/EiffelBS/OpenVoxTuner) 0.1.71, AGPL-3.0):

| Plug-in | ARA | Editor | Case |
|---|---|---|---|
| OpenVoxKey | no | 320 × 200, fixed | fits the card |
| OpenVoxTuner | yes, API generations 3–4 | opens at 1100 × 650, never under 1100 × 600 | too tall |

## What was found

| Question | Result | For the plan |
|---|---|---|
| Does an editor draw inside the card? | Yes, both | The approach works |
| Does it shrink to the card? | Asked for 886 × 229, OpenVoxTuner stayed at 1100 × 600 | Ask for the slot's size, then read the size it took: that decides card or panel |
| Does it scroll inside a slot that is too small? | Yes, in the card and in a 460 high panel | Use this for editors larger than the panel |
| Does it follow the chain when that scrolls? | Yes, at the right position | – |
| Is it clipped at the chain's edge? | **No.** It draws over the browser | Clip the outer window Avalonia makes (the parent of ours). Clipping only our own window leaves a black area |
| Is a dialog drawn in the main window visible over it? | **No.** The editor covers it | Hide the editor while something in the window overlaps it. It came back unchanged |
| Do keys reach Nota? | Space went to whichever window had the focus. With the focus in the plug-in, Avalonia saw nothing; a hook on the thread saw it every time | Route keys as the plug-in window does today, or with a thread hook |
| Does closing the window close the plug-in? | **No.** Avalonia did not call the control's destroy step, and the process hung on exit. Closed explicitly first, it exited cleanly | Close the editor and release the plug-in before the window closes |
| Can the editor be scaled down instead? | JUCE's scale factor works; at 38 % OpenVoxTuner fits and is unreadable | Not used |

## Not covered

- ARA itself: only the factory was read. No document was created and no audio was played.
- OpenVoxTuner reports no analysable content and no time-stretching, so notes, tempo, stretching and saved edits need another plug-in, such as Melodyne or the ARA SDK's test plug-in.
- Keys were sent as window messages, not typed. Mouse input, the plug-in's own menus, and dragging were not tried.
- Only 100 % display scaling, on a remote-display adapter. macOS and Linux were not tried.
