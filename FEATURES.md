<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Nota — full feature list

A consolidated list of what Nota (a cross-platform DAW) can do, as of version
**0.65.1** (plus changes in development on `main`). This document describes what is
implemented in the code, not what is planned. Sources: `CHANGELOG.md`, `README.md`,
`ARCHITECTURE.md`.

Contents
- [Platforms and distribution](#platforms-and-distribution)
- [Project and transport](#project-and-transport)
- [Views](#views)
- [Tracks and mixer](#tracks-and-mixer)
- [MIDI and virtual instruments](#midi-and-virtual-instruments)
- [Audio: recording, clips, warp](#audio-recording-clips-warp)
- [Automation](#automation)
- [Built-in devices](#built-in-devices)
- [Plugin hosting](#plugin-hosting)
- [Browser and assets](#browser-and-assets)
- [Export](#export)
- [Windows and interface](#windows-and-interface)
- [Preferences](#preferences)
- [MCP / AI control](#mcp--ai-control)
- [Scripts and your own tools](#scripts-and-your-own-tools)
- [Other](#other)

---

## Platforms and distribution

- **Multi-output audio interfaces**: every backend opens all of the device's outputs (up
  to 64), so Main and Cue can play on any two pairs.
- **macOS** (≥ 12.0, arm64 + x86_64): CoreAudio, CoreMIDI, **AU + VST3 + VST2 + CLAP + LV2**
  hosting. Distributed as a separate `.dmg` for Apple Silicon and for Intel (ad-hoc signed).
- **Windows** (x64): WASAPI (shared + **exclusive mode** for minimum latency) or **ASIO**
  (any installed driver; falls back to WASAPI if it can't start), WinMM MIDI, **VST3 + VST2 + CLAP + LV2** hosting. Distributed as an Inno Setup installer
  (`Nota-Setup-<version>-x64.exe`; arm64 is also built).
- **Linux**: PulseAudio/ALSA (via miniaudio), ALSA MIDI (RtMidi), **VST3 + VST2 + CLAP + LV2** hosting.
  With **Automatic** or **EGL**, Nota prefers native Wayland and falls back to X11.
  **GLX**, **Vulkan**, **CPU** and safe graphics mode require X11 or XWayland.
  Distributed as a portable **AppImage** (`Nota-<version>-<arch>`) that runs on any distro
  with glibc ≥ 2.28 (RHEL/Alma/Rocky 8+, Debian 10+, Ubuntu 18.10+), and as an **RPM**
  (`Nota-<version>-<arch>.rpm`, package `nota-daw`) for Fedora, RHEL and openSUSE. On **NixOS** (or any
  Linux with Nix) `nix run github:nota-daw/nota` builds and runs a Nix package from the
  flake (x86_64 / aarch64), and `nix develop` / `devenv shell` give a development shell with
  the build tools. Settings live in
  `~/.config/nota` (or `$XDG_CONFIG_HOME/nota`). Without a working xdg-desktop-portal file
  chooser Nota falls back to its own file dialog (`NOTA_FILE_DIALOG=builtin` forces it), and
  with no audio output that opens it runs on a silent device and says so.

Architecture: engine and DSP in C++20 (CMake + Ninja), UI in .NET 10 / Avalonia 12 (C#),
with a C ABI + P/Invoke boundary between them. Plugin hosting is isolated in a separate
JUCE module; the engine core is JUCE-free. A project too heavy for the audio thread renders
on a pool of render threads, export and freeze use every core, and an idle engine uses no CPU.
Long audio files stream from disk instead of loading whole, and silent tracks, instruments,
plug-ins, groups and returns sleep until they have something to play.

---

## Project and transport

- **Time Signature Track**: Add meter markers at bar boundaries in the lane below Sections.
  Double-click empty space or right-click the lane to add a marker. Click a marker to edit
  or delete it, or drag it to another bar.
  The lane is hidden by default: show or hide it with the toolbar button beside Assistant or
  View ▸ Toggle time signature track, and add a marker at the playhead with its **+ Add**
  button. Meter changes apply whether or not the lane is shown. The transport readout,
  Arrangement and Piano Roll grids, and default metronome follow the project's meters.
- **Metronome click patterns** — right-click the metronome and set 1–32 numbered
  clicks for the active meter region. Cycle each pad through Strong, Normal and Muted
  or right-click to pick a level. **Preview** loops the pattern at project tempo while
  stopped. The sounding pad lights up. Choose a built-in pattern or save your own
  with both click sounds from the **Sounds** tab.
- **Meter grid accents**: Choose subdivisions for thick vertical lines per meter region in
  the metronome editor's **Options** tab. Arrangement and Piano Roll use the saved markings.
- **Tempo automation**: tempo is a lane on the master track — pick **Tempo** in the
  master row's target pill (next to Volume) and draw it like any automation: points,
  curved segments for smooth ramps, two points on one beat for an instant change, marquee,
  copy/paste, undo. BPM scale with an editable range; 20–300 BPM. Playback, grid, metronome,
  MIDI, warped audio, freeze, bounce and export follow it; unwarped audio keeps its time.
  While automated, the transport BPM field shows the tempo under the playhead. Changing it by
  hand takes the tempo over until **Re-enable automation**, or, with automation record on
  during playback, writes the move into the lane.
  Projects from the earlier tempo track open with the same timing.
  Without a Tempo lane a BPM change follows the same rule: MIDI and warped clips keep their
  beats, audio with Warp off keeps its place in time.
  Ctrl-drag a beat or bar in the master Tempo lane to align the grid to audio without
  moving or stretching it. MIDI follows the mapped grid, and the edit undoes in one step.

- **Project**: create / open / save (`.nota`), autosaves, undo/redo for every editing
  operation — including volume, pan, send and master-volume moves and the parameters of effects,
  MIDI effects, instruments and plug-ins, from any source (device cards, Mixer, track
  headers, Session mixer, **MST**, Nota Remote, a MIDI controller, MCP), one step per move,
  and every arrangement section edit; a recorded automation pass undoes with its value.
  Mute, solo and devices inside racks are not in the history; automation playback,
  opening a project and freezing add no steps.
- **New project template**: a new project (and the workspace Nota opens with) starts with an
  instrument track (Nota Volt), an audio track and two returns — **Reverb** (Nota Reverb)
  and **Delay** (Nota Delay), both Wet Only — ready to send to; it opens unmodified, with
  nothing to undo.
- **Version history**: every save records a version inside the project. The browser's
  **History** tab draws them as a branching tree (the current one has an orange dot), each
  described by what it changed ("Added Bass · Tempo 120.00 → 124.00"); switch
  to any version, open one as a copy, or name, note, star and delete versions (⌘/Ctrl-click and
  Shift-click select several, deleted together from the footer or the context menu); a star button
  in the tab's header lists starred versions only. Saving on top
  of an older version branches. **Save Version with Note…** (⌥⌘S). The tab's menu deletes all
  unnamed versions at once; Settings → Library turns history off (erasing it, after a warning). Versions share their
  audio, so each costs only what it adds; **Save As** carries the history along.
- **Start window**: the logo follows the theme, recent projects sit in one compact list with
  their dates — click to select, double-click (or the arrow keys and Return) to open. Escape
  or a click outside closes it, keeping the current project.
- **File → Open recent** lists the start window's recent projects, newest first; picking one
  asks to save unsaved changes first.
- **File → Exit** (Ctrl+Q) on Windows and Linux; Quit Nota (⌘Q) in the app menu on macOS.
- **Quit without saving** dialog names the project and how long its changes have gone
  unsaved; Return saves (right in the dialog, then quits), Escape cancels.
- **Project key** (KEY cell in the transport bar, saved with the project): loops dropped on
  the arrangement can be transposed to it. The cell opens a one-octave keyboard with a
  Major / Minor switch; picking a note keeps the mode, switching the mode keeps the note.
- **Transport**: play / stop / record, playhead position. Click the position read-out to
  switch it between bars and time; the arrangement and clip editor rulers follow it.
  - **Stop returns to the launch point** (a seek sets the start anchor).
  - **Pause** (⇧Space) — the playhead stays where it stopped and Play carries on from there.
  - **Follow** keeps the playhead in view in Arrangement and in the docked and detached Piano Roll
    for Arrangement MIDI. During recording, the Piano Roll follows beyond the last clip.
    Horizontal navigation during playback pauses Follow until **Show playhead** (P), the Follow
    button or the next Play.
  - **Show playhead** (P, View menu, or the arrow the ruler shows when it is off screen) —
    scrolls the arrangement to the playhead without moving it.
  - **Edit cursor** — during playback, a click on a lane or a clip places a second, still line
    (snapped to the grid) instead of moving the playhead. Split, Paste, automation paste, Paste
    bounced audio and the section commands use it; without one they use the playhead. Placing it
    pauses Follow, and an arrow on the ruler brings it back into view. It stays after Stop until
    the next lane click; Esc removes it.
  - **Launch quantize** (Q): None … 1/16 … 4 Bars — applied when launching slots and
    scenes in Session, and when a Session audio take starts recording.
  - **Position**: clicking the readout toggles bars ↔ time (mm:ss.ms).
  - **DSP meter**: the share of each audio buffer the engine needs; its tooltip adds the
    CPU used by the whole Nota process, in the system monitor's scale.
    Click it to inspect 10, 30 or 60 seconds of load and dropouts, check memory usage
    or open Audio settings. **Advanced** shows logical CPUs by core and separate
    readings for the audio callback and render workers where available.
- **Tempo (BPM)** and **time signature** (edited by dragging; the denominator snaps to a
  power of two), grid and quantization.
- **Tap tempo**: a TAP cell beside the BPM (and *Tap Tempo* in the command palette) sets the
  tempo from tapped beats — mean of the last eight gaps, restarts on a pace change or a 3 s pause.
- **Loop region** (on/off and range; Cmd/Ctrl+L loops the selection; drag an end of the brace
  to resize it, the brace to move it; double-click the brace to switch the loop off and on;
  right-click the ruler to clear it; saved with the project). Notes held across the
  loop seam keep sounding and release tails ring into the next pass; an arpeggiator keeps its
  pattern going across the seam. The loop wraps only a playhead that plays into its end:
  playback (or recording) started past the loop end carries on.
- **Metronome** and **count-in** before recording, including Session slot takes from stop.
  Count-in uses the starting meter region’s bar length and click pattern, and notes played during it are recorded.
  The click goes to Main, to Cue (past the master chain, never to the audience) or to both,
  at its own level (**Settings → Outputs**).
- **Discard and retry take** (⌘. / Ctrl+., Transport menu, palette, MCP `retry_take`): drops
  the take being recorded — audio, loop passes, notes, controllers, automation, with no undo
  step — and records again. The Arrangement goes back to where the transport was started
  (the take's start with the count-in again, or the Play position for a punch-in); a Session
  slot records again from the next launch quantum, shown as waiting, while other clips play on.
- **Transport shortcuts** (Space play/stop, Enter stop, R/M/A, clip copy-paste, typing
  notes, undo/redo) work in detached windows too.

---

## Views

- Contextual cursors distinguish note tools, trimming, looping, time stretching, curve editing, Ratchet subdivision, panning and zoom direction.

Three top-level views, switched by three icon keys in the transport (**Arrangement ·
Session · Modular**; each names its view in a tooltip). The Mixer (**View → Mixer**, ⌘⇧M,
or the toolbar's **Mixer** button) docks as a panel under any of the three, or floats in its
own window — see
[Tracks and mixer](#tracks-and-mixer).

- **Arrangement View** — a linear timeline:
  place, move, trim and duplicate clips; the snap grid (below); scroll and zoom;
  recording into the arrangement (audio and MIDI); split at the cursor or across a
  selection (Cmd/Ctrl+E cuts every track in the selection); clip scrubbing on the ruler.
  ⌘A selects every clip; moving several selected clips is one undo step. ← / → nudge the
  selected clips by the grid step (⌥← / ⌥→ by a 64th, ⌘⌥← / ⌘⌥→ by 10 samples, with ⇧ by
  1 sample), ⌥↑ / ⌥↓ move them to the next track
  that takes them; clips dropped below the last track make a **New track** per source track,
  with the same instrument, devices and mix.
  Command-drag (Ctrl-drag on Windows and Linux) on a clip body previews independent copies
  of the selection. Drop them on compatible tracks with timing and track spacing preserved.
  Add Shift when starting the drag to create linked copies. Linked MIDI clips share note edits,
  and **Make unique** unlinks the chosen clip.
  Drag the bottom-right corner of a clip to loop its audio or MIDI source through the new end.
  **Make this repeat unique** isolates the repeat under the pointer for independent editing.
  **Loop settings** edits the source bounds and offset and accepts an exact repeat count.
  Option-drag (Alt-drag on Windows and Linux) slips a looped clip without moving it.
  Option-drag (Alt-drag on Windows and Linux) either edge of an independent, non-looped MIDI
  clip to stretch or compress its timing with the opposite edge fixed and Arrangement snap applied.
  The clip menu can reset the offset or use an Arrangement time selection as the loop region.
  The clip menu selects or unlinks all instances of the same source. **Consolidate loops** turns MIDI repeats into notes.
  A selected time range (⇧-drag) copies, cuts, duplicates and deletes with ⌘C / ⌘X / ⌘D /
  Delete — just the covered part of each track, cut at the range edges; ⌘V pastes clips or a
  range at the edit cursor or playhead onto the track clicked last (a range replaces what it lands on).
  **Duplicate time** (⌘⇧D) copies a selected time range right after itself and **Insert
  silence** (⌘⇧I) opens a gap of its length, across the whole song — clips and automation
  after it move right, clips crossing it are cut (Edit menu and the range's right-click menu).
  An **Overview** strip above the ruler shows the whole project in miniature with the
  visible span as a window over it — drag it to scroll, drag its edges (or drag vertically)
  to zoom, double-click to fit the project. Ctrl+wheel (⌘+wheel on macOS) zooms toward the
  pointer over the lanes and over every row above them: Overview, Sections, time signature and
  ruler. A drag from empty lane space, or from the empty area below the last track, selects the
  clips it crosses; with ⇧ it selects a time range.
  Command+Option (Ctrl+Alt on Windows and Linux) plus the mouse wheel resizes a track
  when the pointer is over its header, or scales all tracks elsewhere in Arrangement.
  - **Sections** — a lane between the Overview and the ruler names spans of the song
    (Intro, Verse, Drop). Drag the empty lane to mark one, click it to jump the playhead
    there, double-click to rename, ⌥-drag its body to move the marker alone and drag its
    edges to resize it (always on whole bars). Its menu loops the section, selects it as a
    time range across every track, duplicates it or deletes it. Each edit is one undo step.
    Saved with the project (MCP `list_sections` / `set_sections`); View ▸ Toggle sections
    hides it.
  - **Rearranging by sections** — drag a section to another place in the song and
    everything in it goes along: audio and MIDI clips (cut at its edges), automation on every
    track and the master, take lanes. It lands on the boundary between sections marked while
    dragging (a ghost follows the pointer, the others show their new places, Esc cancels);
    the sections in between close up and the song keeps its length. The section menu's
    **Move earlier** / **Move later**, **Duplicate with content** (the rest moves later) and
    **Delete with content** (the rest moves up), and the same four palette commands for the
    section at the playhead, do it without dragging. One undo step each; a section that
    overlaps another keeps its content in place. MCP `move_section`,
    `duplicate_section_with_content`, `delete_section_with_content`.
  - **Automatic section names** — a new section is named "Section N" for its place in the
    song, left to right, custom-named sections counted, and renumbers as sections are added,
    moved or deleted; a custom name never changes on its own. Renaming: Return keeps the name
    (an empty one goes back to automatic), Esc cancels; the box says whether the name is
    automatic or custom. **Reset to default** (in the rename box, the section's menu and the
    command palette's *Reset section name*, for the section at the playhead) brings the
    automatic name back. Undo / redo restore both the name and its mode.
  - **Resizable tracks and track list** — drag a track's bottom edge (header or lane) to
    set its height, 30–256 px, with a light snap to Compact / Standard / Large; a
    multi-selection resizes together, ⌥-drag resizes every track, double-click resets.
    The track menu's **Height** keys (Compact · Standard · Large) size the selection in one
    click; ⌥-click sizes every track. Headers
    fit their height: one line (name, M / S / arm) when short, input, fader and pan on rows
    of their own when tall, and at Large the track's send to each return as value bars, two
    per row. Drag the seam between headers and lanes to set the header
    width (160–480 px). Both are saved with the project.
  - **Sends in the track headers** — a track at the Large height (128 px) or taller shows one
    small knob per return (A–D) under volume and pan with its level; hover names the
    return, double-click turns the send off, ⌥-click types a value. The level is the same
    one the Mixer and the Sends card show, one move is one undo step, and right-click opens
    the send's automation. A shorter row has no knobs.
  - **Rename in place** — double-click a track name in the Arrangement to edit it; Enter
    renames the track, ⇧Enter also gives its clips the new name, Esc cancels.
  - **Track headers left or right** — View ▸ Track headers on the right (or Settings →
    Layout → Track headers) moves the header column, the return / master headers and
    the header strips to the right edge, so the timeline starts at the left; remembered
    for every project.
  - **Group rows are slim** — a group collapses to a titled bar with its disclosure,
    mute/solo and level, and opens to the full control set when selected, so groups read as
    families rather than as more tracks. A track without a colour of its own takes its
    group's hue, shaded per sibling. The disclosure folds the group here and in the Mixer
    alike; folded groups are saved with the project, and a folded group shows how many tracks
    it holds. In the new look a group is a **tray** of its colour holding its tracks (nested
    groups are trays inside trays, closing under their last track); in the classic look the
    rows step in per level as in 0.59 (specs/094).
  - **Return and Master rows stay pinned** under the tracks, each with a level meter, a
    volume fader and its dB value (the Master fader is the same master volume as the
    transport's and the Mixer's). They start Compact and resize like tracks — drag the
    bottom edge, or **Height** (Compact · Standard · Large) in their context menu,
    double-click the edge to go back to Compact; ⌘- or ⇧-click selects several returns to
    size together. A return shows its mute at Standard and its pan at Large. Past about half
    the arrangement the footer scrolls. Heights are saved with the project; ⌥-drag and the
    all-tracks Height leave them alone.
  - **Clip names appear where a run begins** — a clip is a colour band over its waveform,
    and the name prints only at the head of each run so a repeated pattern reads as one
    block. View ▸ Clip names cycles every clip / first of a run / none; a clip named by
    hand always shows its name.
- **Snap grid** (the arrangement, and the clip editors — piano roll and audio — which
  share one setting; remembered app-wide): **Auto** follows the zoom so you snap to the
  lines you see — finer as you zoom in, whole bars zoomed out, down to 1/16384 for sample-level
  alignment — in **Narrow / Medium / Wide** density; or a fixed step from 1/32 to 4 bars (its label dims when it is finer
  than the drawn lines). **Triplets** in both modes. The toolbar's GRID cell and the piano
  roll's header chip open a menu with every option, as does the audio clip editor's header
  (trim brackets, warp markers and envelope points snap); ⌘1 / ⌘2 narrow / widen (in Auto,
  the density), ⌘3 triplets, ⌘4 snap on / off, ⌘5 Auto ↔ fixed (also Edit → Grid), acting
  on the editor used last (the arrangement while the audio clip editor shows ADSR or an
  unwarped clip, which follow no grid). Hold ⌥ to drag freely; clip edges still attract a
  dragged clip.
- **Phrase lines** (Settings → Appearance; off by default, remembered app-wide): a heavier
  neutral grid line every 4, 8, 16 or 32 bars, counted from bar 1, across the arrangement's
  lanes, return / master rows and ruler, so the song's phrase structure reads at a glance.
  It counts bars, so it follows the time signature, and it follows every colour theme.
- **Session View** — a clip grid (tracks × scenes) with an inspector that the toolbar's
  **Inspector** key (the sidebar icon) shows or hides (remembered); on a narrow window the least-used
  toolbar controls fold into a **⋯** menu. The grid turns either way (**Settings → Editing →
  Session grid**, or the toolbar's turn key): **Scenes down** (a scene per row) or **Scenes
  across** (a scene per column, a track per row with its Stop and mixer sections at the right
  end); the arrow keys follow the screen, the scene / track selection commands keep their
  meaning. Named, coloured clips with note / waveform
  previews and a progress pie on the clip's own clock; selection apart from launching,
  keyboard editing (arrows, ⌘C/X/V, ⌘D, ⌘I, F2, Delete) and playing from the keys (**Return**
  launches the selected clip, records into an armed track's empty slot and ends a take, **⇧Return**
  stops the selected track, **⌘Return** launches its scene row, **⌘⇧Return** stops all; all
  rebindable); drag between slots;
  launch modes (Trigger / Gate / Toggle / Repeat), per-clip quantize, legato, one-shot,
  velocity amount and follow actions with a global switch and a per-clip bypass that holds one
  clip without changing its settings (and resumes on the next multiple of its time, never as a
  catch-up); a clip's **Length** in the inspector set from presets (1 beat … 64 bars), typed
  as bars.beats or dragged, and **Double length** / **Halve length** in a MIDI clip's
  right-click menu (a quarter beat … 256 bars; the notes stay); scenes with names, colours,
  tempo / signature and scene follow, inserted, duplicated, captured and reordered without
  stopping playback; a queued clip or scene cancelled before its launch point (**⌥-click** its
  launch button, or **Cancel launch**) — nothing of it starts, its tempo change and follow are
  dropped, and what plays carries on unbroken; Session rec with fixed length, and a **Take
  length** per empty slot (Global — follow Fixed —, Open, or 1 beat … 64 bars of its own, shown
  on the grid) so slots record different lengths, each stopping on its own; a **When the take
  lands** rule per slot that launches the next scene or a chosen one once the take recorded there
  is ready to play (once per take, on the next launch boundary or a quantum of its own, never for a
  cancelled, empty or overdub take or a global stop); group columns that fold; returns +
  master; I/O · Sends · Mixer sections; removable stop buttons; per-track Back to
  Arrangement; and moving material between Session and Arrangement — the clipboard works
  both ways, and **⌘⇧C** (**Copy to Session** / **Copy to Arrangement** / **Copy to
  scene**) sends clips, slots or a whole scene across with notes, envelopes, warp, pitch
  and gain, as one undo step. An instrument (or instrument preset) dropped from the Browser
  on an instrument column replaces its instrument (a rack gets a chain or pad); on an audio
  column or right of the last column it starts a new track.
- **Modular View** — a signal-graph editor for the track's chain: MIDI FX → instrument →
  effects shown as nodes you can bypass, duplicate, delete and reorder right on the
  canvas. **Global** shows devices and rack internals across tracks, groups, returns and
  Master. Patch **Main**, **Send**, MIDI, sidechain and CV at labelled ports. Inspect,
  reconnect or remove cables with undo. See activity on routed signal paths, search by
  device or track, filter by signal or selected path, and open Modular in its own window.
  Global node positions are layout only; the track's audio inserts stay linear.
  A Track device node shows the device's own card, playable in place, at the size
  its header's **XS · S · L** chip picks — XS is a compact, expandable parameter list; a
  card that comes in S starts at S, otherwise at L. Sizes and positions are saved with the
  project, independent of Detail's card size. Its centrepiece is **CV modulation** — drag a
  modulator's CV output onto any device, instrument or MIDI-FX parameter to link them with
  a patch cable: drop it on a knob to link that knob, or on the node to pick from a
  searchable parameter panel (type to filter, ↑ ↓ and Enter; fast with plug-ins of
  thousands of parameters); click an edge to edit depth and mode, select and delete edges.
  Modulators: **LFO** (with phase), an **envelope follower**, **MIDI→CV**
  (velocity/gate/note), **ADSR** (gated by notes), **Macro** (a manual control → CV) and
  **Math** (two CV inputs → one output); any parameter can also be a CV source
  (param → param). A **CV Scope** oscilloscope reads any modulator signal: drag its trace
  taller (76–320 px) or open it in its own window, set its time window in ms or in beats,
  zoom it 1–8×, hold a repeating shape still with a rising-edge trigger, or freeze it. CV
  ports are drawn only where they actually work. Nodes come from the browser's **Modular**
  tab (dragged to a spot on the canvas, or double-clicked into the middle) and the command
  palette. Beside the canvas, Track view shows the arrangement's own track headers — every
  control, menu, tray and meter, on the side **Track headers on the right** picks: click one
  to see its graph, or drop a CV cable on another track's header to modulate it (the panel
  then lists that track's parameters grouped by device). A group's
  header opens the group's effect chain (Tracks in → effects → out), patched like any
  track's. **Show in Modular** in the arrangement's and Session's track menus opens a track
  here.
  Under the graph, the **Timeline** shows the track's ruler, its clips and a lane for every
  automated parameter, several at once, edited as in the Arrangement with a zoom of its own.
  The plus button or a right-click on a node's control adds a lane; **Node** shows only the
  selected node's. Every control that shapes a CV node's signal takes automation: LFO
  waveform, rate, phase and depth, the envelope times, a Macro, a Math operation.

---

## Tracks and mixer

- **Track types**: Audio, MIDI/Instrument, Return, Master, **Group** (nestable submixes —
  ⌘/Ctrl+G to group, ⌘/Ctrl+Shift+G to ungroup: on a group it dissolves the group, on a
  track inside one it takes just that track out, after the group). Dragging a header above
  the first row or below the last takes the track out of its group; clicking a group's lane
  selects the group.
- **Linked groups** — a group's **Link** key (a chain link on its header, its Mixer and
  Session strip, and **Link tracks** in its menu) ties the tracks below it together, nested
  groups included. Arming one arms them all; clicking a clip also selects the clips with the
  same start and end on the other tracks, and moving, trimming, fading, splitting,
  duplicating, copying, cutting or deleting it acts on them too, as one undo step (a clip
  moved to another track takes its partners along in time only); a time range on one track
  spans the group. ⌥-click (Alt-click) a clip or an arm to act on one track. Linked tracks
  show a chain link before their name. Saved with the project; MCP `set_group_link` /
  `get_group_link`.
- **Adding a track**: the `+ Instrument` / `+ Audio` / `+ Return` buttons above the
  arrangement, or the context menu — right-click the empty space below the tracks, or use
  `Add track ▸` in a track's own menu (the new track goes right after that track, or inside
  it when it is a group). `Add track ▸ Recent` (Arrangement and Session) lists the five
  instruments added most recently — built-in or plug-in, however they were added — and
  adds one in a click; the list is per user, and an uninstalled plug-in drops out of it.
- **Several tracks at once**: ⇧-click headers to select a range, ⌘-click (Ctrl on Windows /
  Linux) to add or remove one (or ⌘A with the headers focused); ⌘C / ⌘X / ⌘V / ⌘D and Delete copy, cut, paste, duplicate and delete the
  selected tracks, and right-clicking the selection groups, colours or freezes them all —
  each as one undo step. Copying, duplicating or deleting a group takes its tracks along;
  pasted tracks land after the selected track, in its group.
- **Track templates**. Right-click selected track headers and choose **Save as track template…**
  to keep their names, mixer settings, devices and routing in a reusable folder tree.
  **Include track content** adds clips, takes, Session content and automation (off by default).
  **Copy media into template** starts on. Turn it off to reference existing files.
  If referenced files are missing, review the list and cancel or continue without them.
  Drag from **Presets → Track templates**, choose **Add track → From template** on a header,
  or **Add track from template** in empty track-list space. External routes reconnect to
  a unique name and track type. One undo removes the inserted set.
  Right-click **Track Templates** to open its library. Right-click a saved template or
  subfolder to reveal it or delete it. Confirming folder deletion also removes its contents.
- **Deactivate tracks**: a track that is off isn't processed, adds no latency, and its hosted
  plug-ins (inside racks too) are unloaded from memory; they load again in the background, with
  their settings, when it is on. Audio, instrument and group tracks, a group with everything in
  it, one track or a selection as one undo step: **Deactivate track** in the header menu (also in
  Session), or `0` after clicking a header. Off tracks are greyed out in the Arrangement, Mixer,
  Session and device panel, with a power icon beside the name that brings them back. Mute, solo,
  arm and all settings are kept; saved with the project.
- **Per track**: volume, pan (bipolar bar), mute, solo, arm (ready to record). Mute and Solo
  are mutually exclusive: Solo temporarily overrides Mute and restores it when switched off,
  and switching Mute on cancels Solo. A click on arm
  arms that track alone, ⌘-click arms several; **Transport ▸ Auto-arm selected track** (off by
  default) arms the instrument track you select.
  Double-click resets to the default.
- **Solo and Mute show what is heard**, the same in the Arrangement, Mixer and Session: while something
  is soloed, M is tinted on every track the solo silences, and a click on a tinted M clears every solo.
  Clips that aren't heard are dimmed in the Arrangement and stay editable. Alt-click S solos a track
  alone. **Solo safe** (Shift-click S, or the track menu; also over MCP) keeps a track audible while
  others are soloed; saved with the project.
- **Mixer** (**View → Mixer**, ⌘⇧M / Ctrl+Shift+M, or the toolbar's **Mixer** button after
  Automation, which reads as on while the Mixer is shown, docked or in its window): a strip
  per track in the Arrangement's order — each group, then its tracks — then the returns,
  then the master (I/O, A/B sends,
  pan, fader with a stereo meter and dB read-out, M / S / Arm), the
  **Strips | Stereo map** switch and the pan law footer. It docks as a resizable panel under
  Arrangement, Session or Modular, above the Devices / Clip panel (either, both or neither),
  or pops out into its own window for a second screen — the panel's pop-out button, the
  window's dock button or **View → Mixer in its own window** switch it; the window is as wide
  as its strips and closes with Escape. Whether it is shown, where and how tall come back on
  the next launch. Strips fit the height they get: the devices hide first, then I/O rows, then
  sends, then the fader shortens; the footer's **Sends** / **I/O** / **Devices** toggles show a hidden section anyway (the
  strips then scroll). Faders, pan and M / S / Arm follow changes made anywhere else. Volume
  faders share one scale in every view, with room for the levels below −20 dB. The
  selected track's strip is outlined and scrolled into view.
  - **Devices**: between the pan control and the fader, each track and return strip lists
    its MIDI effects, instrument and audio effects in signal-flow order, with a switch per
    bypassable device — bypassing dims the row and follows the Devices panel and MCP.
    Double-click a row to open the device (a plug-in editor, or the Devices panel with the
    built-in selected); the dashed **Add device** slot opens the Devices panel to add one.
    The section scrolls inside the strip, the fader never moves; Compact strips
    show the first audio effect (or a dashed slot when there are none).
  - **Groups**: a bar with the group's name in its colour spans the group's strips, one bar
    row per nesting level. The triangle on a group strip folds it — in the Mixer and the
    Arrangement at once; the bar shows how many strips are hidden (**Drums +3**) and dots on
    the group strip flag a hidden track that is soloed, armed or clipped. Folding never
    changes the sound.
  - **Compact strips** (footer **Compact**, remembered): 72 px strips, about twice as many on
    screen, with the same controls — one-line I/O, A/B send bars, a pan bar, a wide stereo
    meter that is also the fader (drag anywhere on it; a triangle marks the volume on the
    meter's scale), the dB value, and full-width M / S / Arm.
  - **MIDI routes** (footer **MIDI routes**, or **View → MIDI routes**; remembered): a side
    panel beside the strips with a row per instrument track — what it listens to (every input,
    or ports with their channels), the track it takes MIDI from, and its instrument or External
    MIDI's port or role and channel — marking any port, role or track that isn't there. Filter by
    source or destination; click a row to pick its track. Read-only. MCP `get_midi_routes`.
- **Cue — a private mix on its own outputs**: with a Cue pair set in **Settings →
  Outputs**, every track gets a **Cue** key (headphones) on its mixer strip, Session mixer
  strip, header and inspector. Any number of tracks, groups and returns can be in Cue. Each is
  heard after its devices and before its fader, pan, mute and solo, so a track muted in Main
  still plays in your ears. The **Cue** strip next to Master shows the output pair, what feeds
  Cue (the cued tracks and the click), the Cue level and a meter. Cue never changes Main, a
  recording or an export. A Cue pair the device doesn't have goes silent and is flagged on
  the strip, and nothing moves into Main. Cued tracks and the Cue level are saved with the
  project. MIDI Learn maps a track's Cue key and the Cue level.
- **Pan law** (per project, in the Mixer footer: **Pan law** Stereo / Balance): under
  Stereo, panning a stereo track or return moves its whole image — at full pan both
  channels play from one side; under Balance the opposite channel fades out. Mono
  material and centred tracks sound the same either way. New projects use Stereo; projects
  from earlier versions keep Balance and are marked **Older project**. Switching is
  click-free during playback and one undo step. Groups keep their balance (marked **BAL**).
- **Stereo Map** (Mixer, **Strips | Stereo map** in its panel or window title bar): every track,
  return and the master as a dot at its pan (left–right) and fader (up–down), with a measured
  cloud — where the sound really sits, how wide it is (from the phase correlation) and how
  loud — and the master correlation under the map. Drag a dot to set pan and volume at once
  (one undo step), double-click for centre, ⌥ double-click for 0 dB; hover shows pan, volume,
  balance, width, correlation and level and flags a source whose image is off its pan; click
  selects the track. Muted tracks show no cloud, solo dims the rest.
- **Reordering** by dragging the name row (with an accent insertion line); returns stay
  after regular tracks; the group hierarchy is saved with the project.
- **Routing**:
  - Input (record source) and **Main** output — route to an audio track, group, return or
    Master, or disconnect. Main and parallel sends are separate from group membership.
  - **MIDI routing between tracks** — an instrument can combine several post-MIDI-FX
    track sources with its hardware input. A muted source keeps sending MIDI. Sustain
    is shared while any source holds it, and disconnecting a source releases its own
    notes and controllers. The receiving track records notes and per-note expression
    into a clip. Selectors live in the track header, Mixer and Global. Routes are saved
    with the project; missing endpoints stay visible.
    Hybrid Auto processes tracks with MIDI effects in real time so routing edits can
    pick up their sounding notes.
  - **Send/Return** buses (sends to returns) with a return list.
  - **Sidechain keys** — a device's key (and Nota Flux's React) listens to another track, or
    to one pad of a Drum Rack, one chain of an Instrument Rack or one voice of Nota Rhythm on
    it: every source picker lists the parts under their track. Pre takes a part before its own
    effects, Post after them and its level and pan. A muted or solo-silenced pad still drives
    its key (a "ghost kick"); the key follows its pad through edits and is saved with the
    project. Up to 16 distinct sources at once. The key arrives in the same moment as the
    audio it keys, live and in an export (a key from a group or return, or two tracks keying
    each other, one audio block later).
- **Level meters** (peak/RMS) on every channel and on the master, plus true peak.
- **Device chain** per track: instrument + effects + MIDI effects, laid out in a row. The
  **+** at its end opens the browser on Audio effects with the cursor in the search.
  - Double-click a device's header (or Fold in its menu) to fold it into a narrow strip with
    its rotated name and on/off switch; double-click the strip to unfold. Saved with the project.
  - Click a device to select it: ⌘C / ⌘X / ⌘V copy, cut and paste it with all its settings
    (also into and out of rack chains), ⌘D duplicates it, Delete removes it; drag a header to
    reorder. Every device header, folded strip and rack chain card has a **×** that removes it
    (also with Tab and Enter).
  - The instrument card selects too: **Replace…** swaps it for any built-in instrument, an
    empty Instrument Rack or Drum Rack, or an installed plug-in, clips and effects kept; a
    copied instrument pasted on another instrument track replaces that track's; deleting the
    instrument leaves an empty instrument track.
  - **Empty instrument track**: **Drop an instrument here** in the chain opens the browser on
    Instruments, or takes a dropped or double-clicked instrument. Settings → Editing →
    **Default instrument on new track** starts new tracks with Nota Volt or empty.
  - **Move to track ▸** in a device's menu, or dragging its header onto a track in the
    Arrangement or a Session column, moves it there with its automation; ⌥ copies instead.
    The instrument replaces the other track's instrument and its own track goes.
  - **Several devices at once**: ⇧-click selects a range across the MIDI effects, the
    instrument and the audio effects, ⌘-click adds or removes one, Esc clears. Copy, cut, paste,
    duplicate, delete, Move to track ▸ and dragging a header act on the whole selection, each in
    one undo step (with the instrument selected too, Delete asks before its track goes).
  - **Group into rack** (⌘G, or the device menu): the rack follows from the selection —
    audio effects → Audio Effect Rack, MIDI effects → MIDI Effect Rack, the instrument with
    the MIDI effects before it and / or the audio effects after it → Instrument Rack, its first
    chain holding them in order. The track sounds the same; automation, modulation links, an
    Arp's CC lane and sidechain keys follow the devices into the rack (and their lanes show in
    the Arrangement as "Rack / Device · Param"). ⌘⇧G (**Ungroup rack**) takes a one-chain rack
    apart. MCP `group_devices`, `ungroup_rack`.

---

## MIDI and virtual instruments

- **MIDI clip**: notes (pitch, start, length, velocity).
- **Piano Roll**: the full MIDI range, C−1 to G9; draw, move, stretch and delete notes on the snap grid; **QUANTIZE** with
  its own step (1/32 … 1/2, triplets; independent of the zoom) and strength; a velocity
  editor; transposing the selection. One toolbar combines the clip picker, dock controls,
  **Notes** and **Envelopes**, the tool palette and its options, snap and scale,
  **Fit**, **Hear** and the side panel toggle. **More** holds track commands and
  overflow. The side panel contains **Clip**, **Notes**, **Scale**, **Display** and
  **Generate**. The status line shows the current tool's gestures and the selection.
  - **Edit tools**: **Select**, **Draw**, **Paint**, **Line**, **Erase**, **Split** and **Mute**
    (keys 1–7), in the notes and the lanes under them. Draw places a note per click (drag
    right for its length; options Length, Velocity and **Chord** — a triad or seventh placed
    with one click); Paint lays a note per step (Repeat / Up / Down / Random); Line draws a
    note at each step along a line; Erase and Mute act on what a click or drag crosses; Split
    cuts at the grid or the pointer (⇧ every note under the cut). Select offers Marquee or
    Lasso. A **secondary tool** sits one key away: ⇧ + its number or a right-click in the
    palette sets it, holding Tab uses it. Outside Select a right-click deletes the note or
    point under the pointer. Options are remembered; each stroke is one undo step.
  - **Keep drawn notes in the scale** (Scale section): with the scale on, notes that Draw,
    Paint and Line place land on the nearest scale note.
  - Double-click empty space to draw a note (Settings → Editing → **Add a note with** can make it
    a single click), drag empty space to select notes, or double-click an existing note to delete it.
  - A note drawn takes the length and velocity of the note last touched (clicked, moved,
    resized or velocity-changed); before any note is touched, one grid step at velocity 0.8.
  - **Shape a note as you place it** (#45): keep the button down after the double-click and
    drag — the new note moves (pitch and time, on the grid, ⌥ free); hold ⇧ to drag its
    end and set the length, ⌘ (Ctrl) to drag up / down for velocity. The modifier can change
    mid-drag.
  - **Note audition** (**Hear** in the header, on by default): a note sounds while
    it is placed, clicked or dragged, re-sounding at each new pitch. Nothing is auditioned
    while a take is recording.
  - **Playable keys**: click a key to hear it, ⇧-drag to glide, ⌘-click to select every note
    of that pitch; a vertical drag on the keys zooms the rows.
  - **Key labels**: only C by default; Settings → Editing → Piano roll labels every note
    (C, C#, D…) instead — an aid for beginners. Folded rows and Drum Rack pads are always
    named either way.
  - Click the roll's ruler to put the playhead there, or drag along it to scrub (snapped to
    the grid, ⌥ free); the playhead line itself drags too, on the ruler or over empty grid.
    The roll shows the playhead while stopped, where playback will start, and its ruler
    reads the clip's arrangement position (a clip at bar 9 starts at 9). A Session slot
    plays on its own loop clock, so its editor counts from the slot's start and doesn't seek.
  - Hold Cmd/Ctrl and drag a note's center to move copies of the selection.
  - Drag either clip boundary in the Piano Roll ruler to resize an Arrangement MIDI clip.
    Hold Alt/Option to bypass snapping, or press Escape to cancel.
    A Session MIDI clip has its end there alone (a slot has no start): dragging it sets the
    slot's loop length. Its editor shows no Notes | Envelopes switch (slots have no clip
    envelopes).
  - Enable **Auto expand** in the side panel's Clip section to grow an Arrangement MIDI clip
    when a note is placed or stretched beyond its boundaries. The view scrolls past both
    clip edges to draw earlier or later notes, and zooming near an edge keeps the beat under
    the pointer in place. The clip and note edit undo together.
  - Drag a note's left edge to move its start (the end stays put); stacked notes keep
    separate velocity stems (grab a stem by its cap, ⇧-click to add it to the selection).
  - Drag the upper part of a note to adjust selected note velocities together.
  - Scroll over the selection velocity readout to adjust the selected notes by one step,
    or hold Shift for ten steps. The notes keep their velocity differences up to the range limit.
  - Right-click selected notes to mute or unmute them. Muted notes remain editable and
    their mute state is saved with the project.
  - Click a value in the selection strip to type a precise edit. Single notes show pitch,
    start, length and velocity. Multiple notes keep the pitch and velocity range readouts,
    which can apply a new value to the selection.
  - Right-click a note to split it at the pointer, or press I to split selected notes at
    the playhead. Press N to join compatible selected notes in the same clip.
  - Middle-button drag pans in time and pitch. The Piano Roll grid offers dotted divisions.
  - **Reset velocity**: double-click a velocity stem, or right-click it → **Reset velocity**, to put
    the note — or the whole selection, when the note is selected — back to the default velocity
    (0.8); one undo step. Notes already at the default and a reference clip's notes are left alone.
  - Notes replace the same-pitch notes they land on instead of stacking: moved, stretched,
    drawn or pasted notes cut or remove what they cover once the selection is let go
    (click elsewhere, Esc, another clip, save); until then the part that will go is drawn
    faint with a dashed edge. ⌘D duplicates notes over whatever they land on, like clips
    in the arrangement.
  - ⌘C / ⌘V pastes the copy selected, on top of the copied notes, ready to move off with
    the arrows or the mouse.
  - Press Q in the Piano Roll to snap selected note starts to the Quantize resolution,
    even when pointer snapping is off.
  - Keyboard: ←/→ move by the grid, ↑/↓ by a semitone (⇧ an octave), ⇧←/⇧→ shorten or
    lengthen by the grid, ⌥↑/⌥↓ change velocity by 10 (⌥⇧ by 1).
  - ⇧ + wheel over a note changes the velocity of the selection (or of that note when it
    isn't selected), one step per notch; elsewhere ⇧ + wheel scrolls. Direction and speed
    (off, 0.25× … 2×) are in **Preferences → Shortcuts**. A run of notches is one undo step.
  - **Scale display**: with the scale on, in-scale rows are lighter, the root's rows the
    brightest, the keys name only scale notes and an out-of-scale note is hatched.
    **Remove out of scale** (Scale section) deletes every note outside the scale in one undo
    step.
  - **Fold** (⌥⇧F) hides the rows you don't use. On a melodic track it keeps the scale's
    notes, or the pitches in use when no scale is set. On a Drum Rack it keeps one row per pad,
    named after it. A pitch that holds a note always keeps its row, and ↑/↓ and drags move
    between the visible rows. Saved per track.
  - Ctrl+wheel (⌘+wheel on macOS) zooms time around the pointer. Horizontal panning can bring either clip boundary to the center of the editor. Space outside the clip is shaded, with a line at each boundary.
  - **Vertical zoom**: rows from 6 to 36 px (all 88 keys fit at the smallest) with
    ⌘⌥ + wheel (Ctrl + Alt on Windows / Linux), a drag on the keys (down taller, up
    shorter) or ⌥ + pinch on a trackpad, keeping the pitch under the pointer in place.
    **Fit to notes** (⇧F, the **Fit** button in the clip editor header, or the command
    palette) sizes and scrolls the rows so every note of the clip is in view.
  - Scroll and both zooms are remembered per clip; a new clip opens at the default row
    height, centred on its own notes.
  - A MIDI clip trimmed in the arrangement mutes note tails at its boundary.
  - Live edits (moving a note, changing its length) reach the engine immediately, and a
    whole drag is a single undo step.
  - **Ghost notes**: selected Arrangement MIDI clips appear as read-only, track-colored
    references in the docked and detached piano roll. Use the eye beside a track in the
    clip strip to hide or show its ghost notes and velocity markers.
  - **Several clips at once**: double-click one of two or more selected MIDI clips, or
    choose **Edit selected clips together** from the context menu or command palette to
    open them together on the arrangement's bars. Selecting, moving,
    transposing, quantizing, deleting and clip tools work across clips, one undo for the
    whole edit; a note moved past the seam into the next open clip of its track moves into
    that clip. A **clip strip** under the ruler shows the open clips: click one to make it
    the active clip (header, inspector and envelopes follow it; new notes go into it), or
    click its lock to keep it as a dimmed, read-only reference. ⌘D copies that run past a clip's end continue
    into the next open clip; past the last one they are left out.
  - **Track mode**: the **Clip | Track** switch at the top of the inspector (also *Toggle
    clip editor track mode* in the command palette) opens every MIDI clip of the track on the
    arrangement's bars from bar 1, each clip marked in the clip strip, with the same editing
    as several clips at once. Selecting a clip of the track makes it active and scrolls to it;
    a clip on another track opens that track; new clips on the track join. The mode is
    remembered.
- **Articulation maps** — an instrument track can hold a map of a sample library's playing
  techniques (Long, Staccato, Legato…) and the MIDI that selects each: keyswitch notes,
  controllers, program changes and bank select, each on the note's channel or one of its own.
  - **Import** a Cubase `.expressionmap`, a Studio One `.keyswitch` list or a Nota `.notamap`
    from the Track inspector (Import…, a pick from the library, or a file dropped on it); the
    file is recognised by its content, and a preview lists every articulation with what the file
    couldn't carry over (Cubase stores palette indices, not colours; neither format stores
    latching or momentary). Studio One `.soundvariation` files are not read.
  - **Per-note articulations**: right-click notes → **Articulation** sets the selection's, as one
    undo step; a note without one plays the map's default. Playback sends a **latching**
    articulation once per phrase (its keyswitch released 20 ms later) and holds a **momentary**
    one with its note, ahead of the note at the same position, in Session slots too; after a
    seek or a loop wrap it re-sends what is in force. Only hosted plug-ins (and racks holding
    one) receive it. A note whose articulation was removed plays the default and carries a
    warning mark.
  - **MIDI offset** (Track inspector, ±2000 ms): the track's notes play earlier or later without
    moving; each articulation adds a **note offset** of its own and a **trigger lead** that sends
    its switch ahead of the note. The inspector and the manager say when each articulation's
    notes play.
  - **Map manager** (View → **Articulation maps…**, or **Edit maps…** in the inspector): the
    library's maps and any a project track holds; create, import, duplicate, delete, export
    `.notamap`; add, copy, remove and reorder articulations and edit their names, colour, group,
    trigger, actions, offsets, enabled state and the default. Hide **Map library** to give the
    selected articulation more space. **MIDI actions** lists messages in send order. Focus a
    keyswitch field to see its pitch and velocity on the keyboard preview. Hover over a
    setting for help. **Save** updates every track using the map in one undo step.
  - **Note colours**: **Colour by articulation** in the side panel's Display section colours
    notes by articulation.
  - Maps, offsets and note articulations are saved with the project, which opens without the
    library.
- **Clip tools (generate and transform)**: the **Generate** section of the side panel, with
  sixteen tools that write or rewrite notes. Six **generators** — *Rhythm* (a pattern that
  leans on the strong beats), *Seed* (learns the clip's own intervals and rhythm, then
  writes a new take in the same voice), *Stacks* (grows each note into a voiced chord),
  *Euclidean*, *Melodic Steps* and *Shape* — and ten **transformations** — *Arpeggiate*,
  *Connect*, *Ornament*, *Quantize*, *Randomize*, *Recombine*, *Span*, *Strum*, *Time Warp* and
  *Velocity Shaper*.
  - **Randomize** also opens from the command palette. Match Nota Random's locked bar
    and seed, vary pitch, velocity and octave, shift timing in either direction, drop
    notes independently and snap to the editor scale.
  - Every knob move is **previewed in the roll and in the engine** — you hear the result
    before deciding — and **Apply** keeps it as a single undo step. Backing out leaves no
    trace in the history.
  - A selection scopes the tool to those notes; with nothing selected it works the whole
    clip. Output can **replace** what it was given or be **added** on top. With several
    clips open, the tool runs on each clip that has selected notes (or the active clip),
    and what it writes stays in that clip.
  - Everything is **seeded**, so a result is repeatable and "New seed" re-rolls it.
  - Tools that think in pitch follow the roll's **Set Scale** key, so what they write
    stays in key.
- **Clip editor side panel**: one panel per clip editor (MIDI and audio) with a rail of
  section icons. Sections stack while they fit the editor's height; when it is short, a click
  on the rail shows that section and the ones after it that fit. It never scrolls — rows that
  don't fit move to **More…**. On the left by default, Settings → Layout → **Clip editor panel**
  puts it on the right; the panel toggle in the header hides it.
- **Pattern (step sequencer)**: every MIDI clip has a **Pattern** tab in the detail panel,
  between Devices and Clip. It shows a step grid with one row per note. On a Drum Rack the
  rows are its loaded pads. On any other instrument track the rows are every semitone of
  the octaves the clip's notes span (C2–B2 for an empty clip), and you can add, remove,
  rename and re-pitch them. A **Scale** (key and mode) in the header folds away the rows
  outside it. Names, step sizes and the scale are saved with the project. Each row has its own step size, 1/4 to 1/32,
  straight or triplet, and spans the whole clip. When a clip opens, each row picks the step
  size that fits its notes. Notes off the grid show as marks.
  - Click a step to place a hit, drag along the row to paint, ⇧-click to accent. The height
    you click at in the step sets the note's velocity. The × on a row
    header clears that row.
  - Velocity is the fill height of each step. ⇧-drag up or down sets it, ⇧-drag across
    brushes it, ⌘ + wheel nudges it.
  - **M** / **S** on a row mute it or solo it (the clip's other notes are muted), through
    the notes' own mute, so the piano roll and an export agree.
  - Rows are tall (the default) or normal. Long clips page by bars. The playing step lights
    up, and holding a row header plays its note.

  It is not a second copy of the pattern: the grid **is** the MIDI clip. Steps written here
  appear in the piano roll, and notes drawn there light up as steps.
- **MIDI file import**: `.mid` files show in the browser's Files tab and drop from there or
  from Finder / Explorer. On the arrangement the file becomes MIDI clips at the drop point —
  the first part on the target track, every other part on its own new track (drum parts get
  a Nota Rhythm); on a session slot the whole file becomes that slot's clip; double-clicking
  a MIDI file in the browser puts it on a new track.
- **Input**: MIDI keyboard (live play and recording), and the **computer keyboard** plays
  MIDI (the S–K row, sharps on W E T Y U) — including while a hosted plugin window has
  focus.
- **MIDI recording**: a note appears in the take as soon as its key goes down and grows
  with the playhead while held, settling in from the accent colour — in the arrangement, in a
  recording Session slot and in the piano roll showing the take, for keyboard, MIDI and
  routed ("MIDI In") input. Notes played on the count-in and keys already held when
  recording starts are recorded where they started: the take's clip begins earlier to hold
  them (at 1.1 the part before the song start is kept beyond the clip's left edge).
- **Loop recording: Overdub / Replace** — with the loop on, **Overdub** adds every pass to the
  MIDI take; **Replace** keeps only the latest pass you play on (a silent pass keeps the take,
  notes already in the clip stay). Switch with the arrow beside Record in the transport,
  Cmd/Ctrl+Shift+R or the Transport menu; applies from the next pass; remembered between
  sessions. A note held across the loop seam is recorded as two notes, up to the loop end
  and on from the loop start.
- **MIDI controllers in clips** — recording keeps the sustain pedal, pitch wheel, mod wheel,
  channel pressure and any other CC with the notes (a pedal already down at Record is in the
  take from its start), and the clip plays them back to the instrument. Starting mid-clip sets
  each controller to the clip's value there; at a clip's end or on stop its pedals are
  released and the wheel centred. In loop recording a pass replaces a controller only over the
  range it moved it, so a pedal-only pass re-records the pedal and keeps the notes.
  Controllers move, copy, split, trim and consolidate with the clip and are saved with the
  project. Polyphonic aftertouch from an ordinary keyboard is kept as each note's pressure.
  Live and from clips, hosted plug-ins get every controller (the pedal with its real value, for
  half-pedalling); built-ins act on those they know — the pedal, the wheel, pressure, CC74,
  and the mod wheel on synths with a *Mod Wheel* control (Bass, Monolith, Volt, Aurora,
  Operator, Pentad, Consort). The sustain pedal holds released keys on every melodic built-in
  (Keys and Mosaic model their own damper; drums ignore it); a re-struck held key restarts.
  MCP `get_clip_controllers` / `set_clip_controller`.
  - **Multiple controller lanes in the piano roll** — **+ lane** below the sidebar entries
    adds independent CC lanes. Each lane has a controller-name/CC-number dropdown and
    adjacent **×** to hide it while preserving data, plus a **127 / 64 / 0** value scale.
    Extra lanes scroll vertically and share the notes' horizontal zoom and position.
    Stacked clips scroll in their strip to keep notes visible. Drag the divider above Velocity
    or a CC lane to resize it; heights return across editor reopening and restarts. Drag the
    divider well down past the smallest usable height, or press the Lanes chip in the clip
    editor's header, to fold the whole lane area into a thin handle: the notes take the room,
    and a click on the handle (or lifting it) brings the lanes back. The folded state is
    remembered across reopening and restarts.
  - **Controller lane in the piano roll** — the fifth tab of the lane under the notes edits
    any controller: use its in-lane dropdown (the clip's controllers first, then
    Sustain, Mod wheel, Pitch wheel, Channel pressure, Expression, Breath and **Other CC**).
    Pedals (CC64–69) are on/off blocks — drag to draw, move or resize one on the grid (⌘ free),
    double-click or Delete removes it; other controllers are a curve — drag to draw (⌥ for a
    straight line), drag a point, double-click to add or delete one, right-click to clear.
    Drag the line between two points to bend it, double-click it to straighten it (also in
    the clip envelopes). The edit tools work here: Draw and Paint set values, Line draws a
    Line / Curve / Steps ramp, Erase removes points. Each gesture is one undo step.
- **MPE (per-note expression)** — an MPE controller's notes each carry their own pitch
  bend, pressure and slide (CC74): channels 2–16 are per-note (lower zone, ±48 semitones by
  default; the controller's MPE Configuration and bend-range messages are honoured), channel 1
  is an ordinary keyboard whose pitch wheel, channel aftertouch and CC74 move the whole
  instrument. **Nota Synth, Volt, Aurora, Operator, Pentad, Physical and Keys** play it: bend moves
  the note's pitch; pressure raises its level and opens its filter (Operator: deepens the FM,
  Pentad: poly aftertouch through *Aftertouch Cutoff*, Physical: bows the struck body so a held
  note sustains); slide sweeps the filter (Aurora: the wavetable position, Operator: the FM
  index, Physical: how long the body rings, Keys: drives the tine into the pickup / shifts its
  symmetry). Instrument Racks pass it to their chains; hosted plug-ins get polyphonic
  aftertouch (and every instrument-wide controller, see above). **Recording** keeps each note's bend, pressure and slide with the note: it plays back
  from the clip, moves, copies and quantizes with the note, is saved with the project, and the
  piano roll draws it over the note (bend as the pitch it played, pressure as a shade).
  - **MPE lanes in the piano roll** — the lane under the notes switches between **VEL**,
    **BEND**, **PRES** and **SLIDE**. In an MPE lane every note's curve sits over its own
    span; drag across a selected note to draw its curve (⌥ for a straight line), go back over
    a stretch you already drew and the return pass replaces it, drag a point
    to move it, double-click to add or delete a point, right-click for **Clear Bend /
    Pressure / Slide** and **Clear All Expression**. The bend lane scales itself (±2, 12, 24,
    48 or 96 semitones) and its **±N st** label picks the least range it shows, so a big bend
    can be drawn on a note without one; each gesture is one undo step and plays back straight
    away. The edit tools work inside each note's span: Select box-selects and moves points,
    Draw, Line and Paint draw, Erase wipes points (an emptied curve returns to neutral).
    A drawn bend reaches hosted instruments too: with no stored route it plays as standard
    MIDI, pitch wheel on channel 1 at ±2 semitones, and a bend that already has a LILT
    route keeps it. That pitch wheel bends the whole channel, so overlapping notes without
    their own route share the bend; a note with an MPE route keeps its own.
  - **Pitch expression in Notes** — generate manual vibrato or use local LILT models for
    vibrato, attack, release and drift. Adjust a take live, retake one layer or draw over
    a note in **BEND**. Resizing keeps the vibrato rate and copies get independent takes.
    Hosted instruments can receive MPE, single-channel pitch bend or a mapped MIDI CC;
    manual vibrato with no stored route plays as standard MIDI pitch bend (channel 1,
    ±2 semitones).
- **On-screen controller**: a MIDI controller in the main window or in its own window (toolbar,
  View → Controller, View → Controller in its own window). Keys, the project's scale or chords, played with the mouse, several
  fingers or the computer keyboard, with velocity, octave and key letters; held and sounding notes
  light up. Sixteen pads with a drum rack's names, pitch and mod wheels and sustain, recorded into
  the take. A 128 × 48 LED display of the shown device and eight knobs with its pages, the same as
  Nota Remote and hardware controllers show; the knobs take MIDI Learn, typed values and undo as on
  the device's card. Track, device and page steppers, **Follow** (select together with Nota), and
  the transport with position, tempo, tap, undo and redo. Parts that do not fit move into tabs, down to
  340 × 190; the size, place and tab are remembered. While it is shown, typed notes play its track.
- **Nota Remote — a phone as a controller**: **Remote** in the top bar (View → Connect
  Phone…) shows a QR code; the phone opens a PWA with pads, keys in the project's scale with
  chords, an XY pad with tilt, named MIDI CC sliders (channels 1-16),
  a loaded-map picker to assign articulations to selected piano-roll notes, the mixer, macros and the Session grid — over Wi-Fi or a USB
  cable, nothing to install. Pairing by a rotating four-digit code, trusted phones and
  permissions (play only / play and control) in **Settings → Remote**. Phone notes record like
  the computer keyboard's; knobs and XY axes map through MIDI Learn (XY and tilt per track);
  several phones play at once, each on its own track, with players' names on the tracks.
  On a computer with several networks, the address in the link and QR is chosen
  automatically (USB, then Wi-Fi, then Ethernet) or by hand, in Settings → Remote or with a
  click on another address in Connect phone; the link opens in the browser or copies with a
  click.
  Pads' **Repeat** (1/4 … 1/32T, triplets included) plays rolls like a hardware pad controller:
  sliding a held pad up or down changes its rate in time, and on an MPE track sliding sideways
  bends the repeated note; the pad shows its rate and bend.
- **Nota Remote in Nota's theme**: the phone wears the colour theme Nota wears and follows
  every change live (including Follow system); **Follow phone** (⋯ → Theme) wears the
  In dark mode / In light mode themes by the phone's own scheme. Its screens follow the
  style guide the desktop wears — the corner scale, one typeface with tabular figures,
  orange solid for what is live and a soft tint for what is picked (Nota's chosen accent),
  values on Macros and XY in the track's colour, semantic mute / solo / arm colours,
  sentence-case labels — and a returning phone paints in its last theme at once. A user
  skin's typeface (when the phone has it) and corner roundness reach the phone too.
- **Nota Remote Scenes shows clip contents**: each filled cell has the clip's name and
  length and a preview of what is in it — notes as a small piano roll, audio as a
  waveform — in the clip's colour, updated within a second of an edit and growing while a
  take records. The scene launch buttons, track names, Stop and Stop All stay pinned at the
  grid's edges while the clips scroll. Group tracks appear as on the desktop: tap the name to
  fold or unfold (shared with the Mixer); a group's slot reads "n of m" with a bar per
  track and launches them all, and its Stop stops them all. ⋯ → **Session grid** turns the
  grid: **As in Nota** (the default — it turns with the desktop's Session grid), **Scenes down**
  or **Scenes across**, kept per phone (Nota NX on the Switch has the same choice). Press and hold a
  queued clip, group slot or scene to cancel its launch; a queued scene blinks like a queued clip.
  The slot or scene selected in Nota (by the mouse or a hardware controller) is outlined, and
  the header shows what a controller's knobs are on; a phone following Nota's selection turns
  its Macros screen to the controller's device (#929).
- **Nota Remote Macros — a controller surface with an LED display**: Track ◀ ▶ and Device ◀ ▶
  buttons walk the tracks and each track's chain (MIDI effects, instrument, audio effects), and
  page buttons walk the device's controller pages — the same eight knobs a MIDI controller's
  knobs show; with "Follow Nota's selection" on, the phone and the controller move together. Above
  the knobs a 128 × 48 dot-matrix display shows a picture of the page — filter curves over the
  live spectrum, envelopes, oscillators, LFOs, EQ and dynamics curves, Reverb's tail with your
  audio's measured tail, delay taps, modulation sweeps, notes for MIDI effects — for every
  built-in device (plug-ins and racks show their knobs as bars), with all eight knobs on a line under
  it; turning a knob puts its name and value, in the units of the device's card, on the top row.
  A Drum Rack's **Pad** page shows the wave of the pad played last with its playhead, and its eight
  knobs turn that pad. Each track has an entry before its devices, with volume, pan and sends: an audio
  track shows the wave of the clip that plays, a group the sound of its tracks. Groups are in the
  track list. Nota renders the dots and sends them, so every client shows the
  same picture. **Follow** (per phone) makes Macros go wherever the controller goes; on its side
  the phone lines the knobs up in one row under a larger display, and the display opens full
  screen.
- **Nota Remote Controller — play and turn knobs at once**: the LED display and eight knobs of Macros with
  **Keys**, **Pads**, **Scale** or **Chords** under them, every finger on its own note, pad, knob or wheel. Device
  and page steppers, octave or bank steps, pitch and modulation wheels and sustain, recorded into the take and let go
  when the track changes or the phone disconnects. The layout fits phones upright and on their side; a tablet shows keys and
  pads together, each with its own octave or bank buttons; a button hides the list of screens, and a track with no instrument shows larger knobs. The
  tabs are **Controller**, **Scenes** and **Mixer**; the other screens are in the **⋯** menu with the settings.
- **Nota Remote Keys — Expressive**: on a track whose instrument takes MPE, the phone's
  Keyboard and Scale modes can keep each finger on the note it struck: sliding sideways bends
  it (a key's width is its pitch step), the height on the key is its slide, and a screen that
  reports touch force sends pressure.
- **Gamepad input (macOS)** — a connected controller (Xbox / DualShock / DualSense /
  Switch Pro / 8BitDo) acts as a small keyboard: the face buttons and bumpers/triggers play
  notes, the D-pad shifts octave and velocity. Notes travel the same path as typed ones
  (live play, recording, roll highlighting); unplugging releases held notes. Enable and
  monitor controllers in Preferences → Gamepads (hot-plug aware).
  - **Any button can be mapped instead** through MIDI Learn — a mapped button drives that
    control and stops playing its note, while the rest of the pad keeps the layout above,
    so one controller both plays and mixes. Nothing is reserved: mapping the D-pad takes
    it over from octave/velocity. Mappings match on the control, not the pad slot, so a
    replug does not break them.
  - **Sticks and triggers map as continuous controls** — both stick axes on each stick
    plus the two trigger travels, so a pad can sweep a filter or ride a fader, not just
    switch things. They play no notes and do nothing until mapped. Sticks are bipolar and
    rest centred (a deadzone keeps a worn stick from drifting a mapped parameter);
    triggers are unipolar and rest at zero.
- **Highlighting** of the pressed key on the roll's keyboard and as a bar along its row.
- **Audio→MIDI** (right-click an audio clip → Convert). With the **basic-pitch** AI model
  installed (Settings → Downloads → AI Models), Melody and Harmony use it instead: every note,
  chords included, with velocities from the playing; Melody keeps the strongest note where notes
  overlap. Without the model the Convert menu leaves Melody and Harmony out and offers the
  model instead (the DSP converters below stay for the AI tools).
  - **Convert Melody** — monophonic pitch detection (YIN) → a new Nota Volt track.
  - **Convert Harmony** — polyphonic (STFT + spectral peak picking) → chords: overtones,
    chorus shimmer and slight detune don't add stray notes, held chords stay whole, and
    notes start on the audio's attacks.
  - **Convert Drums** — hit detection + kick/snare/hat classification → a 3-pad kit and a
    MIDI pattern.
  - **Slice to New MIDI Track** — slices the audio at transients (or into 16 beats) across
    the pads of a new Drum Rack, plus a MIDI clip.
- **MIDI effects** — see [Built-in devices](#built-in-devices).

---

## Audio: recording, clips, warp

- **Recording** from an input (microphone, line, interface) onto an audio track, with
  monitoring (in/auto/off). The input is any input of the device alone (**In 3** — mono,
  centred) or a stereo pair (**In 3/4**), named as the device names them; new tracks take
  In 1. MCP `list_audio_inputs`, `set_track_input`, `get_track_input`.
- **MIDI input per instrument track**: All inputs (every device, the computer keyboard,
  gamepad and Nota Remote) or one MIDI device, and a channel (all or 1–16) — or **Ports and
  channels…**: any set of channels on as many ports as you like (two keyboards on one
  instrument, zones 3, 7 and 11 of one controller), each port's channels apart from another's.
  The track records exactly what it plays; taking a port or channel off ends the notes and pedal
  held on it, and only those; the same key on two listed ports sounds once. A port that isn't
  connected keeps its place by name. Every armed instrument track records its own MIDI clip in
  one take. Nota listens to 16 MIDI inputs; one past that isn't connected and Settings → MIDI
  says so. MCP `set_track_midi_input`, `get_track_midi_input` (with port lists).
- **Several tracks in one pass**: Record records every armed audio track, each its own input,
  aligned, one undo step; a mono input records a mono file.
- **Inputs setup** (Settings → Inputs): switch inputs off and name inputs and stereo
  pairs per device; track input menus follow.
- **Session performance into the Arrangement**: every Arrangement take also writes the Session
  clips that play during it onto their tracks, from the beat each really started (after launch
  quantize) to the beat it stopped — launched by hand, a scene, a follow action, Nota Remote or a
  controller — and shows them on the Arrangement as they grow. A looping slot repeats for as
  long as it played (an instrument slot as one clip, an audio slot as one clip per repetition);
  only the played spans replace a track's clips.
  Notes played on an armed instrument track over its slot join that clip; a scene tempo goes to
  the master Tempo lane when the project has none. The take is one undo step, and ⌘. drops it.
  Record with nothing armed while a Session clip plays records the performance alone.
- **Several Session slots in one take**: while a Session take records, launching an empty
  slot on another armed track (audio or MIDI) records into it too, each from its own input;
  clicking a recording slot stops it alone, the toolbar's stop ends them all. MCP
  `stop_session_record_slot`.
- **Take lanes**: an Arrangement audio recording with the loop on keeps every pass. The
  header shows a disclosure and the take count; open it for one row per take (**Take 1**,
  **Take 2**, …), folded until you do. What plays is the comp, the track's own row — after
  recording, the newest pass at every point. Drag across a take to use that section (the
  snap grid; ⌥ bypasses it). Right-click a lane for **Use whole take**, **Delete take**
  (what plays stays) or **Flatten takes** (the comp becomes one clip and those takes go).
  Each is one undo step. Takes are saved with the project. One pass, the loop off, MIDI
  and Session slots stay a single clip.
- **Audio clips as samples** — drag an arrangement clip onto a track with a Sampler, Nota
  Grain, Drum Rack (next free pad) or Instrument Rack, or anywhere a sample goes (a pad, a
  Rhythm voice, a Session slot); hovering an instrument track opens its devices. The sample
  is the part of the clip you hear; the clip stays put.
- **Recording from an internal bus** (a group, return or master output into a new audio
  track) — dropped frames are padded with silence, so there is no cumulative drift.
- **Import** of audio files by drag and drop: WAV / AIFF / FLAC / MP3.
- **Audio clip**: start and end, waveform drawing, trimming, split, fade in/out, clip
  gain. Changing the length shows the material actually being revealed or hidden. The
  waveform (lanes and clip editor) is an anti-aliased peak outline around its RMS body,
  resolved to device pixels at every zoom; the lanes can draw **Solid** or **Bars** instead
  (Settings → Appearance → Waveform).
- **Reverse** (clip editor ▸ DIRECTION, or the clip's context menu): plays the clip
  backwards without touching the file, so it costs nothing to toggle and composes with
  gain, pitch and warp. The arrangement lane and the clip editor both draw it the way it
  sounds — the editor mirrors the whole view (brackets, warp markers, BPM chips, grid and
  cursor included) so the screen reads left-to-right in playing order — and trims and
  splits mirror, so the audible head and tail follow the edit.
- **ADSR per audio clip**: attack, decay, sustain and release shape the clip's level in
  played time. Every audio clip in the arrangement carries three handles, shown on hover or
  selection — attack and release squares at the top corners, a decay/sustain dot — and the
  clip editor has the same handles over the waveform, with **ADSR** picked in the envelope list,
  plus Attack / Decay / Sustain / Release sliders. The waveform is drawn the way it sounds, ADSR
  and Volume envelope included, live while you drag, with the untouched sample pale behind it. By default the
  sample plays its full length at full level; double-click a handle to reset its stage.
  ⌥-drag a stage's line to bend it into a curve, or set **Curve** beside its slider in the
  side panel; double-click the curve to straighten it.
  Editing in either place updates the other, each edit is one undo step, split keeps the
  attack on the left piece and the release on the right, and — unless Settings → Editing →
  **Fade audio clips when splitting** is off — also writes a 4 ms fade at the cut (release on
  the left, attack on the right) so the cut does not click. Drag those corner handles to make
  it longer or shorter. **Fade at splits** (command palette, or an audio clip's menu; no
  shortcut) writes that fade onto a join where the selected clips already touch, without
  shortening a longer one, in one undo step. MIDI clips are left alone. The shape is saved
  with the project.
- **Locate** (right-click an audio clip, in the arrangement or a Session slot): **In
  browser** opens the Files tab at the file the clip was made from (the tree when it is in a
  sample folder, else the browse view); **In Finder** (In Explorer / In file manager) reveals
  it, or the project's own copy when the source is unknown (a recording) or gone. While an
  audio clip is selected, its file is marked in the Files list whenever its folder is open.
  Projects keep each clip's source path, so this works after reopening.
- **Separate Stems** (right-click an audio clip): the **htdemucs** AI model (Demucs v4)
  splits the clip into Drums, Bass, Other and Vocals — a group of four audio tracks under the
  clip's track. Each stem clip copies the original's shape exactly (region, warp markers, trim,
  reverse, envelopes, ADSR) over a stem file as long as the source, so it lines up sample for
  sample; the original clip is switched off. One undo step; runs locally (about a third of the
  clip's length on Apple Silicon) behind a progress dialog with Cancel; clips up to 10 minutes.
  The first use offers to download the model.
- **Generate audio** (#1527, specs/152; toolbar key, View → Generate audio, palette) — a panel on the
  right that makes a **Loop**, a **Melody** or a **Vocal** from a description with an AI model on this
  computer. Length in bars (1–8, vocals 8–32) or the selection; tempo and key from the project or
  its own; 1, 2 or 4 variations; lyrics with section marks and a language for vocals.
  **Suggestions** add words by group, with 107 genres to search. Each result is cut to whole bars
  from a downbeat, checked for its real tempo (half and double time too) and warped with ordinary markers
  on the bar lines; the notes of melodies and vocals are checked against the key and transposed
  only when they clearly do not fit. **Voice only** separates the voice with htdemucs. A
  placeholder shows progress, Cancel leaves the project as it was, and the first variation lands as one
  undo step. The others play in time with the project, replace it, or drag to a track or Session slot.
  Files go to the Generated folder of the samples folder, each with how it was made beside it.
- **Warp / time-stretch**: **Complex** and **Complex Pro** modes (the latter with formant
  preservation, correct even when the sample rate and the device rate differ), plus
  transient detection. Trim brackets, warp markers and envelope points snap to the clip
  editors' snap grid. Warping runs in the background (the track shows "Processing…" and a
  re-warped clip plays its previous version until the new one is ready), so long files
  don't stall the app. The clip editor redraws the visible waveform at screen resolution.
  In-memory clips show individual samples at high zoom. Streamed clips use the waveform
  overview prepared during decode so drawing does not wait for disk reads. The ruler follows
  the clip's arrangement position in bars or time and shows finer divisions as you zoom.
  Click or drag the ruler, or drag the playhead line, to move the playhead (snapped on a
  warped clip, ⌥ free). The playhead shows while stopped too.
  - **Tempo** next to the Warp switch: the tempo the audio was recorded at — drag it or type
    it; **÷2** / **×2** fix a half- or double-time detection. Warp markers keep their relative
    timing; on an unwarped clip a tempo turns Warp on. One undo step each.
  - Dragging a warp marker (or a segment's BPM chip) stretches the waveform live; the clip is
    re-warped once on release, and Esc during the drag puts it back.
- **Audio clip editor tools**: the same palette as the piano roll with **Select**, **Draw**
  (a warp marker in Sample, an envelope point in Envelope), **Line** (a Line / Curve / Steps
  ramp on the envelope; from a clip edge on Volume it is a fade), **Erase** (envelope points
  and warp markers) and **Split** (splits an arrangement clip at the click). Envelope
  segments bend by dragging the line between two points. A point, bend or Line is heard
  while you drag it, in MIDI clip envelopes too, and the held point shows its value.
  In both editors several points are selected with a frame, ⇧-click or ⌘-click and move
  together, by dragging or with the arrow keys; the group stops as a whole at the clip's edges
  and the value range. The frame's handles stretch time, scale values (a volume in dB or
  linearly) and tilt, and the side panel's **Transform** section does the same by typed or dragged
  amounts around a chosen anchor, with Reverse time and Flip values. ⇧-drag selects a stretch of
  time: it moves up or down, transforms or resets (**Reset range**) while the line outside stays.
  Points and stretches of time are cut, copied, pasted (replacing, or between the points that
  are there) and duplicated, also between clips and kinds of envelope.
  A **Shapes** section puts in a ramp, sine, triangle, square or ADSR, repeated and between chosen
  values, with a preview, in place of the points there or combined with them.
  **Clean up** smooths and thins an envelope with too many points, with a preview and a count.
  All of it is in the command palette too, and can be given keys.
  A **Points** section reads and sets their position, value, line (straight, curve, step) and bend.
  **Reset** clears one envelope, or all of the clip's, an audio clip's ADSR included.
- **Changing the sample rate** does not break third-party plugins or warped clips — the
  caches are rebuilt once when the rate changes.

---

## Automation

- **Automation lanes** on tracks and returns, with curved segments (Alt+drag) and points
  (double-click to add, double-click a point to remove). A track lane drives Volume, Pan, the send
  to one return (it stays with that return when another is deleted) or a
  device parameter. A return's lane (Volume, Pan or a
  device on its chain) is edited in its footer row. The Master row's lane drives the master's
  Volume, Tempo, Pan or a parameter of a device on the master chain.
- **Move a selected automation range**: drag inside a ⇧-dragged range to raise or lower all
  its values together, heard as you drag (⇧ fine, Escape cancels, stepped parameters by
  whole levels).
- **MIDI controller automation** (#69) — on an instrument track the target picker's **MIDI
  controllers** submenu offers Sustain, Mod wheel, Pitch wheel, Channel pressure, Expression,
  Breath and every other CC; the lane sends that controller to the instrument (built-in or
  plug-in) while the song plays, across clips. Pedals are drawn Off / On, the wheel −1…+1.
  Where the lane has points it wins over the clips' data for that controller, and the piano
  roll's controller lane says "Track automation overrides this lane". With Record engaged,
  moving that controller on the hardware writes the lane (latched until stop), and the take
  leaves it out of the clip. Saved with the project.
- **Automation mode** (⌘⇧A): every track shows its lane over the clips; the first time it
  opens, each track that already has automation shows its first automated parameter.
- **Per-track lanes** — a track, group or return with automation gets an automation key in
  its header; a click shows or hides that track's lane alone, the other rows keep their clips
  editable. The toolbar toggle still means every track. Saved with the project.
- **Automation from any control** — right-click an automatable knob, fader, slider or switch
  (devices, mixer volume and pan) for **Show automation** (opens its lane in the Arrangement, or in Modular's timeline),
  **Re-enable automation** (while overridden), **Reset to default** and **Delete automation**,
  above the Controller submenu. An automated control wears a small orange dot, an overridden
  one a hollow grey ring.
- **Draw mode** (the `A` key): drawn automation changes the device parameter in real time,
  and the whole drag is one undo step.
- **The lane follows focus** — touch any knob or fader on any device (built-in, plugin, or
  mixer) and the automation lane switches to that parameter.
- **Already-automated parameters are highlighted** in the target picker (a dot, and
  they sort to the top of the list).
- **Selection and paste**: shift-select a range, Cmd/Ctrl+D to duplicate, and paste that
  does not leave redundant points behind.
- **Recording** automation: there are no record modes — lanes always play back, and with
  the transport **Record** button engaged, moving a control writes that parameter's lane.
  A mouse gesture stops writing on release; a hardware control (MIDI knob, fader, gamepad
  stick or trigger) latches and keeps writing until the transport stops.
- **Stable across device moves** — reordering or removing effects keeps every lane on its own
  device and parameter; removing a device removes its automation.
- **Overriding** — touch an automated parameter while not recording and the lane hands
  control to you: the lane draws dimmed and the header key's glyph turns orange. The lit
  toolbar chip **Re-enable automation** (always shown while anything is overridden, with the
  count in its tooltip) gives every lane back; a control's menu or the lane's target pill
  gives back just that one.
- **Reading** during playback and scrubbing (volume and pan controls follow the automation).
- **Master pan**: a pan knob on the Mixer's master strip, after the master devices and before
  the master fader, in the project pan law with the centre at 0 dB; automatable like a
  track's, saved with the project.
- **MIDI Learn** — the MIDI button in the top right enters learn mode: mappable controls
  light up, and a click plus a move on the controller creates the binding. Mappable
  targets cover every built-in instrument, effect and MIDI FX parameter (switches, ADSR
  and filter included), track volume/pan/mute/solo, the master, the transport, rack
  macros, and chain and Drum Rack pad mute/solo. Saved with the project.
  - **The Map tab** in the browser (specs/154) lists the mappings under the transport and master,
    each track in its colour, the Session, user tools and any missing track. A row shows the source
    with an icon for its type, the parameter and its device; names and colours follow the project.
    The output range is a two-ended bar whose slope shows the direction, with percentages to drag
    or type, **Invert** and delete. It adapts to the browser's width down to the smallest.
  - **Session launch buttons** (#601, specs/108) — each slot's launch button (an empty slot's
    stop / record button) and each scene's launch button are learnable, so a pad or a button
    launches that clip or scene with the Session view showing or not. A pad does what a click
    does: the clip launches with the pad's velocity (scaled by the clip's velocity amount) and
    letting go stops a Gate / Repeat clip; an empty slot records on an armed track or stops the
    track; a recording slot stops its take. A mapping keeps its grid position (track and row);
    the Map tab names it *Launch · track · scene*.
  - Sources are a **CC**, a **MIDI note**, or a **gamepad button, stick or trigger**
    (macOS) — all of them share one mapping table. A button is momentary: it fires a
    toggle target once on press, and holds a continuous one at the top of its range until
    released. A stick or trigger drives a continuous target over its whole travel, and
    fires a toggle target once as it crosses the half-way point.
- **Controller auto-mapping** (#100) — a recognised controller works on plug-in, with no
  MIDI Learn: a profile (port name and MIDI identity) maps its transport buttons, faders (a bank
  of eight tracks, marked in the Arrangement and the Mixer, shifted by its bank buttons) and
  LEDs; its track buttons select the previous / next track in every view (the bank follows); extra buttons can run any Nota command (undo, redo, save, metronome, tap
  tempo, quantize); a control's right-click menu shows which hardware control drives it and
  can unbind it or bind another one by name; in the Session the jog wheel / buttons walk the clips
  and launch or stop the selected one; keys and pads keep playing; an explicit MIDI Learn
  mapping wins. Profiles
  ship for the Arturia MiniLab 3 and KeyLab Essential 61 mk3, the Novation Launchkey MK3, the Behringer
  X-Touch Mini and any Mackie Control surface; your own JSON profiles live in the
  `controllers` data folder, or **Set up…** learns one control by control (encoder type,
  14-bit and NRPN detected).
  - **MiniLab 3** maps eight knobs and four faders in the DAW program (Shift + Pad 3,
    channel 1). Turn the large encoder to jog while stopped or move between Session rows.
    Hold Shift and turn to select tracks. Keys and pads stay playable. Choose Mackie in
    Arturia MIDI Control Center for transport on the separate MCU/HUI input (MIDIIN3 with
    the generic Windows driver). With Shift released, bank A shows Loop in amber on pad 4,
    Stop in white on pad 5, Play in green on pad 6 and Record in red on pad 7. These
    temporary colors follow Nota through the main MIDI output. The OLED shows the selected
    track and device. Move a knob or fader to see its parameter and current percentage.
    After 1.5 seconds the screen returns to the track and device.
  - **Edit mapping…** (#973) on a controller with a profile lists every function by group with
    the control it is on: click one (or Enter), press a control, Finish. A control another
    function has is moved only after **Move here**; a function can be cleared or put back;
    **+ Command…** puts any palette command on a spare button; moving a control while nothing
    listens highlights what it does; *Unassigned only* walks the gaps. Changes to a shipped
    profile are saved as your own copy (init and LEDs kept) — **Back to shipped profile**
    removes it; **Learn everything again** runs the step-by-step walk pre-filled with the
    current controls.
  - **Knobs follow the selected device** (else the track's instrument, else its first
    device), page by page — pages for every built-in device, rack macros, devices inside
    racks, plug-in parameters in order; the card numbers the knobs and shows the page.
    **Edit controller pages…** on a device edits a type's pages (kept for you and in the
    project). Knob modes Device / Volume / Pan / Send A, B, … from the controller or the chip in
    the top bar.
  - **The focus in view** (#929): the controller chip in the top bar reads *track · device ·
    page* (or the mode and its bank of tracks) in every view, the focused device's card carries
    a **Controller** tag, and **Show device** on the chip opens it. **Next / Previous device**
    (commands, controller buttons, keys) walk the track's chain — MIDI effects, instrument,
    audio effects, a rack as one device.
  - **Pickup** (soft takeover, per controller): a control takes over a value only when it
    reaches it; a rail under the control shows where the hardware is until then.
  - **Mackie Control and HUI** surfaces: strips (motor fader with touch, V-pot and ring,
    Rec / Solo / Mute / Select, names on the scribble strips, meters), master fader, transport,
    bank / channel, jog and the time display, with feedback by difference. Any port can be
    forced to Mackie Control or HUI in Preferences → MIDI → Controllers.
  - MCP: `list_controllers`, `set_controller`, `list_controller_profiles`,
    `reload_controller_profiles`, `get_controller_focus`, `step_controller_device`,
    `get_session_selection` (and `controller_inject` /
    `controller_sent` with `NOTA_CONTROLLER_TEST=1`).

---

## Built-in devices

Every built-in device uses the same 700×260 shell with a shared header: on/bypass dot,
name, subtitle, preset picker (its panel has search, categories, starred favorites and your own
presets, tries presets while it stays open and goes **Back to** the sound you started from; a device
with 16 presets or fewer gets a small list; **Init** returns to every default; the loaded preset's name
stays with the device, saved with the project, and shows " *" once a sound parameter changes),
**A/B comparison** (parameter snapshots), stereo meter,
voice count (on synths), move arrows, delete, and the ⠿ drag handle. All support factory
and user presets, automation, persistence and cloning. Instrument cards (built-in, racks
and hosted plug-ins) have the same on/off switch as effects: off silences the instrument
(after a one-block fade it isn't rendered at all) while the MIDI effects before it and the
audio effects after it keep running and keep their settings; saved with the project.

### Instruments
- **Envelopes (built-in instruments)** — one envelope graph across Volt, Aurora, Operator, Bass,
  Physical, Sampler, Mosaic, Consort, Monolith, Pentad and Twin: drag the breakpoints, bend the
  decay and release by their diamonds, Lin / Exp per envelope, a held sustain zone with its level,
  a segment bar, one time scale per card and a dot on the sounding voice.
- **Filter graph (built-in instruments)** — one filter response view across Volt, Aurora,
  Operator, Bass, Consort, Pentad, Monolith, Sampler, Mosaic and Twin: the post-filter spectrum
  behind the curve, a hover marker with frequency, note and gain, and the cutoff lit on the axis.
- **Nota Synth** — *no longer offered for new tracks: Nota Volt covers it and carries its
  presets (specs/026); saved tracks still load and play.* Subtractive synthesizer (the basic one): one oscillator
  (Saw/Square/Triangle/Sine) with pulse width, detune, octave and a 1/2/4/7-voice unison
  stack with stereo spread; ADSR; a filter with type Off/LP/HP/BP, resonance and an
  Env → Cutoff amount; voice modes Poly 16 / Mono / Legato with glide, pan and Vel→Vol.
  Osc · Env · Filter tabs with draggable envelope and filter graphs. Two sizes (L 700 /
  S 260, S by default): S is the draggable filter curve over Cutoff · Reso · Attack ·
  Release; the size is saved with the project. 25 factory presets.
- **Nota Sampler** — sampler (one-shot and loop: Off / Fwd / Ping / Rev), configurable
  polyphonic voice limit (Poly 1–16 / Mono / Choke), Glide (legato in Mono), loop crossfade,
  sample Gain, **Vel → Start**, **Random Start**, pitch Keytrack, **Pitch Bend** (0–24 st) and **Mod Wheel** (`Whl → LFO`, `Whl → Cut`), **Sustain pedal (CC64)**, **Aftertouch & MPE** (per-note Bend, Pressure → Cutoff/Level, Slide → Cutoff), **12 / 24 dB/oct** filter (**LP / HP / BP / Notch**) with **Drive**, Keytrack, **Vel → Cutoff**, and dedicated **Filter ADSR**, **LFO** (Sine / Tri / Saw / Sqr / S&H, free Hz or tempo-synced divisions, Retrig → Pitch, Cutoff, Volume, Pan), **Pitch env** (Attack, Decay, ±48 st Amount), **Spread**, **Pan rnd**, Vel→Vol, Output; Sample · Pitch · Env · Filter · Mod tabs + **Wheels** strip over a zoomable waveform, a
  clickable keyboard for the root, a draggable envelope and a draggable filter response, with
  Snap to zero, Trim silence and Detect from file name; 100 factory presets; MCP
  `get_device_state` / `set_device_params`. **Slice** marks up to 64 stereo regions by transients,
  beats, equal regions or manual cuts with **Fade in** / **Fade out** envelopes, **Trigger** /
  **Gate** / **Thru** playback policies, per-slice **Off** / **Fwd** / **Ping** loops, MIDI
  clip export and **Drum Rack** pad conversion. **Stretch** decouples pitch from duration and
  **Sync** follows the tempo map across five warp algorithms (**Complex**, **Complex Pro**
  with **Formant** shift, **Beats**, **Tones**, **Texture**) and editable **Warp markers**
  (imported when dropping warped Arrangement clips), up to four simultaneous voices. User
  presets and projects save the source, warp map and slice map.
- **Nota Grain** — granular sampler: a read Position that Scans through the file, Freezes
  or follows the keyboard, grains of a chosen size, density and window shape (Hann /
  Gauss / Tukey / Tri) sprayed around it, coarse/fine pitch, per-grain position, pitch and
  pan variation, stereo spread, **Dry/Wet** against the sample itself, an LP/HP/BP filter
  and an amp envelope. The card draws the sample with the live grain cloud on it (drag to
  move Position). Drop a sample from the browser to replace the built-in pad; a **ROOT**
  control (Pitch tab) sets the key that plays it at its recorded pitch, taken from a note in
  the file name ("Pad_F#3.wav") or C4. 101 factory
  presets in nine folders; every preset outside Basics brings its own source (29 synthesized
  on first use — choir, strings, bells, kalimba, a drum break, an arpeggio, ocean, radio …),
  while Basics shape whatever sample is loaded.
- **Nota Volt** — the default instrument. Subtractive synth, two paths: two oscillators
  (saw/square/triangle/sine, a Shape knob that morphs toward the next wave, pulse width) and
  noise, each routed to one of two filters (LP/HP/BP/Notch, 12/24 dB, with Filter 1 able to
  feed Filter 2, a drive in front of both) and its own amp; amp and filter envelopes, two
  LFOs (shapes, depth, fade-in, tempo sync) that the mod wheel can open onto the cutoffs
  (Wheel → LFO), a dedicated vibrato that can ride the mod wheel, a 7×6 modulation matrix,
  8 macros over 12 destinations, unison (one detuned partner, or a 2/4/7-voice stack with
  stereo spread), output drive, glide, oscillator start phase, pitch-bend (±2/±5/±12) and
  modulation wheels, VEL→AMP, VEL→FILTER, Poly/Mono/Legato (Mono falls back to a held key).
  The card comes in two sizes, switched in its header: L, the full 700 × 260 editor, and S, a
  260 × 260 mini card (Filter 1's response, Cutoff · Reso · Attack · Release).
  101 factory presets: its own 25 plus the Nota Synth and Nota Bass libraries.
- **Nota Aurora** — wavetable synth: two wavetable oscillators (16 frames per bank, warp
  Off/Sync/Bend/PWM/Fold) plus a sub oscillator and a stereo unison stack (voices, detune
  in cents, spread), two filters (LP/HP/BP/Notch/Morph, 12/24 dB) with per-source routing,
  two envelopes, two tempo-syncable LFOs, an 8×7 mod matrix, 8 macros over 12
  destinations, pitch-bend (±2/±5/±12) and modulation wheels, output pan, a switchable FX
  chain (drive Tube/Tape/Fold with tone · chorus 1×/2×/4× · reverb Room/Hall/Plate with
  size), Mono/Poly. Both oscillators sit side by side on the Osc tab, each with its own
  table window. **Custom wavetables**: drop a WAV, FLAC or MP3 on an oscillator, or pick
  **Import…** in its table drop-down. A wavetable file keeps up to 256 frames, a short file
  becomes one cycle, and a recording is cut into 16 frames. Tables are band-limited, are
  saved inside the project and in user presets, and the window follows the position each
  note plays. 101 factory presets.
- **Nota Operator** — FM synth: 4 operators (wave, coarse ratio, semitone offset, fine
  detune, level and their own ADSR each), 11 algorithms with interactive diagrams and
  drag-to-reroute, feedback, a live harmonic spectrum, an LP/HP/BP filter with keyboard
  tracking, pitch-bend (±2/±5/±12) and modulation wheels, VEL→FM, VEL→LEVEL, KEY→LEVEL,
  Glide, Mono.
- **Nota Pendulum** — a "pendulum" sequencer: swinging balls generate notes, with swing
  curves (Linear/Pendulum/Ease/Bounce), bipolar Rate, a held chord, Scale, Hold, First
  Note, Reset, Humanize and Pan Spread. The card draws one lane per ball from the engine's
  telemetry (direction, the wall it strikes, the time to the next one) over a bar strip of
  the generated notes; 100 factory presets; MCP `get_device_state` / `set_device_params`.
- **Nota Bass** — *no longer offered for new tracks: Nota Volt covers it and carries its
  presets (specs/026); saved tracks still load and play.* Mono-first bass synth: a morphing oscillator (sine → tri → saw → pulse,
  pulse width), a sub oscillator (sine/square/tri, −1/−2 oct), a filter (LP/HP/BP/Notch,
  12/24 dB) with pre-drive, its own envelope, key tracking and LFO, amp envelope, LFO to
  cutoff and pitch, unison, output drive and pan, glide, Legato, pitch-bend (±2/±5/±12)
  and mod wheels (the wheel opens the LFO onto the cutoff), VEL→AMP, VEL→FILTER,
  Mono/Poly. 25 factory presets.
- **Nota Physical** — modal percussion: a mallet (stiffness, strike noise, colour) and a
  filtered noise burst with its own ADSR and envelope → filter strike one or two tuned
  resonator banks (Beam / Marimba / String / Membrane / Plate / Pipe partial series with
  decay, material, brightness, inharmonicity, ratio, hit position and tune), in series
  (1→2) or parallel (1+2) with a Res 1 / Res 2 mix; the partials drawn as the engine tunes
  them (drag for ratio and brightness), Poly (8 voices) / Mono, tune, fine, note-off
  damping, volume and pan. 100 factory presets. MCP: `get_device_state`.
- **Nota Flux** — vector-morphing analog synth: an XY pad with four "timbre worlds"
  (WARM/GLASS/MOOG/GRAIN) whose resonance, drive and unison the vector blends, **React**
  (sidechain modulation from another track: Filter/Pitch/Space/Vector, with a live scope of
  its envelope, transients and tilt, and transients per bar), 5 macro knobs
  (Age/Motion/Filter/Env/Space), glide, tune and volume. 100 factory presets.
- **Nota Rhythm** — drum machine: 8 voices (analog and FM kick, noise snare, metallic
  hats, clap, rim, tom, perc), a 16-step sequencer (locked to the transport), 4 pattern
  banks (A–D, copy / clear; the bank is an automatable **Bank** parameter, read at each step,
  so an arrangement lane, MIDI learn or a macro switches patterns in the song — at the next
  step or at the pattern start, per **Bank Switch**), accents, quiet steps, per-step velocity, Swing/Humanize, a
  **Glue** bus compressor, and a per-voice **Sample** mode (load your own one-shot, with a
  Start / Length region and Reverse). The 700 × 260 card: kit list, an interactive hit
  contour or sample region, Perform rail (Swing, Humanize, Accent, Volume, Glue), a full-width step strip with
  a velocity lane. Each voice has its own **FX** chain of built-in effects (the voice's FX
  tab). Its kits are the 25 factory drum kits it shares with the Drum Rack — samples and
  per-voice effects — from the card's kit picker or the browser. Eight **macros** (the
  centre panel's MACRO mode) drive voice params and the voices' effects; each kit loads with
  its own. MCP `get_rhythm`,
  `set_rhythm_pattern` (text rows), `set_rhythm_voice`, `set_rhythm_perform`,
  `copy_rhythm_bank`, `audition_rhythm_voice`, `get_rhythm_voice_fx` / `add_rhythm_voice_fx` /
  `set_rhythm_voice_fx`, `add_rhythm_kit_track`, `get_rhythm_macros` / `set_rhythm_macro` /
  `map_rhythm_macro` / `unmap_rhythm_macro`.
- **Nota Pentad** — 5-voice analog poly in the Prophet-5 mould: Osc A (saw + pulse, hard
  sync) and Osc B (saw + triangle + pulse, Lo-Freq, keyboard off), noise, a 24 dB/oct
  resonant filter that self-oscillates and tracks the keyboard, two analog-curve ADSRs,
  **Poly-Mod** (filter envelope and Osc B at audio rate → Osc A freq / PW / cutoff),
  Wheel-Mod (LFO ↔ noise), 5/10/16 voices, round-robin or oldest-note stealing,
  Poly/Unison/Mono, poly unison stacks, glide, the Release switch, and **Vintage Drift**
  (seeded per-voice spread — a render is identical for the same seed, so freezing is
  exact). 101 factory presets.
- **Nota Twin** — morphing analog poly, 4–12 voices: every sound control has a **side A and a
  side B**, and **Morph** sweeps the whole sound between them, effects and modulation depths
  included. Two oscillators running triangle → saw → square with a Metal folder, sync and FM;
  noise; a Steiner-style multimode filter and a 12 / 24 dB ladder in series or parallel; Brute
  feedback and drive; three envelopes, three LFOs (per voice or global); Poly / Mono / Legato /
  Unison, glide, seeded drift. Poly aftertouch and MPE per note (pressure routed to Morph
  morphs only that note), an X · Y · Z expression pad. A 64-route matrix per part as a source ×
  destination grid (29 sources incl. 8 macros and Random → Morph, pitch, vibrato or any
  control), a depth per side. Per
  part: Mod FX (chorus / flanger / phaser / ensemble), Delay and Reverb. Own sequencer, played from a held key
  or locked to the transport (8 patterns × 64 steps of up to six notes, tie, swing, transpose, latch, step record, four motion
  lanes, **To clip**) and arpeggiator (six modes, 1–4 octaves, hold). **Split / Layer**: Lower
  and Upper parts sharing the voices (2 + 10 … 10 + 2), a learnable split key, per-part octave,
  volume and pan; **Parts** copies, swaps or loads a factory or saved sound into one part. The A / B
  switch picks the side knobs, automation and MIDI learn write to; **A → B**, **B → A**,
  **Swap**. Card tabs Osc, Filter, Env, LFO, Matrix, FX, Seq, Voice; S size shows Morph, the
  pad and four knobs. 117 factory presets in 11 folders; MCP `get_device_state`, `set_twin_morph_side`,
  `copy_twin_side`, `copy_twin_part`, `set_twin_route`, `get_twin_pattern`, `set_twin_pattern`,
  `twin_pattern_to_clip`.
- **Nota Consort** — paraphonic semi-modular synth: four oscillators (tri / saw / square /
  pulse, sync 2→1 and 4→3), a mixer with noise, drive and a feedback-normalled EXT input, dual
  ladder filters (HP→LP series, LP/LP or HP/LP parallel stereo with spacing), two ADSRs,
  MONO / DUO / PARA paraphony or 16-voice true poly, per-oscillator glide (LCR / LCT / EXP),
  a six-shape LFO, a stereo bucket-brigade delay, a 16-step sequencer / arpeggiator with
  ratchets and ties, and a 12-cable patch bay over 42 points (matrix, jack strip or full-card
  overlay). Cables are parameters: saved, preset-able and automatable. 100 factory presets.
- **Nota Keys** — modelled electric piano: Tine, Suitcase, Reed and Clav models (a hammer
  pulse into tine + tone bar, reed or string modes). The PICKUP graph is the transfer curve the
  sound passes — drag for symmetry (X) and distance (Y), with H1–H8 bars and the bark readout;
  Clav shows its string and Upper / Both / Lower pickups. Hammer (hardness, vel → hardness,
  noise), resonator (decay, body, bright, key → bright), damper with release noise and a sustain
  pedal (button, automation or CC64), tune / age / stretch, 8 / 16 / 32 / 64 voices. FX tab:
  preamp (drive, bass, treble), mono or stereo-pan tremolo (free or tempo-synced), phaser,
  chorus, Suitcase / Combo / DI cabinet, volume and pan. Two sizes: L (Sound / FX tabs) and S
  (model, pickup, four knobs). 100 factory presets; MCP `get_device_state` / `set_device_params`.
- **Nota Mosaic** — multisample instrument: zones (a sample on a key × velocity rectangle with
  its root, fine tune, gain, pan, start / end and loop) in groups with a shared gain / tune and
  a round-robin (Sequential / Random / No repeat), key and velocity crossfades, exclusive groups
  (choke by `off_by`), release samples on key-up or pedal-up that get quieter the longer the
  key was held. Poly 16 / 32 / 64 / 128 (steals released, then the quietest, then the oldest
  voices with an adjustable fade; up to 1–4 strikes per key), Mono with glide, Choke; sustain
  pedal (CC64); MPE (bend with a set range, pressure → level, slide → cutoff); amp ADSR,
  LP / HP / BP filter with keytrack and env → cutoff, a velocity curve. Card tabs Zones (drag
  tiles and edges on the map, the keyboard plays, Attack / Release view), Sample, Groups,
  Pitch, Env, Filter, and a Voices rail; S size shows a mini map. Samples load into RAM in the
  background (notes silent until ready) and stay referenced, not copied — a project or preset
  on a computer without the pack offers to install it or to locate the folder. **SFZ import** for
  installed packs' SFZ programs and over MCP (`#include` / `#define`, Windows paths, CC articulations picked from the tab strip, an import
  report of what was ignored); **SoundFonts (SF2)**: a preset's zones play their samples straight
  from the `.sf2` (envelope and filter from the file, a searchable preset picker in the tab strip
  that leaves sounding notes ringing; SF3 and the file's modulators and LFOs aren't played), and
  every `.sf2` / `.sfz` in the Browser's sample folders appears both in the Files tree and as an
  instrument entry of its own that opens in Nota Mosaic — drag it to a new track, or drop the file
  on a Nota Mosaic card or from Explorer onto a track — and selecting one previews its first
  preset in Mosaic; a project whose file moved finds it by name there, or the card offers
  **Locate…**; **Create multisample** maps a folder by file names
  (`trombone_gb4.wav`, `_f_`, `_rr2`, `_rel`), checks the octave convention by pitch detection
  and lists gaps, duplicates and guessed notes (browser folder menu, or files dropped on the
  card). Installed sample packs become presets under Nota Mosaic → Packs. 102 factory presets
  on 23 built-in multisamples (felt, tack and prepared piano, mallets, guitars, strings, choir,
  flute, basses, stabs, vocal chops and more) rendered on first use; Init in the card's preset list empties the instrument; MCP `get_device_state`, `set_device_params`, `set_mosaic_zone`,
  `set_mosaic_group`, `import_sfz`, `import_sf2`, `create_multisample`, `list_mosaic_presets`,
  `load_mosaic_preset` (also into an Instrument Rack chain), `scan_sample_packs`. Also plays as
  an Instrument Rack chain or a Drum Rack pad, with the same editor.
- **External MIDI** — plays a hardware or software synth instead of making sound: what the
  track plays (Arrangement and Session clips, live input, after its MIDI effects, with
  articulations) goes to a MIDI output, timed to land with Nota's own audio. The card picks the
  output — or a project **MIDI output role** — and the channel: one of 1–16 for everything, or
  **Keep channels (MPE)**, each note on its own member channel with its bend, pressure and
  slide. A stop, mute, stopped clip, removed track, new destination or undo ends exactly the
  notes the track started, where it started them; a port that goes away is shown as not
  connected and gets its held notes ended (plus Sustain off and All Notes Off) when it returns.
  Only the chosen port is used — never one with a similar name. Exports send nothing to it; it
  doesn't freeze and isn't a rack chain instrument. **Roles** ("Stage Synth", **Manage roles…**
  in the output menu) are bound to one output; rebinding one with the transport stopped moves
  every track that follows it, channels kept, in one undo step. MCP `list_midi_outputs`,
  `set_external_midi`, `get_external_midi`, `set_external_midi_role`, `list_midi_output_roles`,
  `create_midi_output_role`, `rename_midi_output_role`, `rebind_midi_output_role`,
  `delete_midi_output_role`.

### Audio effects

- **Nota Color** (kind 27) — HQ color-bass effect with semitone shifts and attack protection.
  Choose a root, one of four scales, custom pitch classes, or Arrangement and live MIDI from
  another instrument track after its MIDI effects. Limit the affected frequency
  band. Mute the low and high sidebands independently. S and L cards show live Dry and
  Tuned spectra with higher bass resolution. Separate Amount, Resonance and Decay controls,
  stereo-linked Morph for shifted frequencies, a spectral Gate for the wet
  band and resonance tail, Pre and Post Pitch, Mix and Output, and 24 factory
  presets. Choose a 512, 1024 or 2048-sample FFT (default 1024), or toggle Gate
  and Pre Pitch during playback. Nota updates delay compensation and the
  card shows the total latency.
- **Nota EQ-8** (kind 0) — in three sizes (L 700 / S 260 / XL, S·L·XL toggle; S is the graph with 8 mini band slots and the selected band's Freq, Gain, Q and Output; XL/Pop-out moves the editor into a large panel or resizable window with a stretched graph and 228 px right inspector showing Sidechain picker, Phase dropdown, live meters, and inline EQ Match) — 8-band FabFilter-class parametric equalizer: analog-matched Vicanek zero-latency biquads (no Nyquist cramping), `Natural Phase` (`2×` HIIR oversampling, zero latency), and `Linear Phase` (UPOLS FFT with Low/Med/High/Max 512..4096-sample PDC); per-band `Type` dropdown (10 filter shapes with icons + names: `Low cut`, `Low shelf`, `Bell`, `Notch`, `High shelf`, `High cut`, `Band pass`, `Tilt shelf`, `Flat tilt`, `All pass`) and `Slope` dropdown (`6..96 dB/oct + 24th-order Brickwall` on cuts, `6..48 dB/oct` on shelves/bells), Gain `±30 dB`, Q `0.025..40`, per-band color-coded `Stereo / Mid / Side / Left / Right` routing (curve legend + `Split mid / side` & `Split L / R` actions), `Adaptive Q`, `Saturation` (sub-harmonic saturation + DC block), Scale (`0–200 %`), Output (`±24 dB`), and square `A` perceptual `Auto Gain`. Full response graph with selectable `±3..±30 dB` dB zoom, hover-only bottom-right frequency/gain readout, `8192/16384`-pt `Pre / Post / Peak / External Sidechain` analyzers with tilt (`0..6 dB/oct`, default `4.5 dB/oct`), `Slow/Med/Fast` speed, `Freeze`, `Sidechain Collision` overlay, `Piano Ruler` with semitone snap, `Spectrum Grab`, undoable `EQ Match` (multi-frame averaging, cross-track shared reference bank, external sidechain picker, `Pink −4.5 dB` target, `0–200 %` Amount, `Balanced/Adaptive` fit, dashed ref curve preview), multi-band selection/marquee, clickable inline `Labels` (persisted in projects & user presets), documented graph gestures in **Settings → Shortcuts**, cursor-locked knob dragging, plus a 2-row bottom dock (8 separated channel-tinted band cards, `Channel` dropdown, inline `Label` box, and `Listen` headphones solo button); 51 factory presets; MCP `get_device_state`, `set_device_params part "band"`, `set_device_params`.
- **Nota Compressor** (1) — in two sizes (L 700 / S 260, S·L toggle) — 5 character models (Clean/Glue/Punch/Opto/FET), soft knee,
  look-ahead (reported as latency for PDC), Peak/RMS/Auto detection, hold, auto-release,
  auto-gain, Range, MIX; a sidechain key (internal, another track or one pad / chain / voice
  of it, pre/post tap, External key switch) through 2-pole HP/LP filters with Q and SC Gain, Listen, Stereo link on/off.
  Tabs: Curve (draggable transfer curve + gain-reduction history, crest in → out) / Motion
  (reduction envelope against the input, measured transient and recovery) / Sidechain (key
  spectrum under draggable filters), each with its knobs beside it, and a right panel that
  follows them (Dynamics · Timing · Key) over Mix and Makeup. 47 factory presets. MCP: `get_device_state`, `set_device_sidechain` /
  `get_device_sidechain`.
- **Nota Reverb** (2) — in two sizes (L 700 / S 260, S·L toggle) — Hall/Room/Plate/Chamber, a decay calibrated as a true RT60, HF damp,
  pre-delay, size, diffusion (input diffuser + tail allpasses), early reflections spaced by
  the algorithm and size, low/high cut, width, modulation on the tail or on the early part
  only, Vintage (band-limited, 12-bit colour); Freeze (tail held, input muted) and Kill
  tail; output stage with dry level, bass mono, wet only and latency compensation for the
  diffuser. Tabs: Space (the decay in dB with Pre and Decay handles and your audio's measured
  tail under it) / Tone · Mod (the decay across frequency with the cut handles and the tail's
  live spectrum), each with its knobs beside it, and a right panel that follows them
  (Space · Mod) over Dry, Mix and Out. 43 factory presets.
- **Nota Delay** (3) — in two sizes (L 700 / S 260, S·L toggle) — independent L/R times (ms or tempo-synced 1/16…1/2 with triplets
  and dotted values), Link, feedback, spread, ping-pong; a tone stage in the loop (low cut,
  high cut, allpass diffusion, tape saturation) with tape WOW modulation; Freeze (loop held,
  input muted) and Clear loop; a time change either crossfades (Fade on change) or glides,
  bending the pitch tape-style; output stage with dry level, width, bass mono, wet only and
  latency compensation for the diffuser. Tabs: Time / Filter / Loop · Wow — the repeat lanes in
  dB with your echoes' level behind them and the repeat of the latest hit lit, and the loop
  filter over the echoes' spectrum — with their knobs beside them, and a right panel that
  follows them (Stereo · Repeats · Loop) over Dry, Mix and Out. Tap tempo. 43 factory presets.
- **Nota Utility** (4) — in two sizes (L 700 / S 260, S·L toggle) — gain, L/R balance, stereo width 0–400 % with an L/R or M/S law, channel
  mode (Stereo / Left / Right / Swap), mono below a cutoff at 6 / 12 / 24 dB/oct, mute, phase
  invert per side; Gain match and continuous Level match to the input or a Target (LUFS-S / peak /
  RMS), a zero-latency true-peak limiter. Tabs: Field (the stereo field by frequency, drag balance /
  width) / Mono (width over frequency, drag the cutoff) / Levels (in and out over 8 s against the
  target), each with its knobs beside it, and a right panel that follows them (Phase · Mono · Match)
  over Gain, with correlation. 42 factory
  presets. MCP: `get_device_state`.
- **Nota Valve** (6, formerly Amplifier) — in two sizes (L 700 / S 260, S·L toggle) — guitar amp: 7 models (Clean / Boost / Blues /
  Rock / Lead / Heavy / Bass), gain, a Bass / Middle / Treble / Presence tone stack with a
  sweepable middle, Bright and Deep, an even-harmonics-only preamp; a cabinet (Match / 1×12 /
  2×12 / 4×12 / 1×15 with their resonance and presence peak) heard through a Dynamic /
  Condenser / Ribbon mic at a distance, off axis, at the cap or the edge; low / high cut,
  noise gate, auto gain compensation, mix, output, oversampling. Tabs: Amp (the tone stack's
  response, drag the middle) / Cab (the cabinet against on-axis, drag the mic) / Harmonics
  (f … 7f, THD, aliasing, drag for Gain), each with its knobs beside it, and a right panel that
  follows them (Tone · Cabinet · Output) over Gain, Mix and Output.
  43 factory presets. MCP: `get_device_state`.
- **Nota Auto Filter** (7) — in three sizes (L 700 / S 260 / XL, S·L·XL toggle and the pop-out window, as EQ-8; S is the response over
  Freq, Res, Drive and Dry/wet) — LP/BP/HP/Notch with morph, 12/24 slope, Clean/Analog, drive;
  an envelope follower (attack, release, timed or infinite hold, on the input or a sidechain
  key) and an LFO (5 waves, morph, free or tempo-synced, start phase, stereo phase, Retrig on
  onsets) driving the cutoff, the resonance or both, with Smooth. Tabs: Filter (draggable
  response over the incoming spectrum with the modulation range, the cutoff on the axis and a
  hover marker, Freq, Res and Morph knobs on its right,
  the type, slope and circuit under it) / Envelope (cutoff over time) / LFO (motion over two
  bars), whose titles pick the modulation target; the right panel follows the centre tab
  (modulation on Filter, the Envelope or LFO controls on theirs) over Drive, Dry/wet and Gain
  knobs. 43 factory presets. MCP: `get_device_state`.
- **Nota Auto Shift** (10) — in two sizes (L 700 / S 260, S·L toggle; S is the trace over Key, Scale, Amount, Speed, Human and Dry/wet) — real-time vocal pitch correction: an FFT NSDF pitch tracker
  with a detection range (voice-type presets), sensitivity and sibilant detection; Key +
  Scale (5 scales, 8 modes, a Custom 12-note set), Auto key and one-shot Learn (Krumhansl
  key profiles over the sung-note histogram), Follow scale device, or a MIDI target from
  another track's notes (Note / Scale, Latch, Oct lock, Glide within a bend range); Amount,
  Speed, Range, Human (keeps vibrato); a PSOLA shifter with Shift, Fine, Preserve formants
  and Formant shift, Skip sibilants, Mix, latency compensated. Trace / Scale / MIDI graphs with
  their knobs beside them, a right panel that follows them (Detect · Key · MIDI) over Shift,
  Dry/wet and Formant knobs; 46 factory presets; MCP `get_device_state`.
- **Nota Vintage** (8) — in two sizes (L 700 / S 260, S·L toggle) — degradation and saturation: 6 era characters
  (Vinyl/Cassette/Reel/VHS/Tube/Analog, with the voicing switchable off), drive, tone with a
  Warm / Flat / Dark model and low / high shelves, wow (free or tempo-synced) and flutter with
  their rates, noise with a hiss high-pass, crackle, wear, wear that follows the input, stereo
  drift, a Tube / Analog output stage, even-harmonics-only saturation, auto gain compensation,
  mix, output, oversampling. Tabs: Curve (the transfer curve, the input on it) / Wear (pitch
  drift over 4 s in cents) / Output (harmonics against the hiss floor), each with its knobs beside
  it, and a right panel that follows them (Character · Wear · Output) over Mix and Output.
  43 factory presets. MCP: `get_device_state`.
- **Nota Beat Repeat** (11) — in two sizes (L 700 / S 260, S·L toggle; S is the timeline over Interval, Repeat, Chance, Gate, Decay and Dry/wet) — tempo-synced repeater: Interval (1/8 … 4 bars, bars follow the
  time signature), Offset, Grid with Triplet, Variation, Chance, Gate; Mix / Insert / Gate
  modes; Pitch and Pitch Decay, Decay, Volume; a repeat filter (LP / BP / HP, width in
  octaves, optionally narrowing with each repeat); Repeat (hold or Latch) and Mix. Timeline /
  Slices / Filter graphs (drag the offset, the gate and the filter) with their knobs beside
  them, a right panel that follows them (Repeat · Capture · Filter) over Decay, Dry/wet and
  Volume knobs; 44 factory presets; MCP `get_device_state`.
- **Nota Orbit** (9, formerly Auto Pan) — in two sizes (L 700 / S 260, S·L toggle) — auto-pan and tremolo on one LFO: L/R phase (0° =
  tremolo … 180° = pan, with 0° / 90° / 180° buttons), Sine / Tri / Saw / Sqr / S&H, Shape
  (Glide on S&H), Amount, Mix; rate free (0.01–40 Hz) or synced (4/1 … 1/32 with dotted and
  triplet values, locked to the bar). A gain graph over two cycles (drag Amount and Phase)
  with the pan line, Amount and Phase beside it; the LFO panel (rate, Shape, OUT L / R meters)
  over Mix; 43 factory presets; MCP
  `get_device_state`.
- **Nota Crush** (12) — in two sizes (L 700 / S 260, S·L toggle) — bit crusher: Bits (1–24), Rate (fractional sample and hold), Drive,
  Wet; Digital / Analog / Fold modes; Anti-alias (4th order); GRIT (Dither / Jitter / Noise);
  a post filter, output gain, Auto gain and a DC filter. Quantiser / Spectrum (engine FFT:
  signal, added content, images above the Nyquist) / Transfer graphs (drag Bits and Rate, the
  Nyquist and the filter, Drive) with their knobs beside them, a right panel that follows them
  (Grit · Output) over Filter, Dry/wet and Gain; 46 factory
  presets; MCP `get_device_state`.
- **Nota Ceiling** (14) — in two sizes (L 700 / S 260, S·L toggle; S is the level graph over the character, Gain, Ceiling and Release) — look-ahead brick-wall limiter: Gain, Ceiling, Release (with a
  program-dependent auto stage), Clean / Punch / Glue characters, look-ahead, stereo link,
  True Peak (4× inter-sample detection), Delta (hear what it removes), a key high-pass and an
  external key; a BS.1770 / R128 loudness meter (LUFS M / S / I, LRA, PLR, true peak) against
  a Target. Level / Reduction / Loudness graphs (drag the ceiling and the target),
  a right panel that follows them (Meters · Detector · Target, with their meter boxes) over
  Gain, Ceiling and Release knobs; 44 factory presets; MCP `get_device_state`.
- **Nota Dynamic EQ-8** (13) — in three sizes (L 700 / S 260 / XL, S·L·XL toggle and Popout with responsive 228 px right inspector showing Sidechain dropdown, live meters, Phase dropdown, and inline Timing & Engine controls; sharing EQ-8's 2-row bottom dock, per-band `Type` & `Slope` dropdowns, `6..96 dB/oct + 24th-order Brickwall` slopes on cuts, color-coded `Stereo/Mid/Side/Left/Right` routing + `Split mid / side` & `Split L / R` + channel-matched key detection, Vicanek zero-latency & `2×` `Natural Phase`, `Piano Ruler`, `Spectrum Grab`, hover-only frequency/gain readout, cursor-locked knob dragging, `±3..±30 dB` zoom, and `8192/16384`-pt `Pre/Post/Peak/Sidechain` collision analyzers with `Slow/Med/Fast` speed) — 8-band dynamic EQ: each band `Static / Duck / Lift`, `Auto Threshold` program tracker, `Thresh` (`-60..+6 dB`), signed `Range` (`±30 dB`, editable via right-panel knob or graph whisker/`Alt+Drag`, upward/downward expansion + cut/boost flip), adjustable soft/hard `Knee` (`0..18 dB`), `Attack / Release`, `3 ms Lookahead` with PDC, per-band `Self / Ext` track/pad key routing (`SC` overlay button + Rack proxy support), `Listen` isolated bandpass audition, UTF-8 inline `Labels` persisted in projects & user presets, compact `Timing & Engine` popover in L (all inline in XL/Popout), `Dynamic` master switch, and `Output` (`±18 dB`); 46 factory presets; MCP `get_device_state`, `set_device_params part "band"`, `set_device_params`.
- **Nota Strata** (15) — in two sizes (L 700 / S 260, S·L toggle; S is the counter over the transport and Feedback, Input, Speed) — multi-layer overdub looper: layers with waveform, level and mute;
  Record/Overdub/Play/Stop, Undo/Clear, Feedback, input gain, speed/reverse, quantize,
  count-in, set-tempo, Export (the loop as heard), and a layer's right-click Export layer N as
  WAV (that layer alone, as recorded: loop-aligned, one cycle, after input gain — #482); audio
  layers persist into the project.
- **Nota Forge** (17) — in two sizes (L 700 / S 260, S·L toggle; S is the curve and harmonics over Amount, Wet, Out) — multi-stage saturator: 3 stages (Tube/Tape/Diode/Fuzz/Fold/Digital),
  each with drive, output trim, feedback and its own Bias / Tone / Width; Serial / Parallel /
  Mid-Side (Mid · Side · M+S) / Multiband (< 180 Hz · mids · > 2.4 kHz) routings; Amount /
  Wet / Out; LFO→Drive (free or synced) and Env→Tone; a transfer curve (whole device or the
  selected stage, each stage faint, the modulated curve, the live input) and harmonics 2–9
  with THD from the engine; **OVERSAMPLE** (Off/2×/4×/8×) with an aliasing warning; 47 factory
  presets; MCP `get_device_state`, `set_device_params`, `set_device_params part "stage"`.
- **Nota EQ-3** (16) — in two sizes (L 700 / S 260, S·L toggle; S is the response over Low, Mid, High and Output knobs) — three-band DJ isolator: Low / Mid / High faders (−24 … +6 dB, or the
  Classic ±15 dB range) with a 0 dB detent and KILL buttons, two crossovers, 24 / 48 dB/oct
  Linkwitz-Riley slopes (phase-aligned, flat at unity), output gain. A response graph with each
  band's curve, the brass sum and the output spectrum (the same filled analyzer as EQ-8) — drag the crossover handles,
  or ride a band's gain in its zone; 42 factory presets; MCP `get_device_state`,
  `set_device_params`.
- **Nota Level** (18) — in two sizes (L 700 / S 260, S·L toggle) — loudness leveler (BS.1770 LUFS): Auto rides the gain to a Target
  (−36 … 0 LUFS, standards menu) over Window (Fast / Slow), Manual holds a draggable fader and
  MATCH sets it to the distance to the target; Momentary / Short-term / Integrated (gated)
  scales; Max Gain, Trim; holds the gain in silence and release tails; True-peak safe
  look-ahead limiter (5 / 20 ms, PDC) with a Ceiling; match to a reference track (sidechain).
  Loudness (an 8 s graph, drag the target) / Meters (IN / OUT / TP / correction) tabs and a
  right panel that follows them (Correction · Response) over Trim;
  42 factory presets; MCP `get_device_state`, `set_device_params`, `run_device_action "match"`.
- **Nota Shutter** (19) — in two sizes (L 700 / S 260, S·L toggle; S is the Signal graph over Threshold, Attack, Release, Floor) — noise gate and ducker: Threshold/Return (hysteresis),
  Attack/Hold/Release with a Linear / Log / Snap shape, Floor (range), Lookahead, Flip
  (ducker), Retrigger (trigger mode), a 12 dB/oct detector band-pass (switchable) with Listen,
  Peak hold, internal or external key; Signal / Envelope / Sidechain graphs (drag the
  threshold, the envelope nodes and the key filter), a state box, meters
  with peak GR and openings per bar; a Pattern tab — a tempo-synced rhythmic gate: an 8 / 16 / 32
  step grid at 4 / 8 / 16 levels drawn with Draw / Line / Erase / Flip, pattern shapes, a
  Complexity-weighted dice, Smooth and Swing on the gain curve, Rate (1/4 … 4 bars in Sync,
  4 … 0.25 Hz in Free), Depth, Copy / Paste / Clear, MIDI-note retrigger, Gated (pattern × gate)
  and a Volume or Map target (Map drives the Pattern Out CV source instead of the audio), every
  step automatable; 61 factory presets (29 pattern); MCP `get_device_state`.
- **Nota Chamber** (20) — in two sizes (L 700 / S 260, S·L toggle) — hybrid reverb: a zero-latency convolution engine (16 synthesised
  IRs — halls, rooms, plates, spring, spaces, FX — or your own WAV/FLAC/MP3, mono / stereo /
  4-ch true stereo, dropped on the IR view) with Start/End trims, Attack, Size, Reverse,
  True Stereo, and an algorithmic engine (Dark Hall / Plate / Quartz / Shimmer) with
  per-band decay, diffusion, damping, modulation, Freeze + Hold in, Vintage and a pitch
  shifter; Blend (parallel or serial), separate free/synced pre-delays, a 4-band EQ at the
  input / tail / output, ducking, width + bass mono, Dry/Wet, wet-only send mode. IR edits
  morph the tail without clicks; user IRs persist in the project. Convolution (the IR as a clip,
  faded and trimmed as heard) / Algorithm (decay time by frequency, a handle per band and the
  Damping line) / EQ · Mod (the tail EQ on the shared filter graph) / Mix (a clickable
  signal-flow diagram) views with their knobs beside them and a right panel that follows them
  over Dry, Dry/Wet and Output.
- **Nota Prism** (21) — multiband dynamics in two sizes (L 700 / S 260). The Dynamics
  page pairs draggable Linkwitz-Riley crossovers and crossover knobs above High, Mid and
  Low rows with per-band bypass switches, solo, inline rotary ratio and gain knobs,
  non-overlapping threshold handles (plus middle-window dual-threshold drag), paired
  stereo L/R (or M/S) output bars with input markers, gain-change meters and Delta
  audition. One, two or three bands. Each compresses above a threshold (up to ∞:1) and
  expands or lifts quiet sounds below another, with a knee, a gain limit and separate
  attack and release times. Band detail, Time and Spectrum show the transfer curve,
  detector envelope and full spectrum with live band-activity tints. Depth, Time, Upward
  and Downward macros, input trim, Dry/wet, output gain with optional Depth scaling,
  horizontal stereo output meter, auto makeup and 2× oversampled −0.3 dBFS soft
  clipping. Smooth decoupled Peak/OTT/RMS detection, auto release, sliding-window
  lookahead (PDC), Stereo Link (0–100%), Mid/Side with Low-Side upward suppression,
  Feedback mode, and band-split external sidechain with Listen. 41 factory presets
  including **OTT**, **Upward Squash**, and mixing/mastering presets for buses, vocals,
  drums, bass, guitars, synths and keys.
- **Nota Lens** (22) — in three sizes (L 700 / S 260 / XL, S·L·XL toggle; S is the spectrum over Smooth, Decay, Tilt, Floor) — analyzer: spectrum, triggered oscilloscope and waterfall in one card,
  passing the audio through untouched. *Spectrum*: FFT 512–16384, Hann / Blackman-Harris /
  flat-top window, frame averaging, fractional-octave smoothing, fall time, pink tilt, peak
  hold, and a pointer cursor reading frequency, note, cents and level. *Scope*: the trace is
  pinned to the trigger point and stands still while older passes fade; Auto / Normal / Single
  on a rising or falling edge, a level dragged on the trace, holdoff, 20 µs–20 ms per division,
  A/B cursors for Δt / 1/Δt / ΔV with the matching note, and Export WAV of the captured window.
  *Waterfall*: a 4 / 12 / 60-second spectrogram with gain, floor, contrast and FFT overlap.
  **Sync** lines the scope up with the song: a Span from a quarter beat to four bars, beat and
  bar lines and a sweep at the playhead. A sidechain **Key** track is drawn in teal over the
  trace or **Stacked** under it, with its own gain; Lens also opens in XL above the chain or in its own resizable window.
  Freeze, a note grid, a linear or log frequency axis, an L+R / L / R source that can read
  Mid/Side, and peak, crest and momentary LUFS read-outs under the spectrum. Readable from MCP with `get_device_state`.
- **Nota Flanger** (23) — in two sizes (L 700 / S 260, S·L toggle) — a comb filter on a short LFO-swept delay: Delay 0.1–8 ms, Depth,
  bipolar Feedback ±95 % (positive = jet; negative flips the wet polarity so the comb mirrors
  into a hollow tone; − / 0 / + snaps), Mix; Sine / Tri / Saw LFO, free (0.02–8 Hz) or synced
  (2/1 … 1/16 with dotted and triplet values, locked to the bar), Stereo offset 0–180°. A live
  comb-response graph of L and R (drag the notch for Delay, up / down for Feedback), the delay
  of both channels over two cycles, with Delay, Feedback and Depth beside it; an LFO panel (the
  rate, Stereo, the first notch's sweep and null depth) over Mix;
  43 factory presets; MCP `get_device_state` / `set_device_params`.
- **Nota Phaser** (24) — in two sizes (L 700 / S 260, S·L toggle) — 2 / 4 / 6 / 8 / 12 LFO-swept all-pass stages (half as many notches) with
  delay-free feedback: Center 50 Hz – 5 kHz, Depth ±3 oct, bipolar Feedback ±95 % (negative flips
  the wet polarity: the notches move and widen), Mix; Sine / Tri / Saw LFO, free (0.02–8 Hz) or
  synced (4/1 … 1/16 with dotted and triplet values, locked to the bar), Stereo offset 0–180°. A
  live all-pass response of L and R with the notches ticked (drag for Center, up / down for
  Feedback), the corner of both channels over two cycles, with Center, Feedback and Depth beside
  it; an LFO panel (the rate, Stereo, the sweep and null depth) over Mix;
  47 factory presets; MCP `get_device_state` / `set_device_params`.
- **Nota Chorus** (25) — in two sizes (L 700 / S 260, S·L toggle) — modulated delay voices: Classic (2 voices L / R, 8 ± 5 ms), Ensemble
  (3 voices 120° apart, 12 ± 6 ms) and Vibrato (3 ± 2.5 ms, wet only); sine LFO free (0.02–8 Hz) or
  synced (4/1 … 1/16 with triplets, locked to the bar), Offset 0–180°, a wet HPF (off / 20 Hz – 2 kHz),
  Amount, bipolar Feedback ±90 %, Width 0–200 %, Warmth (dark, saturated BBD line), Mix. Every voice's
  delay or detune over two cycles (drag for Amount) over the voices' stereo field, with Amount, Rate
  and Offset beside it; a Voice panel (Feedback, Width, Warmth, HPF, the detune and delay ranges)
  over Mix; 46 factory presets; MCP `get_device_state` / `set_device_params`.
- **Nota Shifter** — transpose in semitones and cents, shift partials by a fixed
  frequency or use ring modulation with drive. Stereo spread, ten LFO shapes,
  envelope follower, filtered feedback delay, MIDI notes with glide and pitch
  bend, and 26 presets. The compact view follows MIDI or internal tuning.
- **Nota Fusion** — a real-time morphing effect for a track and an AUX sidechain track
  with 15 morph algorithms: Spectral (SMS mass-splitting log-frequency 1D optimal transport
  with window-kernel synthesis and Envelope Glide), Weave (Envelope-Glide true-envelope
  cross-synthesis), Braid (time-domain 2× oversampled Ring/Hilbert SSB cross-modulation),
  Pulse (short-window ERB morph with transient phase reset), Shape Smooth and Shape Crisp
  (zero-latency 16/32/48-band complex Gammatone analytic banks), Harmonic (composite-basin
  winner-take-all with smoothed bleed), Resonate (cent-tracked 48-mode birth/death
  resonators with whitened excitation and stereo spread), Clear (full-band phase-locked
  fusion with ERB loudness balance), Lattice (Bark-warped LSF vocal-tract morphing),
  Fracture (flux- and beat-triggered spectral blur-freeze glitches), Voice (F0, glided
  formants and breath morphing), Convolve (zero-padded 2N linear cross-convolution),
  Mosaic (live rolling-buffer concatenative grain-matcher), and Transplant (decoupled
  magnitude/phase morphing). Three-column card (L 700 / S 260) with AUX routing, algorithm
  and contextual processing knobs on the left, the 2D Morph/X-fade pad (plus Transients
  and Filters tabs) in the centre, and three-channel Levels, meters, Limiter and Output on
  the right. Includes 32 factory presets, hardware controller pages and generic MCP device
  controls.
- **Nota Transient** (31) — in two sizes (L 700 / S 260, S·L toggle; S is the Shape graph over
  Attack, Sustain, Gain, Dry/wet) — a transient shaper with no threshold, the same at any level:
  Attack and Sustain −100…+100 %, detector Speed, Rise and Release, and Lookahead (20 ms,
  reported as latency for PDC) so the attack change is in on a hit's first sample. Focus Full /
  Low / High around Split; a sidechain key (this track, another track or one pad / chain /
  voice of it) through a 12 / 24 dB high-pass, with Listen; Clip, Gain, Dry/wet. Tabs: Shape
  (the input with the gain change drawn over it, Attack and Sustain beside it, most boost / most
  cut) / Key (the key's spectrum under a draggable high-pass). 31 factory presets; MCP
  `get_device_state`, `set_device_params`, `set_device_sidechain`.
- **Nota Vocoder** (26) — in two sizes (L 700 / S 260, S·L toggle; S is the band graph over Bands, Formant, Dry/wet, Gain) — a channel vocoder: the track it sits on is the voice (modulator, Mod gain,
  key meter); the carrier is an internal Saw (at a Pitch, C0–C7 — a robot voice by default), Noise,
  or another track picked on the card with its colour (Pre / Post tap; keeps feeding while muted),
  with a Tilt. 8–32 bands between Low and High, Q, Formant ±12 st, Attack, Release; Unvoiced noise
  for consonants, Hold, Mix, Gain. A live graph of each band's voice level and the carrier, with
  draggable range edges; 22 factory presets; a carrier track is routed over MCP with
  `set_device_sidechain`. It also goes in Instrument and Audio Effect Rack chains, with its own
  Saw or Noise carrier.
- **Forge**, **Valve** and **Vintage** each carry an **OVERSAMPLE** selector
  (Off/2×/4×/8×) to suppress aliasing under heavy drive.

### MIDI effects
- **Nota Arp** — arpeggiator in two sizes (L 700 / S 260, S·L toggle; one preset list and
  current preset for both): 9 orders (Up, Down,
  Up·Down, Down·Up, Converge, Diverge, Random, Chord, As played) over 1–4 octaves; a live
  Pattern view of the notes each step plays and a Groove view of five per-step lanes
  (Velocity/Length/Chance/Ratchet/Transpose) plus step mute; Free/Sync (1/1…1/32), Gate,
  Swing, Vel Amt, Retrig Off/Note/Beat, Transpose, Steps 1–16, Hold, Restart. 46 presets,
  full automation, MCP tools (`get_device_state` / `set_device_params` / `set_device_params part "lane"` / `set_device_params part "step"` / `run_device_action "restart"`).
- **Nota Scale** — snaps notes into a scale, in two sizes (L 700 / S 260, S·L toggle; one
  preset list for both): Root, Major/Minor/Dorian/Phryg/Penta/Custom (older scales such as
  Lydian or Harmonic minor still load and show by name), Fold Nearest/Down/Up, Transpose, a
  clickable NOTE MAP (C → B as key cells: scale notes filled, root outlined, the rest showing
  where they fold; the note playing lights up with its target and fades out), last IN → OUT,
  Range (outside passes through), Follow key (the root follows what you play), Learn (a mode
  that builds a Custom scale from the notes you play) and Clear. Held notes release correctly
  when the scale changes. 55 presets, full automation, MCP tools (`get_device_state` / `set_device_params` /
  `set_device_params part "note"`).
- **Nota Length** (formerly Note Length) — forces note lengths: Sync (1/32 … 1/1, 1/8., 1/4T) /
  ms / Gate % (of the held length; clip notes can also shorten), start from note-on or
  note-off, bipolar Vel → Len and Key → Len, Random, Legato (to the next note), Clip length
  limit (the bar line). Two sizes (L 700 / S 260) with an animated GATE window: one bar of five
  notes, input outlined, output filled, Random's range as a band. 48 presets, full
  automation, MCP tools (`get_device_state` / `set_device_params`).
- **Nota Velocity** — velocity transformation: Curve / Compand / Fixed, Drive (0.25 … 4) or
  the Fixed value, Out range (1 … 127, never 0), Random ±0 … 64 with its own switch and Both /
  Up / Down. Two sizes (L 700 / S 260) with an animated TRANSFER graph (curve, Random's band,
  the last 12 notes as dots) and a LAST 12 NOTES histogram (in outlined, out filled). 48
  presets, full automation, MCP tools (`get_device_state` / `set_device_params`).
- **Nota Random** varies notes by Roll probability, with independent Drop, Note (±12 st),
  Velocity (±64), Timing (up to 100 ms late), Octave (±2), Gauss / Even / Walk,
  Per note / Per bar, Stay in scale (C major), Seed, Reroll and Lock.
  Both sizes show a labelled preview until input arrives, then the first 64 notes of
  the last played bar with full changed and dropped counts. Dice shows the Note range.
  48 presets, full automation, MCP tools (`get_device_state` / `set_device_params`).
- **Nota Chord** — chord generator in two sizes (L 700 / S 260, S·L toggle; one preset list
  for both): TYPE Maj7/Min7/Sus4/5th/Custom, six switchable shifts (±12 st ruler + interval
  name + velocity offset), Strum 0–100 ms (low → high), Spread (every other / all shifts up an
  octave), Keep root, Fold in scale (any key, major / minor); a three-octave RESULT keyboard
  that lights a held chord as it strums (and previews the strum once per bar). 53 presets,
  full automation, MCP tools (`get_device_state` / `set_device_params` / `set_device_params part "slot"`).

### Racks
- **One rack card** for the Instrument, Audio Effect and MIDI Effect Racks: eight macro knobs
  (name, value, target count) with a **Map** key; **Chains** (chain list with M·S, zone summary
  and level · the chosen chain's devices left to right as compact cards with their key
  parameters, Browser drops (devices and presets), + Chain, Open for the full editor), **Zones** /
  **Select** (drag zone edges; hover the keyboard strip to see which chains a note plays) and
  **Macros** tabs (rename, curve Lin/Exp/Log/S — "Mixed" when targets differ — and each
  target's range, min above max inverts); a **Chain** panel (Volume, Pan or Transpose, zones,
  Duplicate, Delete) and a **Rack out** / **Output** panel; a status line on the effect racks. **Map** works in
  place: click parameters on the chain's devices to add or remove them; Esc ends it. A chain's
  devices drag by their header to a new place in their section (a drop bar shows where) or
  onto another chain's row to move there with their macro mappings; click one to select it
  for Copy / Cut / Paste / Duplicate / Delete (menu or ⌘C ⌘X ⌘V ⌘D Delete). The clipboard is
  the device chain's too, so devices copy between the track chain and any rack chain.
- **Nota Instrument Rack** — layered chains of MIDI effects → instrument → audio effects, each
  with **key and velocity zones**, gain, pan, M·S; Rack out: Volume, Glide and **Mono (last
  note)** — glide bends each new note from the last one on instruments that take per-note bend.
  A chain can hold **Nota Mosaic** (its full editor, program saved with the rack) or a **Drum
  Rack** — one level deep — whose card opens in a window with its pads, macros and factory kits;
  outer macros can drive its macros. MCP `get_rack` with `nestedChain` reads it. A new rack
  starts empty: drop an instrument or a preset on it for the first chain. User presets retain
  the complete rack: chains, devices, zones, macros and mappings.
- **Nota Drum Rack** — 4×4 pads (banks C1–C4, up to 64 pads), Pads, Mixer, Chain and Macro views,
  per-pad Volume/Pan/Tune/Decay, named pads (rename, re-choke or remove from a pad's
  right-click menu), choke groups (monophonic cut), Swing/Humanize, hot-swap, a pad
  oscillogram with a playhead, and each pad's own effect chain. Eight **macros** over the kit
  map onto pad controls (Volume / Pan / Tune / Decay), pad instruments and the pads' effects,
  with draggable ranges per receiver. A pad plays Nota Sampler, a built-in synth or Nota Mosaic.
  A **kit picker** in the
  card header loads any factory kit in place and names the kit a rack holds. Its clips can
  be stepped in the detail panel's **Pattern** tab (see below). User presets retain the kit's
  pads, chains, devices, macros and mappings.
- **25 factory kits** under Nota Drum Rack and Nota Rhythm in the browser and in their cards' kit pickers:
  *Volta* (warm analog boom), *Kompakt* (punchy analog house), *Micron* (small vintage
  rhythm box), *Linnwood* (80s PCM machine), *Atelier* (acoustic studio kit), *Cellar*
  (dusty vinyl break), *Neon* (modern sub-forward, tuned 808 bass), *Foundry* (industrial
  metal), *Terra* (hand percussion), *Aether* (ambient), *Brass Room* (live rock kit in a
  big room), *Breakline* (jungle break), *Bunker* (warehouse techno), *Pixel* (minimal),
  *Velvet* (jazz brushes), *Circuit* (electro box), *Yard* (dub and reggae), *Byte* (8-bit
  chip), *Lagoon* (amapiano log drums), *Titan* (trailer percussion), *Shuffle* (UK
  garage), *Mirrorball* (70s disco), *Pit* (orchestral percussion), *Hyper* (hyperpop) and
  *Crate* (90s boom bap). 16 pads each on the General MIDI map (36–51), hats choked together,
  with the kit's own swing and humanize, and each pad's own effects (kick saturation, snare and
  clap reverb, hat and percussion delay, scaled to the kit), and the kit's own macros (Tune,
  Decay, Hats, Drive / Tape, Room, Echo, 808 / Sub, as the kit has them). Load onto a new track or drop onto
  an existing Drum Rack or Rhythm to replace its pads / voices. The one-shots are synthesized on first launch rather than
  shipped as audio (nothing added to the installer) and appear in the Files tab under
  **Nota Kits**, ready to drag anywhere a sample goes.
- **Nota Audio Effect Rack** — chains run **Parallel / Serial / Select**; in Select mode a
  selector (dragged, mapped to a macro, or following the input level) picks the chains whose
  select range holds it; Dry/wet, Gain, latency compensation; the add menu lists built-in
  effects and a Plug-ins submenu. ⌘G on selected audio effects groups them into a new rack
  (**Group into rack**); ⌘⇧G puts a one-chain rack's devices back. User presets retain the
  complete chain and macro setup.
- **Nota MIDI Effect Rack** — a MIDI effect with up to 16 chains of MIDI effects (Arp, Chord,
  Scale, Length, Velocity, Random). Each chain takes the notes its key and velocity zone lets in
  (or, in Select mode, the chains whose select range holds the selector), can transpose them
  and scale their velocity (Volume 0–200 %), and the chains' notes merge before the instrument.
  Output: Merge duplicate notes, Pass through outside zones. MCP `get_midi_rack` and the
  `midi_rack_*` tools.
- Every rack: duplicate a chain with its mappings, map the selector or any chain parameter to a
  macro, save it as a preset; edits are undoable.

---

## Plugin hosting

- **LV2** — instruments and effects on Windows, macOS and Linux, with native editors or the parameter view.
- **AU** (macOS), **CLAP**, **VST3** and **VST2** (all platforms) — instruments and effects,
  processed in fixed 64-sample blocks whatever the buffer size (64 samples of latency that
  delay compensation absorbs).
- **Loading in the background**: an inserted plugin (and every plugin in a project being
  opened, a preset or a copy) is in the chain at once — an effect passes audio through, an
  instrument is silent — while its binary loads off the UI thread, so a plugin that hangs while
  it loads can't freeze Nota. After 30 seconds the card offers **Keep waiting** / **Give up**;
  one that couldn't load keeps its saved settings and offers **Try again**. A plugin Nota stopped
  while loading is named at the next start and comes up as "couldn't load" in projects until
  tried again.
- **ARA2** (VST3, #668): a plug-in that supports it works on a track's audio clips directly. **Edit in** in
  an audio clip's menu, or adding it to the track, gives it all of the track's clips. Its card has the
  size **ARA2** with the plug-in's own editor inside; one too tall for the card opens in a panel above the
  chain, and either can move to its own window. Edits follow clips that are moved, trimmed, split, looped,
  copied or warped, and are saved with the project. Clips show the analysis and play as recorded until it
  is done; export, freeze and bounce wait for it. **Convert** puts the plug-in's notes on a new MIDI track.
  One such plug-in per track has the clips; another works as an ordinary effect.
- **Effect plug-ins that aren't installed** keep their place and settings in the project, and load with
  **Try again** once they are installed and scanned.
- **Scanning** and a catalogue of installed plugins (a separate `nota-scanworker`), per-format
  scan paths in Settings — standard CLAP, VST3 and VST2 folders (including
  `CLAP_PATH` and `VST_PATH`) plus each format's folder in `<data>/plugins` listed as
  removable `Default` entries, with **Restore defaults** — and Rescan.
  Removing a default folder stops scanning it and prunes its plug-ins on rescan. Four plugins
  load at a time, each with a time limit (a stuck one is retried alone, then skipped); progress
  shows as "312 of 1,000"; results are saved as the scan goes; plugins that failed are skipped
  until they change or a Rescan; each scan writes `logs/plugin-scan.log`.
- **Plug-in visibility** in Settings. Enable or disable installed variants by name,
  vendor, format and type. Rank formats and review duplicate deactivations before
  applying them. Saved projects retain access to every installed variant.
- **Downloads** (Settings → Downloads, formerly Get Plug-ins) — open-source VST3, CLAP, LV2 and VST2 plugins
  from the [Nota plugin registry](https://github.com/nota-daw/nota-plugins-registry)
  (Surge XT, Dexed, Dragonfly Reverb, CHOW Tape Model, Stochas …), installed, updated and
  removed with a click (checksum-verified; archives only, installers never run). Instant
  search, filters by kind and by format with counts, macOS / Windows / Linux icons per plugin (hover for the
  supported processors), download sizes, and plugins this computer can't install listed
  last with the reason. A progress bar with **Cancel** stays at the bottom of Settings while
  an install runs. A project that needs a missing registry plugin offers to install it and
  reopens with its saved settings. Until then a missing plugin, also in a rack, stays as a
  card with its settings kept (an instrument is silent). Plugins are found even when installed in a different
  folder than on the computer that saved the project.
- **AI Models** (Settings → Downloads, third side): **htdemucs** (Separate Stems, MIT) and
  **basic-pitch** (Convert to MIDI, Apache-2.0), plus the **ONNX Runtime** 1.23.2 library they
  run on, which comes with the first model and goes with the last. Every asset is pinned to a
  URL, size and sha256 in the app; models install into Nota's data folder and run offline.
  For Generate audio there are **ACE Music V1 Flash** (its own terms, shown and accepted before the
  download and readable after it) and **ACE-Step 1.5** (MIT); either works alone, and **Use this
  model** picks between them. Each comes with its own program and needs no ONNX Runtime.
- **Skills** (Settings → Downloads, fifth side): the
  [Nota skill registry](https://github.com/nota-daw/nota-skill-registry) — reference notes
  for agents on devices, plug-ins, genres and workflows — filtered by kind or installed,
  searchable, with Install, **Update to** and Remove (checksum-verified; text and data only).
  Removing a downloaded device skill brings back the built-in one.
- **Plugin device card** in two sizes: the small card shows vendor, format, parameter count
  and latency with Open editor (a toggle: Close editor while the window is open; a window
  that fails to open is reported in the status bar), Save preset and, where the plugin has
  a sidechain, its source; the full card adds every parameter as a knob
  (with filter and pages, the plugin's own value text, double-click for its default) and a
  sidechain source where the plugin has one. Once the plugin's window has been open, the
  card stands on a picture of it (the whole small card, the info column of the full one),
  under a wash of the theme's card colour so the text stays readable, scaled to fill without
  stretching. It's taken each time the window closes and saved with the project (macOS and
  Windows; Linux keeps the plain card).
- **Loading** into a track or rack chain, with the plugin's **native GUI** (an editor
  window that opens on top and focused, and closes when the device is removed). Adding a
  plug-in by hand opens its window straight away (Preferences → Plug-ins → Open plug-in
  window on insert, on by default); loading a project, undo and paste don't.
- **Multi-core rendering**: independent VST3 and VST2 instrument and effect tracks (plus
  vetted macOS AU plug-ins) render in parallel on the engine's worker threads, keeping half of
  each buffer free for playing; plug-ins inside racks and armed tracks render on the audio
  thread.
- **State save and restore** in the project, and **bypass**.
- **PDC** — plugin delay compensation (including a toggle in the Audio Effect Rack).
- **Transport sync** — plugins receive tempo, position, play state and loop boundaries
  through the host playhead (synced devices, tempo delays and LFOs, arps, loopers).
- **The computer keyboard plays MIDI** while a hosted plugin window has focus.
- Plugin parameters are **MIDI-learnable** and **automatable**.

---

## Browser and assets

- An **island panel** with an icon rail down its left edge: **Instruments / Audio Effects /
  MIDI Effects** (and, while Modular is the view, **Modular** — its nodes with category and
  description, searchable by name, category or alias; the browser keeps a separate last tab
  for Modular), then **Files** (with folder tree navigation), **Presets** (a tree of
  category → device → preset), **Projects**, **Map** (MIDI Learn mappings), **History**
  (the open project's versions) and the **Track inspector**. A hairline
  separates the device tabs from the library tabs, and the active one carries an orange edge.
- **Track inspector**: the last rail tab shows the track the Devices panel shows — its name
  (type to rename), Mute / Solo / Arm, record input and input monitoring (audio tracks) or
  MIDI from and **Articulations** — the map, its import, MIDI offset and Edit maps…
  (instrument tracks), colour, row height and the freeze commands (Freeze, Live
  freeze, Unfreeze, Flatten, and Edit source / Done / Discard on a live-freeze link). A
  return shows its name, Mute and colour; the master its name. Changes made from the
  header, the track menu or undo show in it straight away.
- **Category chips**: above each device tab's list, one chip per kind of device — Synths /
  Keys & physical / Drums / Samplers / Racks; EQ & filter / Dynamics / Reverb & delay /
  Modulation / Distortion / Pitch & time / Utility / Racks; Generate / Shape. A click
  narrows the list to that category, and a second click shows everything again. Each tab
  keeps its own pick, and it combines with search and the Favorites and tag chips.
  Installed plug-ins join the same categories from the category they report, under an
  **Other** chip when Nota doesn't recognise it.
- **A compact index**: single-line rows, sectioned into **Built-in** and **Plug-ins** with
  counts, so it is clear where Nota's own devices end and the scanned plug-ins begin. Built-in devices show their short name ("Aurora" — search still matches
  "Nota Aurora"), and the device type sits at the right edge as a quiet tag (a plug-in's
  tag names its format and vendor, which tells the AU, VST3 and VST2 builds of one plug-in
  apart). The name always wins the room: the tag gives way rather than truncating it.
- **Factory presets in folders**: a built-in device expands into category folders — Pads /
  Bass / Leads / Keys & Plucks … for instruments, Vocals / Drums / Mix & Bus / Mastering /
  Ambient / Sidechain … for effects, Triads / Sevenths, Grooves / Ratchets … for MIDI
  effects — with its Init loose on top. Search opens the folders around the hits, and a
  folder name ("Mastering") lists that folder in every device.
- **View options** (the ⋮ button beside the search box): show type tags, category chips,
  group by source, favourites first — each remembered across sessions — plus the tag editor.
- A **status line** counts what the tab is showing (`13 built-in · 4 plug-ins`), and the
  search box counts the matches.
- **Sample player** under the Files tab: the file's real waveform, drawn Solid when the
  arrangement is set to Solid and as Bars otherwise (Settings → Appearance → Waveform;
  click to play from a point, hover for the time), Play / Stop, time readout, Loop, Auto (play on select) and a
  preview volume fader; ↑ ↓ step through files and Space plays the selected one. It stays
  hidden until you use a list and tightens in a narrow browser. Space in the arrangement
  always drives the project transport.
- **Sample folders**: the Files tab shows every folder in the list (Settings → Library, or
  **+ Add folder…** and folders dropped on the tab). One folder looks as it always did;
  with several, each is a top-level node — **Rename** (the label only), **Set as default**,
  Reveal, **Remove from browser** (files stay on disk). The default folder is where sample
  packs install. A folder on an unplugged drive stays listed, dimmed, until it is back; a
  folder already in the list, or inside or around one, is refused with a note.
- **Browse view** (Files → **Tree | Browse**): one folder at a time anywhere on the
  computer, starting at the default sample folder — **Back / Forward / Up** (⌘[ ⌘] ⌘↑) up
  to the drives, **Home**, a path bar whose segments jump, **Copy path**, and ⌘L to type or
  paste a path (a file path selects the file). Rows carry a kind icon (folder, drive, audio,
  MIDI, other file); files show extension and size in their own columns, and files Nota
  can't add are listed faded and inert. Audio and MIDI files preview, drag and open as in
  the tree; a folder's menu adds it to the sample folders. Search filters the folder shown.
- **Projects tab**: newest save first (or by name — a **Date | Name** switch, remembered),
  each project with its save date, tempo, key, length and track count (read in the
  background and cached); the open project carries a dot.
- **Smart samples**: every sample folder is analysed in the background — tempo, key, loop or
  one-shot, and a timbre fingerprint — once per file (results kept across launches, a newly
  installed pack first; the status line shows the progress). Names win over the analysis
  ("Loop_124_Am", "Pad C#m 90bpm", a "One Shots" folder), and a loop's exact tempo comes from
  its length (16 beats in 7.742 s is 124.0). Rows carry `124 · Am` (a tuned hit, its note).
  **Filter chips** on the Files tab: Loops, One-shots, a BPM range (with "project tempo
  ±5 %") and a Key (with the project key; a key also matches its relative). **Show similar
  sounds** (right-click a sample) lists the closest samples of the same kind.
- **Drag and drop** onto a track, into the grid, or into a rack chain.
  - A **loop** dropped on the arrangement warps to the project tempo from its known tempo
    (⋮ → Warp loops to project tempo, on by default); a **one-shot** is never warped. With
    ⋮ → **Transpose to project key**, a loop moves to the project key the shorter way
    (±6 semitones, via the relative across major and minor).
  - Dropping an effect onto Devices puts it between cards (an accent bar marks the spot) or
    in place of the card under the pointer; effects and presets also drop onto a return
    track or the master. While dragging over the arrangement, the target track is outlined
    in its header too.
  - Dropping an instrument onto an existing track **replaces the instrument** in place
    (clips, devices and volume are kept); dropping onto empty space creates a new track.
    Racks are not replaced in place. An instrument preset dropped onto an instrument track
    loads into that track's instrument (switching it if needed; the effects stay).
  - A drop selects the track it lands on (a newly created one included), in the
    arrangement and the session view.
- **Double-click an instrument** to put it on the selected MIDI / instrument track in place
  of its instrument (clips and effects stay; one undo step), or on a new track when no such
  track is selected or a rack is. ⌥ + double-click always starts a new track.
- **Preset preview**: the same player sits under the Instruments, Audio Effects, MIDI
  Effects and Presets tabs and plays the selected factory preset, saved preset, drum kit or
  built-in device (its default sound). These tabs have their own **Auto**, off by default:
  Space / Play auditions, Auto plays on select. The sound is rendered offline on a standalone
  chain (not a track) in a few milliseconds and cached, and the row below is rendered ahead,
  so ↑ ↓ through a folder plays each sound at once. Instruments play a phrase that suits
  them — a chord for pads, a riff for basses, a line for leads, an arpeggio for plucks and
  bells, a held chord for Pendulum / Consort. **Drum Rack and Nota Rhythm kits** play a
  groove on their own pads (gain, pan, choke groups and pad effects as when loaded) at a
  tempo that fits the kit. A preset plays its own state: a Nota Twin preset with a sequence
  plays its pattern. MIDI effects play a phrase that shows what they do into a plain
  keys patch. Audio effects process a **demo track**: Drums / Keys / Bass parts, or genre
  loops (Pop, House, Techno, Hip-Hop, Trap, Drum & Bass, Synthwave, Ambient) built from
  Nota's factory kits and presets and levelled alike. A track that suits the effect is
  picked for you (dynamics hear drums, reverbs and delays keys, EQ and drive the pop mix);
  the track button in the player picks another (scroll over it to step), or the **sample**
  last selected in Files.
  **WAVE / SPEC** in the well switches to a live spectrum of what is playing. Instrument
  Racks and plug-in presets aren't previewed (the well says why).
- **Favourites** (★) and **tags** (assign and clear, an editor with a title and colour,
  filter chips in the header); favourited devices sort to the top of their section. The
  chips keep to one line — whatever does not fit collapses into a **+N** that opens the rest.
- **Context menus**: Projects — Open / Reveal in Finder / Delete (to the Trash, with
  confirmation); Files — Show similar sounds / Reveal in Finder / Copy path; Presets — Reveal in Finder
  and Delete… (to the Trash) on a saved preset, Reveal in Finder on a folder row (opens the
  presets folder).
  On Windows and Linux the reveal item reads Show in Explorer / Show in file manager.
- **Foldable sections**: the BUILT-IN and PLUG-INS headers of the device tabs collapse and
  expand on click.
- **Hints for empty tabs** — explaining what the tab is and how to add content to it.

---

## Export

- **Export the master** to WAV, FLAC or MP3: range (the loop region, the full song, or a
  Custom start and end typed as bar.beat), sample rate and, per format,
  bit depth (**pcm16 / pcm24 / float32** WAV; **16/24-bit** FLAC) or MP3 quality
  (**CBR 128/192/256/320 kbps**, 320 default). MP3 tops out at 48 kHz, so 96 kHz is
  not selectable for it; the footer size estimate follows the format.
- **Export stems** (individual tracks) in the selected format.
- Export, freeze and bounce switch hosted VST3, AU and VST2 plug-ins (inside racks too) into
  offline mode, so disk-streaming sample libraries finish their reads instead of dropping notes.
- **Normalize −1 dBTP** — against the true (inter-sample) peak, estimated with 4×
  oversampling: one render to a temporary file, peak measurement, then a rewrite with the
  exact make-up gain, so there is no risk of overshooting the ceiling because a second
  render differed. Stems share a single gain (taken from the full mix peak), so they still
  sum to −1 dBTP and keep their balance.
- **Dither** — TPDF dithering before quantizing to 16 bit (offered only for 16-bit WAV
  and FLAC targets; 24 bit, float and MP3 do not need it).
- **Add 1-bar release tail** — a decay tail after the end of the project.
- **Export matches playback** — automation, free-running LFOs, the Arpeggiator, Flux,
  Modular CV and hosted plug-ins sound the same at any audio buffer size, in export and in
  Freeze, wherever playback started.
- **Bit-identical** chunked rendering (caches rebuilt once when the rate changes) — no
  clicks at block boundaries, and warped clips keep their length at any export rate.
- **Progress** for long operations: export and conversion show a modal progress dialog;
  audio import shows a thin bar in the status bar.

---

## Windows and interface

- **Command palette (⌘⇧P / Ctrl+Shift+P)** — one search field for everything, from any
  window and any focus (a text field included): every menu and view command (with its
  shortcut), every track including returns and the master, built-in devices, scanned
  VST3 / VST2 / AU plug-ins (vendor and format shown), factory and user presets, drum kits, and —
  when opened from Modular — Modular nodes (LFO, Envelope Follower, MIDI → CV, ADSR, Macro,
  Math, Scope). The chosen item goes **where the palette was opened**: in Devices next to the
  selected card, in Modular onto the shown track (a node unconnected, at the pointer or the
  middle of the view), elsewhere the selected track; the field shows the target
  ("→ Bass · after Nota Vintage") and why an item can't go anywhere. ⌘Enter puts an
  instrument on a new track, ⌥Enter replaces the selected device, ⇧Enter keeps the palette
  open for the next one; every apply is one undo step, with an Undo toast. Search is fuzzy
  ("afl" → Auto Filter), forgives one typo per word, reads a query typed in the wrong
  keyboard layout ("кумуки" → reverb) and understands meaning in English and Russian —
  "warm pad", "reverb for vocals", "компрессор на барабаны" — through a semantic descriptor
  every device, plug-in and preset carries (role, character, part, source, task, genre); a
  semantic hit says why it was found ("warm · pad"). Prefixes `>` `@` `+` `#` `~` (or Tab)
  filter by type; an empty query shows Recent and suggestions for the context. Ranking
  learns from what you use in the palette and the browser.
- **Studio look, in colour themes** — **Studio Dark** (neutral studio greys with one
  orange accent; the default, and what a DAW wants for long sessions in a dark room),
  **Studio Light** (the same system in light greys, the orange a shade deeper), and
  **Ember Graphite** / **Ember Paper** (warm browns with a brass accent, dark and light).
  A built-in theme changes colours only — track colours included — never the layout; the accent
  colour is a separate choice (see [Preferences](#preferences)). Panels dock edge
  to edge on thin seams; orange (or the chosen accent) marks only what is playing, selected or switched on, and a
  knob or fader turns orange while you hover or drag it; mute is amber, solo blue,
  record-arm red; labels are in sentence case. Switching applies immediately, across every
  open window — including the custom-drawn arrangement, piano roll, mixer and device cards.
- **Classic look** — **Look: Classic** in Preferences → Appearance wears 0.59's look over
  any theme: the built-in themes in their 0.59 colours, tighter corners (3 px on controls
  and cards), and values and readouts (tempo, position, dB, Hz, counters) in Geist Mono
  while words stay in Geist. Layouts are the same as in the new look, which stays the
  default. Switching is live, in every window, and remembered. A skin keeps its own
  colours, and its typeface and corners when it sets them. **Clips: Solid | Tinted** draws
  Arrangement clips as solid blocks of the track colour with a darker title band (0.59) or
  as a tint with a title band in the track colour; with no pick it follows the look (Classic → Solid).
- **Skins (user themes)** — theme files in the **Themes** folder of the data folder appear
  next to the built-ins and are worn the same way. A file sets every colour token. Format 2
  can also name an installed system typeface, which replaces Geist for all of Nota's text,
  and a corner roundness from 0 (square) to 2, with optional exact radii per step. All
  three apply live in every window, device cards and drawn views included, without changing
  sizes. Format 3 can also name a typeface for values and readouts (`font.values`). A file
  that fails is listed with the reason. A theme below the readability bar
  still loads, and shows its warnings. Over MCP an AI can validate a theme, get one picture
  per part of the app in it without the window changing, and save, wear or try it on (see
  [MCP](#mcp--ai-control)).
- **Release splash art** — the launch splash shows a picture generated from the version
  number: a bundle of thin lines on a soft gradient, both in two of the theme's track
  colours. There are eight kinds: a twisting ribbon, a plucked string, an orbit, a filter
  sweep, a weave, ripples, an envelope or a drifting phase figure. A version always shows
  the same picture, consecutive patches always differ in kind, and the picture follows the
  colour theme. From 15 December to 10 January it is a holiday picture instead: a fir,
  baubles, a snowflake or a garland. The logo, version and progress bar sit beside it.
- **Right-click menus, one system** — every context menu opens with the object it acts on
  (name, colour, type and position: "Vocals · Audio · 3", "3 tracks", "MIDI clip") and lists
  its commands in one order: properties → settings → actions → create / group → Copy · Cut ·
  Paste · Duplicate → Delete, last and in red. Icons are neutral, a chosen option carries a
  tick, a submenu shows its current value (Record input **Ext**, MIDI from **None**) and
  shortcuts read ⌘G / ⌘⇧G on macOS, Ctrl+G elsewhere. The track menu sets the colour (27
  shades and Auto) and the height in one click, and shows **Live freeze** as a switch —
  on while the track is live-frozen, off to unfreeze.
- **A single frameless window style**: centred title, drag by the header, the macOS
  traffic lights in a left inset (Windows gets its own title bar; Linux uses the system
  frame). **Full screen** — the macOS green button, or View → Toggle Full Screen (F11)
  on Windows and Linux — hides the title bar and its separator so the workspace fills the
  screen edge to edge; leaving full screen brings the bar back. Maximized keeps the bar.
- **The menu under a Menu key** (Windows / Linux): the menu bar is hidden by default and the
  whole menu — File, Edit, View, Transport, Help with the same items, shortcuts and check
  marks — opens from the **☰** key at the start of the transport bar, or from the keyboard
  with **Alt** (alone) or **F10**. **View ▸ Show menu bar** or Settings → Appearance → **Menu
  bar** brings the row back, and the key steps aside. The Windows title bar reads
  "Nota — *project*". On macOS the menu stays in the system menu bar.
- **The ⋯ key at the end of the transport bar**: on a narrow window or a large interface
  scale the bar hides its least-needed parts (Tap, Key, Grid, Snap, Follow, Automation, Mixer,
  MIDI learn, Remote, time signature, loop, loop-record mode, master, DSP meter), and the ⋯ menu
  lists each one, in bar order, working as in the bar — check items, Grid and time-signature
  submenus, Tap that stays open, the master fader in place. An accent dot on ⋯ says something
  is in it. At any width the menu also switches the **Interface scale**.
- **What's New** — a window showing the release notes (`release-notes/X.Y.Z.en.md`, the GitHub
  release text; the CHANGELOG section for versions without them) newer than `LastSeenVersion`, once
  after the first launch on a new version; any time from Help ▸ What's New or the version
  number in the status bar. A release's notes give a summary, then All changes (Added /
  Changed / Fixed, each item linked to its commit), then the contributors; links open in the
  browser.
- **Self-update** — Nota looks for a newer GitHub release on every launch and once a day while
  it runs (Settings ▸ Updates turns that off), and on demand from Help ▸ Check for updates…
  (also in the macOS app menu), which also says when you're up to date or couldn't check. A
  newer release shows in the start screen's banner and in the status bar beside the version.
  **Update** downloads the build for this platform (with progress, checked against the
  release's sha256). **Restart now** installs it and relaunches, and **Later** installs it on
  quit. This covers the macOS .app, the Windows installer (run silently) and the Linux
  AppImage. Other copies fall back to a link to the release page.
- **Sample rate and buffer size in the status bar** ("48 kHz · 256", beside the version). A
  click opens the buffer menu: Device default or 64–2048 frames, each with its latency, and
  Audio settings…; picking a size restarts the device and playback carries on. Under ASIO
  the menu offers Driver settings… instead (the driver owns the buffer); in WASAPI exclusive
  mode it says the device's own buffer is used.
- **Audio dropouts in the status bar** ("3 dropouts" in red, left of the sample rate): the
  dropouts the audio device reported since it started, shown from the first one and hidden
  while there are none; a click resets the count, and so does a new device, sample rate or
  buffer size. Core Audio (macOS) and ASIO report dropouts; the PulseAudio / ALSA and WASAPI
  backends don't yet, so there it never appears.
- **About** — the app and engine versions, the copyright notice, and a pointer to the
  third-party attribution notices (`LICENSES/THIRD-PARTY-NOTICES.md`).
- **Settings** — a larger window with a sidebar grouped into Devices, Remote control,
  Plug-ins and General (each page with an icon and a short description; every setting on the
  page named for it), large switches, latency in
  milliseconds, colour themes shown as miniature Nota windows, and key-cap shortcuts with a filter.
- **Device window** (a device opened from a Drum Rack, Instrument Rack, Audio Effect Rack or
  a Nota Rhythm voice): the title bar carries the device, track, preset picker, bypass and
  S / L size switch; a footer shows where the device sits, its live voice count and type.
- **Edit Tags** — the browser's tag editor.
- **Detail panel (Devices / Pattern / Clip)** — opens on a double-click: empty space in a track
  header shows its devices, a clip or a filled Session slot opens in the Clip tab; also View → Toggle
  detail panel and Show devices. A plain click on a track, clip, mixer strip or slot only
  selects; an open panel follows the selection. A plug-in instrument's own window opens
  from **Open editor** on its card. Settings → Editing → **Open the detail panel when
  you select a track or clip** makes every selection open it. Settings → Appearance →
  **Detail panel tabs** switches between icons (default) and text. Clip and Pattern share
  a manual height across launches. Double-click the splitter to restore the default.
  Settings → Layout → **Detail panel** docks it at the **Bottom** (full width, the default) or
  in the **Center** (under the main view only, the browser running full height; a docked
  Mixer moves with it).
- **Devices/Clip panel in its own window** — the ⧉ button in the bottom panel's header
  detaches it with the clip editor above the device chain. Use **Devices** in the detached
  Piano Roll toolbar to hide the chain and make room for the note grid and velocity lane.
  The choice is remembered independently of the main window and is available under
  Settings → Editing → Piano roll. Devices keep processing audio while hidden.
- **Clip editor fills the window** — the expand button in the bottom panel's header (Clip
  and Pattern tabs), View → Clip editor fills the window or ⌘⇧F / Ctrl+Shift+F folds away
  the browser, the main view and a docked Mixer; the same again brings back the split.
- **Panel edges** — drag to resize the browser, the docked Mixer and the bottom panel;
  double-click an edge to reset that panel to its default size.
- **Popup rack editors** (full UI / Params).
- **Typed values** — ⌥-click any knob, fader or slider (or double-click the number next to
  it) and type the value: "−6", "1.5k", "250 ms", "L 30", "1/16". Double-click the control
  itself resets it to the default; right-click offers **Type value…** and **Reset to
  default**. The same works on graph handles (EQ bands — frequency, gain, Q — filter
  pads, crossovers, thresholds, trim and loop markers, the Stereo Map dots), envelope nodes
  (instrument envelopes and audio clips' ADSR handles) and mod-matrix cells (double-click
  or **Clear** removes a route); Tab moves to the handle's next value.
- **User manual** (EN / FR / RU, https://nota-daw.github.io/nota-docs/) — **Help ▸ Documentation**
  opens it in the interface language, the start window links to the first-track tutorial, and
  each device header menu's **Documentation** item opens that device's page.
- **Assistant panel** (#606, specs/098) — a chat docked on the right, full height (toolbar key,
  **View ▸ Assistant**, ⌘⇧H): questions in English or Russian are answered offline from the
  manual, which ships inside each release (word search with typo, keyboard-layout and word-form
  tolerance); replies quote up to three sections in the question's language with links, rendered
  as Markdown (tables, code, key caps, note / tip / caution boxes) and copyable. **Show me** under a
  how-to walks its steps — opens the view or panel and outlines each control (Back / Next / Done).
  Optional **Manual search** model (multilingual-e5-small, Settings → Downloads → AI Models) adds
  search by meaning. Width and open state are remembered.
- **Assistant model** (#607, specs/124) — **Settings → Assistant model** connects the Assistant to
  an Ollama or OpenAI-compatible server (LM Studio, llama-server, …) by address and optional API key
  (system password store); the server's models are listed with size, quantization and context, filterable,
  and tool support is detected. Answers are grounded in the manual with [n] citations and Show me,
  streamed, stoppable, with manual search as the fallback. Chats are saved as sessions. In **Act** mode
  the model works in the project through Nota's MCP tools in-process (a per-request subset picked by
  search, more via find_tools), starting from the skill the request names — a genre, a device or a
  mixing job, in English or Russian — shown in the chat and kept for follow-ups; calls checked against each tool's schema, collapsible tool steps,
  confirmation before destructive calls, one Undo step per request (Undo stops a running request),
  25-call and 3-failure limits. **Ask** mode reads only, and recording forces Ask. The mode
  switch is available between requests. The switch and the model list support keyboard navigation.
- **Custom keyboard shortcuts** in Preferences → Shortcuts (specs/096): every key is
  rebindable — menu commands, view keys (piano roll, arrangement, Session, devices, Files
  browser, Modular) and the computer-keyboard note map — with a second key per action,
  capture with Confirm / Cancel / Clear, conflict detection before saving (Replace or
  Cancel; system-reserved keys refused), an edited mark with the default and a per-row reset,
  **Edited only**, **Reset all to defaults**, and a filter that matches names and keys. Only
  changed keys are stored; menus, context menus, tooltips and the palette follow them. Mouse
  gestures and list / typing keys are listed read-only.

---

## Preferences

- **Audio**: sample rate, buffer size (latency), the CPU check; **WASAPI exclusive mode**
  (Windows). On Windows, **Audio system** WASAPI / **ASIO**: the driver and **Driver
  settings…** for the driver's own panel (buffer size changes there are picked up without a
  restart); the Latency line shows the driver's latency and round trip. Recorded takes are
  moved earlier by the driver's reported latency; a missing or failed driver falls back to
  WASAPI with the reason in the status bar, and **Try again** returns to ASIO.
- **Outputs**: the output device (under ASIO, the driver) and the test tone, and the output
  pairs, kept per device: **Main**, the pair the audience mix plays on (default 1/2); **Cue**,
  a second pair for the private Cue mix, or **No cue output**; **Click** (Main / Cue / Both)
  and **Click level**. Pairs are listed by the device's channel names, change without
  restarting the device, and a pair the device lacks is marked. If Main's pair is missing,
  Main plays on 1/2. Other outputs stay silent.
- **Inputs**: the input device (under ASIO, the driver's input channel pair) and the inputs
  setup — switch inputs off and name inputs and stereo pairs per device.
- **MIDI**: which MIDI inputs are enabled (the house checkboxes; an input past the 16 Nota listens
  to is marked not connected); **MPE** on/off (on by
  default) and the per-note bend range (±12 / 24 / 48 / 96 semitones).
- **Gamepads** (macOS): enable gamepad input (notes and mapped controls); the controller
  list updates on hot-plug, with a live activity indicator beside each pad that names the
  note played or the control driven.
- **Plug-ins**: format switcher (**VST3** / **VST2**) with per-format scan paths (the
  OS-standard folders as `Default` entries, **Restore defaults**), Rescan, **Open plug-in
  window on insert**, plug-in visibility and format priority.
- **Updates**: automatic update checks on/off, the last check and **Check now**.
- **Downloads** includes Plug-ins, Sample Packs, AI Models, Themes and Skills. Preview and
  install public registry themes for **Appearance** without signing in.
- **Connections** connects GitHub and keeps the connection in the system's password store
  (for the session only where there is none). A user theme's card menu
  submits the theme to the public registry and shows the pull request.
- **Library**: **Sample folders** — the list the browser's Files tab shows (Add folder…,
  drop folders, Set as default, Rename, Show, Remove) — and the Projects folder. Without an
  explicit choice, the Projects and Samples folders
  sit in the system's Documents and Music locations (Known Folders on Windows and macOS,
  `user-dirs.dirs` on Linux), relocated or translated ones included.
- **Appearance**: **Look** — **New** or **Classic** (0.59's colours, corners and monospaced
  values, over any theme), applied live. **Clips** — **Solid** or **Tinted** Arrangement
  clips, following the look until picked. **Colour theme** — **Dark**, **Light** or **Follow system** over two
  rows of cards (Studio Dark and Ember Graphite; Studio Light and Ember Paper), each a
  miniature Nota window in its own colours. Pick one theme, or with Follow system one for
  dark mode and one for light mode, switched with the OS appearance; the choice applies
  live and is remembered. User themes (skins) join the rows, tagged **User theme** and with
  a warning count when they have one. **Duplicate** (right-click a card) copies any theme
  into the themes folder. **Open themes folder** and **Reload** sit under the cards, and
  files that could not be loaded are listed with the reason. **Accent** — the colour of what is live or chosen: seven presets
  (Orange — the default — Lime, Aqua, Sky, Violet, Magenta, Pink) or **Custom**, a colour
  picker (saturation/brightness area, hue strip, hex field) that previews the colour in all
  four themes. One accent for every theme, tuned to each so it stays readable; a grey or a
  colour too close to the record red, mute, solo or the meter green is refused with the
  reason. Applied live, Esc in the picker puts the previous one back. **Interface scale** — 75 / 100 / 125 / 150 / 200 % for the whole
  interface (every window, menu, tooltip and dialog; text stays sharp), applied live and
  remembered (also from the transport bar's ⋯ menu); timeline, piano roll and audio editor zoom work on top of it. **Text size** —
  Smaller / Default / Larger / Largest steps every text by −1 to +2 pt without changing the
  layout (device cards keep theirs), live and remembered. **Interface font** — any font family
  installed on this computer sets the interface's words: a picker beside **Text size**, the
  app's Geist first. It wears over every skin's own typeface, live and remembered; under the
  New look the values and readouts follow the choice, under Classic they stay monospaced, and
  the Scripts editor keeps its monospace. **Waveform** —
  **Smooth** (default), **Solid** or **Bars** for audio clips on the lanes. **Phrase
  lines** — Off / 4 / 8 / 16 / 32 bars (see Snap grid). **Menu bar** (Windows / Linux) — Hidden (default;
  the ☰ key gives the menu) or Shown.
- **Layout**: a live preview of the main window over four rows of cards, the block being
  set lit in the preview. **Browser** — the left (default) or the right side of the main
  window. **Detail panel** — **Bottom** (full width, default) or **Center**
  (under the main view only; the browser runs full height). **Track headers** — Left / Right
  side of the Arrangement and Session track list. **Clip editor panel** — Left (default) or
  Right for the clip editors' side panel. All apply at once, and the browser keeps its fold,
  resize and reset on either side.
- **Graphics**: **Rendering** — Automatic (the graphics card, falling back to the CPU), a
  specific method (Windows: ANGLE (Direct3D), OpenGL, Vulkan (experimental); macOS: Metal,
  OpenGL; Linux: EGL, GLX, Vulkan (experimental)) or **CPU**. On Windows also **Graphics
  card** (Automatic / Power saving / High performance, with Automatic or ANGLE) and **Frame
  presentation** (Automatic / Low latency / Compatibility). Applies after a restart (a
  **Restart** button where Nota can start itself again); a method that can't start falls
  through to the next and finally to the CPU. **In use** shows what this run draws with and
  the card. Starting with `--safe-graphics` (or `NOTA_SAFE_GRAPHICS=1`) draws with the CPU
  whatever is saved; a start with custom graphics settings that never shows its window makes
  the next start go back to Automatic and say so. Also **Settings: Graphics** in the palette.
- **Editing**: **Add a note with** — Double click (default) or Single click on empty piano-roll
  grid with the Select tool. **Label every note in the piano roll** — the keys column names every note
  instead of only C (off by default; very short rows keep C only). **Fade audio clips when
  splitting** — on by default; a split then writes a 4 ms fade at the cut, which the corner
  handles can drag longer or shorter. **Open the detail panel when you select a track or
  clip** (off by default: a double-click opens it).
- **Remote** and **AI control (MCP)** (the Remote control group): Nota Remote (see below);
  the MCP server on/off, a port field, and "Copy config" (copies a ready-made client JSON
  config to the clipboard).
- **Language**: the interface language. Nota ships in **English**; every other
  language is downloaded from [nota-translations](https://github.com/nota-daw/nota-translations).
  The drop-down lists English, the installed languages and those available for download, each
  in its own name with how complete it is for this version; choosing one downloads it
  (checked against its published size and checksum) and keeps it for offline use. **Update**
  appears when a newer translation is published, **Remove** deletes one, and **Load file…**
  runs Nota in a language file from disk, listing the entries it cannot use. The choice applies
  after a restart, and the row says so, with a **Restart** button that closes Nota by its usual
  path (unsaved changes first). A stored language that is not installed yet is fetched in the
  background at start and the status bar offers the restart; with update checks off, Nota asks
  the network only when you click. Menus, panels, dialogs, tooltips, status and error messages
  and the command palette follow the language; device and parameter names, and anything you
  typed, stay as they are; a text a language lacks shows in English. `NOTA_UI_LANGUAGE` (a
  code or a language file's path) sets the language for one run. On macOS the system's own
  text (application menu, open and save panels) follows the language from the next start. The
  Remote phone page, MCP tool descriptions and logs are not translated.
- **Shortcuts**: every keyboard shortcut, editable (custom keys, conflicts, reset); mouse gestures for reference.
- Settings, logs and autosaves live in `~/Library/Application Support/Nota/` (macOS) and
  `%APPDATA%\Nota` (Windows).

---

## MCP / AI control

A built-in **MCP server** (over HTTP, loopback `127.0.0.1` only) lets an AI (Claude Desktop
or Claude Code) write music directly in the open Nota project. Enable it in Settings →
AI control (MCP); it is off by default. Every edit goes through undo and
appears in the UI immediately.

**One device interface**: four tools work on every device — a built-in audio effect, MIDI
effect or instrument, a device inside a rack chain, and hosted plug-ins — addressed as
`{track, chain: audio | midi | instrument, index, rack?}` (the master by its `masterTrackId`).
`describe_device` lists what a device is, the values its profile sets in units, its indexed
parts (an EQ band, an Arp step), its readouts and actions, and its raw parameters (plug-ins
also with id, display text and category, filtered by `group` and paged with `offset` /
`limit`, 1–256, 64 by default, with the total in `parameterCount`; Serum 2 controls are grouped into oscillators, filters, envelopes, lfos,
macros and global). `get_device_state` reads it in units, with the summary and live reading
text of built-in effects. `set_device_params` changes values in units, one part, or raw
parameters by index or id, all or nothing, in one undo step. `run_device_action` runs a
named action (Level `match`, Arp `restart`) or a numbered effect command. 32 built-in kinds
have a profile; every other device is reached through its raw parameters.
**Device skills**: each of 36 built-in devices has a skill — what it is for, signal flow,
the parameters that matter, recipes, common mistakes and what to check, with its text and
command ids. **Genre and workflow skills**: 100 genres (tempo, drums, bass and harmony,
devices, arrangement, mix) and 5 mixing jobs, built in too. `describe_device` names a device's
skill; `list_skills`, `search_skills` (by device kind, plug-in, genre, tag or free text, in
English or by a genre's Russian name; also finds registry skills Nota doesn't have) and
`get_skill` (also `nota://skills/{id}`) read them as reference material. Skills installed in the data folder's `skills/` replace a built-in one
written for the same device version. **Downloads**: `list_downloads`, `install_downloads` and
`remove_downloads` reach the skill registry and the plug-in and sample-pack stores (`source`:
`skills`, `plugins` or `packs`), listed by text in short answers; a downloaded plug-in skill's control map applies to that
plug-in. Every install or removal an
agent asks for opens one prompt in Nota listing each item with its size, licence and source,
and only the ticked items are installed; a plug-in install rescans the store folder and
returns the new plug-in ids, and a plug-in the store lacks is refused with its vendor link.

Coverage:
- **Transport**: play/stop, tempo, time signature, loop, metronome, loop record mode
  (`set_loop_record_mode`; `get_transport` reports it), discard and retry the take being
  recorded (`retry_take`).
- **Project**: `get_overview` (a full snapshot); the arrangement's sections
  (`list_sections`, `set_sections`) and rearranging the song by them (`move_section`,
  `duplicate_section_with_content`, `delete_section_with_content`); version history — `list_versions` (with what
  each changed), `save_version` with a note, `switch_version`, `annotate_version` (name, note,
  star). Deleting versions stays with the user.
- **Tracks**: add and remove, volume/pan/mute/solo, groups and their Link, sends.
- **Instruments**: add by kind, read and write them through the device tools, turn
  on or off (`set_device_bypass` with device index -1; `get_overview` shows it), replace with
  another built-in or an empty rack (`set_track_instrument`); Nota Twin's sides, parts,
  matrix and patterns (`set_twin_morph_side`, `copy_twin_side`, `copy_twin_part`, `set_twin_route`,
  `get_twin_pattern`, `set_twin_pattern`, `twin_pattern_to_clip`).
- **Moving devices**: `move_device_to_track` moves or copies an audio effect, a MIDI effect or
  the instrument to another track, with its automation.
- **Audio effects**: add, remove, reorder, bypass, parameters; load an audio file into a
  device (a Nota Chamber impulse response) and read its resource text (IR names).
- **MIDI clips and notes**: piano roll — add a clip, read/write/append/clear notes, move
  and split; read and write a clip's controller curves (sustain, wheels, any CC).
- **Automation**: create a lane (volume, pan, a send by its return's track id, a device, plug-in or instrument parameter, a
  MIDI controller with `target: "midi_cc"`), read and write points — on the master too (tempo, pan, master device parameters;
  `set_master_pan` sets its pan). A lane is named by its id, which stays the same for the life of
  the project, or by its target with the device and parameter.
  `list_automation` marks
  lanes a hand move has overridden; `reenable_automation` gives one lane or all back.
- **MIDI effects** and engine status.
- **Themes and skins**: `list_themes`, `get_theme` (the file, as a template),
  `get_theme_catalogue` (every colour token with what it colours, the radius steps),
  `list_system_fonts`, `validate_theme` (every problem and readability warning).
  `preview_theme` returns a PNG per part of the app (overview, top bar, arrangement, mixer,
  device rack, piano roll, browser, Preferences, a menu, a dialog) rendered offscreen in that
  theme. `save_theme`, `apply_theme`, `try_on_theme` / `revert_try_on`. `set_look` switches
  between the new and the classic look; `list_themes` reports the look, and `get_theme`
  (a built-in's classic palette) and `preview_theme` take an optional `look`.
- **Session**: the clip launcher (grid snapshot with clip and scene properties, create, copy,
  move and clear slots, read and write slot notes, loop length, clip name / colour / launch
  mode / quantize / legato / loop / follow actions, scene name / colour / tempo / signature /
  follow, insert / duplicate / capture / move / delete scenes, stop buttons, launch and
  release a slot, launch and stop a scene, cancel a queued slot or scene launch
  (`cancel_slot_launch`, `cancel_scene_launch`), launch quantization, the follow switch, slot and
  scene recording with a fixed length, a slot's own take length (`set_session_slot_take_length`),
  a slot's landing rule (`set_session_slot_landing_rule`),
  stopping one recording slot, back to arrangement, slot ↔ arrangement).
- **Racks** (Instrument/Drum): chain snapshot, add, duplicate and remove a chain and change its
  instrument, parameters, mix (gain/pan/mute/solo), key and velocity zones, trigger note,
  8 macros and their mappings (range, curve), rack volume, glide and mono, a chain's MIDI
  effects (`*_rack_chain_midi_fx`); for the Drum Rack, per-pad choke/tune/decay and kit
  swing/humanize.
- **MIDI Effect Rack**: snapshot, chains and their MIDI effects, zones, select ranges,
  transpose, velocity scale, Parallel/Select, selector, merge and pass-through, macros and
  mappings (`get_midi_rack`, `midi_rack_*`).
- **Samples**: create a Sampler or Grain with a file (optionally taking the root from the file
  name), load a sample onto a track or into a rack chain, read sample info, and read / shape a
  Sampler in real units (`get_device_state`, `set_device_params`).
- **Mixer**: sends to returns, the return list, track and master meters, record source.
- **Sidechain**: `list_sidechain_sources` (tracks with their pads / chains / voices and the free
  routes), `set_device_sidechain` / `get_device_sidechain` with a `sourcePart`, and Nota
  Flux's React with `set_instrument_sidechain` / `get_instrument_sidechain`.
- **Plugins**: list enabled AU/VST3/VST2 plug-ins, look up by id, add as an instrument or
  insert effect, open and close the editor, read and write parameters and state.
- **Presets**: factory (list, apply to a new track or in place) and user (list, apply,
  save); `read_preset_state` reads a device's loaded preset and whether it has changed.
- **Audio Effect Rack**: snapshot, Parallel/Series/Select mode, dry/wet, volume,
  chain-select, add, duplicate and remove chains, parameters, 8 macros, the selector as a
  macro target.
- **Export** the master or stems to WAV (pcm16/pcm24/float32), FLAC (pcm16/pcm24) or
  MP3 (CBR 128–320 kbps) — `format` picks it, `bitrateKbps` tunes MP3, `startBeat` sets
  where the render starts.
- **AI models**: `list_ai_models` (installed or not), `separate_stems` (a clip → a group of
  Drums / Bass / Other / Vocals tracks), `convert_audio_to_midi` (melody or harmony with
  basic-pitch → a new MIDI track), `generate_audio` (a loop, melody or vocal from a description,
  fitted and placed). Installing models and accepting their terms stays with the user.
- **Nota Mosaic**: read and shape it, edit zones and groups, import SFZ or an SF2 preset, map a folder of
  samples by name, list and load its factory and pack presets (see Nota Mosaic above).
- **Sample library**: `search_samples` (kind, BPM range, key, words in the path),
  `get_sample_info`, `find_similar_samples`, `get_project_key` / `set_project_key`.
- **MIDI routing over MCP**: External MIDI destinations and channels, project output roles
  (create, rename, rebind, delete), track MIDI inputs as port lists, and the MIDI routes
  overview (`get_midi_routes`).
- **MIDI devices and MIDI Learn over MCP**: list connected MIDI inputs, toggle listening,
  survey the controller's CCs and notes, view and edit bindings (range, inversion,
  deletion), and enter learn mode.

### Selecting MCP toolsets

Launch Nota with `--mcp-toolsets=mixer,plugins` to expose mixing and plug-in
controls together with the core tools. The MCP switch in Settings still
controls whether the server runs. Restart Nota to change selections.

| Toolset | Operations |
| --- | --- |
| `core` (always included) | Project overview, undo, redo and transport |
| `project` | Sections and saved versions |
| `arrangement` | Track editing, MIDI clips, routing and automation |
| `session` | Session clips and scenes |
| `mixer` | Track and master levels, pan, sends, returns, inputs and meters |
| `devices` | Audio effects, MIDI effects and effect racks |
| `instruments` | Instruments, sampler, kits and instrument racks |
| `library` | Samples and presets |
| `plugins` | Hosted plug-ins |
| `controllers` | Controllers and MIDI hardware |
| `export` | Master and stem exports |
| `ai` | Stem separation, model listing and audio-to-MIDI |
| `settings` | Engine information, preview and themes |
| `scripting` | Script tools, custom devices and enabled user tools when scripting is available |

Use `--mcp-toolsets=core` for the smallest list. Omitting the option or using
`--mcp-toolsets=all` keeps the normal catalog. Supply the option once. Empty
or unknown group names prevent server startup and produce a log entry.
This option affects external MCP clients only. It leaves the built-in
Assistant and existing feature gates unchanged. It does not provide a
security boundary or make the session read-only.

---

## Scripts and your own tools

- **Scripts panel** on the right, above the Assistant (View → Scripts, the title-bar key, the
  palette's Show scripts); with both open they split the height (drag the splitter, double-click
  it to reset). A picker with the project's scripts and the library's, a code editor (line
  numbers, syntax by weight, the failing line marked), Run / Stop (Ctrl+Enter, Ctrl+S saves),
  a folding tool section and a console with the run's log lines.
- **JavaScript over every MCP operation**: a script calls `nota.<operation>({...})` for any
  tool the MCP server has (`nota.list()`, `nota.describe(name)`), plus `log`, `warn`,
  `clamp`, `jitter`, `seed`. A run is **one undo step**; an error, a limit or Stop reverts
  it and says the line. Sandboxed: no files, network, timers or .NET; limits of 2 s,
  10 M statements, 64 MB and a recursion depth of 256.
- **Your own tools**: `export default tool({ name, description, can, params, run })` with
  typed parameters (`number`, `int`, `percent`, `ms`, `yesNo`, `text`, `choice`, `track`,
  `clip`, `device`). A tool is published as `user_<name>` to the MCP server and the
  Assistant (live: an edit or turning it off updates the list) and appears in the command
  palette under **Your tools** (a tool with parameters opens a form there: value bars,
  switches, choices, a track; Enter runs). `can` (read / change / destroy) caps what it may
  call; a deleting call asks first from the panel.
- **Keys and MIDI for your tools**: each tool is a key action in Settings › Shortcuts ›
  Your tools (kept by the tool's id, so a rename keeps the key); MIDI Learn maps a
  controller to the open tool's Run button — a note or button runs it with its defaults, a
  knob sets its first number parameter (runs coalesced, one movement one undo step).
- **AI drafts**: the AI can list and read your tools and propose a new version
  (`list_user_tools`, `read_user_tool`, `draft_user_tool`); a draft never runs until you
  **Allow** it, and your allowed version keeps working meanwhile; the editor shows the draft
  as a diff (added and removed lines marked). The Assistant knows which
  script is open ("fix this", "add a parameter"); `read_user_tool` without an id reads it, and
  a draft for it shows in the editor at once.
- **Listeners**: `on(event, handler, { onStop, ...filter })` for `transportStart`,
  `transportStop`, `bar`, `beat`, `section`, `tempo`, `macro`, `param`, `midiNote`, `midiCc`,
  `selection`, `clipLaunch`, `sceneLaunch`, late by at most one UI frame. Edits a listener makes
  leave no undo step; on stop they are restored (default, a hand edit meanwhile becomes the
  value to restore) or kept. One run at a time per listener, the latest event kept; 50 ms,
  500 k statements, 16 MB; three failures in a row turn it off. Change, never destroy. The
  inspector's Listens to shows each with its filter, On stop and whether it is on.
- **Tool patches**: a tool drawn as boxes and wires in the **Patch editor** (New tool patch
  in the Scripts list). Boxes: 14 events, every catalogue operation, the user's tools, If,
  For each, Repeat, Print, Math, Compare, And/Or/Not, values (number, text, yes/no, track,
  random, tool parameter, get), lists. Event wires dashed, value wires solid, checked as you
  wire (a refused wire says why); unwired inputs set on the box; errors outlined on the box,
  a failed run's box too. Undo / Redo, saved on every change; Show as script prints the
  JavaScript it lowers to (read-only). Saved as `<id>.patch.json` in the library or the
  project. MCP `draft_tool_patch` drafts one for review.
- **Trust**: scripts are saved in the library or embedded in the project (format v38). A
  project's script from outside this Nota opens off until you allow it; changing a script
  outside Nota turns it off again. **Review** lists them, each with its text or its changes
  since you last allowed it here: Allow one, Allow all or Keep off.
- **Custom audio effect** (device kind 28, browser › Audio effects › Custom): an effect written
  as a DSP script (a JavaScript subset: `params` of hz, db, percent, ms, choice, toggle; `state`;
  fixed-bound `for` loops; helper functions) compiled to a verified device program that the
  engine's `customdevice` module interprets on the audio thread with no allocation or locks.
  Library: math and conversions, smoothing, filters (lowpass, highpass, bandpass, svf, ladder,
  biquad, allpass), oscillators and `lfo`, envelope follower, sample and hold, delay `buffer`s,
  a scope tap. Knobs on the
  card per parameter (automation, MIDI Learn); Edit (or Edit script in the card's menu, or
  Edit custom device script in the palette) opens the script window, with a CPU chip for the
  share of each block the script takes: names complete and the script is checked as you
  type, Apply (Ctrl+S) is one undo step with a 10 ms cross-fade, values carried over by name.
  Faults (non-finite output, dropout, over-run) stop it and pass the audio through, shown on
  the card with Turn on; an untrusted script passes through until allowed. Saved in the
  project as `custom/<fingerprint>.js` and kept in the data folder's `scripting/devices/`, where
  a project missing one finds it; the Scripts panel's trust bar counts untrusted devices. MCP `list_dsp_library`, `read_custom_device`,
  `check_dsp`, `draft_custom_device`.
- **Custom MIDI effect** (MIDI effect kind 7, browser › MIDI effects › Custom): a MIDI effect
  written as a script of the same language — `onNote(n)`, `onNoteOff(n)`, `onTick(t)` and
  `send()` of the note, a spread copy (`{ ...n, pitch, velocity, at }`) or `noteOn()` /
  `noteOff()`, placed to the sample; `beats()` for tempo-relative time; `random`, `quantize`,
  `chordNote`, `counter`. Held notes are tracked: echoes end with their note when there is no
  `onNoteOff`, and a new script, bypass, a reset or a fault ends what was sounding. Same card,
  editor, trust, undo and project storage as the Custom audio effect. No `onCC` yet.
- **Device patches**: any custom device drawn as boxes and wires in the editor's **Patch**
  view (`"format": "nota.patch"`, kind `audioEffect` / `midiEffect` / `instrument`). Boxes from
  the DSP library plus In / Out, Parameters, Number, Delay 1 sample (loops), Formula (DSP
  script over named inputs and outputs) and Script (a code-written device as one box). Audio,
  control, note and trigger ports; control into audio is allowed. A patch lowers to DSP script
  and compiles like code, so patch and code play the same; **Convert to code** keeps the
  lowered script. Errors name the box or wire, a formula's its line and column. Draft diff
  marks new and changed boxes. Box search (also over the board), family chips, zoom, fit and
  a map; an inspector for the picked box. **Card** is a visual card editor: knobs, value
  bars, switches, segments, dropdowns, numbers, labels, sections, meters and scopes of a tap,
  placed freely on an 8 px grid (`card: { controls }`); a script's `card: { sections }` still
  works. Limits: 512 boxes, 2048 wires, 64 parameters. MCP
  `list_patch_blocks`; `check_dsp` and `draft_custom_device` take patches.
- **Custom instrument** (instrument kind 20, browser › Instruments › Custom): an instrument
  written as one voice of the same language — `voice: { noteOn(), noteOff(), process() }`
  with the note record (`pitch`, `hz`, `velocity`, `gate`, `pressure`, `slide`, MPE per note)
  and `voices` 1–64. The built-ins' voice stealing; per-voice state and per-voice copies of
  every oscillator, filter and envelope; `adsr()`. Up to 8 `sample()` slots, loaded on the
  card (picker or drop, mono, up to 10 min) and played with `.play(speed, loop)` (mono or
  stereo), `.read()`, `.length`, `.rate`; saved in the project as
  `custom/samples/<fingerprint>.wav` and named by fingerprint in the instrument's state, so
  undo and opening a project load them again. A new script takes over with no voices while
  the old ones fade out over 10 ms. The card counts sounding voices against the script's.
- **Saved custom devices and sharing**: a custom device card's own menu section — **Save**
  (under the device's name, replacing that copy), **Save as…** (renames the source, a new
  copy), **Export…** — keeps devices in the data folder's `scripting/devices/library/` as
  `<id>.notadevice` (JSON: format, version, id, kind, name, author, version, description,
  source). The browser lists them in a **Patch** section after Built-in and Plug-ins on their
  kind's tab; double-click or drag adds one with its source. Patch rows: Export…, Import
  device…, Delete (to the trash); palette **Import custom device…**. User tools export and
  import as `.notatool` from the Scripts panel. Imports stay untrusted until allowed; a newer
  format, a file that is not one, or a kind that does not match its source is refused. A
  project copy that differs from the kept one is never replaced silently: **Update library** /
  **Update project** on a tool, **Use the saved version** on a device's card.

---

## Other

- **Undo/redo** for every editing operation.
- **Semantic versioning** with a single source of truth (`VERSION`), a changelog in Keep a
  Changelog format, and `vX.Y.Z` git tags.
- **License**: AGPL-3.0-only.
- **Building** uses `./scripts/build.sh` on macOS and Linux and `scripts/build-win.ps1`
  on Windows. Launch a local build with `./scripts/run.sh` on macOS and Linux or
  `pwsh scripts/run.ps1` on Windows. Packaging uses `bundle-mac.sh`, `package-dmg.sh`,
  `package-win.ps1`, and `package-linux.sh`.
- **Release CI**: a GitHub Actions workflow builds and packages every target (x64 + arm64
  across macOS, Windows and Linux) on a `vX.Y.Z` release tag, and drafts the GitHub release
  with the curated `release-notes/X.Y.Z.en.md` as its body.
- **Nota.UI**: the colour themes, styles, icons and shared controls are a separate library for
  Avalonia apps, with the four built-in themes, an app's own accent and its own theme file.
  Knobs, sliders, faders, wheels and number boxes bind their value, range and default, and
  report where a change begins and ends, so an app can make it one undo step.
  Level and gain reduction meters, a colour picker, context-menu rows and a base for filter graphs are there too.
  The **Nota.UI Showcase** app (`showcase/`) shows the palettes, type, text states, shapes,
  icons and each control in every state, with code to copy. It runs on the desktop, in a browser,
  on Android and on iOS.
- **Tests**: an engine smoke test after every build, and a performance gate on engine
  pull requests: instruction counts (fails above 1%) and timing (above 15%) per scenario
  against the base branch, plus an idle-CPU check on all three OSes
  (`scripts/perf-gate.sh`).
- **Accelerated FFT**: spectral processing (convolution, analyzers) runs on Accelerate on
  macOS and PFFFT on Windows and Linux.
- **Third-party notices**: bundled/linked dependencies and their copyrights are recorded in
  [`LICENSES/THIRD-PARTY-NOTICES.md`](LICENSES/THIRD-PARTY-NOTICES.md).
