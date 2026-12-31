<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# CLAP backend contract

The SDK stays private. No added public C ABI entry point, P/Invoke import or project field is planned.

## Discovery

Implement `IPluginFormatBackend` and use the existing `nota-scanworker CLAP <candidate>` protocol. Return a vector of Nota descriptors through `ScanWireCodec`. For a CLAP job, select the CLAP backend without initializing the JUCE format manager, for example by making the other workers' registration lazy. The full application can still enumerate all registered formats.

- Linux roots include `~/.clap` and `/usr/lib/clap`.
- Windows roots include `%COMMONPROGRAMFILES%\CLAP` and `%LOCALAPPDATA%\Programs\Common\CLAP`.
- macOS roots include `/Library/Audio/Plug-Ins/CLAP` and the corresponding user Library.
- Split `CLAP_PATH` by OS path separator, ignore empty entries and deduplicate normalized directories. Use the existing per-format defaults, user paths and removed-path records. During folder-only scanning restrict discovery to the requested root.
- Guard required entry, factory and descriptor pointers and version compatibility. Load only the exact product ID from the selected bundle. Recheck identity at creation in case the binary changed.

## Host lifecycle and requests

| Owner | Responsibilities |
| --- | --- |
| Loader | Preload binary off the audio thread. No instance init or UI calls here |
| Main thread | Factory creation, init, extension discovery, activation, deactivation, state, GUI, callbacks and destruction |
| Audio role, exclusive per instance | Start, process, reset, stop and active parameter flush. Serialize across live and offline renders |
| Any permitted request thread | Publish bounded flags or queue entries. Never synchronously wait for another thread |

Keep `clap_host_t` stable from creation through destruction. Return only supported extensions. Implement thread-check using the current role, including offline rendering. Start conservatively with `isParallelRenderSafe() == false`. Check the caller for asynchronous creation, direct cloning, state, reprepare and destruction. Marshal off-main operations to the owning loop without waiting on the audio thread or holding an engine lock across a main-thread wait.

- `request_callback` coalesces until the next main tick, which invokes `on_main_thread` outside locks. Keep servicing when no editor is open or load is pending. A callback can request another tick.
- `request_process` sets a wake flag observed before the instrument/effect silence gate. Ensure the engine resumes work when idle. New input, notes and parameter changes also wake a sleeping processor.
- `request_restart` marks the instance for withdrawal at a safe render boundary. Stop processing, retire the old snapshot, await render acknowledgement off audio, deactivate and refresh ports/params on main. Reactivate, refresh latency and tail, publish a new snapshot and resume. If rendering has stopped, use the exclusive audio role after in-flight renders finish. Failed reactivation leaves the device unavailable. Cancellation and destruction supersede restart.
- Query `clap.latency` at activation, handling `changed` during activation and restart for subsequent changes. Return only plug-in samples to the wrappers. Signal the engine to refresh PDC on a changed value. Read `clap.tail` including infinite tails. Honour `clap.render` for offline mode where supported, respecting hard real-time requirements.

## Audio and event exchange

Use [audio ports](https://github.com/free-audio/clap/blob/1.2.11/include/clap/ext/audio-ports.h) to map main mono/stereo buses. Provide complete 32-bit planar buffer arrays, separate input/output scratch and full port counts. Zero unused inputs and sink unused outputs within bounded capacity. Reject impossible layouts before activation. Never depend on in-place processing support.

Activate for 1 through `HostedProcessBuffer::framesPerCall` frames. Derive time solely from `TransportInfo`, setting only valid transport fields and converting to CLAP fixed-point units. Keep a monotonic steady sample counter across seeks. Preserve each hosted MIDI offset. Negotiate a compatible [note dialect](https://github.com/free-audio/clap/blob/1.2.11/include/clap/ext/note-ports.h) on the first usable port. Send MIDI 1 packets when supported or convert note on/off (including zero-velocity note-on) to CLAP notes. Never double-send. Do not invent per-note identities or expression.

Use fixed event arenas sized at preparation for the existing 4096 MIDI slots plus parameter changes and bounded output. Stable merge by time within the current sub-block. Reserve release capacity, coalesce redundant value writes, honour gesture edges, count dropped events and schedule a safe reset on unrecoverable release loss. Output `try_push` validates size, time, type and capacity, copies supported events and returns false on rejection. No raw event pointers survive the call.

Map [process results](https://github.com/free-audio/clap/blob/1.2.11/include/clap/process.h) explicitly. Continue when requested, drain tails, apply quiet/sleep hints only while no work is pending and wake on new work. On error discard the output, silence an instrument or use the existing dry effect path, then report failure off audio.

## Controls and state

- Cache metadata and values. Convert Nota normalized values to bounded plain values and back, handling stepped, constant, hidden, read-only and non-automatable parameters. Reject invalid IDs and nonfinite values. Keep display text conversion on main. Persist existing normalized lanes with stable IDs. Document that a vendor range change may alter the resulting plain value.
- `HostedProcessBuffer` already splits on changed automation. Emit a parameter event at zero of the new sub-block and keep any supplied within-block offsets. Update the cache for immediate reads. Forward output gestures and values via a bounded queue to `IHostedPluginListener`, honour `DONT_RECORD` and suppress feedback. Avoid calls to allocating listeners from audio.
- On `request_flush` use the next process call or serialized audio-role flush while active. Use main-thread flush while inactive. Never overlap it with process. Apply value/text rescans on main. Rebuild structural metadata and rebind lanes only after safe withdrawal.
- Stream [clap.state](https://github.com/free-audio/clap/blob/1.2.11/include/clap/ext/state.h) on main through bounded memory streams with partial I/O, EOF and error handling. Propagate dirty notifications. Restore pending data before publication. Refresh cached values and handle restart requests. Extend internal result reporting where today's void setter cannot express rejection. Without state support, keep automation only.

## Editor

Negotiate `clap.gui` on main. Prefer embedding using NSView, HWND or X11 Window. Under Wayland use an available XWayland path or a compatible floating editor. Never pass a Wayland surface as an XID. Follow create, scale where applicable, size negotiation, set parent or transient owner, show, hide and destroy. Handle host and plug-in resize, show, hide and closed callbacks including already-destroyed resources. Guard callbacks by generation. Service requested timers and Linux file descriptors via native event sources where offered, unregistering before teardown. With no compatible GUI keep existing device controls usable.
