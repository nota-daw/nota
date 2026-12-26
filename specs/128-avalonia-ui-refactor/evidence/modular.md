# Modular graph and connections · 049

[Issue #1247](https://github.com/nota-daw/nota/issues/1247) · [Specification](../slices/049-modular/spec.md) · [Plan](../slices/049-modular/plan.md) · [Tasks](../slices/049-modular/tasks.md)

A gesture on the canvas that is cut short ends there, and only a graph that can be seen ticks.

## Owners

| Decision | Owner | Checked by |
|---|---|---|
| A node drag: place, reorder, put back | ModularView.NodeDrag (new) | ModularGestureChecks |
| Which views the tick follows | VisibleViews (new) | ModularGestureChecks, MixerChecks |
| Dropping a cable without connecting it | ModularView.CancelCable | ModularGestureChecks, GlobalCvChecks |
| Which global ports connect | IsGlobalMainTarget, IsGlobalCvTarget, CompatibleGlobalSidechain | GlobalRoutingChecks, GlobalCvChecks, GlobalSidechainChecks |
| When the global graph is read again | ModularView.PollGlobalTopology | GlobalPollingChecks |
| Held scope traces and scope windows | ModularView.ForgetScopes, ScopeViz | ScopeViewTests, GlobalPollingChecks |

The connection rules already had one owner for each kind of route. Every connect method checks its ends
again against the engine, so they stay. A scope reads its trace only while it is attached and visible, as
GlobalPollingChecks shows. VisibleViews also replaces the Mixer's rule from package 048.

ModularGestureChecks (`--modular-gestures`) is a new route in the three build scripts.

## Cases

1. **A legal connection survives view changes.** A send shown in the global graph is there again after two
   tracks were shown in Track view, with its level, and nothing was edited.
2. **An invalid edge is rejected and hidden graphs stop.** GlobalRoutingChecks covers cycles and stale ends.
   Behind the Arrangement, under the maximized editor and in a minimized window the graph rests.

## Defects

11 of the first 26 cases failed on the base.

- A node drag or a pan that lost the pointer, for example to another window, never ended. The node or the
  canvas followed the pointer without a button, and the global graph was not read again.
- A CV cable that lost the pointer stayed, with its hint. It also stayed when the graph showed another
  track.
- The graph ticked under the maximized editor and in a minimized window. In its own window it stood still
  while the main window was minimized.

macOS can take the pointer away just before the button-up. The drags therefore end on the next dispatcher
pass, and a release that comes first still counts. Two cases replay that order by raising the events. It
was not tried on a Mac.

## Timing

Three quiet pairs against package 048 on 2026-12-25, Release, offscreen, 60 s after 30 s of warm-up, 12
tracks that each have an LFO wired to a scope. The machine draws about 11 frames a second offscreen, so only
the comparison counts. Both sides were built before develop's on-screen controller (#1509) was merged in.

| p95 frame, change per pair | Stopped | Playing |
|---|---|---|
| Track view, scopes shown | +1.3, −0.5, −1.2 % | +0.1, −0.9, +0.2 % |
| Global view | −2.2, +1.7, +0.5 % | −4.3, +0.4, −1.2 % |
| Covered by the maximized editor | −6.1, −5.3, −4.6 % | −5.6, −5.4, −5.2 % |
| Track view again | +0.2, −0.5, −0.3 % | −0.1, −0.1, +0.8 % |

Covered, the UI thread allocated under 1 MB instead of 283 MB while stopped, and 47 MB instead of 305 MB while
playing. There were no dropouts.
