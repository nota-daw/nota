# Modular engine contract

Checked Math/Scope edits run on the native authoring thread. The API takes the
target endpoint, port, expected existing source and desired new source. Both track
and modulator identities are checked before mutation. A missing observed source can
be cleared. A missing requested source is rejected. Clearing and reconnecting use
the same contract. Repeating an exact edit with a current observation yields Unchanged.

Parameter CV edits take the route and the observed source and target identities.
The engine resolves track, device and modulator identities at the addressed
locations on the authoring thread. Editing an existing link also requires its
stable ID and the observed route. Stale and duplicate edits preserve routing and
undo history. Track and Global read each link's stable ID, endpoint addresses,
depth and mode through `GetCvRoute` when inspecting a cable. For graph rendering,
`ReadCvTopology` captures all parameter cables and Math/Scope ports from the
same authoring graph, including Master and nested racks. Endpoints carry their
resolved track and device addresses and stable identities. Track shows an
incoming parameter port even when its source is on another track. It draws a
cable between local nodes only when both addressed endpoints are local.

The engine reports input and output eligibility at an observed device identity.
Both pickers, direct parameter drops, and the checked edit use these capabilities.
Runtime configuration and editor parameters have no CV ports. Live Track
controls update depth and mode by stable link ID without adding a history step
on each slider movement.

The C ABI remains additive. The existing field and route APIs remain valid for
older clients and project loading, including the deferred loading of plug-ins.

Project capture reads modulator settings and the saved input IDs together. It
also reads each parameter CV link's base with its route. Restoration creates
modulators with their settings before linking the remapped inputs. The engine
publishes each restored parameter route with its saved base, depth and mode
already applied and accepts hosted instrument targets that are still loading.
The persistence owner maps track and modulator IDs to the existing document
fields. Runtime identities and Scope history are absent from the document.

The Scope read runs on the authoring thread. It returns window seconds, zoom,
trigger state and the count of points written into caller-owned X and Y buffers.
X is normalized to the window and can extend outside an edge for interpolation.
Y is the raw CV. The live read takes a coherent copy of the native ring. A held
read takes the captured values and time deltas, including a valid empty capture.
Both use the current Scope settings and the engine transport's tempo.

Instrument LFO previews accept zero-based part, side and LFO indices and a
caller-owned sample buffer. Track and rack instruments use the same capability.
Aurora displays its configured window from the song origin. Sampler and Twin
display one cycle and return a playhead from the engine when available. Twin's
preview uses the selected edit part and side. Sample & Hold retains one value
throughout a displayed cycle. Preview reads leave the render state intact.

Auto Filter's preview returns its window in cycles and seconds, an unsmoothed
left trace and two smoothed traces. It uses the device's phase, stereo offset,
sample-and-hold sequence and one-pole coefficient at the display sample interval.
The live playhead comes from the device's telemetry. The same read addresses a
track effect, a rack child or a Rhythm voice effect.

Orbit, Flanger and Phaser return two-cycle traces in gain, milliseconds and
hertz respectively, with a position in the display window. Orbit samples the
same Sample & Hold sequence as the live stereo effect. Chorus returns interleaved
voice traces in milliseconds or cents. Keys returns a tremolo trace scrolled to
its live phase. Twin's Mod FX trace follows the selected part and side and uses
the default modulation shapes of its internal effects.
