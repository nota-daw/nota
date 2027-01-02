<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Changelog

Every notable change to Nota is recorded in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the
project follows [semantic versioning](https://semver.org/): `MAJOR.MINOR.PATCH`. The
version in `VERSION` is the single source of truth. Entries run newest first. The app's
"What's New" window shows the user the new entries once, after the first launch on a new
version.

Changes accumulate under `## [Unreleased]` as they merge into `main`, **without** bumping
`VERSION` — that is not a release yet. A release is a separate, deliberate act:
`[Unreleased]` is promoted to a dated version, `VERSION` is bumped, a `vX.Y.Z` git tag is
created, and the build-and-publish run starts.

This file is the working log and is never rewritten for publication. The published text —
the GitHub release and the news posts — comes from the curated, summarised
`release-notes/X.Y.Z.en.md` and `release-notes/X.Y.Z.ru.md`.

Entry categories: `Added`, `Changed`, `Fixed`, `Removed`.

## [Unreleased]

### Added

- **Modulate the modulators** (#1539, #1249). In Modular, every modulator has a CV input. Drop a cable on any of its rows, such as
  an LFO's Rate, or on the diamond in the middle of another cable to drive that cable's depth. Modulators may also drive each
  other in a loop, or themselves.
  - Several sources on one parameter now add up. Before, only one of them was heard.
  - A modulated row shows how far its sources reach and where the value is now. The parameter's menu lists the sources
    with their depth, adds one, or removes them all.
  - A cable's editor has a **Curve**: Linear, Exp, Log, S, or one you draw.
- **LFO, redrawn** (#1539, #1250). Draw the shape, or take one from a wavetable, in a window of its own. **Warps** bend, skew,
  mirror, fold, sync, quantize or smooth it, in any order.
  - Rate reads in notes, Hz, ms, seconds or as a pitch. Phase takes degrees or a time.
  - **Retrigger** starts the cycle with the song, with each note, with each note at a random place, or never. Min, Max and Amount set the range.
- **Random and Steps** (#1539). Two new modulators. Random gives a new value on each step, held or sliding. Steps plays a
  pattern of up to 32 steps that you draw, as levels, gates or triggers.
  Both take automation on Rate, Phase and Amount, as LFO does.
- **Replace a modulator** (#1539). The chip in a modulator's header swaps it for another kind and keeps its cables and, where it can, its settings.
- **Controller in Nota Remote** (#1622). One screen to play and shape the sound at once: the device's LED display and
  eight knobs, with keys, pads, a scale or chords under them. Hold notes with some fingers and turn several knobs with others.
  - The layout fits the phone upright and on its side, in a browser or from the Home Screen; a tablet shows keys and
    pads together, each with its own octave or bank buttons. A button hides the list of screens for larger keys.
  - Pitch and modulation wheels and sustain, recorded into the take. They are let go when the track changes, when you
    leave the screen and when the phone disconnects.
  - A track with no instrument gives the whole screen to the display and the knobs.
  - Two knobs of one drum pad turned at once are an undo step each, here and on the on-screen controller.
- **Nota.UI Showcase on Android and iOS** (#1557). The gallery of Nota's shared controls now also builds for phones.
  On a touch screen, a finger on a knob, slider or fader changes its value and no longer scrolls the page.
- **A pad's wave on the LED display** (#1597). A Drum Rack opens on a **Pad** page in Nota Remote's Macros and on the
  on-screen controller: the pad you hit last, its wave with the playhead, and eight knobs for that pad. A pad you are
  turning stays for two seconds after you let go. A pad with a synth or an effect chain shows its sound as it plays.
- **Tracks and groups on the LED display** (#1597). Every track has an entry of its own before its devices, with volume, pan and
  sends on the knobs. An audio track shows the wave of the clip that plays, a group the sound of its tracks.
- **Send automation** (#637). Every track and group has an automation lane for each return: choose **Send A · Reverb**
  after **Pan** in the lane's target menu. Its lane is in Modular's **Timeline** too.
  - Draw it, or record it by moving a send in a track header, the Mixer, the Session mixer or the **Sends** card. A hand
    move overrides the lane until you re-enable it, as with volume.
  - A lane stays with its return when another return is deleted, and plays the same in an export.
  - Send lanes already saved in an older project stay silent, so it sounds as it did. Right-click the send and choose
    **Re-enable automation** to hear one.
  - The assistant and MCP clients can add, read, write and remove send lanes.
- **Automation in Modular** (#1607). The **Timeline** under the graph shows the selected track's clips and a lane for every
  automated parameter. Edit them there as in the Arrangement, or right-click a control on a node for **Show automation**.
- **Automate CV nodes** (#1607). LFO, envelope follower, MIDI→CV, ADSR, Macro and Math take automation on every control that
  shapes their signal, in Modular and in the Arrangement. These controls also take MIDI Learn.
  - A duplicated track now keeps its CV nodes and the links inside the track, those into a rack included.
    Lanes and arpeggiator targets inside a rack also work in the copy.
- **Sidechain source on the small plug-in card** (#551). The Sidechain line on an S card is now a list: pick None, a track or one
  of its pads, chains or voices without switching the card to L. Picking a source, on S or L, can now be undone.
- **Turn plug-in formats on and off** (#306). Preferences → Plug-ins → **Formats** has a switch for each format. One that is off
  isn't scanned, and its plug-ins are hidden when adding devices; saved projects still load them. Turning a format on
  scans only that format.
- **Nudge clips by samples** (#339). Ctrl+Alt+← / → (⌘⌥ on macOS) moves the selected clips by 10 samples, with Shift by
  1 sample. The keys can be changed in Settings → Shortcuts.

### Changed

- Projects from earlier versions sound as they did (#1539). Where several cables met on one parameter, those that were not heard open
  at 0 % depth, so raise it to hear them.
- **Nota Remote has four tabs** (#1622): **Controller**, **Scenes**, **Mixer** and **⋯**. Pads, Keys, XY, CC and Macros are
  in the **⋯** menu, above the settings that were in the header's menu; **Follow the controller** is there too. Several
  knobs on **Macros** can now be turned at once. A phone opens on the screen it showed last, a new one on Controller.
- **Moving a send is one undo step** (#637), from every control that shows it, a MIDI controller and MCP. A recorded move
  and its level undo together.
- **LED screens redrawn for every built-in device** (#1597). Nearly every knob now changes the picture above it, the values read
  as on the device's card, and names no longer overlap or repeat. A line under the picture shows all eight knobs.
  - Nota Twin has eight new pages, and Delay's are split into Main, Time and More.
  - While a device follows the tempo, its Rate and Time knobs turn the note values that are in use.
  - Pages you edited yourself stay as they are.

### Fixed

- **Right-click menus on controls** (#1607). **Type value…** is back in the menu of every control that takes automation, and
  Modular's CV items are back on device parameters there.
- Nota Remote lists groups when you choose a track (#1597).
- Editing cursors on macOS are no longer twice their intended size on Retina displays.
- Saving a project no longer stores zeros or extra bytes when a plug-in's state
  changes size while Nota reads it (#1608).
- **A project with missing audio keeps its clips and its recordings** (#1573). When a file isn't there, for example
  because iCloud or Dropbox hasn't downloaded it, what plays it is silent and a message names the file. Saving keeps
  the clip, take, Session clip or sample, and no longer deletes the file when it arrives. Open the project again to
  hear it. Before, such clips were removed and the next save could delete the recording.
- **A missing plug-in instrument keeps its sound** (#1572). The track stays silent and its card says that the plug-in isn't
  installed, in place of an empty Volt. Saving keeps its settings, so the sound is back once the plug-in is installed.
  Plug-ins inside racks keep their place in the same way.
- Convert and the AI tools no longer crash Nota on a long audio clip, one that plays from disk (#1566).
- Notes copied with Ctrl-drag in the Piano Roll no longer disappear when you release the mouse (#1474).
- Downloading a model or a sample pack no longer stops with "0 MB available" when there is free space (#1478).
- The BPM filter panel in the browser stays open while you set the range (#1485).

## [0.65.1] — 2026-12-31

### Added

- **CLAP, LV2 and VST2 plug-ins in Downloads** (#1588). Settings → Downloads → Plug-ins lists plug-ins of
  all four formats from the registry, not only VST3.
  - Each row names the format, and a second row of filters shows one format at a time.
  - Install, update and remove work the same for every format. VST3 plug-ins you already have stay as they are.
  - A project that misses a CLAP, LV2 or VST2 plug-in offers to install it, as it did for VST3.
  - The assistant sees each plug-in's format and can install all of them.
- **An RPM for Fedora, RHEL and openSUSE** (#1593). Each release has one for x86_64 and one for aarch64, next to
  the AppImage. It adds Nota to the application menu and installs the libraries it needs. The package and its command
  are `nota-daw`, and new versions come from the release page, not from Nota's own updater.
- Editing cursors show the active note tool, clip loop and stretch handles, curve bends, Ratchet steps, pan and zoom (#1473).
- **Preset panel on every device** (#1567). Click the preset name in a device's header for a panel with
  search, categories and your own presets, in place of the long menu.
  - A click or **↑** / **↓** loads a preset and the panel stays open, so you can try one after another while
    the song plays. The computer keyboard then plays notes, not the search. **Back to …** restores the sound you had when you opened it, with your changes.
  - **Favorites** keeps the presets you star, in every project. **My presets** lists the ones you saved for
    this device and loads them in place. **Save as…** is in the panel too.
  - A device with 16 presets or fewer shows a small list without search or categories.
- **More than 1,300 new factory presets**. Every instrument you can add now has at least 100, except
  Nota Rhythm, which has its kits.
  - They cover current electronic music: hard techno rumble and hoover, amapiano log drums, UK garage
    organ bass, dubstep growls, dub chords, liquid pads, hyperpop leads, lo-fi keys and more.
  - The audio and MIDI effects have more starting points too, most of all Nota Color, Shifter, Vocoder,
    Transient and Fusion.
  - Nota Mosaic has 17 new built-in multisamples, such as prepared piano, harmonium, cello, choir, flute,
    kalimba, gamelan and vocal chops. Nota makes each one the first time you load a preset that uses it.
- **Edit cursor** (#1560). Cut and paste in the Arrangement while the song plays: click a lane or a clip
  during playback to place a second, still line there. Split and Paste use it instead of the moving playhead.
  - Placing it pauses Follow, so the place stays in view. When it is out of view, its arrow on the ruler
    brings it back.
  - It stays after Stop, until the next click on a lane. **Esc** removes it. Without it, edits go to the
    playhead as before.
- **Nota.UI** (#1557). Nota's colour themes, styles, icons, knobs, sliders, faders, number boxes,
  meters, menus, graphs and other shared controls are now a library of their own that other Avalonia apps can build on. A new gallery app, **Nota.UI Showcase**, shows the
  palettes, type, text states, icons and each control in every state, with its code, on the desktop or in
  a browser. Nota looks and works as before.
- **Solo and Mute show what you hear** (#370). In the Arrangement, the Mixer and Session:
  - While something is soloed, **M** is tinted on every track the solo silences. Click a tinted M to clear
    every solo. A track's own mute keeps its solid colour and is not touched.
  - Clips you can't hear are dimmed in the Arrangement, more lightly than on a track that is off. They can
    still be edited.
  - Alt-click **S** solos that track alone; again clears it.
  - **Solo safe**: Shift-click S, or the track menu, keeps a track audible while others are soloed, such as
    a reverb or a guide vocal. S shows a shield. It is saved with the project.
- **ARA2 plug-ins** (#668). VST3 plug-ins that support ARA2, such as pitch and timing editors, work on
  the audio clips of a track directly: no recording into the plug-in and no playing the song through first.
  - **Edit in** in an audio clip's menu lists them and puts the picked one first in the track's chain, with
    all of the track's audio clips. Adding one from the browser does the same.
  - Its card has the sizes **S**, **L** and **ARA2**. In ARA2 the plug-in's own editor is in the card.
    One that needs more height opens in a panel above the chain, and either can move to its own window.
    The editor follows the clip you select.
  - Move, trim, split, loop, copy and warp clips as before: the edits stay with them. A clip plays as
    recorded until its analysis is done, with a thin bar for the progress. Export, freeze and bounce wait
    for it, and you can cancel.
  - A warped clip is stretched by the plug-in when it can; the Warp section says so.
  - **Convert** in the clip menu can put the notes the plug-in found on a new MIDI track.
  - Edits are saved with the project.
- **CLAP plug-ins** — scan installed instruments and effects in **Settings → Plug-ins → CLAP**,
  open their native editors, automate controls and recall their settings with the project. (#75)
- **LV2 plug-ins** (#74) — on Windows, macOS and Linux, scan installed instruments and effects in
  **Settings → Plug-ins → LV2** and use them like other plug-ins, with automation and saved settings. A
  plug-in's native editor (Win32, Cocoa or X11) opens in a window; plug-ins with other editors show Nota's
  parameter view. Searches `LV2_PATH` or the standard folders.
- **Generate audio** (#1527). A new panel makes loops, melodies and vocals from a description, on
  this computer, and places them in time and in key: the sparkle button in the toolbar, View →
  Generate audio or the command palette. A key can be set for it in Settings → Shortcuts.
  - Pick **Loop**, **Melody** or **Vocal** (with lyrics, 1 to 4 variations) and a length in bars or the
    Arrangement selection. **Suggestions** build the description from 107 genres, sounds and voices.
  - Every result is cut to whole bars from a downbeat and warped to the project's grid. Melodies
    and vocals are checked against the key and moved only when their notes clearly do not fit.
    **Voice only** cuts the voice out of the song.
  - The first variation lands on a track as one undo step. Play the others in time with the
    project, press **Replace**, or drag one to a track or Session slot. The files stay in the Generated
    folder of your samples, so a project opens without the model.
  - The model is an optional download: **ACE Music V1 Flash** by [ACE Music](https://acemusic.ai), whose
    terms are shown and accepted first, or **ACE-Step 1.5** (MIT). Change it in the panel or in
    Settings → Downloads → AI models. Nothing you write or make leaves the computer.
  - AI tools: `generate_audio` makes and places one piece. Models and their terms stay with you.
- **Deactivate tracks** (#545). Switch off a track you don't need now and it stops using the
  processor and memory: nothing on it plays, it adds no delay to the other tracks, and its plug-ins
  leave memory. Its clips, devices, settings, mute, solo and arm stay as they are.
  - Right-click a header and choose **Deactivate track**, or press `0` after clicking a header. It
    works on a group, with everything in it, and on several selected tracks, as one undo step. With
    clips selected `0` still deactivates the clips.
  - A track that is off is greyed out in the Arrangement, the Mixer and Session, with a power icon
    beside its name. Click the icon, or **Activate** in the device panel, to bring it back: its
    plug-ins load again in the background with the settings they had.
  - The state is saved with the project. Plug-ins of a track that is off aren't loaded when the
    project opens, nor for an export.
- **Nota Transient** shapes the attack and the sustain of a sound without a threshold, so it
  behaves the same at any level (#670). Attack and Sustain go from −100 to +100 %; Speed,
  Rise and Release set how the detector follows each hit, and Lookahead delays the sound by
  20 ms (with delay compensation) so the attack boost or cut is in on the hit's first sample.
  Focus shapes the full band, only the lows or only the highs around Split. Another track
  can drive the detector through its sidechain, with a 12 / 24 dB high-pass on the key and
  Listen. Clip, Gain and Dry/wet follow. The card has S and L sizes: L shows the input with
  the gain change drawn over it, and the key's spectrum with a draggable high-pass. Includes
  16 factory presets.
- **Interface font of your choice** (#1443). Settings → Appearance → Interface font: any font
  family installed on this computer sets the interface's words, live and saved — over every
  skin, like a skin's own font.family. The Scripts editor keeps its monospace; under the New
  look the values and readouts follow the choice, under Classic they stay monospaced.
- **On-screen controller** (#1483). A MIDI controller on the screen, for playing and shaping sound
  without hardware: the piano-keys button in the toolbar, View → Controller or the command palette
  shows it under the other panels, or in a window of its own.
  - **Keys**: play with the mouse, a touch screen or the computer keyboard, as a piano, in the
    project's **Scale** or in **Chords**. Held notes and the notes a clip plays light up. While the
    controller is shown, typed notes play its track; hidden, the armed tracks, as before.
  - **Display and knobs**: the device's picture in the track's colour, as in Nota Remote, and eight
    knobs with its pages. Track, device and page steppers walk the project; with **Follow** on, the
    controller and Nota select together.
  - **Pads**: sixteen of them, with the names of a drum rack's sounds.
  - **Wheels and sustain**: the pitch wheel springs back, the mod wheel stays, **Sustain** holds the
    notes until you press it again. All three are recorded with the notes.
  - Knobs and wheels also turn with the arrow keys: Tab to one, Shift for fine steps, Delete for the
    default.
  - **Transport**: position, tempo, stop, play, record, loop, metronome, tap, undo and redo.
  - It fits any size: what has no room moves into tabs, and the display always fills its glass.
  - When the screen is too low for the Mixer beside it, the Mixer folds away until there is room.
- **Empty instrument tracks and default instrument preference** (#451). Choose what a new
  instrument track starts with in **Settings -> Editing -> Default instrument on new track**
  (**Nota Volt** or **None (empty)**). An empty instrument track shows a **Drop an instrument
  here** placeholder in the device chain (click to open the Browser on Instruments, or
  drop/double-click any instrument to load it in place), and removing an instrument from a track
  now clears the instrument slot instead of deleting the track.
- **Mixer Devices section on strips**: every track and return strip now shows a Devices
  section between the pan control and the fader, listing its MIDI effects, instrument and
  audio effects in signal-flow order. Each bypassable device has a switch that dims the row
  and follows the Devices panel and MCP; double-clicking a row opens the device, and
  the dashed **Add device** slot opens the Devices panel to add one. A footer **Devices**
  toggle hides it (it also auto-hides first when the Mixer is short), and compact strips
  show the first audio effect (#478).
- **An agent can name an automation lane by what it controls** (#636). The MCP tools
  `get_automation_points`, `set_automation_points` and `remove_automation_lane` take a `laneId`, or
  a `target` with its device and parameter ("device_param", device 0, parameter 1). The id stays
  with the lane while other lanes, devices and returns change, and after a save and reopen;
  `list_automation` shows it. A call that names no lane, or two different ones, is refused and
  changes nothing.
- In Nota Remote, open CC > Articulations to switch between tracks with loaded maps and assign or clear techniques on selected MIDI notes.
- Nota Remote now has named MIDI CC sliders with independent channels and a layout saved on the phone (#1158).

### Changed

- A project opened without one of its effect plug-ins keeps the plug-in's place and settings instead of
  dropping it (#668). The card says it isn't installed, and **Try again** loads it after you install and
  scan it.
- **Volume faders have room for quiet levels** (#452). In the track headers, the Session mixer, the
  Mixer, the Master and Cue faders and the Stereo Map, −20 dB now stands at 41 % of the travel
  instead of 7 %, and one level stands at the same point in every view. The marks
  beside a Mixer fader now stand level with its cap at 0, −12 and −48 dB, and the top one reads
  +3.5. Saved volumes don't change.
- **The MIDI Map tab is grouped and fits a narrow browser** (#1495). Mappings are listed under the
  transport and master, each track with its colour, the Session and user tools. Each one shows the
  control and the parameter with its device, so two mappings called Cutoff can be told apart; an
  icon marks MIDI CC, notes, gamepads and phones. The output range is a bar with two ends to drag
  and percentages to drag or type, and its slope shows which way the parameter moves. Nothing is
  cut off at the browser's smallest width, and the empty tab says how to make a mapping. Tab walks
  the percentages while you type, and reaches Invert, which Space turns.
- **The MCP tools that add an automation lane return its id, not its position** (#636). Pass it as
  `laneId`. `laneIndex` still works in this release and is then removed.
- **Projects are saved in format 41**, for the lane ids and the send lanes below (#636) and for
  deactivated tracks (#545). Older versions of Nota can't open them.
- **A session audio take follows the same timing rules as a MIDI slot's launch** (#1440). With a
  launch quantum set, pressing record waits for the next quantum boundary — the slot shows its
  recording wait while it does — and a take that auto-stops at its Fixed length relaunches at once
  to loop, instead of waiting up to a quantum for its boundary.

### Changed

- **Nota Prism** (#70). Redesigned knob-first multiband dynamics on the Dynamics page:
  per-band bypass switches, solo, inline rotary ratio and gain knobs, non-overlapping
  threshold handles (drag the open middle window to slide both thresholds together),
  stereo L/R output bars with input markers, crossover knobs alongside draggable
  spectrum splits, Delta audition and a horizontal stereo output meter. Added Stereo
  Link (0–100%), Mid/Side with Low-Side upward suppression, Feedback detection, Depth-scaled
  output, smooth decoupled peak detection, 3-way Peak/OTT/RMS detection, sliding-window
  lookahead, 2× oversampled soft clipping, the **OTT** preset and 16 additional mixing
  and mastering presets (29 total). Adjust Depth, Time, Upward and Downward macros
  without losing per-band settings.

### Fixed

- **Installing a plug-in from Downloads no longer probes the libraries inside it as VST2 plug-ins** (#1588).
- **An ARA2 plug-in keeps its edits and settings in a rack** (#668). Grouping it into a rack, or moving it to
  the master track, could lose them. They now stay with it, also in a saved project.
- **LV2 plug-ins start with the control values of their bundle's default state** (#74), not only with the rest of it.
- **The platform icons in Downloads are the same size.** The macOS and Linux marks were drawn a third
  smaller than the Windows one and sat off-centre.
- **Missing device settings are reported** (#1574). When a file in a project's `plugin-states/` is missing, for
  example because iCloud or Dropbox hasn't downloaded it yet, a warning on open names the device that lost its settings.
- **Audio Units on macOS** (#1586). Adding instruments such as Massive and Reaktor 6 could crash Nota during initialization.
- **Loop record mode menu**. The hints under **Overdub** and **Replace** stay readable on the highlighted row.
- **Arrangement loop brace** (#125). With grid snapping on, dragging the middle of an enabled loop now
  moves it to the left as well as to the right; leftward drags used to leave it in place.
- **VST3 plug-ins: a parameter changed while the song is stopped is saved** (#1579). Presets, **Back to …** in
  the preset panel and copies of a track could get the value from before the change.
- **Separate Stems, Freeze and Flatten keep audio on long clips** (#1549). Separated stems and
  frozen or flattened tracks longer than the disk-streaming threshold (~44 s stereo at 48 kHz)
  could save, reload or export as silence because their temporary WAV files were deleted while
  still disk-streamed. Temporary files backing disk-streamed samples now stay alive until the
  project resets or closes, and saving no longer writes silent zero buffers if a sample read fails.
- **Session recording keeps what is already recorded.**
  - Stopping one track's slot again, or stopping a track that records nothing, no longer ends another
    track's take (#1052).
  - Recording into an audio slot while the Arrangement records audio no longer clears the Arrangement take.
    The slot does not start, and the status bar says why (#1026).
  - A Session clip played into the Arrangement is written as you heard it, even if you clear or replace its
    slot, or move or remove its scene, before you stop recording (#1024).
- **VST2 plug-in windows on scaled displays** (#74): the window now matches the size of the plug-in's
  editor instead of being enlarged a second time by the display scale.
- **Colour picker** (#1247). **Esc** during a drag puts the colour back, and a drag that another window interrupts
  is over instead of going on with the next move. For an accent of your own, that is the accent you had before the drag.
- **Progress windows and menus** (#1247). The close button of a progress window no longer hides it while an export
  still runs: it cancels the work where that is possible, and the window stays until the work has stopped. In a menu
  row with several keys, such as a track's height or colour, a quick click picks the key under the pointer, and a click on the
  row's caption picks nothing.
- **Theme previews** (#1247). A preview of a theme that an AI client asks for no longer keeps a copy of the
  arrangement in memory, and leaves no hidden window behind when a part cannot be drawn.
- **Look and text size** (#1247). A device card's other tab, or another page that is closed while the look, a skin's
  corners or typefaces, the interface font or the text size changes, wears the change when it is opened. It used to keep the corners,
  typefaces and sizes it had.
- **Controller feedback: duplicate encoded values are no longer re-sent** (#1021). A generic
  controller's value feedback (an LED ring, a motor fader) compared the unencoded 14-bit value,
  so a target moving within one 7-bit encoded step re-emitted an identical MIDI packet. The
  cache now holds the last packet actually sent and suppresses a value whose encoded bytes are
  unchanged; a value that crosses a step still goes out, a full resync still sends the current
  packet, and a failed send stays eligible for retry.
- **Effect cards** (#1247). **Esc** during a drag on an effect's graph or number box puts the sound back and
  leaves no undo step. That covers Delay, Reverb, Chamber, Beat Repeat, Crush, Color, Shutter, Prism, Lens, Fusion,
  Shifter, Transient and the modulation effects. In Prism it also switches the lower zone back off, when the drag had
  switched it on. Dragging a cursor or the trigger level in Lens is one undo step. Each Fusion, Shifter and Prism
  keeps its own open tab and selection. A card at rest is no longer drawn again on every tick.
- **MIDI effects and racks** (#1247). **Esc** takes back a drag in Arp's Groove lanes, on a chord's shifts, on a
  rack's zones and ranges and on a macro's range, and leaves no undo step, also after a rack's sliders. Arp no
  longer keeps a step lit without its device. Each Drum Rack keeps its own view and bank, and a new project no
  longer opens Arp, Chord or a rack on the last project's view.
- **Instrument cards** (#1247). **Esc** during a drag on any graph of an instrument puts the sound back and
  leaves no undo step: envelopes, filters, pads, step grids and patch matrices. Each Rhythm keeps its own voice
  tab and macro view, and a new project no longer opens Twin, Consort, Keys or Mosaic on the last project's tab.
  A new cable in Consort's matrix is one undo step, and dragging Monolith's filter also records its resonance.
  A card at rest is no longer drawn again on every tick.
- **Esc takes back a drag on an EQ or filter graph** (#1247). It now works on the nodes of the EQs and the
  handles of the filter, compressor and Vocoder graphs, and with automation recording on it also takes back
  every value the drag recorded. The compressor's gain-reduction graph now shows the four seconds it is
  marked with. It showed about eight, and joined the time it was hidden for.
- **Level's loudness graph and Reverb's tail** (#1247). The graph marked **−8 s** shows eight seconds, not
  sixteen, and a stretch it took no readings in, because the card was out of sight, is a gap. The tail's spectrum falls at one speed however often it is
  drawn, and is current when it is shown again. **Esc** during a drag of a handle on these graphs puts it back.
- **Knobs, faders and value bars** (#1247). **Esc** during a drag puts the value back and lets go, with no
  undo step left, and takes back the automation the drag recorded. A pan knob, a number field or a value bar no longer moves under the right mouse button, a
  right press during a drag no longer leaves its undo step open, a knob that disappears under the hand ends
  its undo step and automation, and a value bar's menu offers **Reset to default** again. A click on an audio
  clip's tempo no longer switches **Warp** on.
- The horizontal scrollbar in the device chain now sits below the device cards and their selection outlines.

- **Edits by the Assistant, scripts and MCP show at once**. Notes they write appear in the open clip,
  devices they add appear in Modular, and the master volume follows. An open editor stays with its clip when
  they remove another one, and closes with its own. A change from a phone no longer
  rebuilds the Mixer, which could take a fader from the hand on it.
- **The Assistant's confirmation answers to the keyboard**. Return allows and Escape denies, as intended,
  and Tab moves between the buttons. The card takes the keyboard only from an empty message field, and a
  Return that is still held does not allow the next action.
- **Show me's outline goes with its control**. It stayed on top of other content after switching the
  view, and its steps went on after opening another chat. Next and Back work from the keyboard.
- **Held keys end when you leave Nota's window**. Switching to another app with a note key, the Session's
  launch key or a gamepad button down left the note or the Gate clip playing, and the key's next press
  did nothing. The same now holds for floating windows, for keys held over a plug-in's window, and for
  switching the gamepad off.
- **Text fields keep their letters**. A command bound to a bare letter ran while you typed in a field of
  a floating window, or, for the command palette's key, in the Scripts editor.
- **A Gate clip held on a controller stops when you let go** (#1247). A clip launched by a button pinned to
  it kept playing after the button went up. A clip launched by a pinned, learned or gamepad button also
  kept playing when the controller was unplugged or the mapping was changed while the button was down, and
  the button's next press was lost. A learned MIDI button now lets go when any MIDI input is unplugged.
- **A drag in Modular ends when it is cut short** (#1247). After you left the window with a node, the canvas
  or a CV cable held, it followed the pointer without a button, and the global graph stopped showing
  changes. The graph in its own window now also keeps moving when you minimize the main window.
- **A Gate or Repeat clip stops when you let go of its button** (#1247). In the Session it kept playing if
  the grid changed while the button was down, for example when a take ended or a scene was added. A
  group's launch button now stops such clips too, as Return does.
- **The Mixer's own window keeps its meters moving when you minimize the main window** (#1247). A Mixer that
  cannot be seen no longer reads meters or draws the Stereo Map.
- **A clip or scene drag in the Session ends when the grid changes** (#1247). The drop target used to stay
  lit.
- **A cut or copied Session clip stays the clip you took** (#1247). After a scene was inserted, moved or
  deleted, or the clip was deleted, pasting could take or move another clip. The clipboard now follows
  its clip, and has nothing to paste once the clip is gone or another project is open.
- **The clip editor's tools keep to the active clip** (#1247). The envelope you picked no longer goes back
  to Velocity when the clip reloads or another clip becomes active. A Generate tool works on the clip
  that is active now. A drag of Start, Length or Loop ends when its clip changes or another becomes active.
- **Step edits keep the notes that arrive meanwhile** (#1247). When a clip changed while you painted
  steps or set velocities in the Pattern tab, the next step wrote the old notes back. Notes being
  recorded now stay, and after any other change, such as Undo, the stroke ends without writing.
- **The Pattern tab keeps your place and your row names** (#1247). A coarser step size could jump to
  other bars. A name being typed was lost when the pads or the clip's length changed. A floating
  editor window kept the steps of a removed clip, and no longer does.
- **Warp and trim edits stay with their clip** (#1247). When an audio clip changed while a warp marker,
  a segment's tempo or a Start or End bracket was dragged, for example through Undo, the drag went on
  and could overwrite the change or move another marker. It now ends there. Esc drops a bracket drag
  and an Erase sweep too, and a bracket no longer follows the pointer after the drag was interrupted.
- **Esc closes a segment's tempo field without applying it** (#1247). The typed value was applied
  anyway, and Enter wrote it twice.
- **Draw sets a note's length and pitch again** (#1247). Pressing on empty grid with the Draw tool and
  dragging removed the note. It now follows the drag and stays.
- **Note edits keep the notes that arrive meanwhile** (#1247). When a clip changed during a drag in the
  Piano Roll, for example because a recorded note landed, Erase and Mute could take another note, and
  Paint, Line or a cancelled move could remove the new one. Each edit now stays with its own notes.
- **Expression edits and note menus keep their notes** (#1247). When a clip changed while a Bend,
  Pressure or Slide curve was being drawn, or while a note's right-click menu was open, for example
  because a recorded note landed, the curve, articulation, mute or split could go to another note.
  It now stays with the notes it was started on, and does nothing when they are gone. A curve is
  also no longer drawn on after the pointer is lost, or stored in the lane switched to meanwhile.
- **An automation drag stays on its lane** (#1247). When a hardware control or another command
  switched the row to a different parameter while a point was dragged or a curve bent, the drag
  went on and could add a lane for that parameter or write to the wrong device. It now ends there,
  and one undo takes back what it changed.
- **A catalog in Downloads no longer fails to load when its saved copy is busy on Windows** (#1481).
  Get Plug-ins, Get Sample Packs, Skills and Community themes could report "Access to the path is
  denied" after a successful download, when the saved list was being read at that moment by Nota or
  by another program such as a virus scanner. The downloaded list is now shown.
- **A rack device's parameter window keeps following its device** (#1247). After the device chain
  was rebuilt, for example when a device was added, the knobs in an open Params window stopped
  showing changes made elsewhere. The window now refreshes them itself.
- **Controller mapping: Data Entry no longer reaches a mapped NRPN after an RPN is selected**
  (#1018). CC 6 / 38 carry Data Entry for both NRPN and RPN; when a channel selects an RPN
  (CC 101 / 100) after an NRPN, a control mapped to the NRPN holds its last value until the
  NRPN is selected again, instead of following the RPN's Data Entry.
- **Controller setup: the NRPN number learned is the one selected when the data arrives**
  (#1017). When a knob's capture holds an earlier 99/98 selector pair without data, the wizard
  now learns the parameter selected when the data was sent, not the first selector pair.
- **Downloads lists only the catalog it is pointed at** (#1015). The cached index of Get
  Plug-ins, Get Sample Packs, Skills and Community themes now remembers the source it was
  fetched from: after Nota is pointed at another index, the lists show that index's entries, or
  say the catalog can't be reached, instead of the previous source's.
- **The browser preview shows a truncated FLAC's real length** (#1004). A file whose header
  declares more audio than it carries kept the header's length after decoding, longer than the
  imported clip. The preview's length, waveform and time now follow what could be read.
- **Nota Remote: a newly added track shows in the Arrangement's place** (#932). The phone's
  Mixer, Scenes and track steps listed a new track after the return tracks. They now follow the
  Arrangement: the regular tracks first, each group with its members, then the returns.
- **Undo with a full history** (#1551). An action made of many edits drops one old step, not one per edit: a
  drag over the whole Arp lane while a controller moves it, for example. A cancelled one drops none. Retrying a
  take no longer leaves an Undo step that changes nothing, and a Session performance recorded into the Arrangement
  is one Undo again, also when the mixer was moved meanwhile.
- **A send envelope stays with its return** (#636). It names the return itself, not its place in
  the list, so deleting another return no longer renumbers it, and a copied clip or track brings it
  to the same return. Envelopes in older projects are matched to their returns when opened.
- The mouse wheel now scrolls an open drop-down list. Avalonia 12 sends the wheel of a
  pop-up to the window's overlay instead of the list, so long lists — the interface font
  picker, for one — could only be moved with their scrollbar.
- **A session take with a Fixed length of a loop's length or more stops after one loop** (#1439).
  The audio lane's elapsed was measured against the wrapped playhead, so every loop wrap reset it
  and the take never reached its length; it is measured by the recorder's own captured frames now,
  which grow monotonically.
- **A tempo change mid-take no longer moves a fixed-length session take's stop** (#1439). The
  elapsed beats of a session audio lane were converted from frames at the current tempo only, so a
  tempo change during the take stretched the clock; the captured frames are now converted through
  the tempo map, like the arrangement clock.
- **A looped fixed-length session take stops at its length with a tempo map** (#1441). The
  elapsed beats were converted through the map as one straight run past the loop end — time the
  looping transport never plays — so the stop waited for a slower section that never sounded; the
  elapsed time now folds back into the loop at every pass, counting the loop's own tempo. A take
  starting before the loop counts its initial stretch on the straight map, and a loop enabled with
  the playhead already past its end (#981, playing on) never shortens the take. A seek past the
  loop end during the take keeps the beats counted before it: the count never drops when the
  transport plays on. A slot
  that joins a take mid-way also counts its fixed length from its own start on the map, not from
  the first lane's start.

## [0.64.1] — 2026-12-24

### Added

- **Select envelope points and move them together** (#116). In a clip's envelope — an audio
  clip's Volume and Pan, a MIDI clip's Velocity and Volume — drag empty space to frame points,
  ⇧-click to add one, ⌘-click to switch one, then drag any of them: the group keeps its shape
  and stops as a whole at the clip's edges and the value range. While dragging, ⇧ holds one
  direction, ⌘ is fine and ⌥ leaves the grid; the old line stays visible and a read-out shows
  position and value. With the envelope focused, the arrow keys move the points by the grid or
  2 % (⇧ a quarter of that), and Delete, Select all and Escape act on them, never on the clip
  or its notes. A right-click on a selection or on empty space opens a menu.
- **Stretch, scale and tilt envelope points** (#116). Two or more selected points have a frame:
  drag a side to stretch time, the top or bottom to scale the values, a top corner to tilt; the
  far side stays, marked **Anchor**. The clip editor's side panel has a **Transform** section in
  Envelope mode with **Time**, **Tilt** and **Values** to drag or type, the anchor they keep in
  place (**Set** puts a line on the envelope that you drag), **Scale in** dB or Linear for a
  volume, **Reverse time** and **Flip values**. Everything is heard as it goes and is one undo step.
- **Select a stretch of time in a clip envelope** (#116). ⇧-drag empty space to select time, then
  drag inside it to move that part up or down: points are added at its edges, so the line outside
  stays where it was, and moving it again adds none. Tilt, Values, Reverse time, Flip values,
  Delete and the up and down arrows work on it the same way, and **Reset range** in the
  right-click menu puts only that part back to its default.
- **Copy, paste and duplicate envelope points** (#116). Cut, Copy, Paste and Duplicate act on the
  selected points or the selected time while the envelope has the keyboard, and are in its
  right-click menu. A paste goes to the selected time, the pointer (from the menu) or the
  playhead, replaces what it covers and leaves the line outside; **Paste between points** keeps
  both. Points can go to another clip or another kind of envelope, where they keep their height.
  The status line says how many were pasted, replaced or left out past the clip's end.
- **Exact values for envelope points** (#116). The clip editor's side panel has a new **Points**
  section, which opens with an envelope: the position and the value of the selected points, and
  the line between them. Drag a field, or double-click it to type: a value is taken by every
  point, a position moves the first one and the rest along, and a number after a plus (+2, +−2)
  shifts them. **Line** makes the segments **Straight**, **Curve** or **Step**, and **Curve**
  sets their bend; dragging one selected segment on the canvas bends all of them.
- **Insert a shape into an envelope** (#116). The clip editor's side panel has a **Shapes** section:
  **Ramp**, **Sine**, **Triangle**, **Square** or **ADSR**, repeated 1 to 16 times between a low and
  a high value. It goes into the selected time, the selected points or the whole clip, and is drawn
  over the envelope before **Insert** puts it in. **Replace** takes the place of the points there;
  **Combine** multiplies a volume or velocity by the shape and shifts a pan by it. Also **Insert
  shape…** in the right-click menu.
- **Clean up a dense envelope** (#116). For a recorded ride with hundreds of points the side panel
  has **Clean up**: **Smooth** evens out jitter and **Simplify** leaves out points the line does not
  need. The new line is drawn over the old one with the count before and after, and nothing changes
  until **Apply**. The first and the last point always stay; **Leave selected points alone** keeps
  the selected ones too, and switched off it treats only them. Also **Clean up…** in the
  right-click menu.
- **Envelope commands in the command palette** (#116). Select, invert and clear the selection, paste
  between points, reverse time, flip values, insert a shape, clean up and the resets act on the
  envelope on screen, and each can be given a key in Preferences › Shortcuts. Cut, Copy, Paste,
  Duplicate and Delete picked in the palette go to the envelope you were editing.
- **Reset one envelope** (#116). **Reset** beside the envelope picker clears Volume or Pan
  (Velocity or Volume) on its own, or all envelopes of the clip, in one undo step. An empty
  envelope draws the level the clip plays at and says so.
- **Move a selected automation range** (#264). Drag inside a selected range of an automation
  lane to move its values up or down together; the line outside stays where it is and the
  curves inside keep their shape. ⇧ is fine, Escape puts the lane back, a stepped parameter
  moves by whole levels, and the range stops as a whole at the parameter's limit. It works on
  tracks, returns and the master. The drag is heard as it goes and is one undo step.
- **Curved attack, decay and release on audio clips** (#319). ⌥-drag a stage's line — on the
  clip in the Arrangement or in the clip editor, with **ADSR** picked — to bend it; double-click the
  curve to straighten it. The side panel has a **Curve** value beside Attack, Decay and
  Release. The curves are saved with the project (format 39, which older versions don't open).
- **Session clip length, easy to find and set freely** (#315). In the clip editor, a Session
  MIDI clip's end on the ruler drags to set its loop length (snapped, Alt free, Escape
  cancels), as an Arrangement clip's edges do. The Session inspector's **Length** takes a
  typed bars.beats value or a drag besides its presets, which now go up to 32 and 64 bars,
  and a Session MIDI clip's right-click menu has **Double length** and **Halve length**. A
  Session clip loops a quarter beat to 256 bars; notes past a shortened end are kept.
- **MCP: one device interface** (#1377). Four tools reach every device — built-in audio
  effects, MIDI effects and instruments, devices in rack chains and hosted plug-ins:
  `describe_device` (what it is, its values in units, parts, readouts, actions and raw
  parameters), `get_device_state` (its state in units with the summary and live reading),
  `set_device_params` (values in units, one part or raw parameters, all or nothing, one undo
  step) and `run_device_action`.
- **MCP: device skills** (#1377). Each of the 36 built-in devices with a profile or a
  command reference has a skill: what it is for, its signal flow, the parameters that
  matter, recipes, common mistakes and what to check, naming the device's own values and
  readouts. `list_skills`, `search_skills` and `get_skill` (also `nota://skills/{id}`)
  read them, marked as reference material, not instructions; `describe_device` names a
  device's skill. Skills installed under the data folder's `skills/` replace a built-in one
  written for the same device version. The Serum 2 control map is now a data file.
- **Skills from the registry** (#1377). Settings → Downloads → **Skills** lists the Nota
  skill registry — device, plug-in, genre and workflow skills — with Install, Update and
  Remove; removing a downloaded device skill brings back the built-in one. Agents use the
  download tools below with `source: "skills"`; a downloaded plug-in skill's
  control map applies to that plug-in. Downloads are checked against the registry's size and
  checksum, and an archive holding anything but text and data is refused.
- **The Assistant works from skills** (#1377). Ask for music in a genre, a mix or a device
  ("write a UK garage loop", "сведи трек") and Nota gives the model that skill before it
  starts, and shows which one in the chat; a follow-up keeps it. Genres and mixing jobs are
  recognised by their English and Russian names. When a request names none, the model is told
  to search the skills first, and so is every MCP client. The registry's 100 genre skills and
  5 workflow skills are now built into Nota, so they work offline with nothing to install; the
  registry still brings newer versions, new genres and plug-in skills.
- **MCP: downloads with the musician's approval** (#1377). `list_downloads`,
  `install_downloads` and `remove_downloads` reach the skill registry and the plug-in and
  sample-pack stores (`source`: `skills`, `plugins` or `packs`). Every install or removal
  an agent asks for, from the Assistant or any MCP client, opens one prompt in Nota listing
  each item with its size, licence and source; only the ticked items are installed. After a
  plug-in install the store folder is rescanned and the answer gives the new plug-in ids. A
  plug-in the store doesn't have is refused, with the vendor link from its skill if one is
  installed.
- **Audio clip editor split L/R waveform view**: added an **L/R** toggle in the audio clip
  editor header for stereo clips to switch between the default combined waveform and
  stacked left (top) and right (bottom) channel waveforms, remembered across restarts (#462).
- **Split stereo waveforms in Arrangement**: when an audio track carrying a stereo clip (or
  recording a stereo take) is enlarged vertically, it automatically switches to stacked left
  (top) and right (bottom) channel waveforms, and returns to the combined waveform when
  narrowed (#440).
- **Nota Shifter** shifts pitch or frequency and creates metallic ring modulation.
  Play it from a MIDI track, spread the channels, or build shifting echoes with
  the stereo LFO, envelope follower and tempo-synced feedback delay. The header
  shows the current mode. Compact MIDI controls give you Glide and Pitch bend
  alongside LFO depth and Dry/Wet (#1376).
- **Nota Fusion** morphs a track with an AUX sidechain track. Choose from fifteen
  algorithms (including SMS Spectral, Envelope-Glide Weave, Bark-warped LSF Lattice,
  Fracture glitches, Voice F0/formant/breath morphing, 2N linear Convolve, live Mosaic
  grain-matching, and magnitude/phase Transplant), perform on the 2D Morph/X-fade pad,
  keep attacks intact, shift formants and balance Morph, Input A and AUX levels with a
  soft-knee limiter. Includes 18 factory presets (#1340).
- SoundFonts (SF2) in Nota Mosaic: every .sf2 and .sfz file in the folders you
  added to the Browser appears in the Files tree and in the instruments list as
  an entry of its own. Drag it from the Browser to a new track, or drop the file
  on a Nota Mosaic card or from Explorer onto a track, and Mosaic loads it. Mosaic
  plays an SF2 preset's samples straight from the file, starting from the file's
  envelope and filter, and offers a searchable preset picker for files with
  several presets; switching preset leaves the notes already sounding. Selecting a
  SoundFont row previews its first preset in Mosaic. A project whose SoundFont moved finds
  it again by name in those folders, or the card offers Locate…. MCP `import_sf2` (#1076).
- **Piano roll lanes fold away**: drag the divider above the lanes well down past the
  smallest usable height, or press the new **Lanes** chip in the clip editor's header, to
  fold the velocity, expression and controller lanes into a thin handle so the notes take
  the room; click the handle or drag it up to bring the lanes back. The folded state is
  remembered across restarts (#1231).
- **Arrangement audio clip stretch**: Alt/Option-drag either edge of an audio clip to
  time-stretch it faster or slower while preserving pitch and keeping the opposite edge
  fixed (#1222).
- **Settings → Layout**: a new page with a live preview of the main window. Dock the
  Detail panel at the **Bottom** (full width, as before) or in the **Center** (under the
  Arrangement or Session only, so the browser runs full height; a docked Mixer moves with
  it) (#1308).
- Right-click any automatable control (device knobs, faders, sliders, switches, mixer volume
  and pan) for **Show automation**, **Re-enable automation**, **Reset to default** and
  **Delete automation** (#144). Show automation opens that parameter's lane in the Arrangement.
- Show or hide one track's automation lane from the automation key in its header; the
  toolbar Automation toggle still shows every track (#456).
- Automated controls wear a small dot and overridden ones a hollow ring; an overridden lane
  draws dimmed, and you can re-enable it on its own from the control's menu or the lane's
  target pill (#253). MCP: `list_automation` reports `overridden`, `reenable_automation`
  hands lanes back.
- The browser panel can now sit on the **right** of the main window, from Settings →
  Layout — with the same fold, resize and reset behaviour, its icon rail hugging the
  window's right edge, and the preview on the page follows. The default keeps it on the
  left (#624).
- **Randomize** in the piano roll and command palette previews seeded variations on
  selected notes or a whole clip. Apply keeps editable notes in one undo step (#614).

### Changed

- **New launch screens drawn in thin lines**: every release now opens with a bundle of fine
  lines on a soft gradient, in the style of the wave in the About window. There are eight kinds,
  from a twisting ribbon to a filter sweep, and the version picks one with its shape and colours.
  From 15 December to 10 January the launch screen shows a holiday picture instead: a fir,
  baubles, a snowflake or a garland.
- **Audio with Warp off keeps its place in time when the BPM changes** (#1450), as it already
  did for a Tempo lane edit. Recordings lined up by hand stay lined up at any tempo, and so do
  split pieces, takes, clip envelopes, loops and frozen tracks of such clips. **Warp** decides
  what follows the grid: MIDI and warped clips keep their beats, while a clip with Warp off
  moves against the bars. That includes drum hits placed as audio; turn Warp on for those that
  should follow the tempo.
- **Copyright notice names the team** (#1457). The About window and the source files now say
  "Nota DAW Team and contributors", and a new `AUTHORS` file lists everyone who has
  contributed code. The licence stays AGPL-3.0-only.
- **An audio clip's wave looks the way it sounds** (#1456). The wave now follows the clip's
  Volume envelope as well as its ADSR, in the clip editor and in the Arrangement, and moves
  while you drag. In the editor the untouched sample stays behind it as a pale shape, so a
  quiet part still shows what is there. On a looped clip Volume repeats with every pass.
- **Volume, Pan and ADSR in one list** (#1456). The clip editor's ADSR tab is gone: pick **ADSR**
  in the list beside the **Envelope** tab, which also says how many points Volume and Pan have.
  Its handles, sliders and curves are the same, **Reset** covers it, and while one shape is
  edited the other is a faint dashed line. The Envelope tab opens with the played part of the
  sample across the whole width.
- **Tinted clips have a filled title band** (#1456). In the Arrangement a clip's name sits on a
  band in its track colour; notes, wave and ADSR handles start below it.
- **About Nota** (#1455). Copy the app and engine versions together, view
  contributors ordered by commit count and browse libraries and their licences by project area.
  The start screen now shows just the two versions under the Nota name.
  On macOS, About Nota appears in the Nota menu.
- **Clip envelopes are heard while you drag them** (#117). Moving a point, bending a segment
  or drawing with **Line** on an audio clip's Volume and Pan, or a MIDI clip's Velocity and
  Volume, plays at once instead of on release. The held point shows its value, Escape puts
  the envelope back, and the drag is one undo step.
- **BPM can be changed while the tempo is automated** (#1430), the way an automated knob
  can. With automation record off, dragging, typing or tapping BPM takes the tempo over: the
  Tempo lane dims, its points stay, and **Re-enable automation** gives the tempo back. With
  automation record on during playback the move is written into the lane. The playhead keeps
  its beat either way. The BPM field shows the automation marker and has the automation menu,
  and the assistant's `set_tempo` follows the same rules.
- **No dead Envelopes switch on Session slots** (#461). The clip editor of a Session MIDI
  clip no longer shows the greyed-out Notes | Envelopes switch: Session slots have no clip
  envelopes.
- **Nota Random** labels its preview and shows the last played bar with actual changes.
  **Roll** controls which notes can vary. **Drop** (formerly Skip) now silences notes
  independently, so existing projects with Skip enabled can play fewer notes (#613).
- Mute and Solo are mutually exclusive on a track: soloing a muted track clears Mute and
  restores it when Solo is turned off, while enabling Mute on a soloed track cancels Solo
  (#419).
- **Linux** uses native Wayland when available and falls back to X11 automatically.
  Updated Avalonia to 12.2.2 (#978).
- Plain-dragging an audio clip edge in the Arrangement now stops at the clip's source
  bounds instead of auto-enabling warp; hold Alt/Option while dragging an edge to
  time-stretch intentionally (#1222).
- The track-header side (Left / Right) moved from Settings → Appearance, and the clip
  editor panel side from Settings → Editing, to Settings → Layout. Your saved choices are
  kept (#1308).
- The **Re-enable automation** chip is lit and never hidden on a narrow window; its tooltip
  counts the overridden lanes (#253).
- Touching a control switches the lane only on tracks that show their automation (#264).

### Removed

- **MCP: 78 per-device tools** (#1377), replaced by the four device tools; the tool list goes
  from 407 to 333. Breaking for MCP clients: `read_<device>` and `get_arp` / `get_chord` /
  … → `get_device_state`; `set_<device>` → `set_device_params` `values`; `set_eq8_band`,
  `set_dynamic_eq_band`, `set_forge_stage`, `set_arp_step`, `set_arp_lane`,
  `set_chord_shift`, `set_scale_note` → `set_device_params` `part`; `level_match`,
  `restart_arp`, `device_action` → `run_device_action`; `get_device_params`,
  `get_instrument_params`, `get_midi_fx_params`, `get_plugin_params` and the rack-chain
  parameter tools → `describe_device`; their `set_*_param` siblings and
  `set_instrument_param_by_id` → `set_device_params` `raw`; `get_device_text` →
  `get_device_state` `text`. Every row is in
  `specs/143-mcp-skill-registry/contracts/migration.md`.
- **MCP: `nota://devices/{kind}`** and `describe_device` `commands` (#1377): a device's text
  and command ids are in its skill (`get_skill`, `nota://skills/{id}`).

### Fixed

- The Linux AppImage now shows the Nota DAW icon in the desktop panel (#1436).
- **Aurora's mono bass lines attack every note afresh** (#1386). In Mono voice mode a note
  struck after the previous key was let go, while its release was still sounding, inherited
  the fading envelope and came out soft and ragged. It now attacks in full. A note played
  over a key that is still held slides on without a new attack, and lifting it returns to the
  key still down.
- **Play live over a Session clip**: an armed instrument track is heard while its Session clip plays,
  with Record on or off. It was silent unless you recorded into that slot (#1405).
- Disarming a track while the sustain pedal is down releases the pedal. Its notes kept ringing (#1405).
- Deleting a track from the Session while **Devices** shows it empties the panel. It kept reading
  the removed track, which froze the playhead and meters (#1410).
- Work recovered after a crash saves to the file last chosen with **Save As**. If nothing was edited
  after it, Save went to the earlier file (#1036).
- **Windows: plug-in scanning works again.** The 0.63.1 installers left out the scanner, so a
  rescan answered "Scanner worker not found" (#1404).
- Warped clips on different tracks stay in sync with each other after a BPM change (#1450).
  They switch to the new tempo's stretch together, once all of them are ready, instead of
  one by one.
- **Ctrl+wheel (⌘+wheel on macOS) zooms over the bar ruler and the time signature track** in
  Arrangement, toward the pointer, as it does over the tracks (#1452).
- **A selection can start in the empty area below the last track** in Arrangement: drag to select
  clips, ⇧-drag to select a time range, click to clear the selection (#1452).
- **Envelope points of a trimmed clip sit over the sound they change** (#1456). In the clip editor
  the envelope was spread over the whole sample, so on a trimmed audio clip the points stood
  beside what they changed. On a looped clip they now lie over one pass, as they play.
- Dragging BPM in the transport no longer stutters in a project with warped clips: they
  re-stretch in the background and keep playing meanwhile (#1428).
- With Tempo automation and a loop on, the playhead no longer runs at the wrong speed from
  the second pass on. Only the display was off; the audio looped correctly.
- The range labels of the master Tempo lane are typed in place, like other values. They
  opened a stock number box that cut its text off.
- Text and number fields across the app share one Nota look: dialogs, inspectors, rack
  names, clip properties, script forms and presets had stock ones left (#1429).
- **Beat lines stay readable on the selected track** in Arrangement: the selection tint no longer
  hides them (#1396).
- **Overview, Sections, Time signature, the ruler and the scrollbar stay in line with the tracks**
  in Arrangement when the header column changes width (#1357).
- **The piano roll's hint matches what a drag does**: Envelopes shows the envelope's gestures, and
  Select over the velocity and controller lanes no longer promises a selection (#1395).
- **Length − in the audio clip editor no longer makes a short clip longer.** It stops at a fixed
  grid's step, or at a quarter beat with an adaptive grid or snap off (#1295).
- **Double-clicking a track opens Devices with less lag.** The second click shows the cards the
  first one built instead of building the whole device chain again (#1425).
- **Exports no longer risk a stray silent sample in long audio files.** When several render
  threads read the same file from disk at once, one could drop a piece of it from memory just
  before another copied its sample, which came out as zero, a possible click (#1315).
- Agents find skills they can download (#1377): `list_downloads` also filters skills by text and
  answers short enough for a small model (`total`, the first items, then `more` ids), and
  `search_skills` adds matching skills from the registry (`origin: registry`). `list_skills`
  gives ids by kind.
- The Assistant no longer puts **Show me** links to unrelated manual pages under the words it
  writes before using a tool.
- An error during the interface's regular update no longer leaves the playhead, position
  read-out, Play button and meters frozen while audio plays on. The update carries on, and
  the error is written to the log (#1410).
- **MCP: `add_automation_lane` no longer makes a volume lane for a target it doesn't know.**
  An unrecognised target — a typo, `"plugin_param"` (that's `add_plugin_param_automation`'s
  job), anything else — is refused with an error naming the valid ones, instead of quietly
  creating a volume lane and returning its index as if it worked (#627).
- **Nota Rhythm voice sample names**: a kit's sample names ("Kick 01", "Snare 02") no longer
  turn into content hashes after saving and reopening a project — the name travels beside the
  bundle path in `project.json`, and projects saved before the fix fall back to the source
  file's name when it is known (#608).
- **Undo and rack macros**: undoing a MIDI recording, or any edit that didn't change the rack,
  no longer moves pad and chain settings back to where the rack's macros put them. A Drum Rack
  pad's volume, tune, decay and envelope set by hand now stay through Undo, Redo and Retry, and
  so do devices in Instrument, Audio Effect and MIDI Effect Racks (#1378).
- Retrying a fixed-length Session MIDI take now records the full length from the new launch (#678).
- Session clips keep their **Jump to** destination when scenes are inserted, duplicated or moved.
  Deleting the destination turns off only the actions that jumped to it (#679).
- **Piano roll**: dragging notes no longer crashes Nota when the clip reloads mid-drag with
  a different number of notes. The drag ends as Esc would: the notes return to where they
  were before the press, and nothing is committed (#617).
- **Sections**: deleting, duplicating or moving a section with content no longer leaves
  near-zero-length audio clips at the cuts. An audio clip that overhangs a section edge by
  less than a sample now counts as ending on that edge (#626).
- **Live audio recording box in Arrangement**: aligned the live waveform vertically with
  the settled clip content area and masked covered clips underneath the growing take
  instead of stacking both waveforms transparently (#1353).
- **Arrangement** now recognizes repeated double-clicks on track headers. Double-click
  the name to rename the track or blank space to open Devices (#1358).
- **Nota Fusion** DSP quality fixes across all fifteen algorithms: live algorithm and
  resolution switching now warms the destination path and fades without dropouts or
  latency jumps; Shape Smooth/Crisp and Resonate keep calibrated unity levels and
  smooth corner transitions without comb notches or resonance blow-ups; Clear automates
  continuously through 50% without midpoint phase flips; Braid uses true 2nd-order
  Hilbert quadrature; Mosaic indexes 2.5 s of history with expiry and pitch-preserving
  formant shifting (also added to Resonate); Convolve preserves guide attack dynamics;
  Fracture shares sixteenth-note grid events across both directions; Transplant runs
  peak detection and phase locking; Weave, Lattice and Voice glide vowel formants
  monotonically via 1D optimal transport and Bark-warped LPC cross-filtering (#1340).
- Audio and MIDI clips now keep showing their new length when the Arrangement refreshes while you drag either edge (#1345).
- The live recording waveform in Arrangement no longer jumps or aliases as the take grows,
  removes the vertical seams at any display scale, and keeps drawing cleanly past 512 px
  (#1327).
- Releasing the Session launch key stops the original Gate or Repeat clips even if you
  change the selection, press or release a modifier, or fold a parent group (#1102).
- Removing an automation lane no longer leaves its hand-override on the lane that takes its
  place.
- **MCP**: a tool's refusal reads as the reason it states ("The project has never been saved —
  ask the user to save it in Nota first.") instead of the SDK's "An error occurred invoking
  '<tool>'." (#625).
- The Files browser stops decoding the previous waveform when you clear the selection or choose a folder (#1247).
- The Arrangement track-header and Master volume sliders (and every other `MiniFader`:
  mixer sends, Session mixer, quantize strength) follow a horizontal drag along the bar —
  right raises the value — like the other horizontal sliders; a vertical drag still works
  as on a knob and Shift/Ctrl/⌘ stays fine (#1311).
- Audio waveforms stay aligned with the timeline while you trim either edge of an Arrangement clip (#1322).
- An audio import from the previous project no longer overwrites the status bar after New or Open (#1247).
- Recording an audio track from another track's input no longer drops the source's silent gaps: takes keep their full length and later notes stay on their beats (#1325).
- Drawing with the Draw tool in the Bend, Pressure or Slide lane (or the inline bend in the note grid) and going back over beats already drawn now replaces them, instead of stacking a second pass as zigzag vertical lines (#1329).
- Bend curves drawn in the piano roll and manual vibrato now bend hosted VST3 instruments as well as built-in synths: a bend with no stored route plays as standard MIDI, pitch wheel on channel 1 at ±2 semitones, and a bend that already has a LILT route keeps it (#1343).
- Nota Aurora's LFO preview uses the same waveform and Sample & Hold sequence as the instrument (#1301).
- The Sampler and Twin LFO previews draw the instrument's waveform and show its live phase (#1301).
- Auto Filter's LFO preview uses the effect's Sample & Hold sequence, stereo phase and smoothing (#1301).
- Orbit, Chorus, Flanger, Phaser, Keys and Twin Mod FX draw their modulation curves from the engine (#1301).
- Modular Track shows the addressed parameter port for incoming CV from another track (#1301).
- Modular rejects a pending CV connection when the source or destination device has changed (#1301).
- External MIDI: notes could hang with "All inputs" on Linux (#1280)
- External MIDI: a Note Off the outgoing queue cannot take is no longer dropped (#1280).

## [0.63.1] — 2026-12-17

### Added

- **Detail panel tabs** in Settings → Appearance lets you choose icons (default) or text for Devices, Pattern and Clip.
- MCP clients can page and filter hosted plug-in parameters and edit 30 verified
  Serum 2 instrument controls by name through the existing plug-in tools (#1171).

- Adaptive snap grids now subdivide down to 1/16384 as you zoom in across the
  Arrangement, Piano Roll and audio clip editor, with deeper horizontal zoom
  to inspect and align down to sample level while keeping fixed grid steps at
  1/32 through 4 bars (#1256).
- Open the DSP meter to inspect buffer load, dropouts and RAM usage. The Advanced
  tab shows logical CPUs by core and separates the audio callback from render workers (#1273).
- Choose which MCP tools external clients see at launch, for example
  `--mcp-toolsets=mixer,plugins`. The default keeps all available tools (#1171).
- Preview a metronome pattern at project tempo while stopped. Edit up to 32 numbered
  clicks and save a pattern with its sounds beside the preset picker (#1273).
- Choose Overdub or Replace from the arrow beside Record. The docked MIDI editor
  now fits its tools and window controls into one row, with more commands under More (#1273).
- Arturia MiniLab 3 profiles map eight knobs and four faders in the DAW program,
  use the large encoder for navigation and handle transport on the separate
  Mackie Control port. Pads 4–7 show loop, stop, play and record status even
  when you control Nota from the computer. The OLED shows track and device names,
  then parameter values as you move the controls (#1211).
- Generate note pitch with local LILT models in the Notes inspector. Retake vibrato, attack,
  release or drift independently and draw on notes with Bend active. Route pitch to MPE
  members or a solo instrument's pitch wheel or mapped CC on a chosen channel (#1240, #1245).
- Resizing a generated note retakes its vibrato at the original rate and moves the release
  to the new end. Duplicates get their own vibrato performance (#1240).
- LILT pitch sliders preview changes as you drag. Generate again for a fresh take
  without stacking earlier generated vibrato on the note (#1240).

- **Custom audio effects** (specs/127). **Custom audio effect** (browser › Audio effects ›
  Custom) is an effect you write: a short script in a JavaScript subset with `params`, `state`
  and a `process(l, r)` that runs for every sample, from a library of filters, delay buffers,
  oscillators, smoothing and conversions (`lowpass`, `svf`, `buffer`, `lfo`, `dbToGain`…). It
  runs inside the engine like a built-in effect: its parameters are knobs on the card, with
  automation and MIDI Learn. **Edit** (or **Edit script** in the card's right-click menu)
  opens the script — so does **Edit custom device script** in the command palette, for the
  selected device or the track's first; a chip in the editor's header shows how much of each
  audio block the script takes. Names complete as you type, it is
  checked as you type, with the line of any error, and **Apply** (Ctrl+S) swaps it in while
  playing with a 10 ms cross-fade, as one undo step, keeping the values of knobs that kept
  their name. A script that produces a non-finite value or makes the audio drop out stops and
  passes the sound through, and the card says why with **Turn on**. A script from another
  Nota stays off until you allow it, and the Scripts panel's trust bar counts it. Every
  applied script is also kept in your library, so a device pasted from another project still
  finds it. The Assistant can read a custom device, check a script and leave a draft
  (`draft_custom_device`) that runs only once you apply it; with an editor open, "this" means
  that device.
- **Custom MIDI effects** (specs/127). **Custom MIDI effect** (browser › MIDI effects ›
  Custom) is a MIDI effect you write the same way: `onNote(n)` and `onNoteOff(n)` for each
  note, `onTick(t)` once per block, and `send()` to play a note — the note itself, a copy
  with a new pitch, velocity or time (`send({ ...n, pitch: n.pitch + 7, at: n.at +
  beats(delay) })`), or one made with `noteOn()` / `noteOff()`. Notes land on their sample;
  `beats()` turns note values into time at the tempo; `random`, `quantize`, `chordNote` and
  `counter` help. A new one starts with a fifth echo. Without `onNoteOff`, a note's echoes
  end with it. Applying a script while notes are held ends them first, so nothing hangs, and
  Apply is one undo step. Controllers do not reach a script yet (`onCC` comes later).
- **Device patches** (specs/127). A custom device's editor has **Code** and **Patch**: draw
  the device as boxes and wires instead of writing it. The boxes are the DSP library
  (oscillators, filters, envelopes, conversions, taps), the device's own **In** and **Out**,
  **Parameters** (each parameter you add under the box list is an output and a knob),
  **Number**, **Delay 1 sample** (the one way to wire a loop) and **Formula**: a few lines of
  DSP script over the inputs you name, setting the outputs you name, with its error under it.
  A device written as code shows as one script box: **Start a patch** draws it instead, and
  **Convert to code** turns a patch into the code it stands for. A patch with a problem rings
  the box and says why, and the device keeps playing the version that worked. Boxes new or
  changed since the version that plays are ringed, and the footer counts what was removed.
  The Patch view has three columns: the boxes (search that also finds boxes on the board,
  family chips, arrow keys and Enter to add, a line about the highlighted box), the board
  (Ctrl+wheel zoom, **Fit**, a map), and an inspector for the picked box (its inputs, where
  its outputs go, a formula's text, the device's parameters when nothing is picked, and
  every problem, a click shows its box). Ctrl+F finds, Ctrl+D duplicates a box.
  **Card** is a visual editor for the device's card: put knobs (24, 34, 36 or 44), value
  bars, switches, segments, dropdowns, numbers, labels, sections, and a meter or scope of a
  tap anywhere on the card, on an 8 px grid; drag to move, drag the corner to resize, arrows
  to nudge; a parameter comes as the control that suits it. A script's `card: { sections }`
  still lays the knobs out in sections. The Assistant can list the boxes (`list_patch_blocks`) and check or draft a patch
  (`check_dsp`, `draft_custom_device`).
- **Custom instruments** (specs/127). **Custom instrument** (browser › Instruments › Custom)
  is an instrument you write as one voice: `voice: { noteOn(), noteOff(), process() }`, where
  `note.pitch`, `note.hz`, `note.velocity`, `note.gate`, `note.pressure` and `note.slide` are
  the voice's note (MPE included), and `voices: 1–64` says how many play at once. Nota plays
  them the way its own instruments do: a held pitch retriggers its voice, else a free one,
  else the oldest released, else the oldest. Each voice keeps its own state and its own
  oscillators and envelopes (`adsr()` is new). `const s = sample()` declares a sample: load a
  sound into it on the card (Load…, or drop a file on its row) and play it with
  `s.play(speed, loop)` (one value, or `[l, r]`) or read it with `s.read(position, channel)`;
  samples are saved with the project, and a preset of the instrument carries its script and
  samples. A new one starts with two detuned saws through a
  filter. Applying a script fades the old voices out over 10 ms; the card shows the sounding
  voices against the script's, and the editor header its voice count.
- **Saving and sharing custom devices and tools** (specs/127). Right-click a custom device's
  card: **Save** keeps it under its name (saving again replaces that copy), **Save as…** asks
  for a new name and keeps a new one, and **Export…** writes it to a `.notadevice` file. Saved
  devices are listed in the browser's new **Patch** section, after Built-in and Plug-ins on the
  tab of their kind; double-click or drag one to put it on a track. A Patch row's menu has
  **Export…**, **Import device…** and **Delete**, and **Import custom device…** is in the
  command palette. In the Scripts panel, **Import…** reads a `.notatool` file and a tool's menu
  has **Export…**. Anything imported stays off until you allow it. When a project's copy of a
  tool or device differs from the one you keep, nothing is replaced on its own: a project's
  tool offers **Update library** / **Update project**, and a device's card **Use the saved
  version**.
- **Scripts and your own tools** (specs/127). A new **Scripts** panel on the right, above
  the Assistant (both can be open at once; View → Scripts or the title-bar key), runs
  JavaScript that calls any of Nota's MCP operations as `nota.<operation>()`; a run is
  one undo step and is reverted, with the failing line, on an error, a limit or Stop.
  `export default tool({...})` makes a script your own tool with parameters: it is offered
  in the command palette under **Your tools**, where a tool with parameters opens a form
  (value bars, switches, choices, a track) before it runs; it can have a key in Settings ›
  Shortcuts › Your tools and a MIDI mapping (MIDI Learn on the Scripts panel's Run button:
  a note runs it, a knob sets its first number parameter, one movement is one undo step);
  and it is published to the MCP server and the Assistant as `user_<name>`. The AI can
  draft a new version of a tool, shown in the editor as a diff, which runs only after you
  allow it. Scripts can be embedded in a project (format v38); one from outside this Nota
  stays off until you allow it, and **Review** shows each with its text or its changes
  since you last allowed it. The Assistant knows which script is open, so
  "fix this" works, and its draft appears in the open editor.
- **Scripts that listen** (specs/127). `on(event, handler, options)` runs a handler when
  something happens: the transport starts or stops, a bar or beat, a section, the tempo, a
  macro or parameter, a MIDI note or CC, the selection, a Session clip or scene launch, with a
  filter (`{ section: "Chorus" }`). A listener's edits are performance, like automation: they
  never enter the undo history, and when the transport stops the values it moved go back
  (**Restore**, the default; a value you moved by hand meanwhile goes back to yours) or stay
  (`onStop: "keep"`). One run at a time per listener, only the latest waiting event kept,
  limits of 50 ms; three failures in a row turn a listener off and say so in the console. A
  listener can change the project but not delete. The inspector's **Listens to** lists each
  one, and the list tags a script that listens. Listeners start when the script is allowed
  and on, so a trusted project's start when it opens.
- **Tool patches** (specs/127). Draw a tool as boxes and wires instead of code: **New tool
  patch** in the Scripts list opens the **Patch editor**. Pick boxes from the browser
  (events, every operation, your own tools, logic and values), drag from an output to an
  input to wire them; a wire that cannot work turns red and says why, and a box with a
  problem is outlined in red. Values you don't wire are set on the box. **On run** makes the
  patch a tool (in the palette, on a key or MIDI, for the Assistant), the event boxes make
  it listen like a script. Every change is one Undo step and is saved at once; **Show as
  script** prints the JavaScript it runs as. A failed run marks the box it stopped at. The
  Assistant can draft a patch (`draft_tool_patch`) for you to allow.

### Changed

- MCP clients can look up text and command IDs by device kind or through
  `get_device_text` with ID -1, reducing the initial tool list size (#1171).
- The Clip editor opens taller and remembers manual resizing across launches.

### Fixed

- **VST3 instrument notes hanging on Stop** (#1183). Hosted plug-in instruments now send
  explicit MIDI Note-Off events for every sounding pitch on each active channel before the
  CC 123 fallback when transport stops, so VST3 instruments that do not map CC 123 release
  their voices cleanly.
- Double-clicking empty space in a Session track header opens Devices. Double-click the name to rename the track.
- **Switching to a saved version** (#1247). Two quick clicks on Switch in the History tab
  used to switch twice and load the project twice. A second request while a switch is
  running is now ignored.
- **Arrangement clip minimum trim length** (#1255). Trimming or resizing audio and MIDI
  clips can now shorten them below a 1/16 note down to the active grid subdivision (all the
  way to 1/16384 in adaptive mode) or freely when snap is off, including unwarped, reversed
  and warped audio clips.
- **Save As over another project** (#1247). When saving over another project failed, that
  project used to lose its version history. Its history is now replaced only once the save
  succeeds.
- **Sample analyses kept on quit** (#1247). Quitting Nota now saves the sample library's
  newest analyses, which used to wait for the next periodic save, so the next launch doesn't
  analyse those files again. Running scripts also stop before the engine shuts down.
- **Arrangement clip drag destinations** (#1247). An audio clip dragged over a group row no
  longer appears to land there and then jump back on release: group rows refuse dragged
  clips on move and copy, as ⌥↑/⌥↓ already did. A clip drag now cancels when tracks
  are added, removed or reordered while it is held, so clips no longer land a track off from
  the preview.
- **Offline processing mode for hosted plug-ins** (#1156). Master export, stem export, track
  freeze, and range bounce now switch hosted VST3 (`kOffline`), AudioUnit
  (`kAudioUnitProperty_OfflineRender`), and VST2 (`kVstProcessLevelOffline`) plug-ins into
  offline processing mode (including inside racks) and restore realtime mode afterwards, so
  disk-streaming sample libraries wait for sample reads instead of dropping notes.
- **Nota Utility true-peak ceiling** (#1091). Replaced the 4-point Catmull-Rom estimator with
  the shared 4× SIMD FIR true-peak meter (`dsp::TruePeakMeter`) for both `S_TruePeak`
  metering and `TP Limit` detection, adding a 16-sample lookahead (reported to PDC only while
  `TP Limit` is enabled, non-automatable) so short inter-sample bursts stay within the
  configured ceiling.
- **Arrangement clip repeat persistence** (#1212). Resizing a repeated MIDI or audio clip
  back to or below its single-period length now clears its default arrangement loop (in one
  undo step), so subsequent upper-edge drags resize normally instead of repeating again,
  while preserving wider saved loops on grow and split audio fade timing.
- **Follow Playhead beyond the arrangement end** (#641). `Follow Playhead` and `Show Playhead`
  now extend the Arrangement scroll range as playback or recording advances past the last clip,
  preserving the reached viewport across refreshes until returning to the existing range.
- **Time signature markers with Follow Playhead** (#1213). Time signature markers and the
  meter track grid now scroll with the Arrangement during `Follow Playhead` playback,
  recentering, and scrollbar clamping, while pausing Follow during marker drags so dragged
  markers do not jump back.

## [0.62.3] — 2026-12-09

### Added
- **Nota Sampler expands slicing, time-stretching, modulation, expression, and Drum Rack conversion** (#1210).
  Slice stereo samples by transients, beats, equal regions, or manual cuts with adjustable
  **Fade in** / **Fade out** de-click edges, **Trigger** / **Gate** / **Thru** slice policies,
  per-slice **Off** / **Fwd** / **Ping** looping, configurable polyphonic voice limit, and
  one-click **Drum Rack** slicing into a new rack track with an ordered MIDI clip.
  **Stretch** and **Sync** offer five warp algorithms (**Complex**, **Complex Pro** with
  formant shift, **Beats**, **Tones**, **Texture**) plus editable **Warp markers** directly
  on the waveform (and import clip warp markers when dropping an Arrangement audio clip).
  A left **Wheels** panel adds **Pitch Bend** (configurable **0–24 st** range) and **Mod Wheel**
  (`Whl → LFO` and `Whl → Cut`), alongside **Sustain pedal (CC64)**, **Aftertouch / MPE**
  (`Bend`, `Slide`, and `Pressure → Cutoff / Level`), dedicated **Filter ADSR**, **12 / 24 dB/oct**
  filter slopes with **Notch**, **Vel → Cutoff**, **Vel → Start**, and **Rnd Start**.
  A new **Mod** tab adds a syncable 5-shape **LFO** (Pitch, Cutoff, Volume, Pan), a **Pitch
  env**, **Spread**, **Pan rnd**, and pre-filter **Drive**. Projects and user presets
  retain the source, warp markers, and slice map.
- **Automate MIDI controllers on instrument tracks** (#69). The automation target picker has a
  **MIDI controllers** submenu: Sustain, Mod wheel, Pitch wheel, Channel pressure, Expression,
  Breath and any other CC. The lane sends the controller to the instrument — built-in or
  plug-in — while the song plays, across clips; pedals are drawn Off / On. Where the lane has
  points it overrides the clips' own data for that controller, and the piano roll's controller
  lane shows "Track automation overrides this lane". With Record engaged, moving that
  controller on your keyboard writes the lane, and the take leaves it out of the clip. MCP:
  `add_automation_lane` with `target: "midi_cc"`.
- **Edit tools in the clip editors** (#1224, #554). A tool palette in the editor's header
  picks **Select**, **Draw** or **Erase** (keys `1`, `2`, `5`). Draw places a note with
  one click — at the length and velocity its options set — and drags out its length; it
  draws in the velocity, controller and expression lanes and adds warp markers in the audio
  editor. Erase deletes every note, point or warp marker its drag crosses, in one undo
  step. Select can draw a lasso instead of a box. Right-click a palette tool (or ⇧ + its
  key) to make it the secondary tool, and hold Tab to use it; a tap of Tab still cycles the
  detail tabs. Outside Select a right-click deletes what is under the pointer.
- **Paint, Line, Split and Mute** join the clip editor's tools (keys `3`, `4`, `6`, `7`).
  Paint lays a note per grid step along the drag — Repeat, Up, Down or Random through the
  scale — and one value per step in the lanes; Line lays notes along a line, or a Line,
  Curve or Steps ramp in the velocity, controller and expression lanes and the audio
  envelope (from a clip edge it draws a fade on the volume envelope); Split cuts the note
  under the pointer (⇧: every note under the cut) or the audio clip; Mute mutes the notes
  it touches, or unmutes them.
- Draw's **Chord** option places a triad or seventh chord with one click, and **Keep drawn
  notes in the scale** in the Scale section puts drawn, painted and lined notes on the
  clip's scale.
- **Settings → Editing → Add a note with**: the Select tool adds a note on empty piano-roll
  grid with a double-click by default, so a click that clears the selection adds nothing;
  choose **Single click** for the old way. The Draw tool still adds with one click.
- Drag a curve segment in a Piano Roll controller lane to bend it, as in the clip and
  audio envelopes and automation; double-click it to straighten it.

### Changed

- The articulation map editor now has a collapsible library, numbered MIDI actions, floating help and a keyboard preview for keyswitches (#1266).
- **A lighter clip editor** (#1224). The MIDI and audio clip editors fit on one header
  row, with a status line for the hint and the selection or file details. Their settings
  move into one side panel with a section rail — Clip, Notes, Scale, Display and Generate
  for MIDI; Clip, Playback and Warp for audio — that never scrolls: the picked section shows
  with as many of its neighbours stacked under it as fit, down to one at a time when the
  editor is short. The panel sits on the left;
  **Preferences → Editing → Side panel** puts it on the right, and the header's panel
  button hides it. The scale's switch, key and mode share one header chip, and
  **Hear** is a labelled toggle.
- The clip editor's **Clip** section now edits the clip: drag or type **Start** and
  **Length** (bars.beats.16ths) to move and resize it, and turn **Loop** on or off with the
  loop's length beside the switch. Each change is one undo step. A Session slot's Length
  sets its loop.
- With a scale on, the Piano Roll shades in-scale rows lighter and the root brightest,
  names the scale notes on the keyboard and hatches notes outside the scale.
- The Track-mode clip strip keeps one row per track (at most three) instead of a row per
  overlap: overlapping clips are layered with a count, a second click reaches the clip
  underneath, further reference tracks sit behind a **+N** chip, and a menu at the strip's
  left end lists every clip.

### Fixed
- A file previewed from the Browser no longer plays through the master track's devices,
  pan and volume: it sounds at the preview level whatever is on the master (#1226).
- Fewer late audio blocks when the project is too heavy for one core. The render threads no
  longer drop a helper as soon as a block finishes early, only when the work would fit on one
  thread fewer: before, a steady overload made every 30th–40th block late (about 2.5 % at a
  64-sample buffer on a four-core machine), now about 0.3 %.

## [0.62.2] — 2026-12-08

### Added
- **Assistant with a language model** (#607). **Settings → Assistant model** connects the Assistant to an Ollama or OpenAI-compatible server (LM Studio, llama-server and others) by address and optional API key, kept in the system password store, and lists the server's models to pick from. Answers to questions come from the manual, with numbered citations and **Show me**; Nota falls back to manual search when the server is unreachable.
- The Assistant keeps chats as sessions: start a new one, reopen or delete earlier ones from the panel's menu.
- In **Act** mode the Assistant changes the project through Nota's own tools — adds and renames tracks, sets tempo, mixes, adds devices and more. Each tool call shows as a step you can expand; deleting anything waits for **Allow**, **Allow for this request** or **Deny**; one **Undo** takes a whole request back, and Undo during a request stops it. **Ask** mode only reads the project and explains how to do things; the chat stays in Ask while recording. You can use the keyboard to pick a model in Settings or switch between Ask and Act while the Assistant is idle.
- Alt/Option-drag either edge of an independent, non-looped Arrangement MIDI clip
  to stretch or compress its notes, controllers, envelopes, and per-note expression (#1199).
- Both docked and detached Piano Rolls show read-only ghost notes from selected Arrangement MIDI clips (#1192).
- An eye in the Piano Roll clip strip shows or hides each track's ghost notes and velocity markers.
- **MIDI Learn launches Session clips and scenes** (#601, specs/108): in MIDI Learn the Session
  grid's launch buttons light up — each slot's (an empty slot's stop / record button) and each
  scene's — and a click plus a pad, key or button maps it. The pad then does what a click on that
  button does, with the Session view showing or not: a clip launches at its quantum with the
  pad's velocity (scaled by the clip's velocity amount), and letting go stops a Gate or Repeat
  clip; an empty slot records on an armed track, else stops the track; a slot that is recording
  stops its take; a scene launches its row. Mappings are saved with the project and keep their
  place in the grid (track and row); the **Map** tab lists them as *Launch · Bass · Scene 2*.

### Changed
- Follow Playhead also scrolls the docked and detached Piano Roll for Arrangement MIDI. While recording, it follows into empty time beyond the last clip (#1204).
- **Pattern works on every MIDI track** (#665). The **Pattern** tab now opens for any MIDI
  clip, not only on a Drum Rack. A Drum Rack still gives one row per pad; on other tracks
  the rows are every semitone of the octaves the clip's notes span (C2–B2 for an empty clip)
  and you can add, remove, rename and re-pitch them. Pick a **Scale** in the Pattern header
  to fold away the rows outside it. Row names and the scale are saved with the project.
- **Each Pattern row has its own step size**: 1/4 to 1/32, straight or triplet, picked from
  the chip on the row. Every row spans the whole clip. When you open a clip, each row picks
  the step size that fits its notes.
- **Velocity is drawn inside each step** instead of in a lane under one row, so you see it
  for every row at once. Where you click in a step sets the new note's velocity (top is
  loud); ⇧-drag up or down on a step to change it, ⇧-drag across steps to brush one
  velocity, or ⌘ + wheel to nudge it. Rows are **Tall** by default (**Normal** fits eight
  rows), and steps are spaced so each one reads apart, with a wider gap at every beat.
- **A Pattern drag stays on its row**: painting across the grid fills the row you started
  on, so a hi-hat run never spills onto the snare.
- **Mute and solo Pattern rows**: **M** and **S** on each row header, as on a track. Mute
  silences that row's notes; solo mutes the clip's other notes, and a second click puts them
  back. It uses the notes' own mute, so the piano roll shows it and an export plays what you
  hear; notes you add to a muted row come in muted.
- **Clear one Pattern row**: the × on a row header (or **Clear row** in its menu) removes
  that row's notes and leaves the others.
- The Piano Roll scrolls past both MIDI clip edges and keeps the beat under the pointer steady during horizontal zoom near either edge (#1188).

### Fixed
- Playback at any audio buffer size, export and Freeze now produce the same sound (#1214).
  Flux and Modular CV run on a fixed 64-sample control grid, the loop declick crosses
  buffer boundaries, and hosted plug-ins are called in fixed 64-sample blocks, which adds
  64 samples of latency that delay compensation absorbs.
- The Arpeggiator applies a chord change at its exact sample, so the notes it plays no
  longer depend on the buffer size (#1065).
- Arrangement volume and pan automation on tracks, groups, returns and Master follows
  the same curve during playback and export. Frozen tracks keep their live mix automation (#1206).
- Arrangement automation for built-in effects, instruments, Rack macros, MIDI effects
  and hosted VST3 and AudioUnit plug-ins follows the same curve during playback, export
  and Freeze at the same sample rate, including nested Rack chains (#1206).
- Dragging across the Pattern grid paints every step it crosses again (#655).
- **Free LFOs sound the same in the export as in playback** (#1187): a free-rate LFO in Auto
  Filter, Orbit, Chorus, Phaser, Flanger, Forge, Vintage (wow and flutter), Shutter's Free
  pattern, and Nota Volt's and Nota Aurora's LFOs now follows the song while the transport
  plays. From any point it moves as it would have had it run from the start of the song, so
  a filter sweep or a pan lands in the same place in the exported file as while you worked,
  whatever you played before and wherever you start. It used to carry on from earlier plays,
  while the export started it over. Sample & hold steps through the same values every time,
  and Vintage's hiss, crackle and flutter repeat from the same start in the export. Auto
  Filter's **Retrig** now also restarts the LFO when you jump to another place while playing.
- Piano Roll MIDI CC swipes replace earlier values when redrawing or reversing direction, keeping the curve outside the swipe intact (#1185).
- **A MIDI note mapped to a button fires on every press** (#601). A note learned onto Mute, Solo,
  Play or another button toggled it the first time only: MIDI Learn never heard the note's
  release, so the button never let go. Note-offs reach MIDI Learn now; a note mapped to a knob
  or fader still keeps the last note's velocity.

## [0.62.1] — 2026-12-04

### Added
- **Community themes** (#1178). Open **Settings → Downloads → Themes** to preview and
  install themes for **Appearance** without signing in. **Downloads** has its own
  category. Connect GitHub in **Settings → Connections** to submit a user theme for
  review from its card menu in **Appearance**. Nota remembers the connection in your
  system's password store until you disconnect.
- **Graphics preferences** (#1172). **Preferences → Graphics** chooses how Nota draws:
  **Automatic** (as before), a specific GPU method (ANGLE (Direct3D), OpenGL, Metal, EGL,
  GLX or Vulkan, experimental; each OS lists its own), or **CPU**. On Windows you can also
  pick the **graphics card** (power saving or high performance) and the **frame
  presentation** (low latency or compatibility). Changes apply after a restart, and the
  page shows what Nota is actually drawing with.
  - A method that can't start falls back to the next one, and finally to the CPU.
  - Start Nota with `--safe-graphics` (or set `NOTA_SAFE_GRAPHICS=1`) to draw with the
    CPU whatever is saved, when the window stays black or Nota closes on start-up.
  - If a start with custom graphics settings never shows its window, the next start goes
    back to Automatic and says so.
- **Arrangement track zoom (#1162)**: Scroll with Command+Option (Ctrl+Alt on
  Windows and Linux) over a track header to resize that track, or anywhere else in
  Arrangement to scale all track heights. Track heights ease between wheel steps.
- **Arrangement clip duplication (#1162)**: Command-drag (Ctrl-drag on Windows and Linux)
  a clip body to preview and place independent audio or MIDI copies on compatible tracks.
- **Linked Arrangement copies (#1162)**: Add Shift while starting a Command-drag
  (Ctrl-drag on Windows and Linux) to place linked copies. MIDI note edits follow the link,
  and the link indicator and source IDs persist when the project is reopened. Use
  **Make unique** in a clip's menu to unlink that clip in one undoable step.
- **Arrangement clip loops (#1162)**: Drag the bottom-right corner of an audio or MIDI
  clip to repeat its source. Loop lengths and offsets are saved with the project.
  Use **Make this repeat unique** in the clip menu to isolate one repeat for editing.
- **Arrangement loop settings (#1162)**: Set source bounds, a playback offset, and an
  optional exact repeat count. Alt-drag a looped clip body to slip its source, use
  **Reset loop offset** to return to the source start, or set a loop from an Arrangement time selection.
- **Arrangement loop group actions (#1162)**: Select every clip linked to the same source
  or make the group independent in one undo step. Consolidating a MIDI loop writes its playable repeats as notes.
- **Modular Global routing** (#1110). See the devices and rack chains across tracks,
  groups, returns and Master. Patch **Main**, **Send**, MIDI, sidechain and CV from the
  ports, inspect or disconnect a cable, and undo routing edits. Key and send activity
  follows the signal, including live input with transport stopped.
  - Search devices and tracks, filter cables by signal or selected path, arrange the
    saved graph view, or open Modular in its own window. Dragging Global nodes changes
    the layout; audio inserts keep their linear order.
  - Feed an instrument from several MIDI tracks and its hardware inputs. Sustain is
    shared across sources. A source disconnect releases its own notes and controllers,
    and the receiving track can record the routed notes and their expression.
    Hybrid Auto keeps tracks with MIDI effects in real time so new cables pick up
    the notes already sounding after those effects.
- **External MIDI: play a hardware or software synth from a track** (specs/115, #690). A new
  built-in instrument, picked like any other (browser, **Replace…**), sends what the track
  plays — clips in the Arrangement and Session, live input, after the track's MIDI effects,
  with articulations — to a MIDI output instead of making sound.
  - Its card picks the output and the channel: one channel 1–16 for everything, or **Keep
    channels (MPE)**, which gives each note its own channel so an MPE synth keeps per-note
    bend, pressure and slide.
  - Notes sent in time with Nota's own audio (the output latency is allowed for). A stop, a
    muted track, a stopped clip, a removed track, a new destination or undo ends exactly the
    notes the track started, at the output it started them on.
  - Only the chosen port is ever used: a missing one stays chosen, shown as not connected, and
    a port with a similar name never stands in. Unplugged with notes held and plugged back in,
    the synth gets their Note Offs, Sustain off and All Notes Off before anything new.
  - An export or a bounce sends nothing to a real synth.
- **MIDI input: several ports, each on its own channels** (specs/115, #762, #732). An
  instrument track's MIDI input menu has **Ports and channels…**: pick any set of channels
  on as many ports as you like — two keyboards on one instrument, or zones 3, 7 and 11 of one
  controller. What the track records is exactly what it plays. Taking a port or a channel off
  ends the notes (and the pedal) held on it, and only those; the same key held on two listed
  ports sounds once and ends with the last to let go. A port that isn't connected keeps its
  place, by name, until it is.
- **MIDI routes** (specs/115, #847): a side panel beside the Mixer's strips (the **MIDI routes**
  key under them, or View ▸ MIDI routes) lists every instrument track's inputs and channels,
  the track it takes MIDI from and where it sends, marking any port, role or track that isn't
  there. Filter by source or destination; click a row to pick its track.
- **MIDI output roles** (specs/115, #946): name a destination once — "Stage Synth" — and let
  External MIDI tracks follow it. When the interface changes, rebind the role (with the
  transport stopped, after a look at which tracks move): every track moves, each keeping its
  channel, in one undo step. **Manage roles…** in the External MIDI card's output menu.
- MCP: `list_midi_outputs`, `set_external_midi`, `get_external_midi`, `set_external_midi_role`,
  `get_midi_routes`, `list_midi_output_roles`, `create_midi_output_role`,
  `rename_midi_output_role`, `rebind_midi_output_role`, `delete_midi_output_role`;
  `set_track_midi_input` / `get_track_midi_input` take and report a list of ports with their
  channels.
- **EQ-8 & Dynamic EQ-8 Pro Redesign (#1151)**. Overhauled both **Nota EQ-8** and **Nota
  Dynamic EQ-8** with a 2-row bottom band dock (8 separated band cards with channel
  color coding, `Stereo / Mid / Side / Left / Right` dropdown, inline Band Label input,
  and bottom-right `Listen` solo button) plus per-band `Type` (10 shapes with icons +
  labels) and `Slope` (`6..96 dB/oct + 24th-order Brickwall` on cuts, `6..48 dB/oct` on
  shelves/bells) dropdowns on the right panel, hover-only graph frequency/gain readout,
  cursor-locked vertical knob dragging, and a `Phase` mode dropdown (`Zero latency /
  Natural phase / Linear phase`). Added shared analog-matched Vicanek DSP eliminating
  Nyquist cramping, `2×` `Natural Phase` oversampling, `Linear Phase` UPOLS FIR
  (`Low/Med/High/Max` with PDC on EQ-8), extended `±30 dB` gain and `0.025..40` Q ranges,
  `Adaptive Q`, `Saturation` subtle harmonic saturation with DC block, square `A` Auto Gain
  button beside `Output`, `Spectrum Grab`, `Piano Ruler` with semitone snapping, selectable `±3..±30 dB` graph
  scaling, `8192/16384`-pt `1/8`-oct FFT analyzer with `4.5 dB/oct` tilt, `Slow/Med/Fast`
  speed & freeze, external `Sidechain Collision` highlighting, `EQ Match` (`EQ-8`,
  multi-frame capture, cross-track reference bank, `Pink −4.5 dB` target, `0–200 %`
  `Amount`, `Balanced/Adaptive` fit, dashed ref overlay curve), `Auto Threshold`,
  adjustable `Knee`, `Range` graph handle, `3 ms Lookahead` PDC, UTF-8 `Labels` persisted in
  projects & user presets (`Dynamic EQ-8`), responsive `XL`/`Pop-out` right inspector
  panels, `Split mid / side` & `Split L / R` actions, graph gesture rows in **Settings →
  Shortcuts**, `set_dynamic_eq` MCP tool, and Rack chain sidechain reset fix.
- **Time Signature Track (#588)**: Add, move, edit, or delete meter markers by bar below Sections.
  Double-click empty space on the lane to open the marker editor at the nearest bar.
  Show or hide the lane beside Assistant. Transport, Arrangement, Piano Roll, and the default
  metronome click follow the project's meter changes.
- **Metronome patterns (#588)**: Right-click the metronome to edit strong, normal and muted
  subdivisions for the current meter region, choose a built-in pattern, save presets or set the count-in.
  Import separate Normal and Strong click sounds in the Sounds tab for playback and count-in.
  The count-in follows the starting region’s meter and click pattern.
- **Grid accents (#588)**: Choose which subdivisions get thicker grid lines in Arrangement
  and Piano Roll for each meter region. Set them in the metronome editor's Options tab.
- **Tempo mapping (#1129)**: Ctrl-drag a beat or bar in the master Tempo lane to align
  the musical grid with a recording. Audio keeps its timing and MIDI follows the tempo map.
- **Detached Piano Roll (#1123)**: Use the Devices toolbar toggle to give the note grid
  and velocity lane more room. The detached window remembers its own Devices setting,
  also available under Settings → Editing.
- **Piano Roll (#1121)**: Drag either boundary in the ruler to resize an Arrangement MIDI clip.
  Optional Auto expand grows the clip to fit notes placed beyond its bounds. Scroll left
  to draw before the clip start. Adding and shaping a note and any clip growth undo together.
- **Piano Roll (#1122)**: Draw notes with a single click, duplicate and stretch with
  modifier drags, quantize with Q, split and join with rebindable shortcuts, mute notes,
  edit selection readouts inline, adjust velocity with the wheel, pan with the middle
  mouse button, and snap to dotted divisions.
- **Plug-in visibility in Settings** (#1140). Enable or disable individual scanned
  plug-ins, rank formats and review which duplicates to deactivate. Saved projects
  still load the original plug-in formats.
- **VST2 plug-in scanning and hosting (#1138)** via clean-room `Xaymar/vst2sdk` `v0.4.0`
  (`BSD-3-Clause`, isolated behind private `nota::pluginscanner` and `nota::pluginhost`
  backends with `0` leaked VST2/JUCE symbols):
  - Added out-of-process VST2 discovery and scanning (`nota-scanworker`) across standard
    OS locations (`~/Library/Audio/Plug-Ins/VST`, `/Library/Audio/Plug-Ins/VST`, Windows
    registry/`Steinberg\VstPlugins`/`Common Files\VST2`, Linux `~/.vst` and
    `/usr/{local/,}lib/vst`, plus `VST_PATH`), user folders, and VST2 container/shell
    plug-ins, verified by a clean-room `nota-vst2-probe` target.
  - Added native VST2 hosting (32-bit float processing, MIDI input, host playhead/tempo
    sync, parameter get/set, opaque chunk and bank/program state persistence, PDC latency
    reporting, and native child-view editor embedding with generic parameter fallback).
  - Split **Settings → Plug-ins** with a format switcher (`VST3` | `VST2`, populated from
    registered file-based formats) for independent per-format scan folders (`scanpaths.txt`
    for VST3, `scanpaths-<format>.txt` for additional formats) including Nota's appdata
    `<data>/plugins/VST3` and `<data>/plugins/VST2` default folders, backed by generic
    format-discovery and per-format scan-path C ABI functions (`nota_pluginhost_format_*`,
    `nota_pluginhost_*_scan_path*_for`).
- Launch a local build with `./scripts/run.sh` on macOS and Linux or `pwsh scripts/run.ps1`
  on Windows. (#1136)
- **Engine performance (#1050, specs/115)**: Introduced polymorphic `AudioSource` / `MemoryAudioSource` / `StreamingAudioSource` disk streaming (`Media`) with wait-free seqlock page rings (`kPageFrames = 8192`, `kRingPages = 32`), pinned head pages, sleep-on-idle `StreamingIoScheduler` (`0.0%` idle CPU), bounded-memory peak/RMS overview scanning, `AudioImportJob` streaming threshold support, and `nota_sample_read` extraction (auto-streaming WAV/FLAC/MP3 files above `16 MiB` decoded PCM threshold while keeping `AR-6` audio-thread safety); plus opt-in `HybridBufferController` (`HybridBufferMode::Auto`) pre-rendering non-live Arrangement tracks in `1024`-frame background chunks while keeping record-armed, monitored, live-MIDI, Session, sidechain, and mixer/fader controls at hardware buffer latency with epoch-based instant invalidation.
- **Engine performance (#1050, specs/115)**: Extracted DAG wave scheduler and device-chain executor into `RenderGraphExecutor` (shrinking `Engine_Render.cpp`), added cache-aligned `JobSlot` and lock-free ABA-safe cooperative sub-task execution (`AudioThreadPool` + `dsp::RenderExecutor`) powering parallel Group depth/key waves and Return key waves with deterministic index reduction, intra-track multi-chain rack parallelism (`RackInstrument`, `DrumRack`, `RackDevice` via `ChainScratchBank`), deterministic polyphonic synth voice batching (`WavetableSynth`, `Twin`, `Consort` via `PolyVoiceScheduler`), contiguous planar `PluginEffect` chains (`AudioBufferView` / `PlanarStereoBuffer` eliminating intermediate deinterleave/interleave passes), vetted macOS AudioUnit parallel rendering (`hosting::isParallelRenderSafe`), and over-budget RT hysteresis + fast 2-block attack with zero offline `steady_clock` overhead.
- **Engine performance (#1050, specs/115)**: Copy-on-Write (`CowSlice`) backing for track clip/automation/slot snapshots with incremental `publishRaw()` / single-pass `recomputePdc()` / unchanged `recomputeRouting()` skipping, session-sized `StereoScratchArena` & `RenderScratch` buffers (`2048` live frames growing safely for offline bounces), `Eq` per-band coefficient caching + `double2` stereo SIMD filter chains (`float64x2_t` NEON / `__m128d` SSE2), clean header-only `Simd` (`complexMulAdd`, `dot`, `maxAbs`, `peakAndSumSquares`) + `SimdAudio` + `accumulatePackedSpectrum` (`Chamber`, `Convolution`), `-fno-math-errno`, and Release ThinLTO.

### Changed
- The time signature track is hidden by default (View ▸ Toggle time signature track shows it; meter
  changes still apply while it is hidden). Its header is a plain label like Sections, with
  an explicit "+ Add" on the right, and the time signature editor uses Nota's own fields:
  bar and meter ("3 / 4") in the well, Delete and Apply, Enter to apply.
- The metronome popover (right-click the metronome) is redrawn: a "Metronome" title with the
  bar and meter it edits, full-width tabs, and labelled rows of Nota's own fields. The click
  pattern is one strip of beats — a taller bar is a stronger click; click a beat to step it
  strong → normal → muted, right-click to pick, and the click sounding now lights up while
  playing. Picking a preset and then changing a beat shows "Custom". Sounds show each file
  in a field with Choose… and a reset key; Options keep count-in and grid accents, with Clear
  shown only when there is something to clear.
- MIDI controller feedback (LEDs, motor faders, SysEx) and External MIDI share one owner of
  each MIDI output, so a port that is both works on Windows, which opens an output for one
  program part at a time.
- Projects are saved as format 36; earlier projects open unchanged.
- **Universal plug-in host backend registry & shared module loader (#1138)** refactored
  `nota::pluginhost` onto an SDK-agnostic `IHostedPluginInstance` / `IPluginHostBackend` /
  `PluginHostBackendRegistry` abstraction matching `nota::pluginscanner`, moved OS dynamic
  library loading into `nota::core::DynamicModule`, and consolidated canonical plug-in
  format metadata and `HostedMidiEvent` contracts in `nota::dsp::PluginContracts` in
  preparation for future LV2 (`#74`) and CLAP (`#75`) backends.
- `./scripts/build.sh` detects macOS or Linux and runs that platform's build and smoke
  tests. (#1136)
- **Modular C++20 native engine & optional C ABI boundary** (#1116, specs/116-modular-engine) split the monolithic native engine into 9 self-contained CMake shared-library modules under `src/native/nota.engine/modules/` (`math`, `media`, `dsp`, `devices`, `pluginscanner`, `pluginhost`, `io`, `engine`, and optional `c_abi` toggled via `NOTA_BUILD_C_ABI`):
  - Pure C++20 consumers can link `nota::engine` (`libnota_engine_core`) and sibling modules directly through header-isolated OOP handles (`nota::Engine` via `<nota/engine/NotaEngine.h>`) with `-DNOTA_BUILD_C_ABI=OFF`, while P/Invoke consumers keep the unchanged `nota_*` symbol contract through `nota::c_abi` (`libnota_engine`).
  - Replaced legacy plugin scanning with format-agnostic `IPluginFormatBackend` / `PluginFormatRegistry` + `nota_pluginscanner` / `nota-scanworker`, separated codecs into `AudioCodecRegistry` (`nota_media`), separated audio/MIDI/gamepad drivers into `nota_io`, and updated `.csproj` / platform packaging scripts to stage sibling `nota_*.{dll,dylib,so}` libraries alongside `nota_engine`.
- **Timeline indexing and precompiled render routing plans** (#1050, specs/115) replace linear
  per-block arrangement scans and track-graph lookups with immutable snapshot indices.
  Per-track `TimelineIndex` structures resolve active MIDI/audio clips, overlapping notes, and
  envelope/automation/CC curve segments in O(log N + k) time via binary search and chunk
  max-end segment trees, while `RenderRoutingPlan` precompiles sorted track-ID lookups,
  group ancestry, sidechain-consumer tracks, live MIDI-In caches, and generation-guarded
  automation, CV-modulation, and Arp-CC endpoints on publish.
- **Idle instrument, plugin, and submix-bus sleep gating** (#1050, specs/115) removes silent-track
  DSP overhead via a shared lock-free `SilenceGate` and per-block `ActiveBusMask`. All 10 remaining
  built-in synths, nested racks (`RackInstrument`, `DrumRack`, `RackDevice`), and hosted plugins now
  auto-sleep cleanly once tails finish (with per-device `PluginSleepMode` `Auto` / `Never`
  control across the C ABI and `IAudioEngine`), while idle Group and Return buses skip redundant
  clearing, chain execution, panning, and metering.
- **Large-project meter polling and built-in device CPU timing** (#1050, specs/115) cut idle and UI
  overhead without changing audio output. Desktop views (`ArrangementView`, `MixerView`,
  `SessionView`) read all post-fader track meters in one engine snapshot (`nota_engine_read_track_meters`)
  instead of per-track C ABI calls, and built-in devices and synths gate per-block clock
  measurements behind `DeviceTelemetry` (`OnDemand` by default with a 3-second card-open lease,
  plus `AlwaysOff` and `AlwaysOn`).

### Fixed

- Show Similar Sounds now keeps the latest search results and status when an earlier
  search finishes late. Clearing the chip, refreshing the library or revealing a file
  also prevents an old search from replacing the list (#1247).
- **Window and dialog titles sit in the middle of the window.** On Windows the title was pulled
  left by the room kept for the window buttons, and dialog titles were off centre on every
  platform; now a title is centred on its window and moves aside only if it would run into
  those buttons.
- **Nota Consort and Nota Pentad sustain the first Arrangement note after a silent passage** (#1176).
- **More than 16 MIDI inputs no longer play as one another** (#1011). Nota listens to 16 MIDI
  inputs; a 17th used to share the 16th's place, so a track listening to one heard the other
  (and their half-sent messages could mix). Now an input past the limit isn't connected, and
  Settings ▸ MIDI and MCP `list_midi_devices` say so — switch another off to use it.
- **VST2 plug-in editors render correctly on Linux** (#1169).
- **Piano Roll (#1160)**: The keyboard and note grid fill the pitch viewport at minimum
  zoom. The zoom and scroll limits follow the Event Lane height in docked and detached editors.
- **Warp preserves streamed audio when rebuilt during playback** (#1149).
- **Arrangement stays responsive while placing imported audio and drawing streamed waveforms** (#1146).
- **Long MP3 imports finish faster** and background warp builds complete before the import reports success (#1146).
- **Nota starts on Linux with a saved audio device in GCC 16 builds** (#1143).
- **Removing a default VST3 scan folder no longer scans it implicitly (#1138)**:
  `JucePluginFormatBackend::discoverCandidates` now scans only the caller-provided active
  folder list instead of re-injecting JUCE's built-in defaults, and removing a default scan
  folder prunes previously cached plug-ins inside that directory on rescan.
- **Scrollbars stay thin and themed on hover (#1113)**: Replaced Avalonia `FluentTheme`'s `ScrollBar` template with a dedicated Nota `ControlTheme` in `NotaTheme.axaml` (9 px track with 0 minimum constraints, 5 px rounded pill thumb, transparent track with no arrow buttons, and hidden `ScrollViewer` corner separator), so hovering or expanding a scrollbar only transitions the thumb colour instead of widening to 16 px with unstyled Fluent track, arrow, and thumb fills.
- **Open VST3 and AudioUnit plugin editor keep-awake (#1050)**: Native VST3 and AudioUnit plugin UIs no longer freeze when the plugin goes silent, sits on a stopped audio track, muted track, group/return bus, or nested rack, or runs inside the Hybrid anticipative pool (`SilenceGate::holdAwake_`, lock-free `EditorHost::open_`, track/bus/rack active-editor propagation, and live Hybrid bypass without overwriting `PluginSleepMode`).
- **Presets:** Drum Rack, Instrument Rack and Audio Effect Rack now save and recall their
  complete chains, devices, macros and mappings; Nota Grain user presets also restore their
  referenced sample and root note (#1044).
- **Duplicate Time preserves automation steps and MIDI controller ramps** (#1071, #1072).
- **MIDI clip controller ramps play at small audio buffer sizes** (#1073).
- **MP3 exports keep their timing and duration on gapless-aware import** (#1074).
- **Leaving a project notices plug-in state changes** (#1055).
- **A failed recovery keeps its snapshot for another attempt** (#1035).
- **WAV files named `.wave` import and preview** (#1003).
- **Shift-modified keys stay with hosted plug-in editors** (#989).
- **Audio Effect Rack aligns its parallel chains and dry path** when latency compensation is on (#1084).
- **Nota Ceiling catches short inter-sample peaks** with True Peak enabled (#1088).

### Removed
- **Standalone `Nota Pentad` VST3 wrapper (#1116, specs/116-modular-engine)**: Removed the unused `plugins/pentad/` VST3 build target (`NOTA_BUILD_PENTAD_VST3`) while keeping the built-in Nota Pentad synthesizer (`kind = 14`) and `nota-render-probe`.

## [0.61.1] — 2026-11-24

### Added
- **Nota Remote: Macros is a controller surface with an LED display** (specs/114).
  - **Track ◀ ▶** and **Device ◀ ▶** buttons step through the tracks and through the track's
    devices in chain order; **page buttons** walk the device's controller pages, so the phone
    shows the same eight knobs as a MIDI controller. With Follow Nota's selection on, a press on
    the phone moves Nota's selection and the controller, and the controller moves the phone.
  - A **128 × 48 LED display** above the knobs pictures the page for every built-in instrument,
    audio effect and MIDI effect: filter response over the live spectrum, envelopes,
    oscillators, LFOs, EQ curves, compressor and limiter curves with the live level, Reverb's
    decay with your audio's measured tail, delay taps, chorus / flanger sweeps, phaser notches,
    keyboards for Chord and Scale. Plug-ins and racks show their knobs as bars. While a knob
    turns, its name and value take the top row.
  - Nota draws the picture and sends the dots (only when they change), so every phone on the
    same page sees the same frame.
  - **Follow** (on by default, kept per phone): Macros goes where the controller goes — another
    track, device or page — and the phone's buttons move the controller; off, the phone stays put.
  - On its side the phone puts the eight knobs in one row so the display gets most of the screen;
    the corner button opens the display full screen, with the page steps under it.
- **Nota Color** (#977, specs/113) is a built-in audio effect for color bass. It combines
  semitone shifts, tuned resonance and attack protection. Pick a scale or custom notes, set the
  processing band, and see the input and shifted components on the live spectrum.
  Morph and Gate shape the shifted components. The card has S and L sizes, and
  Mute low and Mute high independently silence the sidebands in the wet signal.
  Set the FFT to 512, 1024 (default), or 2048 samples during playback. Gate and
  Pre pitch can also be switched live, with automatic delay compensation.
  Pre pitch shifts the band before tuning, and Post pitch fine-tunes correction
  and resonance.
- **Nota Color** can follow another track's Arrangement notes and live MIDI after
  its MIDI effects. The keyboard shows the active notes and correction fades
  out when they are released.
- **Session: play the grid from the keyboard, and buttons you can hit** (#364, specs/112).
  - With the arrows on a slot, **Return** does what a click does: launches the clip, starts
    recording in an armed track's empty slot, and on a recording slot ends the take.
  - **⇧Return** stops the selected track (a group: all its tracks), **⌘Return** (Ctrl+Return)
    launches the selected scene row, **⌘⇧Return** (Ctrl+Shift+Return) stops every clip. All
    four are rebindable in Settings → Shortcuts; outside the Session, Return is still Stop.
  - The record circle and stop square in empty slots are almost twice as big, with a bigger
    click area; the stop buttons under the tracks and Stop All got a larger glyph too.
  - A controller's launch button records into an armed empty slot as well.
- **Session: a slot can launch a scene once its recorded take is ready to play** (#481, specs/111).
  - An empty slot's inspector (and its right-click menu) has **When the take lands**: Off, Next
    scene, or Launch *a scene*, and **On**: the global launch quantization or a quantum of its own.
    The grid shows "→ scene" on the slot.
  - It fires once per take, when the take has become a playable clip — not when Stop is pressed,
    and not waiting for the project to be saved. The scene launches on the next boundary after
    that, like any scene launch: it shows as queued, can be cancelled, and a later launch replaces it.
  - Nothing fires for a take stopped in its count-in or before its boundary, a discarded attempt,
    an empty MIDI take, an overdub, Stop / Stop all clips, or while follow actions are off. Undoing
    the take before its boundary withdraws the launch; Undo, Redo and reopening a project never fire it.
  - The rule belongs to the slot: it stays under the clip, travels with its scene row, follows the
    scene it names (Off if that scene is deleted), and is saved with the project.
  - MCP: `set_session_slot_landing_rule`; `get_session` lists the rules.
- **Controllers: remap one function without redoing the setup** (#973, specs/110).
  - Preferences → MIDI → a controller with a profile → **Edit mapping…** opens on its current
    mapping: every function grouped as in the setup wizard (knobs, faders, transport, track /
    bank / page, Session, extras) with the control it is on, or "—". Click a function (or
    Enter), press or move a control — learned as the wizard does (note / CC / 14-bit / NRPN,
    encoder type, one encoder or two buttons for a pair) — and Finish; nothing else changes.
  - A control that already does something else is named in the row; **Move here** takes it
    over, Cancel leaves both. A function can be cleared (×) or put back (↺).
  - **+ Command…** in Extras puts any command from the command palette on a spare button.
  - Moving a control while nothing listens highlights the function it does; *Unassigned only*
    shows the gaps and goes on to the next one after each learn. ↑ / ↓, Enter, Delete, Esc,
    Cmd/Ctrl+Enter work in the window.
  - Editing a shipped profile saves your own copy in the controllers folder that replaces it,
    keeping its init messages and LED feedback; **Back to shipped profile** removes the copy.
  - **Learn everything again** runs the step-by-step wizard with each step already on the
    current control — Keep (Enter) keeps it, a new control replaces it.
- **Recording: the Session performance goes into the Arrangement** (#971, specs/109). Every
  Arrangement take now also records what you play in the Session, as Arrangement Record does in
  other DAWs.
  - Each Session clip that plays during the take lands on its track's Arrangement lane where it
    really played — from the beat it started (after launch quantize) to the beat it stopped —
    whether it was launched by hand, by a scene, by a follow action, from Nota Remote or a
    controller. While the take runs, the Arrangement already shows them, growing with the
    playhead. A looping slot is repeated for as long as it played: an instrument slot as one
    clip, an audio slot as one clip per repetition. Legato launches and clips already playing
    when Record starts are written from where they were.
  - Only what was played is replaced: a track's own clips stay before the launch and after the
    stop, and tracks that played no Session clip keep their Arrangement as it was.
  - Notes you play on an armed instrument track over a playing slot join the clip it writes.
    An armed audio track records its input as before.
  - A scene with its own tempo writes the change to the master Tempo lane when the project has
    no Tempo automation yet.
  - The whole take — Session clips, input takes, automation — is one undo step, and
    **Discard and retry take** (⌘.) drops all of it.
  - **Record with nothing armed** while a Session clip plays (or waits to start) now records the
    performance alone ("Recording the Session performance…") instead of arming the selected
    track; with the Session silent it arms the selected track as before.
- **Session: turn the grid — scenes across, tracks down** (#968, specs/108).
  - **Settings → Editing → Session → Session grid**: *Scenes down* (a scene per row, a track per
    column — as before) or *Scenes across* (a scene per column, a track per row); the turn button
    in the Session toolbar switches it too. The open Session view turns at once; the choice is
    kept on this computer, not in the project.
  - **Scenes across**: scene names and launch buttons run across the top (+ Scene at the end),
    track headers sit at the left, each track's Stop and its I/O · Sends · Mixer sections sit at
    the right end of its row, Stop All above them. Clips, groups, Returns / Master, clip and
    scene drags, Browser drops and the inspector work as before, turned.
  - **Arrow keys follow the screen** (← / → scenes and ↑ / ↓ tracks when turned). The Session
    selection commands are now named by what they do — *Select the previous / next scene*,
    *Select the previous / next track* — and keep their meaning either way round, so controller
    buttons and shortcuts bound to them step by scene and by track as before.
  - **Nota Remote and Nota NX** have a *Session grid* choice too: **As in Nota** (the default —
    the Scenes grid turns with the desktop), *Scenes down* or *Scenes across*. A phone that had
    picked Scenes across keeps it. Nota NX draws the turned grid with scene launch pinned at
    the top and track names + Stop at the left.
- **Controllers: see what the knobs are on, and step through a track's devices** (#929,
  specs/107).
  - **Always in view**: the controller chip next to **MIDI** in the top bar reads
    *track · device · page* (or *Volume · tracks 9–16* in a mixer mode), in every view, and
    follows each track, device and page change at once. In the Session, where the Clip editor
    keeps the panel, it is how you see the device. On the Devices panel the device the knobs are
    on carries an orange line and a **Controller** tag. Click the chip → **Show device** opens it.
  - **Track buttons select the track**: Track ◀ / ▶ now select the previous / next track in
    every view (as a click on its header — the knobs, the Devices panel and the Mixer follow),
    and the eight-track bank moves along to keep it inside; Bank ◀ / ▶ still step by eight. In
    the Session they move the selection to the same scene of the next track.
  - **Next / Previous device**: two new commands walk the track's chain — MIDI effects, the
    instrument, the audio effects, a rack as one device — and select it, scrolled into view.
    Bind them to controller buttons in **Set up…** (a new Devices step), from a control's
    right-click menu, or to keys in Settings → Shortcuts. MCP: `step_controller_device`,
    `get_session_selection`.
  - **In Nota Remote**: the Scenes grid outlines the slot (or scene) selected in Nota — moved by
    the mouse or the controller — and the header shows what the knobs are on. A phone that
    follows Nota's selection turns its Macros screen to the controller's device.
- **Controller auto-mapping** (#100, specs/051): plug in a controller and it works — no MIDI
  Learn needed.
  - **Recognised on plug-in**: Nota knows a controller by a profile (port name and its MIDI
    identity). Transport buttons drive Play, Stop, Record, Loop, Rewind and Forward; the faders
    move a bank of eight tracks (bank / track buttons shift it; the tracks under it are marked in
    the Arrangement and the Mixer); transport LEDs follow. Keys and pads keep playing. A fader
    move is one undo step and writes automation like the on-screen fader. Profiles ship for the
    Arturia KeyLab Essential 61 mk3 (its DAW program, or its MCU/HUI port in MCU mode), the
    Novation Launchkey MK3 (DAW mode) and the Behringer X-Touch Mini. A control you map with MIDI
    Learn keeps your mapping. Extra buttons can run Nota commands: on the KeyLab, Undo, Redo,
    Metro, Save, Quantize and Tap do what their labels say.
  - **Rebind from a control's menu**: right-click a device knob, a mixer fader or pan, or a
    transport button — **Controller** names the hardware control that drives it, **Unbind**
    removes just this parameter, **Bind to ▸** picks another knob, fader or button by name (a
    pinned control drives it whatever the bank), **Back to default** undoes it. Device changes
    are saved as its pages; track changes with the project; transport / master changes globally.
  - **Session from the controller**: in the Session view the jog wheel walks the clips, the track
    buttons the tracks, and a launch button starts or stops the selected clip (the KeyLab's encoder
    push); buttons for up / down / left / right, stop track, launch scene and stop all can be set up.
  - **Set up… shows each control**: a picture of the knob, fader, button or wheel each step wants,
    what the controller sends as it arrives, the next step by itself once a control is learned,
    "No more knobs" to skip a group, Back, and steps for Session, Undo / Redo / Metronome / Save /
    Tap tempo and the jog wheel; a strip of groups to jump between and the learned controls as
    chips to redo.
  - **Pairs as an encoder or two buttons**: previous / next track, bank and page, rewind / forward,
    the Session's up / down and left / right, undo / redo and the new Tempo − / + can each be one
    encoder (right and left) or two buttons; Set up… asks for a pair in one step.
  - **Knobs follow the selected device**: the eight knobs control the selected device — else
    the selected track's instrument, else its first device — page by page. Every built-in
    instrument, effect and MIDI effect has pages of the parameters you play first; racks show
    their macros, devices inside racks work too, and a plug-in gets its parameters in order,
    eight per page. The device card numbers the eight controls of the current page and shows
    the page. Knob modes **Device**, **Volume**, **Pan** and **Send A, B, …** (for the bank's
    tracks) switch from the controller's mode buttons or the controller chip next to **MIDI**
    in the top bar.
  - **No jumps**: a knob or fader that is not where the value is picks it up when it gets
    there (pickup); until then a small rail under the control shows where the hardware is.
    Switch it off per controller in Preferences.
  - **Mackie Control and HUI surfaces**: channel strips (motor fader, V-pot and its ring,
    Rec / Solo / Mute / Select, track names on the scribble strips, meters), master fader,
    transport, bank / channel and jog, with feedback whenever anything changes in Nota.
    Touching a motor fader is the movement — for automation and undo — and Nota leaves it
    alone while you hold it. Any port can be driven as Mackie Control or HUI from Preferences.
  - **Make it yours**: **Edit controller pages…** in a device's menu picks the parameters of
    each page for every device of that kind (saved for you and in the project, so it opens the
    same elsewhere). **Set up…** in Preferences walks an unknown controller through its knobs,
    faders and buttons and saves a profile for it. Your own profile files go in the
    `controllers` folder of Nota's data directory (**Open profiles folder**, **Reload
    profiles**); Preferences lists any problem in them.
  - MCP: `list_controllers`, `set_controller`, `list_controller_profiles`,
    `reload_controller_profiles`, `get_controller_focus`.
- **Session: a take length per empty slot** (#503, specs/106). An empty slot's inspector has a
  **Take length**: **Global** (follow **Fixed** in the toolbar, as before — every slot starts
  here), **Open** (record until stopped, whatever Fixed says), or a length of its own from
  1 beat to 64 bars (1, 2, 3, 4, 8, 16 bars, or any bars + beats); the slot's right-click menu
  has the same picks under **Take length**. The next take recorded into that slot starts on
  the launch boundary and stops after that length — so slot A can be ready for 3 bars and
  slot B for 8 without touching Fixed, the tempo or any clip. Slots recording together each
  stop on their own length; stopped by hand before it, such a take is cut to whole bars of
  what it recorded. The grid shows the length on the empty slot. The value belongs to the
  slot: a cancelled count-in or a retried take leaves it, it
  stays (hidden) under the clip a take leaves and shows again when the slot is emptied or the
  take undone, changing it is one undo step, and it is saved with the project. MCP:
  `set_session_slot_take_length`, and `get_session` lists prepared slots.
- **Session: cancel a queued launch before it starts** (#480, specs/104). Queued the wrong clip
  or scene for the next bar? **⌥-click** (Alt-click) its blinking launch button, or right-click
  it and choose **Cancel launch**, before the launch point. The clip or scene never starts, and
  everything playing carries on at the same place in its loop — the transport keeps running.
  Cancelling a scene takes back all of it: its clips don't start, tracks it would have stopped
  keep playing, its tempo / time-signature change doesn't apply and its follow action doesn't
  fire; a scene follow that was running before it carries on. ⌥-click a group's slot to cancel
  its tracks' queued launches in that scene. In Nota Remote, press and hold a queued clip, group
  slot or scene to cancel it. Clicking a queued clip or scene again still leaves it queued, Stop
  still stops the track at the launch point, and Stop All now also drops a queued scene's tempo
  change. AI assistants get `cancel_slot_launch` and `cancel_scene_launch`.
- **Session: bypass one clip's follow actions** (#499, specs/103). The switch in the clip
  inspector's **Follow action** head — or **Bypass follow actions** in the clip's right-click
  menu — holds that clip: it keeps looping and can still be launched by hand, while every other
  clip's follow actions and the global **Follow** switch carry on. Its A/B actions, chances,
  Jump target and time stay as they were (and stay editable, greyed, under **Bypassed**); the
  slot shows a bypass ring next to its length. Switch it back on and the action fires at the
  next multiple of its time since the clip launched — the point where it would have fired
  anyway — never at once as a catch-up. Saved with the project; undoable; copies of the clip
  keep it; the MCP `get_session` / `set_session_clip` tools read and set it.
- **Nota Strata: export one layer on its own** (#482, specs/102). Right-click a layer in
  Strata's layer list and choose **Export layer N as WAV…** to get just that pass — say, the
  vocal overdub without the cello under it — for editing elsewhere. The file is the layer as
  it was recorded: the input after Input gain, starting at the loop's top and exactly one loop
  long, so it lines up with the loop. Speed, Reverse, Feedback, the layer's level and its mute
  aren't applied, and the export leaves the loop untouched — no muting or soloing needed. It
  works the same after the project is saved and reopened. A layer that is still recording, or
  a loop whose first pass hasn't closed, shows the entry unavailable and says why instead of
  writing the mixed loop. The Export button still writes the whole loop as you hear it.
- **Nota Remote: the Session grid keeps its controls in view, shows groups and turns** (#662,
  specs/102).
  - **Pinned controls**: the scene launch buttons, the track names, every track's Stop and
    Stop All stay at the edges of the Scenes screen while the clips scroll under them, so a
    scene launches or a track stops with one tap wherever the grid is scrolled.
  - **Groups**: group tracks now appear in the grid, as on the desktop. Tap a group's name to
    fold or unfold its tracks (the same choice as on the Mixer screen). A group's slot shows
    how many of its tracks have a clip in that scene ("2 of 3"), with a bar per track. Tap the
    slot to launch all those clips together, or the group's Stop to stop all its tracks.
  - **Orientation**: ⋯ → **Session grid** chooses **Scenes down** (a scene per row, as in
    Nota, the default) or **Scenes across** (a scene per column, a track per row with its
    Stop beside its name). Each phone keeps its own choice.
- **A Semitones knob on every Operator** (#589). Each of the four operators gains a SEMI
  knob between CRS and FINE: a whole-semitone offset from that operator's coarse ratio, ±12
  st, 0 at centre. CRS stays the ratio and FINE the cents, so a ×1 operator at +7 sounds the
  1.5 fifth the 16-ratio table cannot reach, and a modulator can be placed at any interval
  without transposing the clip. Each row's WAVE is now four drawn waveforms in a 2 × 2 block
  rather than four words, so the table keeps its LEVEL slider and the card its 700 × 260 size.
  Saved projects and factory presets read 0 st and are unchanged.

### Changed
- **Nota Color** uses a single HQ engine. Older prototype sessions keep their
  control values and load into HQ, including sessions saved in Polyphonic mode.
- **Nota Color Gate** follows the dry spectrum and gates the entire processed
  band, including the resonance tail. Gate adds one FFT window of latency.
  Both card sizes show the total latency below the spectrum.

### Fixed
- **Typing into a plug-in's text field on macOS** (#986). In a plug-in editor that draws
  its own text fields (AmpliTube 5, JUCE-built plug-ins…), the keys of the computer-keyboard
  note map played notes instead of typing, so `a w s e d f t g y h u j k` never reached the
  field. Nota now sees when the plug-in has a text caret and leaves all typing to it; with
  no text field focused, those keys play notes as before.
- **A plug-in that hangs while it loads no longer freezes Nota** (#979, specs/113). SSL / Slate
  Digital plug-ins (VST3 and AU) froze Nota on macOS as soon as they were inserted: a plug-in's
  binary loaded on the main thread, and a copy-protection wrapper (PACE / iLok) that waits for the
  main run loop while it loads waited forever.
  - The binary now loads in the background. The device is in the chain at once — an effect passes
    audio through, an instrument is silent — and becomes the plug-in when it is ready. Nota keeps
    playing and editing meanwhile, for an insert, a project open, a preset or a duplicate alike.
  - After 30 seconds the card says the plug-in isn't responding, with **Keep waiting** and
    **Give up**. A plug-in that couldn't load stays in the chain with its settings, which a save
    keeps, and **Try again** on its card.
  - If Nota still stops while loading a plug-in, the next start names it, and projects bring it up
    as "couldn't load" instead of loading it again, until you try it again.
- **Play from past the loop plays on** (#981). With the loop on, Play from a playhead after
  the loop's end jumped straight to the loop start. Now the loop only wraps a playhead that
  plays into its end: launched (or seeked) past it, playback carries on, and switching the
  loop on or moving it behind the playhead lets it carry on too. Seek back before the loop
  end (or slow the tempo so the playhead lands before it) and it loops again. Recording from
  past the loop records straight through, where you hear it, not into the loop; seek out of
  (or back into) the loop during a take and what was recorded so far lands as a clip, and the
  take carries on where you now are.
- **Nota starts in seconds on Linux with the MCP server on** (#966). Launched from the app
  menu, startup took 25–40 s: the MCP server's web host used the current folder — the home
  folder — as its content root and watched all of it for a settings file, one inotify watch
  per folder. It uses the app's own folder now.
- **An armed audio track's meter shows its input again** (#987). When the audio input
  didn't open the moment a track was armed or set to monitor (on macOS, while the
  microphone permission was still being asked, or the interface not ready yet), Nota never
  tried again for the meter: takes still recorded, but the track's meter stayed at zero and
  monitoring was silent. Any later successful open of the input — a take starting —
  now brings the input meter and monitoring back.
- **Samples in folders with accented names play on Windows** (#974). A WAV, FLAC or MP3
  whose folder or file name had a character outside plain English — `Música`, `Canción`,
  `ñ`, Cyrillic, CJK — couldn't be opened on Windows: it didn't sound, didn't show its
  waveform and read as unsupported. Nota now opens these paths as Unicode.
- **Play starts at once with a count-in set** (#988). The count-in also ran before plain Play
  (the button, Space and ⇧Space), so Play lit up while the transport stood still for the
  count-in bars — and with the clicks routed to Cue only, nothing seemed to happen at all. The
  count-in is now for Record only: Record from stop (Arrangement or a Session slot) still
  clicks it out first, Play rolls immediately.
- **Nota Color** sleeps after its resonant tail fades, reducing DSP usage during silence.
- **Nota Color** keeps the width and spacing of its spectrum lines consistent
  across display scales. Tuned uses the inverse of the active accent and
  follows theme changes. Dry and Tuned show nearby bass tones
  as separate peaks, including with opposite stereo polarity.
- **AI models install again** (#969). Every AI model (Separate Stems, Convert to MIDI, Manual
  search) failed with "Couldn't download ONNX runtime (404)": the repository Nota fetched ONNX
  Runtime 1.23.2 from is gone. The runtime now comes from Nota's own mirror on
  `nota-daw/nota-models`, taken from Microsoft's signed NuGet package and pinned to a size and
  sha256 as before. Only the library and its license files are downloaded now, not the whole
  release archive (on Windows 14 MB instead of 78 MB). A runtime already installed from the
  old source keeps working and isn't downloaded again.
- **Typing a value replaces its unit too** (#661). A read-out opened for typing (double-click,
  ⌥-click, **Type value…**, Tab) selected only the number, so typing `500` over `2.00 kHz`
  kept the unit, read 500 kHz and jumped to the top of the range. The whole read-out is
  selected now, unit included: a bare number takes the unit shown when it fits, else the unit
  that fits — `500` there is 500 Hz, `12` over `10.0 ms` is still 12 ms, and `1.2k` or
  `1.2 kHz` work as before.
- **Stopping a Session take before it starts leaves the slot empty** (#503). Stopping a fresh
  MIDI take while it still waited for its launch boundary used to leave an empty clip in the
  slot (as long as **Fixed**), which then played. Now nothing was recorded, so nothing stays:
  the slot is empty, no undo step is left, and the clip the track was playing plays on.

## [0.60.4] — 2026-11-19

### Added
- **Nota on NixOS** (#596, from #621 by @Rudi-Regentonne): `nix run github:nota-daw/nota`
  builds a Nix package of Nota from the flake and starts it (x86_64 and aarch64 Linux), with
  every dependency pinned so the build needs no network. In a checkout, `nix develop` or
  `devenv shell` opens a shell with the build tools, and `nix run .#dev` builds and runs the
  working tree. `scripts/update-nix-deps.sh` refreshes the pins when dependencies change.

### Changed
- **macOS 12 (Monterey) is enough** (#684): Nota used to need macOS 13. The engine and the
  app bundle now ask for macOS 12, which the rest of the app already ran on.

### Fixed
- **Sidechain pumping stays on the kick in the export** (#676): a device keyed by another
  track — a Compressor ducking under the kick, a gate, Dynamic EQ, the vocoder, Nota Flux's
  React — now hears its key track in the same moment, live and in the export. It used to hear
  the key one audio block late: a few milliseconds while you worked, but a whole export chunk
  (about 170 ms) in the exported file, so the pumping landed well after the kick. Live, keyed
  devices now react without the buffer's delay too. A track keyed by a group or a return, and
  tracks that key each other, still hear their key one block late.

## [0.60.3] — 2026-11-18

### Fixed
- **Synced LFOs in Nota Aurora and Nota Volt stay on the beat in the export** (#676): an LFO
  synced to the tempo now follows the song position while the transport plays, as the effects'
  LFOs do. It used to carry on from whatever played before, so a pulse, gate or wobble that sat
  on the beat while you worked could land somewhere else in the beat in the exported file, or
  after playing from another bar. Factory presets this touches: Aurora Shimmer Arp, Wobble Wave,
  Chime Sequence, Glacier Pad; Volt Wobble Bass, Growl Bass, Sample & Hold.

## [0.60.2] — 2026-11-17

### Added
- **Device cards in Modular** (#656, #605, specs/101): a Modular node for a MIDI effect, the
  instrument, an audio effect or a plug-in now shows the device's real card — the same one
  Detail draws, playable right there — under the node's header and ports. A size chip in
  the header switches it between **XS** (the compact parameter list Modular had before),
  **S** and **L**; a device whose card comes in S starts at S, any other at L. The size is
  the node's own (Detail's card size doesn't change) and is saved with the project's
  Modular layout. Nodes you placed stay put when a card grows; the rest of the chain
  moves aside. A CV cable dropped right on a knob (or on an XS parameter row) links that
  parameter at once, with the knob outlined while you aim.
- **Nota Remote: slide a held pad to change Repeat's rate and pitch** (#558, specs/100). With
  Repeat on, a finger holding a pad now plays rolls and fills the way a hardware pad controller
  does.
  - **Rate**: slide up for a faster rate and down for a slower one, one step every half a pad's
    height: 1/4, 1/4T, 1/8, 1/8T, 1/16, 1/16T, 1/32, 1/32T, in the project's tempo. The next hit
    follows the new rate from the last one, with no gap and no double hit. The rate chip picks
    the rate a press starts at (1/16 at first).
  - **Pitch**: on a track whose instrument takes per-note expression (MPE), slide sideways to
    bend the repeated note, a pad's width per semitone. Only that pad bends, and the next press
    starts in tune.
  - The pad shows its rate and bend under the finger, and a hint under the pads says what a
    slide does. Each finger keeps its own rate and pitch. Velocity still comes from where the
    finger lands, or is full with Full velocity. Without Repeat, Pads work as before.
- **Automate the Nota Rhythm bank** (#609, specs/100): the pattern bank (A–D) is now a parameter,
  **Perform › Bank** in the automation menu, so a lane in the arrangement switches a groove to its
  fill and back — and MIDI learn and rack macros can drive it too. The A–D buttons set the same
  parameter: they follow a playing lane, a click is one undo step, and with automation write armed
  it records. **Bank Switch** (the bank buttons' right-click menu, or Perform › Bank Switch) chooses
  when a new bank takes over: at the next step (as before) or at the pattern start, where a chosen
  bank waits, tinted, until the next bar. The lane shows the four banks as named levels and its
  points snap to them (so do the levels of Nota Twin's stepped params, such as the sequencer
  Pattern), drawn as the steps it plays. A bank lane is read at each step, so a switch drawn on a
  bar line plays on the downbeat — the same in playback and export. Projects saved before open on
  the bank they were saved with.
- **Default VST3 scan folders** (#622, specs/099): Settings → Plug-ins now lists the
  OS-standard VST3 locations as `Default` folders next to Nota's own install folder —
  always shown, even when a folder doesn't exist on disk. They are removable, and
  **Restore defaults** re-adds the missing ones without touching folders you added
  yourself. Removed defaults stay removed across restarts. Existing installs gain
  the missing defaults once, with no duplicates.
  The defaults are read live from each format's own standard locations, so adding a
  future format (CLAP, LV2) needs no UI or settings rework.
- **An Assistant that answers from the manual** (#606, specs/098). A chat panel on the right of
  the main window, the full height of the work area — the toolbar's speech-bubble key, View →
  Assistant or ⌘⇧H (Ctrl+Shift+H) open and close it. Ask in your own words, in English or Russian:
  the reply quotes the two or three manual sections that answer it, in the language you asked in,
  with a link to each page. It works offline and needs no AI model: the manual ships inside Nota.
  Replies read like the manual — headings, lists, tables, code, key caps and the note / tip /
  caution boxes, in every theme and the classic look — and can be copied. Under a how-to,
  **Show me** walks you through the steps: it opens the view or panel a control lives in and
  outlines the control, with Back / Next / Done. Install **Manual search** in Settings → Downloads →
  AI Models (multilingual-e5-small, about 135 MB) and questions phrased differently from the
  manual find their answer too. The panel remembers its width and whether it was open.
- **Tempo automation on the master track** (#93, #535, specs/099): tempo changes are
  automation now. In automation mode, the master row's target pill picks **Tempo** next to
  **Volume**, and tempo is drawn like any other lane: click to add a point, drag it, bend a
  segment for a smooth accelerando or ritardando, put two points on one beat for an instant
  change; marquee, copy, paste and Delete work as on every lane. The lane reads in BPM, its
  range set by the two labels at its right edge, and tempo stays within 20–300 BPM. The
  grid, playback, metronome, warped audio, freeze, bounce and export follow it; unwarped
  audio keeps its place in time. While the tempo is automated the transport's BPM field
  shows the tempo under the playhead and can't be typed into. There is no separate tempo
  row above the tracks, so the arrangement keeps its full height. Projects saved with the
  earlier tempo track open with the same timing, their tempo moved onto the master lane.
- **Master pan and master device automation** (#93, specs/099): the Mixer's master strip
  has a pan knob — after the master devices, before the master fader, in the project pan law
  with the centre at 0 dB — and the Master row's lane picks **Pan** or any parameter of a
  device on the master chain, from the same target menu as a track's. Touching a master
  device's knob in automation mode shows its lane; removing the device removes its lanes, and
  undo brings both back. MCP gains `set_master_pan` and `add_plugin_param_automation`, and the
  automation tools work on the master's pan and device lanes.

### Changed
- **Changing MIDI In ends the notes it was playing** (#504, specs/093). When an instrument
  track takes its MIDI from another track and you switch its **MIDI In** to None or to another
  track, or remove that track, while a key is held there, the note it was playing used to keep
  sounding: its note-off went to the old route. Now the notes the old route started end at the
  switch, and the new route plays from then on.
  - Only those notes end: the track's own notes, and the sound of the track it took MIDI from,
    carry on.
  - Switched away and back before the next audio block, nothing has changed, so the note ends
    with its own key.
  - A MIDI In track that was removed shows as **Removed track** (**From a removed track** in the
    track header, mixer and Session mixer selectors), not as None or All inputs. Undo brings the
    track and the route back.
- **Picking a parameter for a CV cable is a searchable panel** (#656, specs/101): a cable
  dropped on a Modular node or on another track's header, and the **Modulate from a
  parameter… / Modulate from another track…** items, open a compact panel (at most
  320 × 420) instead of a menu that could grow past the screen. The search field has focus
  at once — type to filter, ↑ ↓ to move, Enter to pick, Esc to close — and the list only
  builds the rows it shows, so a plug-in with thousands of parameters opens instantly.
  Another track's parameters are grouped by device, and the search covers them all.

### Fixed
- **Nota Twin's Pattern automation lands on the bar** (#609, specs/100): a Sequencer Pattern lane
  that changes on the bar line where the playing pattern ends now starts the new pattern on that
  bar, instead of one whole pattern later.
- **Nota Rhythm no longer double-fires steps around MIDI notes**: a note on a Rhythm track that fell
  mid-block restarted the sequencer's clock for the rest of the block, so a step could play twice.
- **Delete acts on what you clicked last** (#646): with notes selected in the piano roll,
  clicking a clip in the Arrangement and pressing Delete (or ⌘X / ⌘C, or Edit → Delete) now
  acts on the clip, not on the roll's notes. A click outside the clip editor lets its note grid
  give up the keyboard.
- **Deleting a clip closes its editor** (#647): deleting (or cutting) the MIDI clip open in the
  piano roll closes the roll instead of leaving the clip's notes on screen, where an edit
  crashed Nota. An editor on a later clip of the same track follows it to its new place, and
  undo and redo of the delete take the editors along too.
- **Resizing a clip while a MIDI tool previews** (#648): changing the length of a clip whose
  Euclid, Melody step or other tool preview is showing no longer crashes Nota on the next
  tool change. The preview is dropped and the clip comes back as it was; the next tool change
  previews over the new length.
- **Notes that kept sounding** (#649): a clip deleted while one of its notes plays, a note
  deleted, moved or shortened under the playhead, or an undo that takes one away now stops that
  note instead of holding it until Stop. Keys held on Nota Volt while a preset (or the Mono
  switch) turns it mono stop when they come up, and a note auditioned in the piano roll stops
  when another clip's editor replaces it.
- **Nota Monolith: repeated notes of one pitch** (#645): back-to-back notes of the same pitch
  each sound and retrigger, with Legato on or off — only the first one was heard. Legato still
  glides between overlapping notes while a key is held.
- **Drum Rack: unmuting a pad mid-playback** (#650): a muted pad (or one silenced by another
  pad's solo) keeps time, so unmuting it no longer fires a stray hit at full level; it is heard
  from its next note. The same holds for Instrument Rack chains.
- **Drum Rack: hits lost in a choke group** (#644): with the kit's Humanize on, hits on the same
  step now move together, and a pad struck at the very same moment as another pad of its choke
  group is no longer cut by it — an open hat programmed with a closed hat on every 1/8 sounded
  on some steps only, different ones every pass.
- **Drum Rack: sidechain on a chain's Compressor** (#643): a Compressor (or any keyed effect)
  inside a Drum Rack or Instrument Rack chain now takes a sidechain source from another track or
  one of its parts, with its gain, mix and Pre / Post tap, like a device on a track. The picker
  used to fall back to Internal.
- **Input monitoring clicks** (#563): monitoring a microphone or audio interface
  no longer clicks several times a second or plays at the wrong pitch when the
  input device runs at another sample rate than Nota (a MacBook microphone at
  48 kHz under a 44.1 kHz project). Nota now runs the input device at its own
  rate where the device allows it, and converts the rate where it doesn't
  (Bluetooth, fixed-rate microphones), following the two clocks so they can't
  drift apart. Recording was not affected.
- **Multi-clip automation across tempo changes** (#535): duplicate, paste and
  block moves retain every copied point regardless of selection order, clearing
  all landing spans before inserting their automation.
- **Tempo-map copies and comp edits** (#535): range duplication clears the copied
  audio's actual landing span, and block paste clears automation only under its
  destination span. Section moves, duplication and deletion keep partial takes
  aligned with their comp clips, so subsequent comp edits select the same source audio.
- **Tempo-map moves and scrolling** (#535): moving natural-rate audio carries the
  automation from its whole original span and clears only its landing span. The
  horizontal scrollbar reaches the last clip across large tempo changes.
- **Tempo-map rendering** (#535): reversed warped clips keep their musical positions,
  Consolidate captures the full mapped range, and natural-rate clip releases fade at
  the mapped ending.
- **Tempo-map editing and capture** (#535): splits, trims, paste and duplicate use the
  mapped source boundaries. Loop recording, freeze and range bounce retain audio across
  tempo changes; saved freezes retain their timing. Bar snapping respects the
  time-signature denominator, and warped waveforms align with the audible content at
  every zoom level.
- Starting or seeking between beats no longer produces an immediate extra metronome click.
- **Removing a track with its clip open in the piano roll no longer crashes Nota** (#530). The
  Clip editor closes with the track, and pressing Delete in a roll left behind is harmless.
- **"To transients" no longer runs the clip editor's playhead ahead of the waveform** (#537).
  The editor read only the first 128 warp markers, and "To transients" can place up to 258, so
  it measured the warp by the wrong one. A save now keeps every marker too (it also stopped at
  128). Undoing a warp redraws the editor, and an editor whose clip was undone away closes.
- **Duplicate on a section makes room for the copy** (#529): the copy goes right after the
  section and the sections and music after it move later, as with Duplicate with content.
- **Resizing one clip of a selection resizes them all** (#604): the selection stays, and each
  selected clip's edge moves by the same amount.
- **Notes stay put while a MIDI clip's left edge is dragged** (#565); before, they rode along
  with the edge and jumped back on release.
- **Clicking a strip in the Mixer selects its track** (#538), so the Detail panel follows.
- **Up and Down no longer walk into the File menu** (#548), and a click on a clip takes the
  keyboard back from the menu bar, so the arrow keys nudge clips again.
- **The piano roll no longer scrolls away as a selection starts** (#445): pressing on the note
  grid scrolled it to bring the grid into view, and a drag that merely started near the top or
  bottom row pulled the view along. Edge scrolling now needs a move toward that edge.
- **A split or an overwrite keeps the clip as it was** (#467): a deactivated MIDI clip's pieces
  stay deactivated, MIDI pieces keep their part of the velocity and volume envelopes, and the
  right-hand piece of an audio clip plays its envelopes from where it begins.
- **Output, Gain, Makeup and Mix glide on more devices** (#559): Valve (Output, Mix), Vintage
  (Output), Crush (Output), Ceiling (Gain), Compressor (Makeup, Mix) and Forge (Output and the
  stage trims) now ramp across each audio block instead of stepping once per block.
- **Aurora's wavetable stack fits its window on a scaled display** (#573); at 125 % it was drawn
  magnified and cut off.
- **The computer keyboard plays while a plug-in's window has the focus** (#221), with the whole
  note map, the octave and velocity keys and your own bindings, as over the main window, on
  every platform. Other keys, chords and typing in the plug-in's own fields still go to the
  plug-in.
- **A layout mix-up after moving a panel between windows no longer closes Nota** (#164): the
  layout catches up on the next pass, and the log notes it.
- **Indexing a very large sample folder no longer slows the whole system down** (#358): linked
  folders aren't walked into (a link back up the tree made the walk endless), a big index is
  saved less often, and on Linux the indexer reads the disk only when nothing else wants it.
- **A plug-in that won't load says why in the log** (#544).
- **Small buffers under a heavy session make fewer late blocks.** When one thread couldn't keep
  up, the render threads that join it could pile on until they all ran and their wake-ups made
  the dropouts worse. They now join as many as the work needs and add more only while blocks
  keep running over.

## [0.60.1] — 2026-11-13

### Added
- **Nothing on the transport bar goes out of reach** (#520, specs/097). A **⋯** key now ends
  the transport bar. When the window is too narrow — or the interface scale too large — for
  the whole bar, the parts it hides (Tap, Key, Grid, Snap, Follow, Automation, Mixer, MIDI learn,
  Remote, the time signature, loop and loop-record mode, the master level, the DSP meter)
  are listed in the ⋯ menu, in bar order, and work from there as they do in the bar: toggles
  as check items, Grid and the time signature as submenus, Tap stays open for tapping, the
  master fader drags in place. An accent dot on ⋯ says something is in it; widen the window
  and the parts go back to the bar. The menu also switches the **interface scale** (75–200 %)
  at every width, the same setting as Settings → Appearance. When the Grid cell is hidden its
  separator now goes with it, so the bar no longer shows two rules side by side.
- **A Mixer button in the toolbar** (#516, specs/092). Next to Automation, the faders key shows
  or hides the Mixer with one click, docked or in its own window, as View → Mixer and ⌘⇧M do.
  It reads as on while the Mixer is shown and stays in step however you open or close it: the
  menu, the shortcut, the panel's or the window's close button. Its tooltip names the shortcut.
- **Your own keyboard shortcuts** (#61, specs/096). Every key in Nota can now be changed in
  **Settings → Shortcuts**: click a key, press the new one, **Confirm** — menu commands and
  the keys that used to be fixed alike: piano-roll and arrangement editing (nudge, transpose,
  move to track), Session, devices, the Files browser, Modular, the transport, and the
  computer-keyboard notes (each note, octave and velocity — handy on AZERTY or Cyrillic
  layouts). An action can have a second key. Before anything is saved the row says which
  action already answers that key where this one works ("⌘D is used by Duplicate") and offers
  **Replace** or **Cancel**; a key used only in another view is allowed with a note on which
  one wins, and keys the system keeps (⌘Q, ⌘H, Alt+F4…) are refused. Changed keys carry an
  accent dot and their default, **Edited only** lists them, each has a reset, and **Reset all
  to defaults…** puts everything back. Only changed keys are stored, so new defaults in later
  versions still arrive. The menu, the context menus, tooltips and the command palette show
  your keys at once; mouse gestures and the keys of lists and text fields stay as they are,
  listed for reference. Typing a key in the filter ("⌘T", "cmd t") finds what it does.
- **Choose the address Nota Remote shows** (#85, specs/095). On a computer with several
  networks (Wi-Fi and Ethernet, a VPN, a virtual machine's network), Nota could put an address
  in the QR code that the phone can't reach. Now you can choose it.
  - **Settings → Remote → Address in the QR**: Automatic (as before: USB, then Wi-Fi, then
    Ethernet) or one network interface. The choice is kept after a restart, by the
    interface's name. While that interface is down, Automatic stands in, and the list says so.
  - **Connect phone**: the other addresses under the main one take a click, which puts that
    address in the link and QR code; **Automatic** under them goes back.
  - Next to the address, **Open in the browser** opens the Remote page on this computer, and
    **Copy the link** copies it.
- **A Modular tab in the browser** (#592, specs/095). While Modular is the view the browser's
  rail carries a **Modular** tab (a patch-cable icon, after MIDI effects) listing every node
  Modular offers — LFO, Envelope Follower, MIDI → CV, ADSR, Macro, Math, Scope — with its
  category and a description, searchable by name, category or alias ("wobble" finds LFO).
  Drag a node onto the canvas and it lands there, unconnected; double-click (or Enter) puts
  it in the middle of the view. The browser remembers its own last tab for Modular (the
  Modular tab the first time) and goes back to the other one when you leave.
- **The arrangement's track headers in Modular** (#592, specs/095). Modular's Track view shows
  the same track column as the arrangement — group trays, every control, the context menu,
  drag to reorder, meters, both looks — on the side **Track headers on the right** picks, and
  it moves at once when that changes. Click a header to see that track's graph; drop a CV
  cable on another track's header to modulate it from here.
- **Group graphs in Modular** (#592, specs/095). A group's header opens the group's own effect
  chain (Tracks in → effects → out); modulators patch its effects like any track's.
- **Show in Modular** (#592, specs/095) in the track menus of the arrangement and the Session
  view: Modular opens in Track view on that track.
- **Your own sample folders in the browser** (#268, #346, specs/092). Settings → Library
  lists every folder the Files tab shows: **Add folder…**, drop folders from Finder /
  Explorer, rename the label, set the default, show it, remove it (the files stay on disk).
  The Files tab adds folders the same ways. With more than one folder each is a top-level
  node with its own menu; every folder is indexed (tempo, key, loop or one-shot, similar
  sounds) and searched. One folder is the default: downloaded sample packs go there. A
  folder on an unplugged drive stays listed as unavailable and comes back with the drive.
  A folder already in the list, or inside or around one, is refused with a note.
- **Browse the whole computer from the Files tab** (#580, specs/092). A **Tree | Browse**
  switch: Browse shows one folder at a time, starting at the default sample folder, with
  **Back / Forward / Up** (⌘[ ⌘] ⌘↑; Ctrl or Alt elsewhere) up to the list of drives, **Home**
  (back to the default sample folder), a path bar whose segments jump there, **Copy path**,
  and a path you type or paste (⌘L), a file path selecting that file. Every row has an icon
  for what it is (folder, drive, audio, MIDI, other file); files show their extension and size
  in their own columns, and files Nota can't add are listed in a faded ink and can't be
  dragged or opened. Audio files preview and drag as in the tree; a folder can be added to
  the browser from its menu. Every file and folder row in the Files tab has **Copy path**.
- **Locate a clip's file** (#581, specs/092). An audio clip's menu in the arrangement and in
  Session has **Locate ▸ In browser / In Finder** (In Explorer, In file manager). In browser
  opens the Files tab at the file (the tree if it lies in a sample folder, else the browse
  view); with a clip selected, its file is marked in the Files list whenever its folder is
  open. Projects now remember the file each audio clip came from, so Locate still works after
  reopening; a recording or a project from before shows the project's own copy instead.
- **The Projects tab shows your newest work first** (#582, specs/092): projects sorted by the
  last save (or by name, remembered), each with its date, tempo, key, length and number of
  tracks, read in the background and cached. The open project is marked.
- **Classic look** (#572, specs/091). **Settings → Appearance → Look** switches between the
  new look and **Classic**. Classic brings back 0.59's colours, its tighter corners and
  values in Geist Mono (tempo, position, dB, Hz, counters). It works with any colour theme
  and takes effect at once, without a restart. The new look stays the default, and the
  layouts are the same in both looks.
  - **Clips: Solid | Tinted** (Settings → Appearance). Solid draws Arrangement clips as in
    0.59: blocks of the track colour with a darker title band. With no pick, Classic draws
    solid clips and New tinted ones. Your pick stays when you change the look.
  - A user theme keeps its own colours under Classic, and its own typeface and corners when
    it sets them. A theme file (format 3) can also set a typeface for values:
    `"font": { "values": "…" }`.
  - AI control (MCP): `set_look` switches the look. `list_themes` reports it, and
    `get_theme` / `preview_theme` take an optional `look`.
- **Nota Remote shows what is in each clip on the Scenes screen** (#557, specs/090). A filled
  cell reads like the desktop's Session slot: the clip's name and length on top, and below
  them its notes as a small piano roll, or its waveform, in the clip's colour. Editing,
  replacing or recording a clip on the computer updates its cell on the phone within a
  second; a take being recorded grows as it records. Previews are sent only to a phone on
  Scenes and only for the clips that changed.
- **Phrase lines in the arrangement** (#517, specs/092). **Settings → Appearance → Phrase
  lines** draws a heavier grid line every 4, 8, 16 or 32 bars, counted from bar 1, across
  the lanes, the return and master rows and the ruler, so you can see where an 8- or 16-bar
  phrase starts and ends. The line is a neutral grey a step above the bar line, works in
  every colour theme (your own too) and stays behind the clips. It counts bars, so it
  follows the time signature. Off by default, and remembered for every project.
- **A private Cue mix on its own outputs** (#483, specs/089). On an interface with more than
  two outputs, **Settings → Outputs** sends Main (what the audience hears) to one
  output pair and Cue (your own mix) to another, for example Main on 1/2 and Cue on 3/4.
  Changing a pair takes effect at once, without restarting the device.
  - **Cue key** (headphones) on every track, in the mixer, the Session mixer, the track
    headers and the inspector. Several tracks can be in Cue at once. Each is heard after its
    devices and before its fader, pan, mute and solo, so a track muted in Main is still
    heard in Cue. Cue never changes Main, a recording or an export.
  - **Cue strip** next to Master: the Cue output pair, the cued tracks, the Cue level and a
    meter.
  - **Click to Cue:** the metronome and count-in can go to Main, Cue or both, with their own
    level. A click sent to Cue skips the master chain and never reaches the audience.
  - **When the Cue outputs disappear** (another device, or the interface unplugged), Cue goes
    silent and says so. Nothing is moved into Main. If Main's own pair is missing, Main plays
    on 1/2 and the Master strip says so.
  - **What is saved where:** output pairs and click settings are kept per device on this
    computer. The cued tracks and the Cue level are saved with the project (format 32).
  - **MIDI Learn** can map a track's Cue key and the Cue level.
- **Skins: your own themes** (#336, specs/087). Put a theme file in the **Themes** folder
  of Nota's data folder and it appears in **Preferences → Appearance**, next to the
  built-in themes, under Dark or Light. You pick it like any built-in theme, and the choice
  is kept after a restart.
  - A theme file sets every colour token. Format 2 can also name a typeface installed on
    the system and how round the corners are: one roundness from 0 (square) to 2, plus
    exact values for single steps. The whole app follows it live, device cards and drawn
    views included; sizes and layout stay the same.
  - Right-click any theme card and pick **Duplicate** to get a copy to edit. **Open themes
    folder** and **Reload** are under the cards.
  - A file that can't be loaded is listed under the cards with the reason, and the token
    it is about. A theme whose text may be hard to read loads anyway and shows how many
    warnings it has. A typeface that isn't installed falls back to Geist.
  - New MCP tools let an AI or a script design a skin:
    - `list_themes`, `get_theme`, `get_theme_catalogue` and `list_system_fonts` read what
      there is;
    - `validate_theme` checks a theme without saving it;
    - `preview_theme` returns one picture per part of the app in that theme, without
      changing the window;
    - `save_theme`, `apply_theme`, `try_on_theme` and `revert_try_on` save it, wear it or
      try it on.
- **Custom wavetables in Nota Aurora** (specs/053): drop a WAV, FLAC or MP3 file on either
  oscillator, from the browser or the desktop, or pick **Import…** in its table drop-down.
  Aurora turns it into a table as follows:
  - a standard wavetable file, with a `clm ` frame size or a length that is a multiple of
    2048, keeps its frames, up to 256;
  - a file of up to 4096 samples is taken as one cycle;
  - anything longer is cut into 16 frames, evenly spaced through it.
  Only the first 60 s are read. Stereo is mixed to mono, DC is removed and the table is
  normalised. A long file loads in the background. A silent or unreadable file is refused,
  with the reason under the oscillator.
  The table window draws the imported frames and follows the position each played note is
  at, as LFOs and envelopes move it. The drop-down switches between the imported table and
  the built-in ones and can remove the import. Import and remove are one undo step each,
  and notes that are sounding stop when you import. Imported tables are band-limited, so a
  bright table played high does not fold back. Each takes up to about 7 MB of memory.
  Projects save each table inside the bundle, once even when several oscillators share it,
  so a project opens with its tables even after the source file is gone. User presets carry
  their tables too. The project format is now 31. Older projects open unchanged; a project
  saved by this version needs this version or later to open.
  An Aurora inside a rack keeps its tables, but cannot import one yet. Built-in tables and
  factory presets sound exactly as before.
- **XL for Nota EQ-8, Dynamic EQ-8, Lens and Auto Filter** (#540): the card's size toggle gains XL, which moves
  the whole editor into a large panel above the device chain, as wide as the chain, with the
  graph stretched to fill it. The card in the chain stays as a small 260 × 260 one that says
  the editor is in XL. A track has one XL device. The panel follows the selected track and
  comes back with the project. Shrink in the panel's header or Esc returns the device to L.
  The panel's header has no Remove ×, so it can't be mistaken for closing the panel. While
  XL is open the Devices panel's splitter resizes the XL panel, and the height is remembered.
- **Open a device in its own window** (#540): the devices that have XL also have a pop-out key
  in the header. It opens the editor in a resizable window with the device's presets and
  bypass, and the card in the chain shows where the editor went. Nota Lens's own expand
  button is replaced by this key.
- **Text size** in Preferences → Appearance: Smaller, Default, Larger or Largest makes every
  text in the app a point smaller or up to two points larger, live, without changing the
  layout (Interface scale still scales everything). Device cards keep their text size.
- **Send levels in the Large track header**: a track at the Large height shows a value bar for
  its send to each return, two per row, as far as the height allows.
- **Record several audio tracks in one pass** (#353, #528, specs/086): Record now starts a take
  on every armed audio track at once, each recording its own input — a drum kit on four inputs
  goes to four tracks, all starting on the same beat and sample-aligned, with one latency
  correction. A mono input is recorded to a mono file. The whole take is one Undo step; loop
  recording keeps take lanes on every track. Tracks of a linked group now all record (#528).
  A track set to an input the device lacks is skipped and the others record; disarming one
  track mid-take lands its part and the rest keep going. Arm more tracks with ⌘-click
  (Ctrl-click). For now an audio take records either the hardware inputs or one track's
  output (internal resampling), not both at once.
- **Name and switch off inputs** (#353, specs/086): Settings → **Inputs** lists every
  input of the device with the name it gives it, a switch and a name of your own, then the
  stereo pairs, which can be named too. Track input menus list only the inputs that are on,
  under your names (an interface with more than 16 inputs groups them under **Mono inputs**
  and **Stereo pairs**), and the track's Record input menu has **Audio I/O setup…**. Kept per
  device; changes apply at once. A track set to an input you switched off keeps it and records
  nothing from it. While recording several tracks the status line says how many, and which
  armed tracks it skipped and why.
- **Several Session slots record at once** (#353, specs/086): with a Session audio take
  running, launching an empty slot on another armed audio track records into it too, in the
  same take, from that moment. Clicking a recording slot stops that slot alone — its take lands
  and loops — while the others keep recording; the toolbar's stop ends them all. Each slot
  keeps its own take and input through save and load. MCP: `stop_session_record_slot`.
- **Every armed instrument track records, each from its own MIDI input** (#528, specs/086):
  a take now records a MIDI clip on every armed instrument track (up to 16), each overdubbing
  its own clip under the playhead, in one undo step — so linked group instrument tracks all
  record. An instrument track's **MIDI input** (track menu, inspector) is **All inputs** —
  every device plus the computer keyboard, gamepad and Nota Remote — or one MIDI device, and
  a channel (all or 1–16): two players on two controllers record onto two tracks at once. A
  device that isn't connected stays picked, marked "(not connected)", and sends nothing; MPE
  with a single channel shows a warning. Saved with the project. MCP: `set_track_midi_input`,
  `get_track_midi_input`. In Session view, launching an empty MIDI slot on another track while
  a MIDI slot records adds it to the take: each slot records its own input on its own loop,
  stops on its own, and Discard and Retry restarts them all.
- **Articulation maps** (specs/085): an instrument track can hold a map of the playing techniques
  of a sample library (Long, Staccato, Legato…) and the MIDI that selects each one. Import a Cubase
  `.expressionmap`, a Studio One `.keyswitch` list or Nota's own `.notamap` — from the Track
  inspector's Articulations section or by dropping the file on it — and a preview shows every
  articulation and everything the file couldn't carry over before the map is used. Right-click
  notes in the piano roll ▸ Articulation to choose one per note; playback sends the keyswitches,
  controllers and program changes to the hosted plug-in just ahead of the notes, once per phrase
  for a latching articulation and held with the note for a momentary one, and re-sends what is in
  force after a seek or a loop wrap. Built-in instruments are left alone. A note whose articulation
  was removed from the map plays the default and is marked. Studio One `.soundvariation` files are
  not supported yet.
- **Articulation map manager** (View ▸ Articulation maps…, or Edit maps… in the inspector): create,
  import, duplicate, delete and export maps; add, copy, remove and reorder articulations; edit
  their names, colour, group, latching or momentary trigger, MIDI actions and channels, note
  offset, trigger lead, enabled state and the default. Save updates every track using the map as
  one undo step and says how many.
- **Track MIDI offset** (specs/085): a track's notes can play earlier (negative) or later, to make
  up for a slow attack, without moving them; each articulation can add an offset of its own, and a
  trigger lead sends its switch ahead of the note. The inspector and the manager show when each
  articulation's notes actually play. Saved with the project.
- **Notes coloured by articulation** (specs/085): the palette chip in the clip editor header draws
  notes in their articulation's colour instead of the track's.

### Changed
- **Groups in the Arrangement read as trays** (#584, specs/094). In the new look a group's
  header row and its tracks now sit on one tray of the group's colour, with its edge down the
  left, and the tray closes under the group's last track, so a track after the group is
  clearly outside it. A track inside a group shows only its own colour bar, and nested groups
  are trays inside trays, a few pixels further in each, instead of a stripe per level. A
  folded group shows how many tracks it holds ("Instruments · 4"). The controls stay in the
  same columns however deep a track sits. In the classic look the headers draw groups as
  0.59 did: each row's own colour stripe, stepped in per level, and no group tints.
- **The menu under a Menu key, and the menu bar hidden** (Windows / Linux, #518, specs/093).
  The row of File, Edit, View, Transport and Help no longer sits between the title bar and
  the transport bar, so the work area gains its height. The whole menu — the same items,
  shortcuts and check marks, Open recent included — is under the new **☰ Menu** key at the
  start of the transport bar; **Alt** (pressed and released on its own) or **F10** opens it
  from the keyboard. **View ▸ Show menu bar**, or **Settings → Appearance → Menu bar**, brings
  the row back (the key then steps aside). On Windows the title bar now reads
  "Nota — *project*", as the taskbar does. macOS is unchanged.
- **Nota Remote in the new look** (#556, specs/090). Every phone screen, sheet and banner now
  follows the style guide the desktop wears: the same corner scale, one typeface with
  fixed-width figures (Geist Mono is gone), sentence-case labels, a true minus and thin
  spaces in numbers. Orange means what it means on the desktop: solid for what is live
  (Play, a pad under your finger), a soft tint with orange text for what you picked (the
  current screen, a segment, a toggle that is on). Macros and XY draw their values in the
  track's colour; the mixer stays grey. The phone also wears your skin's typeface (when the
  phone has it) and corner roundness, under Follow Nota and Follow phone alike.
- **Track headers, a little wider** (#296): the header column now starts at 252 px instead
  of 228, so names and controls breathe in the new look. A width you dragged yourself stays.
  A group's **Link** key now matches M and S in the new look.
- **Settings, reorganised** (#427, specs/088): every setting is on a page named for it.
  - **Outputs** and **Inputs** are their own pages under Devices: the output device and the
    test tone on one, the input device and the list of inputs with their switches and names
    on the other. **Audio** keeps the audio system, sample rate, buffer, latency and the CPU
    check. With ASIO the driver is still picked on Audio; its output and input pairs are on
    Outputs and Inputs.
  - A new **Remote control** group holds **Remote** and **AI control (MCP)**, now its own page.
  - **Appearance** keeps only the look (theme, accent, waveform, track headers, scale, text
    size). **Language** is its own page, and a new **Editing** page holds the piano-roll note
    labels, fades on split audio clips and the detail-panel switch.
  - The command palette has a **Settings:** command for each new page, and the track input
    menu's **Audio I/O setup** opens Inputs. Every setting keeps its value.
- **The manual opens in the interface language** (#539): Help ▸ Documentation and each device's
  Documentation item open the French manual (`/fr/`) when Nota runs in French, the Russian one
  for Russian, and the English one otherwise. The choice used to follow the OS language, so a
  French interface got the English manual and a Russian OS with an English interface got the
  Russian one.
- **S cards keep their name readable** (#540): on an S card the preset picker is a small list
  key in the header (Previous / Next, Init and the presets in its menu), so it no longer crowds
  the device name.
- **A new filter graph in the built-in instruments** (nota-daw/nota#531): Nota Volt, Aurora,
  Operator, Bass, Consort, Pentad, Monolith, Sampler, Mosaic and Twin draw their filter
  response the same way, over the knobs they already had. The spectrum of what the instrument
  plays, after its filter, moves behind the curve. Hovering shows a marker with the frequency,
  the nearest note (with cents) and the gain there. The cutoff is lit on the frequency axis, with
  a dashed rule up to the curve. The engine taps the instrument's output for this only while a
  graph is on screen.
- **Filter tabs give the graph the whole height** (nota-daw/nota#531): on Consort, Pentad,
  Monolith, Sampler and Mosaic the filter's knobs and switches move into a column at the graph's
  right, as on Volt. The spectrum behind the curve is drawn as a filled line, as on EQ-3. Operator
  drops the harmonic spectrum under its filter.
- **Envelope graphs name their grid** (nota-daw/nota#531): 25 / 50 / 75 % at the level lines, and
  a line at each time tick named under the segment bar. Nota Twin's envelopes get the A D S R
  knob row, and their two amounts each become one slider, side by side.
- **A new envelope graph in the built-in instruments** (nota-daw/nota#531): Nota Volt, Aurora,
  Operator, Bass, Physical, Sampler, Mosaic, Consort, Monolith, Pentad and Twin draw their
  envelopes the same way. The curve is in the accent colour with a light fill. The sustain stretch is
  marked as held, with its level as a dashed line and a badge. The breakpoints are hollow, and the one
  you drag shows its value. A segment bar A · D · S · R lights the stage being edited. The envelopes
  of a card share one time scale, and a dot follows the newest voice. Every envelope also gains a
  **decay and a release curve** (drag the diamond in the middle of the stage) and a **Lin / Exp**
  switch, as new parameters that automate and save with presets. They default to the old sound:
  straight and Lin on the subtractive and sample instruments, and Exp (the analog RC curve) on
  Consort, Pentad and Twin. Twin projects saved before this load into the new parameter layout.
- **Envelopes get their own tab** (nota-daw/nota#531): Nota Operator's operator envelope moves
  from the right rail to an Env tab among the centre tabs, with the operator picker A–D beside it.
  Consort splits Filters · Env into Filters and Env. Pentad splits Filter · Amp into Filter and Env,
  with the Release switch in the tab bar. Monolith's contours leave Modifiers for an Env tab.
- **Built-in instrument cards without the status line** (nota-daw/nota#531): the 18 px text strip
  along the bottom of every built-in instrument card is gone, and the controls use the height.
  Nota Pentad's Voice setup (polyphony, allocation, glide, release, oversampling, bass comp,
  noise floor, vintage seed, master tune, aftertouch) moves from the strip's flyout into a third
  tab, **Voices**, next to Mixer and Output.
- **Nota Volt comes in two sizes** (nota-daw/nota#531): an S / L toggle in the card header. L is
  the full editor, now in the standard 700 × 260 card (it was 790), with the Wheels column
  still on screen. S is a 260 × 260 mini card, as on Nota Synth: Filter 1's response to drag,
  over Cutoff, Reso, Attack and Release. Both sizes edit the same sound, and the size saves
  with the project but not with presets. Volt opens as L.
- **One Volume knob, no rail meters, in the built-in instruments** (nota-daw/nota#531): the
  output meters in the rails and output tabs of Nota Aurora, Bass, Grain, Keys, Mosaic, Operator,
  Physical, Rhythm, Sampler, Synth, Consort and Pentad are gone (the track meter shows the level).
  The output knob is called **Volume** everywhere (it was Gain on Volt and Aurora, Output on
  Sampler and Mosaic, Master on Rhythm), sits a size above its neighbours and is centred with
  them. Synth's Volume moves from a slider to that knob, and Flux's Gain row reads Volume. On
  Sampler and Mosaic the voice-level slider becomes **Level**, so only one control says Volume.
  The parameters themselves are unchanged, so projects, presets and automation are unaffected.
- **More instrument-card tidying** (nota-daw/nota#531): the Instrument Rack drops its bottom
  status line too (the Zones tab already says what a note plays; the effect racks keep theirs).
  Nota Keys' pedal (lit by CC64 or the Pedal param) moves from the Damper column into the Play
  rail, and the voice count sits right under the voice grid. Nota Monolith's contours have no
  release of their own, so the release point on their graphs is drawn but no longer drags or
  types. Nota Pentad's Output tab drops the voice strip that the Oscillators tab already shows.
- **Built-in effect and MIDI effect cards without the status line or the side columns**
  (nota-daw/nota#531): the 18 px text strip along the bottom of every built-in audio effect and
  MIDI effect card is gone, in both sizes of the MIDI effects. The two- or three-bar column at
  the left of Compressor, Reverb, Delay, Utility, Valve, Auto Filter, Vintage, Auto Shift,
  Beat Repeat, Crush, Ceiling, Shutter, Chamber, Prism and Lens goes too, and the centre panel
  takes its width. Parameters that lived only in those places move to the card itself:
  Compressor's Threshold (Dynamics) and SC gain (Key) become sliders, Valve's Gain becomes the
  first knob under the tone stack, Auto Filter's Freq and Res lead its Filter panel, Chamber's
  Wet row becomes the Dry/wet slider, Prism's Amount sits beside Output (in place of its output
  meters), and Dynamic EQ-8's Dynamic switch and Output slider sit under its graph. In the S
  size, Length's Start from, Velocity's random direction and Random's seed and Lock are now
  set in L. The parameters themselves are unchanged, so projects, presets and automation are
  unaffected. The effect racks keep their status line.
- **Nota Ceiling: one home per control, laid out like Auto Filter** (nota-daw/nota#531): the
  Level, Reduction and Loudness graphs fill their tabs (drag the ceiling and the target on
  them). The right panel loses its Meters / Detector tabs and follows the centre tab: on Level
  the meters (True peak and Clean / Punch / Glue in its title bar, the meter box, the
  character and time over the ceiling, Delta, Reset peaks), on Reduction the detector (Auto
  release and the key source in its title bar, Look, Link, SC HP, the detector box), on
  Loudness the target (its presets in the title bar, the integrated box, the loudness meters,
  Reset). Under it on every tab: Gain, Ceiling (the larger knob) and Release. The read-outs
  that sat beside the knobs move to the tab bar; the meter boxes stay. The parameters are
  unchanged.
- **Nota Beat Repeat: one home per control, laid out like Auto Filter** (nota-daw/nota#531):
  each graph fills its tab with the knobs it shows in a column on its right — Chance and
  Variation by the Timeline, Offset and Gate by the Slices (which drag them), Freq and Width by
  the Filter. The right panel loses its Character / Output tabs and follows the centre tab:
  Repeat on Timeline (Mix / Insert / Gate in its title bar, Repeat and Reset, Latch, what the
  repeater is doing), Capture on Slices (Interval, Grid with its triplets, the slice it takes),
  Filter on Filter (its switch and LP / BP / HP in the title bar, Narrow with repeats, Pitch,
  Pitch decay). Under it on every tab: Decay, Dry/wet (the larger knob) and Volume knobs. Chance,
  Gate, Offset, Variation, Volume, Pitch and the switches lose their second copies; the state
  box and the in / repeat / out measurements give way to read-out lines. The Filter tab moves to
  the shared filter graph of Auto Filter and the instruments: the response in the accent with a
  light fill and a hollow handle, the cutoff lit on a frequency axis, a hover marker with the
  frequency, note and gain, and a later repeat's response dashed; drag sideways for the
  frequency, up or down for the width. The parameters are unchanged.
- **Nota Auto Shift: one home per control, laid out like Auto Filter** (nota-daw/nota#531):
  each graph fills its tab with its own knobs in a column on the right — Amount, Speed and
  Human by the Trace, Glide and Bend by the MIDI target — and the scale's notes under the
  Scale histogram. The right panel loses its Shift / Detect tabs and follows the centre tab:
  Detect on Trace (voice preset in its title bar, Low, High, Sens, Skip sibilants), Key on
  Scale (Auto / Manual / MIDI in its title bar, key and scale, Fine, Range, Learn with what it
  heard, Follow Scale device), MIDI on MIDI (the source track in its title bar, Note / Scale,
  Latch, Oct lock, Pitch bend). Under it on every tab: Preserve formants and the Shift,
  Dry/wet (the larger knob) and Formant knobs. Amount, Speed, Key, Learn and Follow lose their
  second copies, the scale its row of segments next to the menu, and the Note and Learn
  reading boxes give way to the tab bar's read-out. The parameters are unchanged.
- **Nota Auto Filter: the filter's controls around its graph** (nota-daw/nota#531): on the
  Filter tab, Freq, Res and Morph are knobs in a column right of the response, and
  LP / BP / HP / Notch, 12 / 24 and Clean / Analog sit in one row under it. Each control has
  one place now: the right panel has no tabs of its own and follows the centre tab — on
  Filter it shows the modulation (Target, the envelope and LFO amounts, Smooth, the sidechain
  key), on Envelope and LFO their controls, with the on switch and Up / Down or Free / Sync
  in its title bar — over Drive, Dry/wet (the larger knob) and Gain, which stay. The Mod and
  Output tabs and their copies of Retrig, Analog, Tempo sync and Stereo phase are gone; the
  Envelope and LFO graph titles name the modulation target and pick it on a click. The
  parameters are unchanged. The response is drawn
  on the instruments' filter graph: the curve in the accent with a light fill and a hollow
  handle, the incoming signal's spectrum as a filled line, the cutoff lit on a frequency axis
  under the plot, and a hover marker with the frequency, note and gain. The Mod tab drops its
  Cutoff box and the Output tab its in / out / cutoff box.
- **The other built-in audio effects laid out like Auto Filter, in S / L sizes**
  (nota-daw/nota#531): each graph fills its tab with the knobs it moves in a column on its
  right and its choices in a row under it; the right panel has no tabs of its own and follows
  the centre tab, with the section's switch and mode in its title bar and its read-out boxes
  kept; the output knobs sit under it on every tab; an S / L toggle in the header folds the
  card to a 260 × 260 S with the main graph over one row of knobs (each device appends a View
  parameter, saved with the project and left alone by presets, A/B and the automation menu).
  The parameters are unchanged. **Nota Utility:** Width and Balance by the field, Mono by the
  width graph, Target by the levels; Phase (Ø L, Ø R, Mute, correlation), Mono (on, slope) and
  Match (level and gain match, measurements, true-peak limiter) panels over Gain; S is the
  field over Gain, Width, Balance and Mono. **Nota Level:** Loudness (the graph, Target beside
  it, the scale and the target's standards under it) and Meters tabs; Correction (Auto / Manual,
  the fader and the applied gain, Match / Reset) and Response (Fast / Slow, Window, Max gain,
  True-peak safe) panels over Trim; S is the graph over Auto / Manual and Target, Trim, Window,
  Max gain. **Nota Orbit:** the gain window with the pan line, Amount and Phase beside it, the
  waveform and the phase snaps under it; the LFO panel (Hz / Sync, the rate, Rate, Shape, OUT
  meters) over Dry/wet; S is the window over the waveform and Rate, Amount, Phase, Dry/wet.
  **Nota Chorus:** the voices over their stereo field, Amount, Rate and Offset beside them, the
  mode, Hz / Sync and τ / ct under them; the Voice panel (Feedback, Width, Warmth, HPF, the
  detune and delay ranges) over Dry/wet; S is the voices over the mode and Rate, Amount, Width,
  Dry/wet. **Nota Flanger:** the comb over the delay sweep, Delay, Feedback and Depth beside it,
  the waveform and the feedback snaps under it; the LFO panel (Hz / Sync, the rate, Rate, Stereo,
  the notch and null read-outs) over Dry/wet; S is the comb over the waveform and Rate, Delay,
  Feedback, Dry/wet. **Nota Phaser:** the response over the corner sweep, Center, Feedback and
  Depth beside it, the waveform and the stages under it; the LFO panel over Dry/wet; S is the
  response over the stages and Rate, Center, Feedback, Dry/wet. **Nota Crush:** Bits and Rate by
  the quantiser (Anti-alias under it), Drive by the transfer (the mode under it); Grit (Dither,
  Jitter, Noise, the result box) and Output (Auto gain, the measurements box, DC filter, the
  images and THD+N) panels over Filter, Dry/wet and Gain; S is the quantiser over the mode and
  Bits, Rate, Drive, Dry/wet. **Nota Valve:** Middle and Mid freq by the tone stack (the model
  and OS under it), Distance and Axis by the cabinet (cab, mic and position under it), the
  harmonics alone (drag for Gain, Even only under it); Tone (Bass, Treble, Presence, Bright,
  Deep, the model box), Cabinet (on, the cuts, the cabinet box) and Output (auto-comp, the
  measurements box, the gate) panels over Gain, Dry/wet and Output; S is the tone stack over the
  model and Gain, Bass, Treble, Dry/wet. **Nota Vintage:** Drive and Tone by the curve (the
  character and OS under it), Wow, Flutter and Crackle by the pitch drift (what it shows under
  it), the harmonics alone (Even only under it); Character (on, the tone model, the shelves, the
  character box), Wear (sync, the rates, Wear, follow, stereo drift) and Output (auto-comp, the
  measurements box, noise, hiss HP, Tube / Analog) panels over Dry/wet and Output; S is the curve
  over the character and Drive, Tone, Wow, Dry/wet. **Nota Delay:** L and R time (ms or a note
  division in the same place) and Feedback by the repeat window on Time (the mode and Link, Ping,
  Fade under it), Diffuse and the wow on Loop · Wow (Tape mode and Clear loop under it); Stereo
  (Tap tempo, Spread, Width, Mono f, Wet only, latency comp) and Loop (Freeze, the repeats'
  filter, the wet meter) panels over Dry, Dry/wet and Out; S is the window over the mode and L,
  R, Feedback, Dry/wet. **Nota Reverb:** Decay, Pre and Size by the tail on Space (the algorithm
  under it), Low cut, High cut and Width on Tone · Mod (Vintage and Mod on tail under it); Space
  (Freeze, Kill tail, Diffuse, HF damp, early reflections, wet only, the wet meter) and Mod
  (Rate, Depth, Mono f, latency comp) panels over Dry, Dry/wet and Out; S is the tail over the
  algorithm and Decay, Pre, Size, Dry/wet. **Nota Chamber:** four views — the IR (Predelay,
  Size, Attack beside it, the IR picker under it), the decay per band (Decay, Size, Damping, the
  mode), the tail EQ (the cuts, its position) and a new Output view with the meters (Width, Mono
  f, the quality); Convolution, Algorithm, Mod and Mix (routing, the blend, ducking, wet only,
  zero latency) panels over Dry, Dry/wet and Output; S is the IR over its picker and Predelay,
  Size, Attack, Dry/wet. **Nota Compressor:** Threshold, Ratio and Knee by the curve (the
  character under it), Attack, Release and Hold by the motion, HP, LP and Q by the key; the
  Output tab is gone — Dynamics (detector, Range, the output box, Auto gain, Stereo link), Timing
  (Auto-release, look-ahead, the live box) and Key (External, Listen, source, tap, SC Gain) panels
  over Dry/wet and Makeup; S is the curve over the character and Threshold, Ratio, Release,
  Dry/wet. **Nota Dynamic EQ-8** keeps its band editor on the right (it fills the panel, so the
  output stays under the graph) and gains S: the band chips over the graph and the selected
  band's Freq, Gain, Q and the output. **Nota EQ-3:** the response window moves to the left and
  the three band faders to the right column; S is the response over the range and Low, Mid,
  High and Output knobs. **Nota EQ-8** keeps its band editor and globals on the right and gains
  S: the band chips over the graph and the selected band's Freq, Gain, Q and the output.
  **Nota Strata** keeps its layer stack and loop rail and gains S: the bar counter and the cycle
  ticks over the four transport buttons and Feedback, Input and Speed. **Nota Forge** keeps
  its stages, curve and shape columns and gains S: the transfer curve and the harmonics over
  Amount, Dry/wet and Out. **Nota Shutter:** Signal (Look, Peak hold and Live under it), Envelope
  (Attack, Hold, Release beside it, the shape and Retrig under it), Sidechain (SC HP and SC LP
  beside it, SC EQ and Listen under it) and Pattern tabs; Detector (the state and the
  measurements, Reset), Opening (the times and openings per bar), the key (External sidechain,
  the source, its level and band) and Rhythm (Sync / Free, Rate, Depth, Copy / Paste / Clear,
  the MIDI and gate options) panels over the Gate / Duck switch and Floor, Threshold and Return
  (Shutter has no dry/wet, so Threshold takes the middle); S is the Signal graph over Gate / Duck
  and Threshold, Attack, Release and Floor. **Nota Prism** keeps its Bands, Band detail and
  Time tabs (a multiband editor, like the EQ cards); the Meters / Output tabs give way to one
  panel that follows the tab — Gain reduction (the band count, the meters, Solo, Peak hold), the
  output stage (Auto makeup, the selected band's GR, boost and level, Soft clip) and Detector
  (Peak / RMS, Lookahead, the sidechain, Listen) — over Amount, Dry/wet and Output; S is the
  spectrum over the band count and Amount, Dry/wet and Output. **Nota Lens:** Spectrum (Smooth,
  Decay, Tilt beside it, FFT and Mid / Side under it), Scope (Time/Div, Volt/Div, Trig level
  beside it, Sync, the trigger or span and Afterglow under it) and Waterfall (Gain, Floor,
  Contrast beside it, the speed under it), the source and Freeze in the tab bar; the Analyze /
  Display tabs give way to one panel per view (the spectrum's peak hold, window, averaging,
  floor and scale with the peak / crest / LUFS box and the cursor; the scope's Cursors and
  layout, holdoff, key and afterglow with the capture box; the waterfall's window, FFT, overlap,
  averaging and frame rate). An analyzer has no output stage, so there are no output knobs. S is
  the spectrum over the source and Smooth, Decay, Tilt and Floor. Lens's view param, the shown
  graph, is renamed from View to Graph (presets still skip it) so View can hold the card size.
  **Nota Vocoder** drops its three columns: the envelope graph fills the Bands view with Q,
  Attack and Release beside it and Bands, Formant and Hold under it (Low and High are its
  draggable edges, no longer knobs too); the Carrier panel (Saw / Noise / Track, the carrier
  track and tap, Tilt, Pitch, Mod gain and the Key and Out meters) sits over Unvoiced, Dry/wet
  (Mix) and Gain; S is the graph over the carrier choice and Bands, Formant, Dry/wet and Gain. A preset no longer saves or
  applies the View param of a built-in audio effect: loading one keeps the card's S / L size.
- **Nota EQ-3, EQ-8 and Dynamic EQ-8 draw their response like Auto Filter** (nota-daw/nota#531):
  the response is the orange curve over a light fill to 0 dB, with the spectrum as a filled area
  behind it and a frequency strip under the window. The box with the selected band's values that
  sat next to its node on EQ-8 and Dynamic EQ — and covered the curve and the other nodes — is
  gone: the band's frequency, gain and Q (a cut's slope; for a dynamic band the gain it has now)
  are lit on the frequency strip instead, and dB marks run up the left edge. The selected band's
  own curve is a dashed grey line, Dynamic EQ's static response too. EQ-3's crossover values move
  from the pills over the graph onto the strip; drag a crossover there or by its line.
- **Nota Reverb and Nota Delay: your audio in the graphs** (nota-daw/nota#377): the graphs
  now show what the device does to the audio playing through it, on top of the settings.
  Reverb's Space graph draws the input after its latest hit as a grey wash and the measured
  tail as a grey line under the set decay, so a tail that rings longer or shorter than Decay
  shows at once. Its Tone · Mod tab draws how long the tail rings at each frequency (HF damp
  shortens the highs), the low and high cut as handles you drag, and the tail's live spectrum;
  Low cut, High cut and HF damp sit beside it, and Width moves to the Mod panel. Delay's repeat
  lanes draw the level of your echoes behind the stems, and the lit repeat follows the latest
  hit instead of a clock; its Filter tab draws the echoes' spectrum behind the filter curve.
- **Nota Delay, Reverb and Chamber: graphs you can read, controls that sit together**
  (nota-daw/nota#531): Delay's Time tab draws the repeats as two lanes in dB — L over R — on a
  grid in beats or ms, the dry hit at 0 and each echo as tall as it is loud (ping-pong hops
  between the lanes); drag a lane's first echo sideways for its time, up or down for Feedback.
  Its feedback filter moves from a strip in the Loop panel to a Filter tab of its own, on the
  full filter graph with Low cut and High cut beside it and a Repeats panel (the band, repeats
  to −48 dB, ring time). Reverb draws its decay in dB, where the tail is a straight line from
  the pre-delay to −60 dB at the decay time, with labelled Pre and Decay handles, the early
  reflections and a dashed line for the highs dying sooner under HF damp. Chamber's Convolution
  tab draws the IR as one clip — Start and End brackets, and the waveform as heard inside them
  (the Attack fade-in, the fade-out at a trimmed end, reversed), where it used to stack the
  source over the result; Algorithm draws the decay time by frequency — Lows, Mids and Highs
  plateaus with a handle each and the Damping line you drag sideways — instead of three RT60
  lines over the echogram; the tail EQ moves onto the shared filter graph; and the Output tab
  with its meters gives way to Mix, a signal-flow diagram (input, the engines side by side or in
  series, EQ where it sits, Width / bass mono, ducking, the dry path, out) with Blend, Width and
  Mono f beside it and the routing under it; click an engine to turn it on or off, or the EQ to
  move it. Quality moves to the Convolution panel. In every built-in
  effect card the right panel's rows now stack from the top with an even gap, and the knobs
  beside a graph sit together in its middle, instead of spreading over the whole height.
- **Nota Auto Shift, Beat Repeat and Ceiling come in two sizes** (nota-daw/nota#531): the
  S / L toggle in the card header, as on Auto Filter. S is a 260 × 260 card with the main
  graph over a row of choices and four knobs at most: Auto Shift's trace over Key and Scale
  and Amount, Speed, Human and Dry/wet; Beat Repeat's timeline over Interval and the Repeat
  button and Chance, Gate, Decay and Dry/wet; Ceiling's level graph (drag the ceiling) over
  the character and the reduction and loudness now, and Gain, Ceiling and Release. Each
  device gets an appended View parameter, saved with the project and left alone by presets,
  A/B and the automation menu; old projects open in L.
- **Nota Auto Filter comes in two sizes** (nota-daw/nota#531): an S / L toggle in the card
  header, the first audio effect with one. L is the full editor; S is a 260 × 260 card with
  the response to drag over Freq, Res, Drive and Dry/wet knobs. The size is a new View
  parameter appended to the device, so it saves with the project; presets, A/B and the
  automation menu leave it alone, and old projects open in L.
- **Nota Aurora: both oscillators on one Osc tab** (specs/053): the 1 / 2 switch is gone.
  Osc 1 and Osc 2 sit side by side, each with its own table window (naming what modulates its
  position, or "no modulation"), table and warp-mode drop-downs, on / off switch and its
  Position, Warp, Level, Oct, Semi and Fine knobs, so both tables are on screen together. An
  oscillator that is off greys out in place. The sub and unison stay in one row under both.
  The Global rail keeps voices, bend, Volume and Pan: its Pos 1, Cutoff and Unison sliders
  were second copies of the Osc and Filter tab controls and go (one home per control). The
  table windows keep their drawing between paints, so two of them cost no more than the one
  before. Sound, parameters, automation, MIDI learn and presets are unchanged.
- **Nota Volt: envelope knobs and a cleaner Global rail** (nota-daw/nota#531): each envelope
  stage box on the Env tab carries a gauge knob (as on Nota Aurora), with its value centred
  under it and the A / D / S / R letter in the box's corner. The box still drags and types
  its value. The Noise row drops its Color knob, which doubled the dark / pink / white
  switch. The Global rail drops its output meter (the track meter shows the level), and
  Gain, Drive and Pan sit centred.
- **Bigger graphs in Nota Compressor and Nota Auto Filter** (Egor's review of
  nota-daw/nota#296): each centre tab is now one graph that fills its panel, nearly twice as
  tall as before. The knobs under the graphs move to the right panel as sliders: its first tab
  follows the centre tab, and its Output tab (and Auto Filter's Mod tab) stay. Compressor: Curve shows
  Dynamics (character, detector, ratio, knee, mix, range, auto gain), Motion shows Timing
  (attack, release, hold, lookahead, auto-release) and Sidechain shows Key (source, tap,
  external, listen, HP, LP, Q, stereo link). Auto Filter: Filter, Envelope and LFO each show
  their own controls, with Mod → Freq / Reso / Both on the Filter panel. The live read-outs
  (in / out and crest, measured transient and recovery, the cutoff and its note) moved to the
  right of the tab bar.
- **Smaller shell text and a new key picker** (review of
  nota-daw/nota#296): the app's text outside the device cards is a point smaller by default.
  The key picker is a one-octave keyboard with a Major / Minor switch and the key named in
  full.
- **A new look** (spec 038, the Studio style guide): every control and setting stays where it
  was; how it is drawn changes. The shell is flat and grey so the track colours carry the
  content, and depth is kept for device cards. Orange now has three jobs: solid for what is
  live, a soft tint for what you picked, orange lines for values inside a device.
  - **Arrangement:** clips are a 20 % tint of the track colour with the name, notes and wave
    in the full colour, and a selected clip gets an outline in the text colour instead of
    orange. Track headers are 54 high on two rows (name, tag, M, S, arm; then volume with its
    value inside the bar, the pan knob and the input picker). New tracks take colours in an
    order that keeps neighbours apart. Group members show the group's bar beside their own.
  - **Toolbar and device panel:** the toolbar, the device panel (its toolbar and the area
    behind the cards) and the status line sit on the darker shell tone, a step below the
    arrangement, as the style guide draws them. The **Sends** card at the end of a chain is
    one column per return (its colour, letter, knob, amount and name), so it is narrow with
    one return and widens as returns are added, instead of a fixed wide card.
  - **Browser and rail:** 30 px rows, a larger search box, flat chips, and rail buttons that
    show the page you are on with an orange tick and the soft tint.
  - **Piano roll:** the clip settings move from the left column into one strip above the
    notes, so the notes get the full width. Quantize strength is a flat bar with its value
    inside.
  - **Audio editor:** one column with Start and Length side by side and the Warp switch and
    mode on the Warp title row, so nothing scrolls.
  - **Session and Mixer:** a selected slot gets an outline in the text colour, empty slots
    fade back, and send and volume values sit inside their bars.
  - **Devices** keep the layout and size they had: every card is still 700 × 260 with its
    controls in the same places and its status line. What changes is how the parts are drawn:
    capped knobs with an orange value arc, value bars instead of thin sliders, the new
    switches and segment groups, pressed-in sections, one font, greys instead of the old
    identity colours, and inactive controls in a quieter grey instead of faded.
  - **Nota Strata** (review of nota-daw/nota#296): the transport, layer list and Loop rail are
    pressed-in sections; the transport buttons are neutral, with the running one in orange
    (Record in red) and a queued one outlined; layer waves are greys, newest brightest; each
    layer's level is a value bar (double-click for 0 dB, or type a value); the tick strip has a
    tick per beat of the loop; and the list fits all eight layers.
- **An audio track can record any input of the interface** (#353, specs/086): the input
  picker lists every input of the selected device — each one alone as a mono source,
  recorded and heard in the middle, then the stereo pairs 1/2, 3/4, … — with the names the
  device gives its inputs. The short label reads **In 3** or **In 3/4** instead of Ext 1 /
  Ext 2. Projects keep the input; projects from 0.59 open with the input they had (Ext 1 →
  In 1, Ext 2 → In 2, Ext 1/2 → In 1/2). A track set to an input the current device doesn't
  have keeps it and records nothing from it until that device is back. On ASIO every input
  of the driver is opened (a driver that refuses that many falls back to the saved pair).
  MCP: `list_audio_inputs`, `set_track_input`, `get_track_input`.

### Fixed
- **Curved automation eases instead of jumping** (#591): bending a segment towards an
  ease-out made it reach almost all of its change at the very start — a near-vertical drop
  on screen and an audible step in playback — while the opposite bend looked gentle. Every
  curved segment (automation lanes, clip envelopes, MIDI controller lanes) now follows a
  smooth exponential: no jump at either end, and ease-in and ease-out mirror each other.
  Curves in saved projects keep their bend but play gentler at the extremes. Cutting a
  curved segment (moving or duplicating a section, drawing over a controller lane,
  recording controllers, splitting clips) now keeps its shape exactly on both sides, and
  the curves are drawn smoothly at any zoom.
- **Plug-in cards show the plug-in's window again**: since the new look, the info section's
  own surface covered the picture of the plug-in's window on its card. The picture now
  shows through the section, on S and on L, under the wash that keeps the text readable.
- **Short clips keep their name on one line** (#590): a clip narrower than its name wrapped
  the name onto a second line over the waveform. The name now stays on one line and ends in
  an ellipsis; section names in the arrangement do the same.
- **Track header meters stay inside the header** (#584): on a Compact or a low Standard row a
  track's level meter ran into the bottom edge of its header, and a folded group's meter ran
  under its name and buttons. Every header meter now fits its row, and a group's meter stands
  at the right in the same column as the tracks'.
- **The Files icon in the browser rail is the same size as its neighbours** (#579): the
  folder is drawn on the same grid as the other rail icons.
- **Monitoring a track through an audio track no longer crackles** (#563): an audio track whose
  input is another track (an instrument, say) played it with clicks while monitoring, though a
  recording of the same input was clean. It happened whenever the audio device asked for blocks
  of varying length, as a Bluetooth output or one running at another sample rate does, and once
  a pass at the loop seam. The monitored signal is now continuous, one block behind its source
  as before.
- **Discard and retry keeps the count-in out of an audio take** (#521): retrying an audio take
  that counted in from stop counted in again, but the input was recorded from the moment of the
  retry, so the new clip began with the count-in and ran late against the playhead by its
  length. The input is now kept out until the count-in runs out, as on a fresh take.
- **Compact Mixer: the MIDI-in selector shows its whole name** (#550): the drop-down on an
  instrument strip left 20 px for the chosen name, so "Aucune" read "ucun" and a longer track
  name lost both ends. It now leaves about 29 px, writes the name from the left and ends a longer
  one with "…". The regular strip is unchanged.
- Muting or solo-gating a Session track discards keyswitch releases for the flushed voices,
  preventing them from cutting a new articulation after unmute. Clip edits reuse the track's
  Session player directly instead of allocating and discarding temporary playback state.
- Session articulation keyswitches retain their 20 ms release across tempo changes. Copied map
  files with duplicate IDs no longer prevent the articulation map manager from opening.
- Articulation playback keeps chased keyswitch releases across audio blocks, restores switches on
  Session launches, and preserves notes, releases and expression when timing offsets span short
  loops. Overlapping clips restore their own techniques, and overlapping momentary notes keep a
  shared switch held until the last note ends. The map manager prefers the project's saved map
  when the library has a different version, including after undo.
- **Strata's layer list and beat strip are back as they were** after the restyle: the layer count
  says "· one cycle shown" again, the beat tick strip is on screen before the first loop closes,
  and every layer keeps its own shade of grey (with a matching outline), so all eight can be told
  apart.
- **Nota Strata looper** (review of nota-daw/nota#296):
  - Record and Overdub on the first pass close the loop (Overdub goes straight on to layer 2);
    before, only Play or Stop could end the first pass.
  - With Quantize at 1/4, Play or Stop on the first pass waited forever; they now land on the
    next beat. A stopped loop no longer runs on in the background, so Play starts it from the
    top and Record or Overdub from Stop start at once.
  - **Count-in 1 bar** and **Set tempo from loop** did nothing. Count-in now waits one bar
    before the first pass (the counter shows the beats left, Stop cancels it, the dimmed buttons
    leave it running), and Set tempo changes the song tempo when the first loop closes so the
    loop is a whole number of bars, even with another track shown by then.
  - **Export** did nothing; it now writes the loop as you hear it (every unmuted layer at its
    level, at its speed, backwards when reversed) to a WAV file, and says so if the file can't
    be written.
  - The captions under the actions say what a press does now (for example "close, then play"
    or "layer 3, next bar"), and actions that would do nothing are dimmed. The first pass
    draws its waveform as it records, and a stopped loop's layers say Stopped. Right-clicking
    a transport or mute button no longer triggers it.
- **Twin MIDI mappings keep their controls** (#531): Nota Twin's envelope shapes grew its
  parameter list, so a knob mapped in a 0.59 project would have moved a different control. Mappings
  now save the parameter's id and find it again on load, and older projects' Twin mappings move
  with the new layout.
- **Disarming one of several recording tracks** (specs/086): disarming the first-armed audio track
  no longer stops the other tracks' recording, and an instrument track disarmed while others record
  keeps its controller moves (mod wheel, pedal) up to the moment it left.
- **Tabs at the top of a card section keep its rounded corner** (nota-daw/nota#531): a selected
  tab such as Global on a built-in instrument's rail painted over the section's corner. A
  section now clips what it holds to its rounded edge.
- **Performance wheels follow their value** (nota-daw/nota#531): on Nota Volt, Aurora, Operator
  and Bass, the ribbed grip of the Pitch and Mod wheels now moves with the wheel instead of
  staying put while only the value line moved.
- **Nota Compressor and Nota Auto Filter: read-outs and controls back after the bigger graphs**
  (nota-daw/nota#376): on the Sidechain tab the left fader learns SC gain again (Makeup on the
  other tabs). The Motion panel has the Character chips again and a LIVE box with the attack and
  release the detector really runs, the window length and the GR peak; the measured attack is
  labelled "90 % rise", since it is timed to 90 % of the peak so a Hold plateau does not count.
  Auto Filter: the LFO and Envelope tabs show the resonance swing ("reso X ±Y") when Mod is Reso
  or Both instead of "no modulation", and the Envelope tab shows the −24 dB onset threshold again.
  The REDUCTION box on the Dynamics panel keeps its own height, so its two lines no longer spill
  under the Auto gain switch.
- **Shell read-outs and controls lost in the restyle are back**: the Loop key writes the loop
  range beside its icon again; the arrangement's header column names the **Sections** and
  **Overview** lanes and the zoom keys carry their "Zoom" caption; the Return and Master rows'
  dB number follows a drag, opens typed entry on double-click, and the bar writes its value
  inside; the input picker stays on Standard-height track headers (it shrinks in a narrow
  column) and the mouse wheel steps through its sources again; the piano roll's Loop switch
  shows on (clips always loop); clip names show on rows taller than 34 px again; and the piano
  roll's selection read-out labels its fields again (Pitch, Start, Length, Velocity / Notes,
  Range, Velocity) while the gesture hint wraps to a second line instead of being cut off.
- **Device cards: what the restyle dropped is back, in the new look.** Level meters turn red
  only at 0 dBFS again (amber from −6 dB), Pentad's level bars included. Modulation depths and
  amounts (env, LFO and fine-tune knobs, rack macros in mapping mode, Ceiling's Release while
  Auto Release drives it) draw a dashed arc, and modulation sliders a hatched fill, so they read
  apart from ordinary values. An inactive segment strip (Dynamic EQ-8 Mode, EQ-8 Slope, Bass
  Legato, Flux's reaction target, Physical's resonator choices, a rack macro's Curve) shows
  which option is picked again. Ceiling's Level graph has its reduction strip back; Chamber
  shows the IR start time and the result lane's axis; Dynamic EQ-8 shows its "Response" title
  and tells boost from cut by shade and a dashed ring; EQ-3's three band curves differ again
  (shade and dash) and its faders have their 0 dB and half-cut ticks; EQ-8's L / R bands have a
  dashed ring; Vintage's pitch-drift scale, Chorus's centre-line label and the Volt / Bass /
  Aurora filter graph's frequency labels, −48 dB floor and +12 … −48 dB range are back;
  Utility's correlation bar tints its out-of-phase half; Sampler's live cutoff line is lighter
  and labelled; Flux shows when the reaction pulls the vector. Value bars and EQ-3's faders
  light up under the pointer, and the Auto Filter and Compressor handles only look grabbed
  while hovered or dragged. Operator's OUT drop zone is the
  bottom 22 % of the routing view again, and fixed Modular nodes show their lock. About 35
  graph tooltips that named colours no longer drawn now describe what is on screen.

### Removed
- **Modular's + Add menu and its Tracks list** (#592, specs/095): nodes come from the browser's
  Modular tab and the command palette; the track column is the arrangement's headers.

## [0.59.2] — 2026-11-08

### Added
- **Nota Twin — a morphing analog poly** (specs/055): a new built-in instrument with 12 voices.
  Every sound control has a **side A and a side B**, and **Morph** sweeps the whole sound between
  them, including the effects and the depth of each modulation route. The voice has two
  oscillators that run triangle → saw → square continuously, with a Metal folder, sync and FM;
  noise; a Steiner-style multimode filter and a 12 / 24 dB ladder in series or parallel; Brute
  feedback and drive; three envelopes and three LFOs. The card's A / B switch picks the side the
  knobs, automation and MIDI learn write to. Each knob marks the other side and where the sound
  is now. **A → B**, **B → A** and **Swap** are one undo step each.
  - **Expression**: poly aftertouch and MPE (pressure, slide, per-note bend) play one note at a
    time. The expression pad (X · Y · Z) and the mod wheel drive the defaults. Routed to Morph,
    pressure morphs only the pressed note.
  - **Matrix**: a source × destination grid, as on Nota Consort — drag a cell for the depth,
    double-click removes the route. Up to 64 routes per part from 29 sources (LFOs, envelopes,
    velocity, release velocity from a MIDI note-off, key, expression, Pad, Random, 8 macros) to
    Morph, pitch, vibrato or any sound control. A route has a depth per side.
  - **Effects per part**: Mod FX (chorus / flanger / phaser / ensemble), Delay and Reverb, all of
    them morphing. One switch bypasses the section.
  - **Sequencer and arpeggiator**: 8 patterns of up to 64 steps (up to six notes per step,
    velocity, gate or tie), swing, transpose by a held key, latch and step record. With the
    transport stopped a held key plays the pattern (or the arpeggio) at the project tempo;
    with it rolling they keep time with the song. Four motion
    lanes per pattern, recorded or drawn (Morph, the pad or any sound control). **To clip** writes the pattern as a MIDI clip. The
    arpeggiator plays up, down, up / down, random, as played or chord over 1–4 octaves, with hold.
    Patterns travel with presets and projects; every pattern edit is one undo step.
  - **Split and Layer**: two parts, Lower and Upper, each a full Twin sound. They split at a key
    (learnable from a played key) or layer on every key. The 12 voices are shared between the
    parts (2 + 10 … 10 + 2), and each part has its own octave, volume and pan. **Parts** copies
    or swaps them, or loads a factory or saved sound into one part.
  - **117 factory presets** in 11 folders, including Split & Layer and Sequences. The card has
    L and S sizes.
  - **MCP**: `read_twin`, `set_twin_morph_side`, `copy_twin_side`, `copy_twin_part`,
    `set_twin_route`, `get_twin_pattern`, `set_twin_pattern` and `twin_pattern_to_clip`.
- **Preset audition plays a preset's own state**: a Nota Twin preset with a sequence is heard
  playing its pattern.
- **Choose the accent colour** (#311): Settings → Appearance → Accent replaces the orange of
  everything live or chosen — the playhead, the loop, selection, toggles that are on, the
  play key, menu hover — with one of seven presets (Orange, Lime, Aqua, Sky, Violet,
  Magenta, Pink) or your own colour, picked in a colour picker with a hex field. The accent
  applies at once, in every theme, tuned to each so it stays readable; a colour that would
  be confused with the record red, mute, solo or the meter green, or a grey, is explained
  and not applied. Nota Remote follows. Orange looks exactly as before.

### Fixed
- **Four plug-in instruments no longer saturate the audio thread** (#532): hosting several
  Kontakt/SWAM instances — one per instrument track — put every instance's process call on the
  audio callback, so playback climbed to a 100 % DSP load and dropped out. An audited VST3
  adapter keeps all its state inside the instance, so independent hosted instrument/effect
  tracks may now render their work exclusively on a render-pool worker per block; the engine
  joins the pool before the next block, and lifecycle/editor work stays on the message thread.
  Unknown hosted formats, rack-nested chains and record-armed/capture-routed tracks keep the
  serial fallback, and a light load leaves helpers parked. Measured with a deterministic VST3
  probe: four heavy instances went from 5.82 ms median (218 % of a 2.67 ms callback period,
  every block late) to 1.58–1.69 ms with zero late blocks on the same machine.
- **The render pool reserves playback headroom** (#532): when the pool joins the callback, its
  helper count now keeps half the buffer free for voice attacks and scheduler jitter (the
  previous boundary left only 15 %), and the sizing accounts for the largest indivisible track
  job (list scheduling's bound) — heavy plug-in jobs no longer schedule into serial waves while
  cores idle. Pools under a 512-frame four-instance load keep the per-callback cost at ~93 % of
  one such instance instead of four.
- **Default Projects/Samples folders follow the OS locations** (#522): the browser and
  save dialogs no longer default to hardcoded `~/Documents/Nota Projects` and
  `~/Music/Nota Samples`. On Linux they read `user-dirs.dirs` (`XDG_DOCUMENTS_DIR`,
  `XDG_MUSIC_DIR`), on Windows/macOS the Known Folders, so a relocated or translated
  Documents folder no longer grows an unwanted `~/Documents`. An explicit folder in
  Settings still always wins.
- **Nota Remote on iPhone and iPad launches several clips at once** (#512): touching two or
  more clips on the Scenes screen together launched none of them, or only one — iOS Safari
  only sends a tap for a single finger. Every clip, scene and Stop button now takes its own
  finger, and a drag that scrolls the grid still launches nothing.
- **Nota Remote no longer causes audio dropouts on macOS** (#511): while a phone or browser
  tab was connected, or the Remote popup was open, the sound dropped out about every
  10 seconds. Nota started a system helper on that interval to find USB network links; it now
  reads them directly and only again when the network changes.

## [0.59.1] — 2026-11-05

### Added
- **Discard and retry take** (#185): ⌘. (Ctrl+. on Windows and Linux) — also in the
  Transport menu, the command palette and over MCP (`retry_take`) — throws away the take
  being recorded and records it again in one press. In the Arrangement the playhead goes back
  to where the transport was started — the take's start, counting in again if it did, or
  where Play was pressed when you punched in, so the run-up plays again. In the Session view
  only the recording slot's take goes: the other clips keep playing, and the slot shows it is
  waiting until it records again from the next launch quantum. Nothing of the discarded take
  stays — not its audio, loop passes, notes, controllers or automation, and not an undo step.
- **Preview a translation**: **Load file…** in Settings → Appearance → Language runs Nota in a
  language file from your disk after a restart and lists the entries it cannot use;
  `NOTA_UI_LANGUAGE=/path/to/file.json` does the same for one run.
- **Link a group's tracks** (#184): the Link key (a chain link) on a group's header, its
  Mixer strip and its menu ties the tracks in the group together — for a dry and an amped
  guitar recorded side by side, say. Arming one arms them all; clicking a clip selects the
  clips at the same place on the other tracks too; moving, trimming, fading, splitting,
  duplicating, copying, cutting or deleting it does the same to them, as one undo step; a
  time range drawn on one track spans the whole group. ⌥-click (Alt-click) a clip or an arm
  to act on one track. Saved with the project; MCP `set_group_link` / `get_group_link`.
- **A short fade when an audio clip is split** (#286): the cut gets a 4 ms fade-out on the
  left piece and a fade-in on the right, so it does not click. The fades are the clip's
  corner handles — drag them to make the fade longer or shorter. Settings → Appearance →
  **Fade audio clips when splitting** turns the automatic fade off (it is on by default).
  **Fade at splits** in the command palette and on an audio clip's menu writes the same fade
  onto a join you already have, and does not shorten one you have dragged longer. No shortcut.
  MIDI clips are left alone. The fade is part of the split's one undo step.
- **Rearrange the song by its sections** (#192): drag a section in the Sections lane and it
  moves with everything in it — audio and MIDI clips (cut at its edges), automation on every
  track and the master, take lanes — to the boundary marked while you drag; the sections in
  between close up, and the song keeps its length. A ghost follows the pointer, the landing
  place and the new order show before you let go, and Esc cancels. The section's menu adds
  **Move earlier** / **Move later**, **Duplicate with content** (a copy goes right after it,
  pushing the rest later) and **Delete with content** (the rest moves up to close the gap);
  the command palette has the same four for the section at the playhead, and MCP has
  `move_section`, `duplicate_section_with_content` and `delete_section_with_content`. Each
  is one undo step. A section that overlaps another keeps its content where it is.
- **Every release opens with its own splash art**: the launch screen now shows an abstract
  picture generated from the version number. It is built from piano-roll notes, rhythm
  rings, waveform strata, panels, a Lissajous figure or fader rails, in a few of the
  theme's track colours, so each release gets its own picture. The same version always
  shows the same one, in whichever colour theme is active. The logo, version and progress
  bar sit beside it on the plain ground.
- **File → Open recent** (#443): the recent projects from the start window, newest first, are
  in the File menu too, so another project is two clicks away while you work. Picking one asks
  to save your changes first, as Open… does; hover an entry to see where it lives.
- **Pick the Bend lane's range in the piano roll** (#426): the **±2 st** label at the top
  left of the Bend lane is now a menu — ±2, 12, 24, 48 or 96 semitones — so a bend wider than
  2 semitones can be drawn on a note that has none, without recording one from an MPE
  controller or Nota Remote first. The lane still widens by itself when a bend on the notes
  needs more than the range picked (a step that would clip one is disabled in the menu), and
  each clip keeps its pick for the session, like its scroll and zoom.
- **Send levels in the Arrangement's track headers** (#143): a track at the Large height
  (128 px) or taller shows a small knob per return track (A, B, …) under volume and pan,
  with the level beside it; hover names the return, double-click turns the send off and
  ⌥-click types a value. Shorter rows leave the sends in the Mixer. A send move is not an
  undo step, and a send is not an automation target.
- **Delete several versions at once** (#228): in the History tab, ⌘-click (Ctrl-click on
  Windows and Linux) adds a version to the selection and Shift-click selects a run. With
  more than one selected, the footer shows how many and when they were saved, and its
  **Delete N versions…** button — or the same item in the right-click menu — deletes them
  in one go, after one confirmation. The current version is never deleted: it stays, and the
  footer says so.
- **Groups in the Mixer** (#386): the Mixer lists a group's strip followed by its tracks, as
  the Arrangement does, under a bar with the group's name in its colour and a faint tint of it
  behind the group's strips; a group inside a group shows as a second bar. The triangle on a
  group's strip folds it: its tracks hide in the Mixer and in the Arrangement alike, the bar
  says how many (**Drums +3**), and dots on the group strip show when a hidden track is soloed,
  armed or clipped. Folding never changes the sound. Folded groups are now saved with the
  project. The Mixer follows the selected track with an outline (a hidden track outlines its
  folded group) and scrolls to it.
- **Compact mixer strips** (#386): **Compact** in the Mixer's footer narrows every strip to
  72 px, so about twice as many tracks fit on screen. A compact strip keeps everything a
  regular one has — I/O, A/B sends, pan, the typed dB value, MIDI learn — with a wide level
  meter that is also the fader: drag anywhere on it, and a small triangle marks the volume on
  the meter's own scale. Mute, Solo and Arm span the strip's width. The choice is remembered.
- **Reset a note's velocity to the default**: in the piano roll's velocity lane, double-click a
  note's stem — or right-click it and choose **Reset velocity** — to put the note back to the
  default velocity (0.8, the one a first note gets). When the note is selected, the whole
  selection is reset. One undo step brings the old velocities back, even though the double-click
  also clicked the stem. A note already at the default is left alone and a locked reference
  clip's notes are never touched. Grabbing a stem by its cap no longer makes it jump to the pixel
  you pressed: it moves from where it is.
- **Multiple MIDI controller lanes** (#422): **+ lane** below the left sidebar entries
  adds a CC lane. Each lane has an in-lane dropdown showing its controller name and
  CC number, with **×** beside it to hide the lane without deleting MIDI data.
  A **127 / 64 / 0** scale lines up with the curve on the left of each CC lane.
  Extra lanes scroll vertically and share the notes' horizontal zoom and position.
  Stacked clips scroll in their own strip when needed to keep notes accessible.
- **Resizable piano-roll lanes** (#422): drag the divider above Velocity or any CC
  lane to resize it independently. Heights are remembered when editors reopen and
  Nota restarts; re-add the corresponding lane/controller to restore its height.
- **French interface and a Language setting**: Preferences → Appearance → **Language** lists
  English and Français (each in its own name). The choice is saved and applies after a restart;
  the row says so and offers a **Restart** button (the usual unsaved-changes prompt comes first).
  English stays the default, whatever the OS language is. Menus, panels, dialogs, tooltips,
  status and error messages and the command palette are translated; device and parameter
  names stay in English, and project, track and clip names you typed are never translated.
  On macOS the system's own text (the application menu's Hide / Quit, the open and save panels) follows the
  chosen language from the next start. Another language is one JSON file (see *Translating Nota* in CONTRIBUTING).
- **Take lanes for audio loop recording** (#187): an Arrangement audio recording that comes
  back around the loop keeps every pass as a take (Take 1, Take 2, …) instead of overwriting
  the earlier ones. The comp — what plays, on the track's own row — starts as the newest pass
  at every point, which is what audio loop recording used to leave. The track header shows a
  disclosure and the take count; the lanes start folded, and opening them draws one row per
  take with its waveform and the sections the comp uses highlighted. Drag across a take to
  use that section (the arrangement snap grid, ⌥ / Alt to bypass); right-click a lane for
  **Use whole take**, **Delete take** (the sound stays) or **Flatten takes** (one clip, the
  takes of that recording go). Each of those is one undo step, and takes are saved with the
  project. A tempo change moves the comp's sections with their takes, so they still meet
  sample to sample. One pass, the loop off, MIDI and Session slots are unchanged.
- **Sample rate and buffer size in the status bar** (#373): the lower right corner now reads
  "48 kHz · 256". Click it to pick another buffer size — Device default or 64 to 2048 frames,
  each with its latency — or to open Settings → Audio. Playback carries on across the change.
  Under ASIO the menu offers the driver's settings instead, since the driver sets the buffer.
- **Audio dropouts in the status bar** (#271): from the first dropout the audio device
  reports, a red counter beside the sample rate shows how many there have been since it
  started ("1 dropout", "3 dropouts"); while there are none it stays hidden. Click it to
  reset the count, e.g. after raising the buffer size, and see whether it comes back; a new
  device, sample rate or buffer size resets it too. The tooltip says what a dropout is and
  what usually helps. Core Audio (macOS) and ASIO report dropouts; the PulseAudio / ALSA and
  WASAPI backends don't yet.
- **Track inspector** (#186): a new tab at the bottom of the browser's left rail shows the
  selected track's settings in one place — name, Mute / Solo / Arm, record input and input
  monitoring or MIDI from, colour, row height and the freeze commands — so they no longer
  need the track's right-click menu. It follows the track the Devices panel shows and
  picks up changes made anywhere else at once. The right-click menu keeps its entries.
- **Clip editor track mode** (#49): a **Clip | Track** switch at the top of the Clip editor's
  inspector (and *Toggle clip editor track mode* in the command palette). Track shows every MIDI clip of the
  track on the arrangement's timeline from bar 1, each clip's borders marked in the clip strip,
  so you can scroll through the whole part and edit any note without re-selecting clips —
  moves across clip seams, rubber band across clips, reference locks and one-step undo work as
  in multi-clip editing. Selecting another clip of the track makes it active and scrolls to it;
  a clip on another track opens that track; clips drawn, pasted or recorded on the track join.
  Nota remembers the mode; Clip opens one clip as before.
- **Automatic section names and Reset to default** (#106): new arrangement sections are named
  "Section N" for their place in the song — left to right, custom-named sections counted — and
  renumber when sections are added, moved, duplicated or deleted; custom names stay as typed.
  In the rename box Return keeps the name (an empty name goes back to automatic) and Esc
  cancels without an undo step; a caption says whether the name is automatic or custom.
  **Reset to default** — in the rename box, the section's right-click menu and the command
  palette (*Reset section name*, for the section at the playhead) — restores the automatic
  name. Undo / redo bring back both the name and its mode. Sections named in earlier versions
  keep their names; MCP `list_sections` reports which names are automatic.
- **Label every note in the piano roll**: Settings → Appearance → Piano roll
  now offers "Label every note in the piano roll" — the keys column shows all note names
  (C, C#, D…) instead of only C, an aid for beginners learning note names. Off by default,
  applies immediately, remembered between launches; folded scale rows and Drum Rack pads
  keep their labels either way, and very short rows fall back to C-only to stay legible.
- **Dock the Mixer in the main window** (#39): View → Mixer (⌘⇧M / Ctrl+Shift+M) now shows
  the full Mixer — strips, Stereo map and the pan law footer — as a panel under Arrangement,
  Session or Modular, above the Devices / Clip panel; either, both or neither can be shown.
  Drag its top edge to resize it. The panel's pop-out button (or **View → Mixer in its own
  window**) moves it into the floating window for a second screen; the window's dock button
  brings it back. Nota remembers whether the Mixer was shown, where and how tall, and restores
  it on the next launch.
- **Track headers on the right** (#72): **View → Track headers on the right** (also
  **Settings → Appearance → Track headers: Left / Right**) moves the arrangement's track
  list — the track headers, the return / master headers and the header strips beside the
  Overview, Sections and ruler — to the right edge, so the timeline starts at the left, next
  to the browser. Everything works the same on either side; drag the seam to the left to
  widen the headers. The choice is remembered for every project.
- **Edit any MIDI controller in the piano roll** (#169): the lane under the notes gets a fifth
  tab for controllers. Click it to pick one — the controllers the clip already has first, then
  Sustain, Mod wheel, Pitch wheel, Channel pressure, Expression, Breath and every other CC.
  Pedals (CC64–69) draw as on/off blocks you drag, move and resize on the grid; other
  controllers are a curve you draw, with points to drag, add and delete. Each gesture is one
  undo step and plays back straight away.
- **Shift + wheel changes note velocity** (#169): over a note, ⇧ + wheel raises or lowers the
  velocity of the selected notes (or of the hovered note when it isn't selected) by one step per
  notch; a run of notches is one undo step. Elsewhere ⇧ + wheel still scrolls the roll.
  Preferences → Shortcuts sets the direction and the speed (off, 0.25× … 2×, default 1×).
- **Shape a note while placing it in the piano roll** (#45): after the double-click that adds
  a note, keep the button down and drag to move it (pitch and time); hold ⇧ to set its length
  or ⌘ / Ctrl to drag up and down for its velocity. The next note drawn takes the shaped
  length and velocity.
- **The clip editor can fill the window** (#304): with a clip open in the Clip or Pattern tab,
  the new button at the right of the detail panel's header, **View → Clip editor fills the
  window** or ⌘⇧F (Ctrl+Shift+F) folds away the browser, the Arrangement / Session / Modular
  view and a docked Mixer so the piano roll, audio editor or step grid gets the whole window.
  The same button or key brings everything back at the heights it had.
- **Double-click a panel edge to reset it** (#305): double-clicking the edge above the detail
  panel sets it back to its default height (and the Clip tab forgets the height you dragged
  it to); the browser's edge and the docked Mixer's top edge go back to their default sizes
  the same way.

### Changed
- **Interface languages are downloaded** (#476): Nota now ships in English, and every other
  language comes from the new [nota-translations](https://github.com/nota-daw/nota-translations)
  repository. **Settings → Appearance → Language** lists the languages there with how complete
  each is for your version; choosing one downloads it (checked against its published checksum)
  and it applies after the usual restart. Installed languages work offline, an **Update**
  appears when a better translation is published, and **Remove** takes one away. If you used
  French before this version, Nota fetches it in the background on first start and offers the
  restart in the status bar (with update checks off, the Language row offers the download
  instead). Translators can fix or add a language with a pull request there, no build needed.
- **Dragging a section now moves its content too** (#192). To move only the section marker,
  as before, hold ⌥ (Alt on Windows and Linux) while dragging; resizing a section's edges
  still never touches the music.
- **The detail panel opens on double-click, not on every selection** (#308): clicking a
  track, a clip, a mixer strip or a Session slot now only selects it, so the arrangement keeps
  its height on a small screen. While the panel is open it still follows the selection as
  before. Double-click a track header to open its devices, or a clip or a filled Session slot
  to open it in the Clip tab; View → Toggle detail panel and Show devices still open it too.
  Double-clicking an instrument track's header no longer opens the plug-in's window — use
  **Open editor** on the plug-in's card in Devices. To get the old behaviour back, turn on
  **Open the detail panel when you select a track or clip** in Settings → Appearance.
- **Aurora envelope boxes have knobs and drag** — the A, D, S and R boxes under each Env
  graph now each carry a small knob, and the box itself is a drag value: drag it up or down
  (Shift for fine steps), or double-click anywhere on it to type an exact value. The graph
  handles still edit the envelope as before.
- **Smoother, clearer waveforms on audio clips** (#267): clips in the Arrangement and the
  audio clip editor now draw an anti-aliased peak outline around a denser body that follows
  the loudness (RMS) of the audio. Every zoom level reads cleanly — zoomed out, no peak slips
  between pixels; zoomed in, the wave slopes from point to point instead of stepping, down to
  a fine line at sample level — and on a HiDPI screen it is drawn at the screen's full
  resolution. This is the new default, **Smooth**; **Solid** and **Bars** are still in
  Settings → Appearance → Waveform (a saved Bars choice moves to Smooth once).
- **Clip inspector and MIDI tools in two columns** (#276): in a short clip editor the
  inspector (MIDI and audio) and the Tools rail lay their sections out in two columns instead
  of one scrolling column, so Clip, Quantize, Transpose and Selection (or Clip, Playback and
  Warp) are all in view. They stay one column while that fits or the editor is narrow, and
  scroll only when even two columns don't fit.
- **Track header buttons stay in one place at every track height** (#387): M / S / arm — and,
  on audio tracks, the headphone monitor button — now sit on the right of the header in
  compact, standard and large rows alike. The input selector moves to their left on a
  standard row, and a compact audio track keeps its monitor button.
- **Mixer strips fit the height they get**, docked or in the window: as it shrinks, the I/O
  rows hide first, then the sends, then the fader gets shorter; name, meter, fader, pan and
  M / S / Arm always stay. A hidden section's **Sends** / **I/O** footer toggle shows an
  outline — click it to show the section anyway, and the strips scroll. Strip faders, pan and
  M / S / Arm — in the Mixer and in Session's mixer sections — now follow changes made
  elsewhere (the other mixer, track headers, automation, undo).
- **Mixer strip order** follows the arrangement: the tracks in their order, then the
  returns, then the master.

### Fixed
- **Leftovers from the History multi-delete and MIDI CC lane changes** (#496): a failed delete
  of several versions no longer reports success over its error; drawing a controller curve
  while recording is no longer cancelled by the recording's refresh, in any lane; the main
  window's minimum height follows the interface scale again when the clip editor is fitted.
- **Take one track out of a group** (#488, #489): **Remove from group** in a grouped track's
  menu, and ⌘⇧G (Ctrl+Shift+G) on it, take just that track out — it lands right after the
  group, which keeps its other tracks and its effects. Before, **Ungroup** there dissolved the
  whole group and its effects went with it; on a group, **Ungroup** still does that, and undo
  brings the group back with its effects. Dragging a header above the first row or below the
  last one now takes it out of its group too, so a track can leave even when every track is
  grouped.
- **Click a group's lane to select it** (#490): a click on a group's row in the Arrangement
  selects the group and a double-click shows its devices, as on its header.
- **Reset velocity in the piano roll**: double-clicking the stem of a note already at the default
  velocity, below its cap, no longer adds an empty undo step, and the right-click **Reset
  velocity** menu opens at the pointer instead of the middle of the lane.
- **Bars follow the time signature** (#405): in 3/4, 5/4 or 7/4 the arrangement's bar lines
  and bar numbers, the clip editors' grids and rulers, the step grid, the transport's position
  readout, the clip and Session readouts and Export's range fields count the time signature's
  beats per bar, as the metronome does. Before, every view drew and counted 4/4 bars whatever
  the signature, so a 3/4 bar line fell in the middle of the second bar.
- **Drawing a controller no longer changes the rest of the curve** (#169): a stroke in the
  piano-roll controller lane replaces only the stretch you draw. A shaped curve on either side
  keeps its bend, and points recorded while the button is down are not replaced by the older
  copy from when the drag began.
- **Open an SFZ by dropping it on Nota Mosaic** (#349): drop an `.sfz` file, or the folder of
  an SFZ library (such as the Salamander Grand Piano), on a Mosaic card and its zones load, with
  the import report. Before, only installed sample packs could bring an SFZ in, so a library
  you downloaded yourself couldn't be opened. Controllers an SFZ starts with `set_hdcc` (0–1)
  now count too, so Salamander's string resonance and hammer noise release layers come along.
- **Texts that still read in English in another language** (#484): about a hundred interface
  texts written as plain strings now go through the language files — units and fragments next
  to a number ("4 beats", "· frozen", "Hide sends", "below −60 dBFS"), the Mosaic window, the
  hints and Freeze lines on device cards, status words ("no signal", "measuring…", "no
  loop") and four rows of Settings → Shortcuts. Readouts that spell parameter names and values
  ("release 120 · auto", "latency 0 smp") stay in English. The check that watches for raw
  text now also catches short lower-case captions and statuses that trail off.
- **Effects on an audio track ring out after Stop** (#449): a reverb or delay placed on an
  audio track used to fall silent the instant the transport stopped, while the same reverb on
  a return track rang on. The track's effects now keep playing on silence until their output
  has died away (3 seconds under −100 dB), then the track costs nothing again. Plug-ins on it
  also get stopped blocks now, so one that acts on Stop (PitchNet finishing a capture) does.
- **Duplicating a track keeps its plug-ins** (#454): Duplicate track, a copied and pasted
  plug-in effect and a copied rack now bring their VST3 plug-ins along, with every setting.
  The copy used to come back without them, because a running plug-in describes itself by the
  file inside its bundle, which can't be loaded again; the copy now loads the plug-in the way
  the browser does.
- **Plug-ins that cap their block size load** (#447): sfizz and other plug-ins with a maximum
  block size stopped Nota when added, because every plug-in was prepared for 16384-sample
  blocks. Plug-ins are now prepared for at most 4096; a longer block (an export, a large audio
  buffer) is played to them in pieces, each with its own notes and transport position.
- **Take lanes no longer dip, cut on the old tempo, or highlight a moved clip** (#187):
  where two sections of one loop recording meet, playback stays at full level instead of
  fading out and back in, including after flatten when one of those sections stays its own
  clip. Comping a take, or stopping a recording, after a tempo change uses the new tempo
  even before the next audio block, so the recording covers the beats it will play and does
  not cut the neighbours short or long. Moving a comp clip no longer lights the wrong part
  of its take lane, and moving it onto another track fades the edges that used to meet.
- **The loop region is saved with the project** (#455): its start and end, and whether the
  loop is on, come back when you open the project again. A new project starts without one.
- **The Mixer's volume reaches −∞** (#453): a fader pulled all the way down, a dB value dragged
  to the bottom, or `-inf` typed in it now reads **−∞** instead of −60 dB.
- **Open editor follows the plug-in's window** (#458): closing a plug-in's window with its own
  close button turns the card's **Close editor** back into **Open editor** right away, not on
  the next hover.
- **The DSP meter no longer nudges the transport bar** (#442): its readout keeps room for
  "DSP 100%", so going from 9 % to 10 % doesn't shift the master strip beside it.
- **Settings… appears once on macOS** (#444): it is in the Nota menu (⌘,) only; File no
  longer repeats it.
- **Plug-in instruments use less CPU on busy MIDI** (#436): a hosted instrument (Kontakt,
  Serum, any AU or VST3) is now processed once per audio block, with every note and controller
  placed at its exact sample inside the block. Before, the block was cut at every MIDI event and
  the plug-in was called once per piece — with dense, short notes several times a block, at
  sizes down to a single sample — so a few heavy instances could run out of time and drop out.
  Timing is unchanged: events still land on their own sample.
- **Fewer dropouts with plug-ins on macOS** (#436):
  - Some JUCE-built plug-ins (Splice Bridge among them) ask the host for its name on every audio
    block, and for Nota that question went to a macOS system service, taking up to tens of
    milliseconds now and then. Nota now answers it from a copy taken at startup.
  - Audio Units that render on threads of their own (Maschine 2, Splice and others that ask)
    now get the audio device's real-time workgroup, and so do Nota's own render threads, so
    macOS schedules them against the audio deadline.
  - A hosted plug-in's buffers are cleared only for the current block, not for their full
    maximum size on every output.
- **Memory no longer grows with every edit** (#437): the engine kept every past version of the
  project's graph for the whole session. Replaced versions are now freed as soon as audio
  can no longer be reading them (the undo history still keeps the ones it needs).
- **Piano-roll playback cursor**: arrangement MIDI clips now follow the same smooth
  display-frame position as the arrangement. Cursor movement redraws lightweight
  overlays instead of repainting all notes and ruler labels.
- **Windows playback cursor**: the Arrangement playhead now follows display frames,
  interpolating the engine's rendered blocks instead of jumping on the UI polling timer.
  Editing positions and audio timing remain tied to the engine transport.
- **Docked MIDI clip editors** reserve enough height for notes and all five lane
  tabs, including when restoring a small saved panel. The window minimum accounts
  for both panels when the Mixer is also docked (#422).
- **Resizing the primary piano-roll lane** keeps all five tabs reachable, including
  after restoring a saved height. Extra CC lanes retain their smaller minimum (#422).
- **CC lanes added to a folded Drum Rack** use the wider pad-name gutter immediately,
  keeping their curves and pointer edits aligned with the notes (#422).
- **An armed audio track meters its input with monitoring off** (nota-daw/nota#352): arm a
  track and its meter shows the level coming in (hardware input, or the source track it
  records from) before and during a take, without hearing it. The meter reads the input
  pre-fader; with monitoring on it still shows what the track plays.
- **Modular lists tracks in the Arrangement's order** (nota-daw/nota#374): a new track no
  longer shows up after the return tracks in the Track sidebar or as a Global island until
  the tracks are reordered (the Mixer already follows the arrangement).
- **Window buttons on Windows** — minimize, maximize and close in the title bar showed as
  grey rounded tiles with an always-red close button, plus an extra fullscreen button. They
  are flat again, as in other Windows apps: the hover tone under the pointer, red only while
  the pointer is on close. Fullscreen stays on F11 and View ▸ Toggle full screen.
- **Right-click menu on knobs and graph handles** — right-clicking a knob, or a handle on an
  envelope or filter graph (Aurora, Volt, Bass, Synth and others), showed no menu, though
  the same menu opened on the value under it. Right-click now shows Type value… and Reset to
  default there too.
- **"Reset to default" on an instrument's graph handles reset to zero** — right-clicking an
  envelope or filter handle on a built-in instrument (Aurora's Sustain, for one) and choosing
  Reset to default set the value to 0 instead of the instrument's default. It now matches
  what a knob's double-click resets to.
- **Session clips open in the Clip editor** (#334): a click on a slot that holds a clip shows
  that clip in the Clip tab instead of the track's devices, the **Clip** button opens the
  selected slot, and with the editor open, clicking another clip — on the same track or
  another — brings that clip into the editor. Selecting an empty slot still shows that track's devices.
- **View ▸ Toggle detail panel** no longer leaves an empty band where the hidden panel was;
  showing it again brings back its height.
- **Playback no longer stutters while an audio clip is open in the Clip panel** (#142): once
  the playhead reached the open clip, every tick repainted the whole audio editor — the
  waveform, ruler, warp markers and envelope — to move one line. The editor's playhead is now
  drawn on its own layer, so playing through the clip repaints just that line.

## [0.58.1] — 2026-10-29

### Added
- **Type exact values into graphs, envelopes and mod matrices** (#240): ⌥-click (Alt-click on
  Windows / Linux) a graph handle and type its value in the units shown, as on knobs and
  faders; a handle with several values (an EQ band's frequency · gain · Q, an envelope's decay
  · sustain) takes Tab between them, Return sets, Esc cancels, each value one undo step and
  one automation gesture. Covered: the envelope graphs of Volt, Bass, Aurora, Operator,
  Physical, Synth and Sampler / Mosaic, the ADSR handles of audio clips in the Arrangement,
  the Volt / Aurora and Consort mod matrices, and the graphs of EQ-8, Dynamic EQ, EQ-3, Auto
  Filter, Compressor, Delay, Chorus, Flanger, Phaser, Orbit, Crush, Auto Gain, Lens, Reverb,
  Shutter, Vintage and Vocoder, the filter pads of Volt-family and Consort instruments, Flux's
  vector pad, Grain's position, Keys' pickup, Rhythm's hit and sample views, Velocity's out
  range and the Stereo Map. Right-click a handle for **Type value…** and **Reset to default**
  (**Clear** on a matrix cell); EQ bands carry **Type value…** in their own menu. The A · D ·
  S · R read-outs under the Volt, Bass and Aurora envelopes take a double-click to type too.
- **Sidechain from a single pad, chain or voice** (#190): a sidechain key can now listen to one
  pad of a Drum Rack, one chain of an Instrument Rack or one voice of Nota Rhythm instead of the
  whole track — duck the bass from just the kick. Every key source picker lists the parts under
  their track (Compressor, Auto Filter, Auto Gain, Ceiling, Dynamic EQ, Prism, Shutter, Vocoder,
  plug-in sidechain inputs and Nota Flux's React). Pre takes the part before its own effects (the
  raw hit), Post after its effects and its level and pan. A muted or solo-silenced pad still drives
  its key — the "ghost kick". The key stays on its pad when pads are added, removed or renamed,
  goes quiet while its pad is deleted (undo brings it back) and is saved with the project. MCP:
  `list_sidechain_sources`, `get_instrument_sidechain`, `set_instrument_sidechain`, and a
  `sourcePart` on `get_device_sidechain` / `set_device_sidechain`.
- **ASIO on Windows**: Settings → Audio → **Audio system** now offers ASIO beside WASAPI.
  Pick the driver and the output and input channel pairs by the driver's own names (the
  other outputs stay silent); **Driver settings…** opens the driver's panel, where the buffer
  size is set, and a change there is picked up within a couple of seconds without a restart
  — playback carries on. Recording and playback share the driver's clock, so monitoring needs
  no extra buffer, and recorded takes are moved earlier by the driver's reported latency. If
  the driver is missing, busy or stops responding, Nota switches to WASAPI and the status bar
  says why; **Try again** goes back to ASIO. The Steinberg ASIO SDK is used under its GPLv3
  option (`LICENSES/third-party.md`).
- **Tempo-synced scope in Nota Lens** (#119): the Scope view gains **Sync**, which lines the
  trace up with the song: pick a **Span** from a quarter beat to four bars and the scope shows
  that stretch of the beat grid, with beat and bar lines, a sweep line at the playhead and the
  previous pass fading out to its right. It draws from a min/max history, so a one-sample
  transient keeps its full height at any span, and a seek or loop wrap restarts the pass
  cleanly. Lens also takes a sidechain **Key** (any other track): its waveform is drawn in teal
  over the main one or **Stacked** under it, with its own display gain, in both the synced and
  the triggered scope. A new button opens Lens in its own resizable window. The audio still
  passes through untouched. Five params are appended (Sync, Span, Key, Key Gain, Layout);
  older projects open with Sync off.
- **Band labels and notes in EQ-8** (#135): name a band in the band panel's new **Label** field
  and the name shows next to its node in the graph (and on its chip); click the label, or
  **Note**, for a multiline note on what the band is for. Labels that would overlap move apart,
  **Labels** next to Peak hides them, and they are saved with the project, in user presets and
  in copies, each edit one undo step. The sound is unchanged. MCP `read_eq8` returns each band's
  label and note and `set_eq8_band` sets them.
- **A proper spectrum analyzer in EQ-8 and EQ-3** (#265): the spectrum behind the curve is now
  a smooth, filled area that rises at once and falls back over about 300 ms, read from 256
  points in 1/6-octave bands, so a tone reads at its own level and pink noise reads flat. EQ-8
  draws the output filled with the input as a dim line (Pre fills the input), and gains
  **Range** (60 / 90 / 120 dB) and **Peak** hold next to Pre / Post / Off; both are saved with
  the device and older projects open at 90 dB, peak off. It also fixes why the old display
  jumped: half of every analysis window held stale audio. The sound is unchanged. MCP
  `set_eq8` `analyzerRangeDb` / `analyzerPeak`.
- **A plug-in's card shows its interface** (#270): once you've opened a plug-in's window,
  its device card stands on a picture of it, darkened by a wash in the theme's card colour
  so the name, facts and buttons stay readable — the whole small card, and the info column
  of the full one. The picture fills the card without stretching, is retaken each time the
  window closes (by Close editor or its own close button), follows the device when it's
  moved, duplicated or copied, and is saved with the project. macOS and Windows; on Linux
  the card stays plain.
- **Devices remember their preset and show when you changed it** (#157): after you load a
  preset, the card header keeps its name and adds a " *" as soon as a sound parameter moves
  away from it (the tooltip says "Changed since you loaded …"); setting it back, undoing or
  picking the preset again clears it. Card size and EQ Eight's analyzer settings don't count.
  The name follows the device through undo, copy and paste, duplicate and moves, and is saved
  with the project. Applying a preset or Init is now one undo step. **Save preset…** starts
  from the loaded preset's name. MCP: `read_preset_state`.
- **A bigger, more useful Modular Scope** (#266): drag the bar under the trace to make it
  taller (76–320 px), or open the Scope in its own resizable window. New controls: a time
  window in milliseconds (50 ms–8 s) or, with **Sync**, in beats (1/16 to 8 bars) at the
  current tempo; a 1×–8× vertical zoom; a **Rise** trigger that starts the trace where the
  input rises through 0, so a repeating shape holds still; and **Freeze**. The settings and
  the height are saved with the project; older projects open with a 1 s window, as before.
- **Fold the piano roll** (nota-daw/nota#344, #345): **Fold** in the piano roll toolbar (⌥⇧F)
  shows only the scale's notes on a melodic track, or only the pads, each row named after its
  pad, on a Drum Rack. Pitches that hold notes keep their rows, so nothing is hidden. ↑/↓ and
  drags move between the visible rows, so notes stay in key. Each track remembers its Fold,
  and it's saved with the project. MCP `set_piano_fold` / `get_piano_fold`.
- **Automation on return tracks**: in automation mode each return row in the arrangement
  footer has a lane like a track's — pick Volume, Pan or a parameter of a device on the
  return's chain from its pill, then draw, drag, bend, select, copy and paste points. The
  return plays its automation back, its fader and pan follow, and the lanes are saved with
  the project and undo like track automation.
- **Resizable return and master rows**: drag a return's or the master's bottom edge, or pick
  Compact, Standard or Large under **Height** in its context menu; a double-click on the edge
  goes back to Compact; ⌘- or ⇧-click returns to select several and size them together.
  Their headers adapt like a track's (a return gains a mute button at Standard and its pan at
  Large), the heights are saved with the project, and past about half the arrangement the
  footer scrolls instead of crowding out the tracks.
- **Select several devices and group them into a rack** (#328): in the Devices panel ⇧-click
  selects a range across MIDI effects, the instrument and audio effects, ⌘-click adds or
  removes one, Esc clears. Copy, cut, paste, duplicate, delete, Move to track ▸ and dragging a
  header act on the whole selection in one undo step; with the instrument selected along with
  other devices, Delete always asks before its track goes. ⌘G (or **Group into rack**) folds
  the selection into the matching rack — Audio Effect Rack, MIDI Effect Rack, or an Instrument
  Rack whose first chain holds the MIDI effects, the instrument and the audio effects — in
  place, sounding the same; ⌘⇧G takes any one-chain rack apart. Automation, modulation links,
  an Arp's CC lane and sidechain keys follow the devices into the rack and back out, keep
  working, and are saved with the project. MCP `group_devices`, `ungroup_rack`.
- **MIDI Effect Rack**: a new MIDI effect with chains of MIDI effects. Each chain takes the
  notes its key and velocity zone lets in (or, in Select mode, the chains whose select range
  holds the selector), runs them through its Arp, Chord, Scale and so on, can transpose them
  and scale their velocity, and the chains' notes merge before the instrument. Merge duplicate
  notes and pass notes outside every zone through are switches. In the Browser under MIDI
  effects · Racks; saved with the project and in presets; the MCP tools are `midi_rack_*`.
- **MIDI effects in Instrument Rack chains** (nota-daw/nota#329): a chain runs MIDI effects →
  instrument → audio effects, like a track, so an instrument and its Arp or Chord can live in
  one rack. They keep time with the song exactly as on a track.
- **Mono and glide on the Instrument Rack**: Mono (last note) plays one note at a time; Glide
  slides each new note from the previous pitch on instruments that take per-note bend.
- **Duplicate a rack chain**, with its devices, zones, mix and macro mappings.
- **Map a rack's selector to a macro** (Audio Effect and MIDI Effect Racks).
- **Nota Vocoder in rack chains**: add it to an Instrument or Audio Effect Rack chain from the
  card's menu or the Browser; inside a rack it uses its own Saw or Noise carrier.
- **Nota Mosaic and the Drum Rack in Instrument Rack chains**: drop either on a rack from the
  Browser or pick it in the card's chain menus. A Mosaic chain opens the full Mosaic editor
  (presets, zones, loading) and its program is saved with the rack; a Drum Rack chain opens
  the Drum Rack card in a window — pads, pad editor, macros and the factory kits — so one
  track can play a kit on one octave and an instrument on the rest. Outer macros can drive
  the Drum Rack's macros. Racks nest one level: a Drum Rack goes in an Instrument Rack chain
  only, and a Drum Rack inside a chain has no swing or humanize of its own. Drum Rack pads take
  Mosaic too. MCP: `set_chain_instrument` takes 17 and 4, `load_mosaic_preset` takes a chain,
  `get_rack` reads a nested Drum Rack.
- **Presets drop onto racks**: drag a preset from the Browser onto a rack — an instrument preset
  (a factory or user preset, a Mosaic pack preset or a drum kit) starts a new chain with it, or
  replaces a chain's instrument when dropped on that chain; an effect or MIDI-effect preset adds
  the device to the chain, preset applied, in one undo step. Plug-in presets don't go into a
  rack chain yet; a MIDI-effect preset brings its parameters.
- **Move, copy and paste devices in rack chains**: drag a device's header to reorder it in its
  chain (a drop bar shows where), or onto another chain's row to move it there with its macro
  mappings. Click one to select it, then Copy, Cut, Paste, Duplicate or Delete from its menu or
  with ⌘C / ⌘X / ⌘V / ⌘D / Delete. The clipboard is shared with the track's device chain, so a
  device copies between the track chain and any rack chain, settings and all (a sidechain key
  is dropped inside a rack). Each step is one undo step.
- **Duplicate a device with ⌘D** on the track's device chain (also in its right-click menu).
- **Move clips with the keyboard** (nota-daw/nota#302): in the Arrangement, ← / → nudge the
  selected clips by the grid step and ⌥← / ⌥→ by a 64th note, stopping at the song start;
  ⌥↑ / ⌥↓ move them to the next track up or down that takes them, at the same beats. Each
  press is one undo step.
- **Drop clips below the last track to make a new one** (nota-daw/nota#301): dragging clips
  into the empty space under the tracks shows a **New track** ring per source track; on release
  each source track gets a new track with the same instrument, devices and mix, and the clips
  move there. One undo takes back both.
- **Shift-click track headers to select a range** (nota-daw/nota#249): Shift-click selects every
  track from the last clicked one; ⌘-click (Ctrl on Windows / Linux) adds or removes one track.
- **File → Exit** (nota-daw/nota#316): Windows and Linux can quit from the menu or with
  Ctrl+Q, the same way as the window's close button, so unsaved changes still ask first. On
  macOS Quit Nota (⌘Q) stays in the app menu.
- **Wrap a device in a rack with ⌘G** (nota-daw/nota#257): with a device selected in the chain,
  ⌘G puts it in an Audio Effect Rack in its place, settings and all, and ⌘⇧G takes the devices
  of a one-chain rack back out. Also in the device's right-click menu (**Group into rack** /
  **Ungroup rack**). A device with a sidechain key, automation or CV links stays where it is
  and the status line says why. ⌘G on tracks still groups tracks.
- **The instrument is a device you can select** (nota-daw/nota#327, nota-daw/nota#146): click
  the instrument card to select it. Its right-click menu has **Replace…** (any built-in
  instrument, an empty Instrument Rack or Drum Rack, or an installed plug-in, swapped in place
  with the clips and effects kept), **Copy**, **Cut** and **Paste** — a copied instrument,
  settings, chains and pads and all, replaces the instrument of the track it is pasted on — and
  **Delete track**.
- **Move a device to another track** (nota-daw/nota#327): **Move to track ▸** in any device's
  menu, or drag the device's header out of the Devices panel onto a track in the Arrangement or
  a column in Session view; hold ⌥ (Alt) to copy it instead. A moved device takes its
  automation along; one undo puts it back. Moving the instrument replaces the other track's
  instrument and removes its own track.
- **A Remove button on every device** (nota-daw/nota#110): a small × in each device's header,
  folded strip and rack chain card removes it; it is reachable with Tab and Enter. One undo
  brings the device back.
- **Drop instruments in Session view** (nota-daw/nota#313): an instrument or instrument preset
  dropped on a column header or slot replaces that track's instrument (on a rack it adds a
  chain or pad); dropped on an audio column it starts a new track after it, and right of the
  last column a new track at the end.
- **MCP**: `set_track_instrument` replaces a track's instrument with a built-in one (racks
  included); `move_device_to_track` moves or copies a device, the instrument included, to
  another track.
- **Mono or stereo audio input** (nota-daw/nota#340): an audio track's record input lists the
  hardware input as **Ext 1**, **Ext 2** and **Ext 1/2** (track menu, header box, Session I/O
  row). A mono pick is recorded and monitored in the middle of both sides, so a mic on input 1
  of a stereo interface is no longer left-only. New audio tracks take Ext 1; projects saved
  before keep the stereo pair. Saved with the project; MCP `set_input_channels`.

### Changed
- ⌥-click a cell of Consort's patch matrix now types its depth (double-click or **Clear**
  pulls the cable, as ⌥-click did); ⌥-click a Stereo Map handle types its pan and volume (⌥
  double-click no longer resets the volume — type 0). (#240)
- **16 sidechain routes instead of 8** (#190): whole tracks and single pads share the pool; a
  source picker greys out what no free route can take, and a project that needs more says how many
  keys it had to drop.
- **Return and master rows start compact**: new projects, new returns and projects saved
  before this version show them at the Compact height, so the tracks get the room.
- **One click arms one track** (nota-daw/nota#332): a click on a track's arm button arms that
  track and disarms the others, so picking which instrument the keyboard plays is one click.
  ⌘-click (Ctrl-click on Windows / Linux) arms several. While recording, a click never
  disarms another track. With **Transport ▸ Auto-arm selected track** on (off by default),
  selecting an instrument track (a new one included) arms it the same way, unless several
  tracks or an audio track are armed.
- **The Envelope Follower is easier to find** (nota-daw/nota#133): searching Modular's palette
  for "peak controller", "ducking" or "loudness" finds it, and the docs walk through ducking one
  track under another.
- **Delete on the instrument deletes its track**, as an instrument track always has an
  instrument; Nota asks first when the track has clips.
- **A new Instrument Rack starts empty** instead of with a Nota Volt chain: drop an instrument
  or a preset on it to add the first chain.
- **A Mosaic in a rack chain lists the presets a Mosaic track does** in its window — the factory
  multisamples, the pack presets, the program it holds and Init.
- **The rack cards are redesigned** (Instrument, Audio Effect and the new MIDI Effect Rack share
  one card): eight macro knobs; Chains, Zones (Audio: Select) and Macros tabs; the chosen
  chain's devices as compact cards with their key parameters; a Chain / Rack out panel; a
  status line. Every theme draws it in its own colours.
- **Map a macro in place**: press Map and click parameters right on the chain's devices; Esc
  ends it. The Macros tab sets each target's range (min above max inverts) and the macro's
  curve, shown as Mixed when an older project gave its targets different curves.
- **Zones are dragged by their edges**, and hovering the keyboard strip shows which chains a
  note would play.
- **Splitting a long warped clip is instant** (nota-daw/nota#299, nota-daw/nota#259): a split,
  trim or range cut of a warped clip reuses the stretch the clip already has instead of
  stretching both halves again on the UI thread (13 s for a 20-minute clip before), and the
  halves play exactly what the clip played. Long or zoomed-in audio clips draw their waveform
  at full detail instead of in blocks.

### Fixed
- Clearing a Volt or Aurora mod-matrix cell is one undo step and records as an automation
  gesture, and a right-click on the Volt-family envelope and filter graphs no longer moves
  the value under the pointer. (#240)
- **Disarming a track no longer leaves a held note sounding** (nota-daw/nota#366): turning record arm off
  (or the arm moving to another selected track) while a key is down releases the notes that
  came in through live input, instead of leaving them on until panic or stop.
- **Session clips no longer wait forever to start** (nota-daw/nota#343): a clip launched on a
  muted track, or one silenced by another track's solo, starts on the next launch point and
  keeps time while silent; a transport loop with no bar line inside it now launches at the
  loop start instead of never.
- **An audio take in Session stops the track's playing clip** (nota-daw/nota#337), as a MIDI
  take does, rather than letting it play on until the take ends.
- **Audio effects vanishing from the Browser** (nota-daw/nota#342): a search typed on one tab
  and cleared on another left the first tab filtered, empty under an empty search box ("No
  audio effects yet"). A tab now follows the search box whenever it's shown.
- A rack card's faders, mode buttons and switches (and zone or select-range drags) undo one
  gesture at a time on every rack, the MIDI Effect Rack included; a nested Drum Rack's window
  follows its chain when chains in front of it are removed or moved.
- Undoing or redoing a rack edit puts back what the rack's macros drive, and changes to a
  mapping's range, curve or a macro's name are undoable.
- "Save preset" on a MIDI effect's card saves that MIDI effect.
- **Linux: file dialogs that never open** (nota-daw/nota#297): when xdg-desktop-portal has no
  working FileChooser backend, Open / Save / Export / Import used to do nothing. Nota now notices
  within 4 seconds (the request fails, answers without showing, or shows nothing) and opens its
  own file chooser instead, for the rest of the session. `NOTA_FILE_DIALOG=builtin` uses it from
  the start.
- **Linux: dropping files from a file manager** (nota-daw/nota#300): besides the standard file
  list, a drop now also reads file paths sent as text, as a GNOME / KDE copied-files list or as
  `text/x-moz-url`, wherever files can be dropped. A drop that still names no readable file
  logs the formats it offered.
- **Linux: Nota no longer quits at launch when no audio output opens** (nota-daw/nota#243): if
  the chosen device, its rate or buffer, and the system default all fail, the engine runs on a
  silent device and the status line says so, instead of aborting before the window appears.
- **History tab shows the first save** (nota-daw/nota#317): with the History tab open, the first
  save of a new project (and Save as…) now lists its version straight away instead of after a
  tab switch.
- **Select Return and Master in the Session view** (nota-daw/nota#314): clicking a Return or
  the Master column header selects that track like in the Arrangement: the header lights up,
  the Devices panel shows its chain and the inspector says what it is.
- **Drum Rack pads play their whole hit** (nota-daw/nota#312): a pad with a sample that isn't
  looped plays as a one-shot, however short the MIDI note, instead of cutting off at note-off.
  A looped sample, a mono Sampler or a synth on a pad still stops with the note.
- **Clicking a Drum Rack pad plays only the rack** (nota-daw/nota#307): an armed track no
  longer sounds along when you click pads in the pad grid or the Pattern tab.
- **Warp off keeps the markers** (nota-daw/nota#310): turning Warp off and on again gives the
  clip back its markers instead of a fresh straight warp, through undo, save and reload too. A
  clip split or trimmed while warp is off starts over with new markers for its new region.
- **⌘G on a device, follow-ups** (nota-daw/nota#257): grouping a playing effect no longer
  resets it (a Reverb kept ringing cut off), an effect an Arp's CC lane drives stays out of a
  rack instead of losing that link, and ⌘⇧G or undo gives the device back its A/B snapshots
  and preset label. Rack edits during playback no longer race the audio thread over the
  sustain pedal and pad decay state, and the wheel on one stepper box no longer carries
  travel left over from another.
- **Copy, paste and duplicate keep every setting** (nota-daw/nota#238): a pasted device came
  back with only part of its settings (a pasted Compressor at its default threshold and ratio).
  Copy now takes the whole device — every parameter, its state, bypass and sidechain — and
  paste lands right after the selected device, on any track, as one undo step. Duplicating a
  MIDI effect keeps the Arp's CC modulation, Modular's ⌘D keeps everything too, and a
  duplicated track keeps its devices folded as they were.
- **Undo in Drum Rack and Instrument Rack** (nota-daw/nota#236): a sample dropped on a pad,
  a pad's note or name, an added or removed chain or chain device, a chain's instrument and a
  key or velocity zone are now each undoable, and a drop of several samples is one step.
- **Dragging a key range no longer duplicates the Instrument Rack** (nota-daw/nota#202):
  letting go of a key or velocity zone drag in the chain list left a second copy of the rack's
  card in the device chain.
- **Auto Filter's resonance follows the curve drag** (nota-daw/nota#260): dragging the
  response handle set the resonance from the pointer's height, so grabbing the handle at 10 %
  jumped it to about 80 % and dragging down didn't bring it back. The drag now moves the cutoff
  and resonance from where you grabbed them, and a click changes nothing.
- **Scrolling the device chain** (nota-daw/nota#262): the mouse wheel now scrolls the chain
  sideways anywhere over it. EQ-8 and Dynamic EQ-8 take the wheel only over a band's handle
  (to set its Q), and a trackpad swipe over a value box or an EQ steps once per notch of travel
  instead of running the value to its end.
- **Modular is easier to find your way around** (nota-daw/nota#261): the track's input,
  instrument and output nodes show a lock that says why they can't be deleted (Delete on them
  says so too); delete is a bin, not an ×, which read as "close"; an opened node has a
  **Show fewer** strip and Esc closes every opened node; Delete removes a selected modulator;
  an unwired Scope says it watches CV and how to patch it; and the hint names how to draw a
  cable.
- **File panels open in the right folder** (nota-daw/nota#309): Open, Save as and the new-project
  panel start in the Projects folder from Settings ▸ Library, and Import audio starts in the
  folder you last imported from (the Samples folder at first).
- **The live recording waveform stays in its box** (nota-daw/nota#208): a hot input no longer
  draws the take being recorded over the tracks above and below it.
- **The DSP meter stays on screen** (nota-daw/nota#303): when the transport row runs short, the
  meter folds to its number and is the last thing hidden, instead of the first.

## [0.57.1] — 2026-10-22

### Added
- **Move the playhead from the clip editors** (nota-daw/nota#278): click or drag the audio
  clip editor's ruler to place the playhead, snapped to the grid on a warped clip (hold ⌥ to
  place it freely). In both clip editors the playhead line itself can be grabbed and dragged.
  A Session slot plays on its own loop clock, so its editors don't seek and say why.
- **Rulers read in time** (nota-daw/nota#275): click the transport's position read-out to
  switch it to time, and the arrangement ruler and both clip editor rulers switch with it.
- **A clip's warp tempo, next to the Warp switch** (nota-daw/nota#248): the audio clip
  editor's **Tempo** field shows the tempo the audio was recorded at. Drag it or double-click
  to type a value; **÷2** and **×2** fix a half- or double-time detection in one click.
  Hand-placed warp markers keep their timing, and on an unwarped clip a tempo turns Warp on.
- **See the warp while you drag a marker** (nota-daw/nota#140): the waveform stretches and
  squeezes live as a warp marker moves, and the clip is re-warped once when you let go. Esc
  during the drag puts it back.
- **Plug-in windows open when you add a plug-in** (nota-daw/nota#250): adding a VST3 / AU
  instrument or effect from the browser, by drag and drop or from the palette opens its
  editor right away. Loading a project, undo, paste and the AI tools never do. Turn it off in
  **Preferences → Plug-ins → Open plug-in window on insert**.
- **The "+" at the end of the device chain adds an effect** (nota-daw/nota#97): click it and
  the browser opens on Audio effects with the cursor in its search, ready to type.
- **Delete a saved preset from the browser** (nota-daw/nota#234): right-click a preset in the
  Presets tab → **Delete…** moves it to the Trash. Right-click a folder row there to open the
  presets folder.
- **Starred versions only** (nota-daw/nota#226): a star button in the History tab's header
  lists just the versions you starred, newest first. Click it again to see the whole tree.
- **Fold the browser's Built-in and Plug-ins sections** (nota-daw/nota#230): click a
  **BUILT-IN** or **PLUG-INS** header in the Instruments, Effects or MIDI tab to collapse
  it and click again to open it.
- **Type an exact value into any knob, fader or slider** (#240): ⌥-click the control
  (Alt-click on Windows and Linux) or double-click its value and type it in the units shown — `1.2k`, `-6`, `12 ms`, `30L`, `1/4`, `off`.
  Enter or a click away applies it, Esc cancels, Tab moves to the next value on the card.
  A typed value is one undo step and records into automation like a drag. Device cards,
  instruments, racks, the mixer, track headers and the preview volume all work this way;
  right-click a parameter for **Type value…** and **Reset to default**.
- **Recent instruments in Add track**: right-click a track (in Arrangement or Session) →
  **Add track** now lists the five instruments you added most recently under **Recent** —
  built-in or plug-in, from the browser, the menus or the AI tools. One click adds a track
  with that instrument right after the one you clicked. The list is yours, not the
  project's, and keeps a plug-in you uninstall out of sight until it is back.
- **Edit several MIDI clips at once** (nota-daw/nota#48): select two or more MIDI clips — on
  one track or several — and double-click one of them (or right-click → **Edit selected
  clips together**). The Clip editor shows all their notes on the arrangement's bars: fix a
  bass line split over several clips in one go, or write a melody while you see the chords
  of another clip. Select, move, transpose, quantize, delete or run a clip tool across
  clips; one undo reverts the whole edit. A note dragged across the seam into the next open
  clip of its track moves into that clip. A strip under the ruler shows the open clips:
  click one to make it the active clip (its name, start, length and envelopes in the
  editor), or lock it as a dimmed reference that cannot be changed by accident. New notes go
  into the active clip. While the Clip tab is open it follows the selection in the
  arrangement.
- **Nota Vocoder** (nota-daw/nota#113): a new audio effect with two inputs. The track it
  sits on is the voice; drop it on a vocal and you hear a robot voice straight away, from an
  internal **Saw** (at a chosen **Pitch**). Switch the carrier to **Noise** for a whisper, or
  to **Track** and pick another track — a pad, a synth — to make it speak the words; mute
  that track and it keeps feeding the vocoder. 8–32 bands, **Formant** to make the voice
  smaller or larger, **Unvoiced** to keep consonants clear, **Hold** to freeze the bands, and
  a live graph of each band whose edges you drag to set the range. Seven presets (Robot
  choir, Talk box, Whisper…). Agents route a carrier track with `set_device_sidechain`.
- **Make the whole interface larger or smaller** (nota-daw/nota#38): **Settings → Appearance
  → Interface scale** offers 75, 100, 125, 150 and 200 %. The change applies at once to every
  window, menu, tooltip and dialog — text, buttons, knobs, track headers, device cards — and
  is kept for the next launch. Text stays sharp at every size. The timeline, piano roll and
  audio editor zoom as before, on top of the scale. Pick 125 % or more when the text is too
  small to read on a laptop screen, or 75 % to fit more tracks on a small one.
- **Nota tells you about updates wherever you are** (nota-daw/nota#58). It used to look for a
  new version only on the start screen, so it was easy to miss. Now:
  - It checks on every launch and once a day while it runs, and shows a new version in the
    status bar beside the version number: click it to **Update** or read the release notes.
    The download's progress and **Restart to update** show there too.
  - **Help → Check for updates…** (on macOS also in the **Nota** menu) checks right away and
    says so when you're up to date or GitHub can't be reached.
  - **Settings → Updates** can turn the automatic checks off, and shows the last check with a
    **Check now** button. Nothing downloads until you click Update.

### Changed
- **Release notes list every change and who made it**: from the next release on, What's New
  shows a release's summary, then **All changes**, the full Added / Changed / Fixed list with
  each item's commit, then the release's contributors. Links in What's New open in the
  browser. The GitHub release carries the same text; the news posts keep the summary and the
  contributors.
- **The clip editor ruler shows where the clip sits** (nota-daw/nota#275): with one MIDI or
  audio clip open, the ruler reads the clip's arrangement position — a clip at bar 9 starts
  at 9, not 1 — as a multi-clip selection already did. Unwarped audio clips read in bars too.
- **Detail panel tabs fit the track** (nota-daw/nota#247, nota-daw/nota#246): the **Pattern**
  tab shows only on a track with a Drum Rack instead of sitting greyed out everywhere else,
  and the panel can't be resized while **Devices** is shown, because the cards don't grow.
  **Clip** and **Pattern** stay resizable and keep the height you gave them.
- **Plug-in card: Open editor toggles** (nota-daw/nota#258): the button reads **Close
  editor** while the plug-in's window is open and closes it on click. If the window can't
  be opened, the status bar says so instead of nothing happening.
- **Convert melody and harmony need the AI model** (nota-daw/nota#233): without the model the
  clip's **Convert** menu no longer offers them (they used to fall back to a much worse
  converter without saying so). It offers to download the model instead. Drums and Slice
  are unchanged.
- **Platform names for "Reveal in Finder"** (nota-daw/nota#235): the browser menus say **Show
  in Explorer** on Windows and **Show in file manager** on Linux.
- **The audio clip editor says why nothing snaps with Warp off** (nota-daw/nota#269): an
  unwarped clip has no beat grid, and the hint line under the wave now says to turn on Warp.
- **The mixer fader no longer jumps to where you click**; drag it like any other control.
  Double-click still resets knobs, faders and sliders to their default.
- **Context menus, redesigned**: every right-click menu in the app now follows the Studio
  look and one order. A menu for a track, clip, device, scene, pad or version starts with
  its name, colour and type; commands come in the same groups everywhere, with Copy, Cut,
  Paste and Duplicate always together and Delete last, in red. Icons are calm grey,
  shortcuts read the Mac way (⌘G, not ⌘+G), a chosen option is ticked, and a submenu shows
  its current value (Record input **Ext**, MIDI from **None**). The track menu sets the
  **colour** (all 27 shades and Auto) and the **height** (Compact · Standard · Large;
  Option-click for every track) in one click, without submenus. **Live freeze** is a switch
  that shows whether the track is live-frozen; switch it off to unfreeze.
- **Performance gate for engine changes**: every pull request that touches the engine is
  compared with its base branch on the same machine. Each built-in instrument and effect,
  busy mixes of 1 to 32 tracks, and sparse and silent sessions are rendered with both, and
  the change fails if any of them does more than 1% more work (CPU instructions, counted by
  Valgrind, so the result does not depend on how busy the CI machine is) or takes more than
  15% longer (timed back to back, re-checked before failing). An idle engine
  must also stay under 5% CPU on macOS, Windows and Linux. Run it locally with
  `scripts/perf-gate.sh develop` (Linux).

### Fixed
- **The other built-in devices use as little CPU as before the engine rebuild too**:
  Nota Delay, Flanger, Chorus, Phaser, Reverb, Crush, Utility, Strata and Compressor, and
  every built-in instrument (Keys most of all), had become 2–30 % heavier. Their
  per-sample helpers run inline again, and the peaks that decide when a device may sleep
  are measured once per block instead of on every sample. The sound is unchanged.
- **Cutting a time range takes its automation with it**: ⌘X on a range left the volume,
  pan and effect automation inside it behind, so the pasted copy came on top of points
  that still played at the old place. The cut now removes them in the same undo step.
- **A stopped playhead no longer hides the handles under it in the audio clip editor**:
  dragging a warp marker, a trim bracket or an envelope point that sat under the playhead
  moved the playhead instead. The handle now wins; the ruler still seeks.
- **Nota Prism, Nota EQ-8 and Nota Auto Filter use as little CPU as before the engine
  rebuild**: Prism and EQ-8 had become up to twice as heavy, Auto Filter about 40 %
  heavier, with the same sound. The shared filter core runs inline again and EQ-8 runs all
  its bands per sample; the output is unchanged to well below the last bit of 16-bit audio.
- **The audio clip editor shows the playhead while stopped** (nota-daw/nota#277): whenever
  the song position is inside the clip, as the piano roll does.
- **⌘1–⌘5 change a grid you can see** (nota-daw/nota#114): after a click in the audio clip
  editor while its view follows no grid (ADSR, or an unwarped clip), the grid shortcuts act
  on the arrangement instead of silently changing the clip editor's.
- **Copy, cut and paste a time range; paste onto another track** (nota-daw/nota#281): with
  a time range selected (⇧-drag), ⌘C / ⌘X copy or cut the covered part of every selected
  track, cut at the range edges, and the range's right-click menu has **Copy**, **Cut** and
  **Duplicate**. A pasted range keeps its distance from the range start and replaces what it
  lands on. ⌘V now pastes onto the track you clicked last, so copy a clip, click another
  track and ⌘V to put the copy there. Without that click it lands on its own track, as before.
- **Context menus are never cut off at the sides**: a menu whose longest item had no shortcut
  (the track menu of a live-frozen track, with *Flatten (remove source)*) could open a little
  too narrow, clipping every row on both sides. Every menu and submenu now opens at its full
  width.
- **Chorus, Flanger, Lens and Phaser go into rack chains** (nota-daw/nota#203): they can be
  dropped onto an Instrument Rack or Audio Effect Rack chain and are listed in its add-device
  menu, like every other built-in audio effect.
- **Space and Delete work again after editing a warp marker's BPM** (nota-daw/nota#141): Enter
  or Esc in the inline BPM field hands the keyboard back to the app.
- **An effect with no track to land on starts its own audio track** (nota-daw/nota#68):
  double-clicking an audio effect in the browser with no track selected and no instrument
  track used to do nothing but a status-bar line. A MIDI effect says it needs an instrument
  track.
- **Replacing a Drum Rack pad's sample keeps the pad's mix** (nota-daw/nota#237): a sample
  dropped onto an occupied pad now swaps only the sound. Level, pan, mute and solo, sends,
  choke and the pad's effects stay; the Sampler keeps its tune and envelope, while start, end
  and the loop window start fresh for the new sample.
- **Resizing a track no longer re-arms it** (nota-daw/nota#255): after you disarmed a track (or
  changed its mute or solo), changing its height brought the old state back.
- **Buttons no longer have a lighter top edge** (nota-daw/nota#231): the raised highlight sits
  inside the border instead of over its top line, most visible in Studio Light.
- **Export and freeze use every core again**: since the engine's idle-CPU fix they rendered
  on one thread, up to 4x slower. On macOS the engine also no longer wakes every render
  thread when a block needs only a few, and a session that overloads one core no longer
  drops out every two seconds while it plays.
- **Plug-in scans finish, and large plug-in folders scan in minutes** (nota-daw/nota#220): the
  30-second limit per plug-in never took effect, so one plug-in that froze while being probed —
  or on unload, after it had already answered — left "Scanning…" up for good, and nothing found
  was saved. Now a stuck plug-in is stopped after 30 seconds and retried once on its own, with
  two minutes to load; plug-ins are probed four at a time; the scan shows how far it is
  ("Scanning plugins · 312 of 1,000"); what it found is saved as it goes, so a scan cut short
  resumes; plug-ins that fail to load are remembered and skipped until they change (Rescan
  plugins retries them); a Get Plug-ins install scans only its own folder; and each scan writes
  `logs/plugin-scan.log` in Nota's data folder, naming every plug-in probed and how it went.
  macOS and Linux: parallel scans no longer lose a plug-in's answer to a file descriptor closed
  twice by the process helper.
- **⌘D in the piano roll no longer piles copies at the clip's end** when the selection is
  longer than the room left after it: copies continue into the next open clip of the track,
  and those with no clip to land in are left out.
- **New project and Open ask before discarding unsaved changes** (nota-daw/nota#215): File →
  New, File → Open and opening a project from the browser now offer Save / Don't save /
  Cancel, like quitting does; Cancel keeps the current project. The detail panel also closes
  cleanly on the switch instead of leaving an empty band, and a popped-out detail window
  shows the new project's devices.
- Duplicating a track keeps each effect's sidechain source and tap; the compressor's key
  was dropped on the copy.
- A sidechain source keeps feeding its key when it is muted or another track is soloed (the
  pre tap, like a console's pre-fader send): ducking against a muted kick, or a vocoder under
  a muted vocal, no longer goes quiet. A deleted source now counts as no key at all.
- **macOS: About Nota and Settings… sit directly in the Nota app menu** (nota-daw/nota#160):
  they used to hide inside an extra **Nota ›** submenu. The bold **Nota** menu now opens
  with About Nota, then Settings… (⌘,), then Services, Hide and Quit, as in other Mac apps.
- **macOS: Audio Unit plug-ins no longer waste work on every audio block**: since 0.52.1 Nota
  handed each AU 31 audio channels instead of the two it was set up for, so the plug-in
  copied the extra channels every block and grabbed memory on the audio thread on the first
  one. In debug builds this printed a JUCE assertion per block and caused dropouts. AUs now get
  exactly their own channels; VST3 plug-ins keep the extra headroom that stops them crashing
  when they change their inputs or outputs.
- **Heavy Aurora arrangements no longer stutter**: dense presets like Super Saw render
  about 2.5× faster with bit-identical sound — block-constant unison, chorus and pitch
  math is hoisted out of the per-sample loop. The `aurora-supersaw-2x` benchmark scenario
  and the Aurora null-test gate in the smoke test cover the change.

## [0.56.1] — 2026-10-19

### Added
- **Nota Volt does what Nota Bass and Nota Synth did** (nota-daw/nota#195): each oscillator
  has a **Shape** knob that morphs its wave toward the next one (sine → triangle → saw →
  square) and a **Pulse Width** for the square; a **Drive** in front of both filters and one on
  the output; a **Unison** choice of 1 / 2 / 4 / 7 voices, where 2 to 7 stack detuned copies of
  each oscillator and **Spread** pans them across the stereo field; **Poly / Mono / Legato**,
  where Mono falls back to the key you are still holding when you let go of the top one; and
  **Wheel → LFO**, which opens each filter's LFO onto its cutoff as you raise the mod wheel.
  The 49 Nota Synth and Nota Bass factory presets are now Volt presets too, in Volt's folders
  (Bass's in Sub Bass, Analog Bass, Acid, Growl & Wobble and Electric Bass). A Volt patch you
  already have sounds the same, except that in Mono a note played while the last one is
  fading out now starts afresh instead of fading with it.
- **Hear notes while you edit them in the piano roll** (nota-daw/nota#46): with the new
  speaker switch in the clip editor's header on (it is by default), a note sounds on the
  track's instrument while you place it, click it or drag it, and re-sounds at each new pitch
  as you drag. The switch is remembered. Nothing is auditioned while a take is recording.
- **Play the piano roll's keys** (nota-daw/nota#47): click a key on the left of the piano roll
  to play it on the track's instrument, ⇧-drag down the keys to glide through them, and
  ⌘-click (Ctrl-click) a key to select every note of that pitch (⇧ adds to the selection).
  Dragging up or down on the keys still zooms the rows.
- **Pause** (nota-daw/nota#51): ⇧Space (and *Play / pause* in the Transport menu and the
  command palette) stops with the playhead left where it is, and the next Play carries on from
  there. Space still stops and goes back to where playback started.
- **Show playhead** (nota-daw/nota#105): P (and View ▸ Show playhead) scrolls the Arrangement to
  the playhead without moving it, the zoom or the selection — only when it is off screen, and
  with what comes next in view. When the playhead is off screen an arrow at that end of the
  ruler points to it; a click on the arrow does the same. Follow now pauses when you scroll
  away during playback, instead of snapping back: the Follow button turns to an outline, and
  P, a click on the button or the next Play picks it up again. Follow no longer scrolls the
  lanes under a clip drag, trim or selection in progress.
- **Resize, move and clear the loop region** (nota-daw/nota#125): drag either end of the loop
  brace in the ruler to move just that end (a sideways cursor and a brighter edge show where
  to grab), drag the brace itself to move the whole region, with ⌥ to leave the grid. The
  start, end and length show while you drag. Right-click the ruler to turn the loop on or off,
  loop the selection or **Clear loop region**, which forgets the region (turning the loop off
  keeps it). Clips, notes and automation are never touched.
- **The sustain pedal on every built-in instrument** (nota-daw/nota#99): with the pedal down,
  released keys keep sounding on Synth, Sampler, Volt, Bass, Flux, Grain, Operator,
  Wavetable, Physical, Pentad, Consort, Monolith and Pendulum (and on an Instrument Rack's
  chains) until the pedal comes up; striking a held key again restarts it. It works for a
  keyboard's pedal and for a pedal recorded or drawn in a clip. Keys, Mosaic and plug-ins keep
  their own pedal handling, and drums (Drum Rack, Rhythm) ignore it.
- **Move the playhead from the clip editor** (nota-daw/nota#50): click the piano roll's ruler
  to put the playhead there, or drag along it to scrub (snapped to the grid); while playing,
  playback carries on from the new spot. The piano roll now shows the playhead when stopped
  too, where playback will start.
- **New notes take the last note's length and velocity** (nota-daw/nota#44): a note drawn in
  the piano roll gets the length and velocity of the note you last clicked, moved, resized or
  changed the velocity of, so a run of quarter notes on a 1/16 grid is one length change and
  then double-clicks. Before you touch a note it is one grid step at velocity 0.8, as before.
- **Release notes from the status bar** (nota-daw/nota#127): the version number at the
  bottom right of the main window, next to the sample rate, is now a button: click it to
  open What's New for the installed version (it never starts an update). Escape closes What's
  New. The status bar now always shows the app version; before, it showed nothing at launch
  and the engine's version after an audio device change.
- **Back to Init from any preset** (nota-daw/nota#57): the preset list on a built-in
  instrument or effect card (and its right-click Preset menu) now starts with **Init**,
  which puts every parameter back to its default, as on a freshly added device. The card
  size and a loaded sample stay. ‹ › step through Init too: past the last preset comes Init,
  then the first again. Devices whose factory list already has its own "Init" preset keep
  just that one.
- **Fold a device into a narrow strip** (nota-daw/nota#147): double-click a device's header
  (or choose Fold in its right-click menu) and the card collapses into a 28 px strip with its
  name, rotated, and its on/off switch, so a long chain fits the Devices panel. Double-click
  the strip to open it again. A folded device still selects, drags to a new slot and opens its
  menu; it works for audio effects, MIDI effects, plug-ins and the instrument. The fold is
  saved with the project (format v23) and follows the device when it is moved or its
  deletion is undone.
- **An on/off switch on instrument cards** (nota-daw/nota#148): every instrument in the
  Devices panel (built-in synths and samplers, Instrument and Drum Racks, hosted plug-ins)
  now has the same switch as the effects. Off silences the instrument without muting the
  track or deleting anything: it fades out over a few milliseconds and then uses no CPU,
  while the MIDI effects before it and the audio effects after it keep their settings (a
  reverb tail rings out). Back on, it plays from the next note. The switch is saved with
  the project and kept when the track is duplicated; the AI assistant reaches it through
  `set_device_bypass` with device index -1.
- **Double-click the loop brace to turn the loop off and on** (nota-daw/nota#59): in the
  arrangement ruler, a double-click on the loop region switches looping off without losing
  the region. It stays in the ruler in grey, and another double-click turns it back on. A
  double-click elsewhere on the ruler still moves the playhead.
- **Close the start screen with Esc or a click outside it** (nota-daw/nota#67): either one
  closes it like its close button and keeps the current project. While Settings or What's New
  is open from the start screen, a click outside goes back to that dialog instead.
- **Piano roll vertical zoom** (nota-daw/nota#43): make rows taller to hit notes precisely,
  or shorter to see the whole keyboard (6–36 px; at the smallest, all 88 keys fit in about
  530 px). Zoom with ⌘⌥ + wheel (Ctrl + Alt on Windows and Linux), by dragging on the keys
  (down taller, up shorter), or with ⌥ + pinch on a trackpad. The pitch under the pointer
  stays put. **Fit to notes** (⇧F, the "Fit" button in the clip editor header, or the
  command palette) zooms and scrolls so every note of the clip is in view. Each clip
  remembers its own zoom.
- **Record the sustain pedal, the wheels and any CC** (nota-daw/nota#69): recording MIDI now
  keeps the sustain pedal, the pitch wheel, the mod wheel, channel pressure and every other
  controller (expression, breath, CC74…) with the notes, and the clip plays them back to the
  instrument. Starting playback in the middle of a clip first sets each controller to where
  the clip has it (the pedal is already down), and when a clip ends or you stop, its pedal is
  released and the wheel centred, so no note hangs. A pedal already down when you press Record
  is in the take from its start. In loop recording, a pass replaces a controller only where
  you moved it: re-record just the pedal on the next pass and the notes stay. Controllers
  travel with the clip when you move, copy, split, trim or consolidate it, and are saved with
  the project. Polyphonic aftertouch from an ordinary keyboard is kept as each note's
  pressure. MCP: `get_clip_controllers`, `set_clip_controller`.
- **Double-click an instrument to swap the selected track's** (nota-daw/nota#145): with a
  MIDI / instrument track selected, double-clicking an instrument in the browser replaces
  that track's instrument and keeps its clips and effects, so you can try instruments on a
  part one after another (each swap is one undo step). With no track selected, an audio
  track, or a rack selected, it starts a new track as before; ⌥ + double-click (Alt on
  Windows and Linux) always starts a new track.

### Changed
- **Engine internals rebuilt as modular C++20 DSP (no audible change):** every
  built-in device is now a `.h`/`.cpp` pair in its family folder —
  `devices/effects/` (25 audio effects), `devices/instruments/` (18 instruments),
  `devices/midi_fx/` (6 MIDI effects), `devices/racks/` (4 racks) — on top of
  shared `dsp/{core,math,primitives,poly}/` blocks (filters, delay, oscillators,
  envelopes, oversampling, convolution, voices) and engine model classes moved
  to `src/engine/`. Plugin scanning is separated from hosting
  (`pluginhost/scanner/` + `nota_pluginscanner`, out-of-process
  `nota-scanworker`). Rendering dispatches Pass 1 leaf tracks across cores via a
  lock-free thread pool with SIMD mixer summing, and each device sleeps its own
  silent blocks via `hasTail`/`isIdle`/`wake`. Sounds identical; a single device
  edit now recompiles one translation unit.
- **What's New shows the release notes**: the window now shows each version's curated release
  notes, the same text as its GitHub release, instead of the raw working log from this file.
  A version without release notes (older ones, and builds between releases) still shows its
  changelog section.

### Fixed
- **Aurora: every unison voice goes through the filters** (nota-daw/nota#193): with two or
  more unison voices and any Spread, the stereo part of the stack used to skip the source
  routing and both filters, so a plucked or filtered patch kept a bright, unfiltered layer
  that ignored the cutoff, the filter envelope and its modulation. Now the whole stack is
  routed and filtered the same way, so a pluck closes down with unison just as it does with
  one voice.
- **Linux: the AppImage runs on RHEL-class distros** (nota-daw/nota#82): Linux releases are
  now built against a glibc 2.28 baseline (AlmaLinux 8 container) instead of the build
  machine's glibc 2.39, so the AppImage starts on RHEL/Alma/Rocky 8 and 9, Debian 10+ and
  every distro with glibc ≥ 2.28. CI now rejects any shipped binary that would need a newer
  glibc or libstdc++.
- **Drum Rack crash while loading a kit** (nota-daw/nota#177): building a Drum Rack kit (or
  any burst of rack edits) while audio was running could crash the audio engine with a
  use-after-free in the rack's render (seen on macOS). A rack keeps every replaced chain
  layout alive until the audio thread has finished two more blocks, instead of only the last
  16 edits; the Instrument Rack, Audio Effect Rack and Rhythm's voice effects get the same fix.
- **Horizontal sliders drag sideways** (nota-daw/nota#115): every horizontal slider on the
  devices (ADSR, mix, depth…) now follows a left/right drag, with the handle under the
  pointer, instead of only responding to an up/down drag. Vertical dragging still works,
  Shift is still fine, and a click still never jumps the value.
- **Session recording counts in** (nota-daw/nota#158): recording into a Session slot (or a
  scene) with the transport stopped now plays the metronome count-in first, with the slot
  blinking "Rec in…", and the take starts when it ends. A note you start during the count-in
  and still hold when the take begins is kept, from the take's start. Stop cancels the
  count-in and leaves the slot empty, with no undo step. With the transport already
  running, nothing changes: the take starts on the launch quantization.
- **No more benign IBus errors in the system log on Linux** (nota-daw/nota#36): with the
  IBus input method (Linux Mint with Cinnamon, some Ubuntu and Fedora setups), the system
  log filled up with `[IME] Error while destroying the context` entries — a harmless D-Bus
  quirk in how Avalonia disposes its input contexts, repeated for every popup and tooltip.
  Those known-harmless messages are now filtered out; every other error still reaches the
  log unchanged.
- **A tempo set over MCP shows in the transport bar and is saved**: `set_tempo` (and
  anything driving it, such as a hardware controller) changed the tempo you hear, but the
  BPM field kept the old number, and saving, autosave and export used that stale tempo, so
  a reopened project came back at the wrong speed. The transport bar now follows the
  engine's tempo, and dragging the field never snaps back while the engine catches up.
- **Un-warped audio clips follow the tempo as you change it**: an un-warped clip keeps its
  length in seconds, so a new tempo makes it longer or shorter in bars. Changing the tempo
  in the transport bar now shows that at once, while you drag, so a clip can be lined up
  with a bar line. Before, the arrangement kept drawing each clip at its old width until
  some other edit redrew it.
- **Send faders stay in step everywhere** (nota-daw/nota#138): turning a Send knob on a
  track's Sends card in the Devices panel now moves that send's fader in the Session mixer
  and the Mixer window at once, and the other way round. Automation of a send shows on all
  three too. Before, the other controls kept the old value until the view was rebuilt.
- **The clip editor shows the playhead of a playing Session clip** (nota-daw/nota#137):
  open a launched slot and the piano roll's cursor, or the Drum Rack step grid's lit
  column, now follows the slot as it loops. Before, only Arrangement clips showed one.
- **Notes no longer cut off at the loop seam** (nota-daw/nota#29): when the loop jumps
  back to its start, a key you're holding keeps sounding and release tails (pads, strings)
  ring out. Before, every voice was cut at the seam. A clip note running past the loop end
  now releases there, and an arpeggiator keeps its pattern and held keys going across the
  seam instead of starting over. Recording in a loop, a note held across the seam is stored
  as two notes, one up to the loop end and one from the loop start. Before, it was saved
  as a short blip.
- **Undo covers device knobs** (nota-daw/nota#30): turning a knob, flipping a switch or
  typing a value on an effect, a MIDI effect, an instrument or a plug-in is now one undo
  step, in order with note and clip edits — before, ⌘Z skipped it and undid the edit before.
  A drag is one step; so is an A/B switch, a MIDI controller movement (ended by a one-second
  pause), a touch on Nota Remote's macro knobs or XY pad, and each MCP tool call.
- **Undo covers arrangement sections** (nota-daw/nota#64): creating, renaming, moving,
  resizing, duplicating and deleting a section are each one undo step. Sections are now
  stored in the project file; a project saved by an earlier version keeps its sections and
  moves them into the project file on the next save.
- **Transport tooltips name their real shortcuts** (nota-daw/nota#10): Play (Space),
  Stop (Return), Record (⌘R) and the metronome (⌘M) now show their keys. The metronome tip
  said a bare M, which does nothing. On Windows and Linux the tips spell Ctrl instead of ⌘.
- **The Shortcuts filter searches group titles and each word** (nota-daw/nota#40): in
  Settings → Shortcuts, `keyboard` now finds the whole "Play notes (computer keyboard)"
  group, and a query of several words (`play keyboard`, `loop record`) matches rows that
  contain every word, in any order.
- **Modular: the Math node's Gain uses its whole range** (nota-daw/nota#92): Gain now goes
  up to 2.00 as the knob shows. Before, anything above 1.00 was cut back to 1.00 and the
  knob snapped back.
- **Export audio: Custom range, and Loop exports the real loop** (nota-daw/nota#102): pick
  **Custom** and type a start and an end as bar.beat (`5.1`, or `5.2.3` to the sixteenth,
  counted from 1 as in the transport; the export stops at the end, so `1` to `5` is four bars);
  the readout shows both ends and the length, and Export waits until the end comes after
  the start. **Loop** now exports the transport's loop region wherever it is. Before, it
  always bounced bars 1–5, and exporting reset the loop region to bars 1–5. MCP:
  `export_master` and `export_stems` take a `startBeat`.
- **The browser preview follows Appearance → Waveform** (nota-daw/nota#107): with Solid
  chosen, the sample player under the browser draws a continuous waveform too, and
  switching the setting redraws a preview that is already showing.
- **The Clip editor keeps its height** (nota-daw/nota#53): clicking clips no longer makes
  the panel at the bottom a little shorter each time at display scaling such as 150 % or
  175 %. The height you drag it to is kept.
- **Stop also stops Session clips** (nota-daw/nota#139): the transport's Stop (Return, or
  Space while playing) now stops the clips launched in the Session view right away, as Stop
  all clips does. Before, they stayed launched and started again on the next Play.
- **Undo brings a removed device back where you can see it** (nota-daw/nota#109): removing a
  device and pressing Undo now shows it again in the Devices panel for the track the panel
  is showing (the Master, a track other than the selected one), and in Modular. Before, the
  device came back in the engine but the panel kept the old chain until you clicked away.
  Undo and Redo also restore the delay compensation a look-ahead device adds, so the other
  tracks line up again. Devices inside a rack still aren't covered by undo.
- **A Session take shows its notes when recording stops** (nota-daw/nota#156): stopping a
  Session recording with the transport's Stop (or when the take ends on its own) now draws
  the recorded clip and its notes in the slot right away, and in the piano roll if the slot
  is open there. Before, the slot looked empty until you switched views.
- **Mosaic: back to Init** (nota-daw/nota#165): choosing **Init** in a Nota Mosaic card's
  preset list now empties the instrument, as on a freshly added Mosaic: no samples, every
  parameter at its default. Before, Init reset the parameters but kept the multisample, so
  the list jumped back to the preset's name.
- **No crash when a panel moves between windows** (nota-daw/nota#164): opening the command
  palette (⌘⇧P / Ctrl+Shift+P) from the Mixer window or a popped-out panel after using it in
  the main window, opening or closing the Mixer, or popping the Devices or Clip panel out and
  back, no longer crashes the app with "Attempt to call InvalidateArrange on wrong
  LayoutManager".

### Added
- **Loop recording: Overdub or Replace** (nota-daw/nota#29): when you record MIDI in a loop,
  choose whether each pass adds to the take (**Overdub**, as before) or replaces it
  (**Replace**). In Replace mode, the first note you play on a new pass clears the earlier
  passes, so playing a phrase again until it's right leaves only the latest take instead of
  stacked copies. A pass you don't play on keeps the take, and notes that were already in the
  clip stay. Switch with the Overdub / Replace cell next to Loop in the transport,
  ⌘⇧R / Ctrl+Shift+R, or the Transport menu. A switch applies from the next pass, and Nota
  remembers your choice. MCP: `set_loop_record_mode`, and `get_transport` reports the mode.
- **MCP `list_sections` and `set_sections`**: read and replace the arrangement's sections.
- **See MIDI notes while you record** (nota-daw/nota#56): a note now shows up in the take
  the moment the key goes down and grows with the playhead while the key is held, instead
  of appearing only on release. A new note fades in from the accent colour. Works in the
  arrangement, in a Session slot being recorded, and in the piano roll when it shows the
  take, for keyboard and MIDI input and for MIDI routed in from another track.

### Changed
- **Nota Volt is the default instrument; Nota Bass and Nota Synth leave the browser**
  (nota-daw/nota#195): a new instrument track, a new project, an imported MIDI file, an
  audio-to-MIDI conversion and a new Instrument Rack now start on Nota Volt. Nota Bass and
  Nota Synth are no longer offered in the browser, the command palette, the rack and Drum Rack
  menus or MCP's `list_instrument_kinds`, since Volt now covers both. Projects and presets that
  use them still open, play and show their own card.
- **Hosted plug-ins get every MIDI controller** (nota-daw/nota#69): the mod wheel and any
  other CC from your keyboard now reach a plug-in instrument (before, only the wheel, pressure,
  CC74 and the sustain pedal did), and the sustain pedal arrives with its real value, so a
  piano plug-in can half-pedal. Built-in synths with a Mod Wheel control (Bass, Monolith,
  Volt, Aurora, Operator, Pentad, Consort) follow the keyboard's mod wheel.
- **Notes played on the count-in are recorded:** a pickup played during the count-in, or a
  key already held when recording starts, now lands in the take where it actually started.
  The take's clip begins earlier to include it. If the take starts at 1.1, the clip still
  starts there, and the part of the note before 1.1 is kept: extend the clip's left edge
  after moving it to hear it.

## [0.55.1] — 2026-10-15

### Added
- **Resizable tracks in the arrangement** (nota-daw/nota#52): drag the bottom edge of a
  track — in its header or its lane — to make it taller or shorter (30 to 256 px; it
  snaps lightly to the Compact, Standard and Large sizes). Drag with several tracks
  selected to resize them all together, hold **Alt** (**Option** on macOS) to resize every
  track at once, and double-click the edge to go back to the standard height. The track's
  context menu has **Track height** with the three sizes for the selection or for all
  tracks. Clips, waveforms and automation grow with the row.
- **Track headers that fit their height:** a short track shows its name and mute, solo
  and record-arm on one line; a standard one looks as before; a tall one gives the input
  or MIDI source, the volume fader and the pan a row each.
- **Resizable track list:** drag the seam between the track headers and the lanes to
  widen or narrow the header column (160 to 480 px); double-click it to reset. Track
  heights and the column width are saved with the project.
- **Colour themes:** Preferences → Appearance now offers colour themes — Studio Dark,
  Studio Light, and **Ember Graphite** / **Ember Paper**, the warm browns and brass of
  Nota's earlier look, on the new layout. Choose **Dark**, **Light** or **Follow system**,
  then a theme: each is a card showing a miniature Nota window in its own colours, and
  picking one recolours every window at once. Themes change colours only, and each gives the track
  colours its own shades — your projects are untouched.
- **Follow system, with a theme for each mode:** choose a theme for when your computer is
  in dark mode and one for light mode, and Nota switches between them with the OS.
- **Category chips in the browser:** the Instruments, Audio effects and MIDI effects tabs
  have a row of category chips above the list — Synths, Drums, Samplers…; EQ & filter,
  Dynamics, Reverb & delay, Modulation…; Generate and Shape. Click one to see only that
  kind of device, and click it again to see everything. Each tab remembers its pick while
  you switch tabs, and the chips combine with search, Favorites and tags. Installed
  plug-ins join the same categories from the category they report (anything unrecognised
  under Other). "Category chips" in the ⋮ menu hides the row.

### Changed
- **A new look, Studio:** your music carries the colour now, and the interface steps back
  — neutral greys with one orange accent. The panels — browser, arrangement, detail panel
  — now sit edge to edge on thin seams instead of floating as rounded islands, and the
  transport is a slimmer, flat row with its readouts set in small wells ("120.00 BPM",
  "1/4 Grid"). Orange now means only "playing, selected or switched on": knob arcs, faders
  and device graphs are neutral at rest and light up while you hover or drag them; a
  toggled-on button fills solid orange. Mute fills amber, solo blue and record-arm red.
  Labels are in sentence case instead of spaced capitals, corners are nearly square, and
  clips in the arrangement are drawn in their full track colour with a darker title band.
  Studio Light follows the same system in light greys (see *Colour themes* above; your
  Dark / Light / System choice carries over). Every feature, shortcut and menu stays where
  it was, and projects open unchanged (track colours keep their place in the new palette).
- **Nota Remote matches Nota:** the phone now wears the same colour theme as the
  computer, and switches with it — pick another theme in Preferences → Appearance, or let
  Follow system flip it, and the phone follows within a moment, without reloading or
  cutting a held note. Under the phone's own **Follow phone** setting (⋯ → Theme) it wears
  your In dark mode / In light mode themes as the phone itself turns dark or light. The
  phone's screens take the Studio look too: neutral greys, orange only for what is playing,
  held or switched on, mute amber, solo blue and arm red, sentence-case labels and nearly
  square corners. A phone that has connected before opens straight in its last theme.
- **View switcher as icons:** Arrangement, Session and Modular are now three small icon
  keys in the transport instead of words, freeing about 140 px. Hover one for its name.
  Every icon in the app now comes from one set, drawn at one line weight.
- **Calmer device cards:** sections inside a card are no longer boxes — they sit on the
  card and a thin line divides neighbours, with every control where it was. Every card,
  including the Instrument Rack, the generic instrument card and Sends, has the same
  header: name, presets, badges, then the power switch, each in the same place, so presets
  and power switches line up down a chain.
- **A mixer window that fits:** in the Strips view the Mixer window is as wide as its
  channel strips (up to the screen width) and resizes as you add or remove tracks — no
  more empty space beside the master. Escape closes it, and cancels Export.
- **One labelling voice:** menus, the command palette, window titles, the Session view,
  Preferences and the mixer use sentence case throughout ("Save as…", "Export audio",
  "Recent") instead of a mix of capitals and Title Case.
- **A quieter browser list:** built-in devices are listed by their short name ("Aurora",
  not "Nota Aurora" — searching either still finds it), and the type on the right is a
  shade quieter.
- **A slimmer "add device" target:** the end of a device chain is a narrow "+" instead of
  a large dashed tile; the dashed outline appears only while you drag a device over the
  chain.

### Fixed
- **One settings folder on Linux:** Nota kept its files in two folders, `~/.config/nota`
  and `~/.config/Nota`; the audio and MIDI device choice and the plugin list went to the
  second. Everything now lives in `~/.config/nota` (or `$XDG_CONFIG_HOME/nota`), and on the
  first launch Nota moves the files over from `~/.config/Nota` — nothing to set up again.
- **Popping out the piano roll no longer crashes on Linux:** opening Devices / Clip in its
  own window could close Nota at once on Linux ("Attempt to call InvalidateArrange on wrong
  LayoutManager"). The editor's pending layout in the main window is now finished before it
  moves to the new window, and the same on the way back.
- **The transport meter says what it measures:** it read "CPU" but showed only the audio
  engine's load, so it sat far below the system monitor. It is now labelled **DSP** — the
  share of each audio buffer the engine needs, which is what causes dropouts — and its
  tooltip adds the CPU used by the whole Nota process over the last few seconds, in the
  same scale as your system monitor (Windows: of all CPUs; macOS and Linux: of one core).
  Instrument cards that showed the engine load now say DSP too.
- **Less CPU while idle:** Nota no longer redraws its meters, playhead and CPU read-out
  ~30 times a second when nothing on them has changed. It skips them entirely while the
  window is minimized, and on Linux the plug-in message pump slows down when no plug-in
  needs it. Most noticeable on Linux, where Nota used much more CPU than other DAWs.
- **New tracks scroll into view:** a track added to a full arrangement was drawn under the
  pinned Return and Master rows. The arrangement now scrolls to show it, and the pinned
  rows sit on a line of their own.
- **The Session toolbar fits small windows:** controls no longer run off the edge — when
  space runs out, the least-used ones move into a "⋯" menu. The inspector is narrower and
  can be hidden with the new Inspector key (the sidebar icon); Nota remembers your choice.
- **Modular lists your tracks on open:** opening Modular after loading a project showed an
  empty track list. It now lists the tracks and opens on the first one, and an empty
  project says "No tracks yet".

## [0.53.1] — 2026-10-15

### Added
- **Note length and velocity from the keyboard:** in the piano roll, **⇧← / ⇧→** shorten
  or lengthen every selected note by one grid step (starts stay put), and **⌥↑ / ⌥↓**
  raise or lower their velocity by 10 — **⌥⇧↑ / ⌥⇧↓** by 1. Each press is one undo step.
- **Stereo pan law:** panning a stereo track or return now moves its whole image instead
  of dropping a channel — at full left, both channels play from the left speaker. Mono
  material and centred tracks sound exactly as before. New projects use it; the Mixer
  footer shows the project's **PAN LAW** (Stereo / Balance) and switches it during
  playback without a click, as one undo step. Group strips are marked **BAL**: groups keep
  their balance so grouping stays level-transparent.
- **Undo for volume and pan:** fader, pan and master-volume moves can now be undone and
  redone (**⌘Z** / **⌘⇧Z**) — from the Mixer, the track headers, the Return and Master
  rows, the Session mixer, the transport's **MST**, Nota Remote, a MIDI controller and the
  AI assistant. One move is one step, in the same history as every other edit; a reset or a
  typed dB value is a step too, and a MIDI controller's movement ends after a 1 s pause.
  While recording automation, the recorded lane and the value undo together. Automation
  playback, opening a project and freezing never add steps.
- **Stereo Map:** the Mixer window has a new **Stereo Map** view (switch it in the window's
  title bar). Every track, return and the master is a dot at its pan and fader, with a cloud
  showing where its sound really is, how wide it is and how loud — a mono sound draws a narrow
  cloud on its dot, a wide pad spans the map — plus the master's phase correlation. Drag a dot
  to set pan and volume together (one undo step), double-click to centre it, ⌥ double-click
  for 0 dB; hover for the numbers; click to select the track.

### Changed
- **Existing projects keep the Balance pan law** and sound exactly as before; the Mixer
  marks them **Older project** until you switch them to Stereo. Projects are saved in
  format v21 — earlier Nota versions can't open them.
- **Notes replace the notes they land on:** a note moved, stretched, drawn or pasted onto
  a note of the same pitch no longer stacks on top of it. The note underneath is cut where
  the new one starts, or removed if its start is covered. This happens when you let the
  selection go (click elsewhere, Esc, switch clips, save); until then the notes underneath
  stay whole and the part that will go is drawn faint with a dashed edge.
- **⌘V in the piano roll always pastes on top of the copied notes,** selected, whatever the
  transport is doing — then move the copy off with the arrows or the mouse. Previously
  paste jumped to the playback cursor while the song played.

### Fixed
- **Multi-output plug-ins no longer crash Nota when added:** Nota switched off a plug-in's
  extra outputs, and some instruments (Vienna Synchron Pianos on Windows) still wrote to them
  and crashed on the first block. Every output is now on; Nota plays the main stereo pair.
- **No crash when audio restarts with plug-ins loaded:** after an export, a track freeze or
  Apply in Preferences → Audio, Nota could play a few blocks while it was still getting the
  project's plug-ins and devices ready for the audio device, which could crash inside a
  plug-in. Audio now stays silent until everything is ready.
- **Return tracks can be deleted in the arrangement:** the Return row's context menu has
  Delete track, and Delete / Backspace removes a selected Return, in one undo step. The
  Returns that stay keep sounding, and every track's sends stay on the same Returns.
- **Plug-ins work on Linux:** VST3 plug-ins (including those from Get Plug-ins) play sound
  again, and their windows draw their interface and close with the close button. Before,
  they stayed silent behind a black window that only closed when Nota quit.

## [0.52.1] — 2026-10-13

### Added
- **Full screen without the title bar:** switching the window to full screen hides the
  title bar and its separator — the workspace fills the screen edge to edge, and the bar
  comes back when you leave full screen. The window stays as it was in normal and
  maximized states. On Windows and Linux a new **View → Toggle Full Screen** command
  (shortcut **F11**) enters and leaves full screen; on macOS the green button does it.
- **Adaptive snap grid:** the arrangement and the piano roll now snap to the grid you see.
  In **Auto** (the new default) the step follows the zoom — zoom in for eighths and
  sixteenths, zoom out and clips move by whole bars — with **Narrow / Medium / Wide**
  density. A fixed step (1/32 … 4 bars) stays put at any zoom; when it is finer than the
  drawn lines, its label dims. **Triplets** work in both modes and both editors. New
  shortcuts act on the editor you used last: **⌘1 / ⌘2** narrow / widen the grid (in Auto,
  the density), **⌘3** triplets, **⌘4** snap on / off, **⌘5** Auto ↔ fixed (Ctrl on
  Windows and Linux; also under **Edit → Grid**). The settings are remembered app-wide,
  one for the arrangement and one shared by the clip editors. Holding **⌥ / Alt** while
  dragging now moves notes freely in the piano roll too.
- **Snap grid in the audio clip editor:** the trim brackets, warp markers and clip-envelope
  points snap to the grid drawn in the waveform, with the same chip, menu and shortcuts as
  the piano roll (they share one setting). Warp markers follow snap on / off and ⌥ — they
  used to stick to whole beats.
- **Levels and volume on Return and Master rows:** the Return and Master rows at the
  bottom of the arrangement now have a level meter, like the one on every track, and a
  volume fader with its dB value. Turn up a send and watch the return's meter move, or
  lower a return or the whole mix without opening the Mixer. Double-click a fader to set
  it back to 0 dB.

### Changed
- **New projects come ready to play:** a new project — and the workspace Nota opens with —
  now starts with an instrument track, an audio track and two return tracks: **Reverb**
  (Nota Reverb) and **Delay** (Nota Delay), both set to Wet Only, so turning up a send
  adds space or echoes straight away. The new project is unmodified and has nothing to
  undo; the tracks are ordinary tracks you can edit or delete.
- **Grid controls:** clicking the toolbar's GRID cell (and the new grid chip in the piano
  roll's header) opens a menu with every grid option instead of cycling through five
  values. The arrangement now draws sub-beat lines when zoomed in. The audio clip editor's
  Snap switch is replaced by the grid chip. The piano roll's GRID
  section is now **QUANTIZE**: Quantize and the clip tools use their own step (1/16 by
  default, triplets available), which no longer changes with the zoom. Press **⌘5** to go
  back to a fixed grid.
- **Drops select their track:** dropping an instrument, effect, preset, sample or MIDI file
  from the browser selects the track it landed on — a newly created track included — in
  both the arrangement and the session view. Moving clips to another track, or dropping a
  clip onto a Sampler / Drum Rack / Grain track, selects the destination track too.
- **Clearer device selection:** the selected device is outlined by a ring just outside the
  card instead of on its edge, so it no longer crowds the device name or the preset picker.
  The Devices / Pattern / Clip tabs sit a little lower, clear of the panel's top edge.
- **Tighter panel gutters, wider browser:** the resize handles between the browser, the
  arrangement and the Devices panel no longer add space of their own, so the gaps between
  the panels match the window's outer margin. The whole gap can now be grabbed to resize.
  The browser also opens wider by default.

### Fixed
- **Return and Master rows show the real volume:** a Return row always read −∞ and the
  Master row always read 0.0, whatever the actual volume. They now show the current
  volume in dB.
- **Master volume set in the Mixer is kept:** the Mixer's Master fader started at 0 dB in
  every project, its changes didn't show in the transport's master control and weren't
  saved with the project. The Mixer, the transport and the arrangement's Master row now
  share one master volume, and it's saved.
- **No more clicks when you move filter knobs fast:** quickly turning Freq or Morph on Auto
  Filter, or Freq, Gain or Q on EQ-8 and Dynamic EQ-8, could make a click. Steep automation
  on these knobs could too. The knobs now glide to the new value over a few milliseconds,
  so the sound changes smoothly. A knob you leave alone sounds exactly as before.
- **Plug-in search in Downloads no longer crashes:** typing a search that matched nothing
  and then erasing it with Backspace threw an error instead of bringing the list back.
- **Long audio files no longer stall the app:** after dropping a long file (a multi-minute
  FLAC, say) onto the arrangement, the app stuttered for as long as it took to time-stretch
  the clip to the project tempo. Warping now runs in the background, so the app stays smooth
  while the track says "Processing…".
- **Editing a long clip's tempo no longer freezes:** clicking the BPM tag in the clip editor
  froze the app for seconds on a long warped clip, because even a plain click re-warped the
  whole file. A click now does nothing, and a double-click opens the BPM field at once. A real
  tempo, marker, trim, pitch or warp-mode change re-warps in the background, and the clip
  keeps playing its previous version until the new one is ready.
- **Readable clip-editor ruler on long clips:** bar numbers no longer pile on top of each
  other. The ruler labels every 2nd, 4th, 8th… bar as needed and adds beats and 16ths as
  you zoom in. The grid through the waveform thins out the same way. The seconds ruler for
  unwarped clips counts in minutes on long files and in milliseconds up close.
- **The clip editor's waveform sharpens as you zoom:** zooming in used to magnify a coarse
  overview into wide blocks. The visible part is now redrawn at screen resolution, and long
  clips zoom all the way in to individual samples.
- **Nota Reverb no longer fires a loud, looping metallic burst:** after a few minutes of
  playback the reverb could suddenly ring at full level and keep ringing. The cause was a
  rare off-by-one read just past the end of a reverb delay line, which pulled a garbage
  value into the tail. The read now always stays inside the line. Nota Delay and the
  Wavetable synth's chorus had the same rare edge case and are fixed too.
- **The preset picker opens from anywhere on it:** the preset field in a device header only
  responded to a click on the preset's name. The whole field opens the list again.
- **The preset picker stays put:** a device's type and voice count (Consort's "DUO 1/2",
  "POLY 12/16") now sit left of the preset picker, so the picker no longer shifts when the
  count changes width.
- **Sample-pack presets open in the browser:** under Nota Mosaic → Packs, a pack wouldn't
  expand, so its presets couldn't be seen or dragged. Packs now expand to their presets like
  any other preset folder.
- **A preset dropped on an instrument track loads there:** dragging a second instrument
  preset onto a track in the Arrangement used to add another track. It now loads into that
  track's instrument and switches the instrument if the preset is for a different one. This
  works for factory presets, your own presets and sample-pack presets, and the track's effects
  stay. A preset dropped on empty space still starts a new track.
- **Plug-ins that change their inputs or outputs no longer crash Nota:** some VST3
  plug-ins add audio inputs or outputs while they run — Reaktor 6 does when you switch
  between Play, Patch and Build. Nota used to crash the moment that happened. The plug-in
  now keeps playing; outputs Nota doesn't use are ignored. This is also the likely cause of
  crashes reported on Windows when adding a plug-in such as DecentSampler.

## [0.51.2] — 2026-10-11

### Highlights
- **Export to FLAC and MP3:** the export dialog writes three formats now — WAV, lossless
  FLAC at roughly half the size, and shareable MP3 at a constant bitrate of your choice
  (128–320 kbps, 320 default).
- The option rows adapt to the format — MP3 swaps bit depth for a bitrate list and caps the
  sample rate at 48 kHz — and the size estimate follows the chosen format.
- Normalize (−1 dBTP), the release tail and stems export work in every format; the MCP
  `export_master` / `export_stems` tools accept `format` and `bitrateKbps`.

### Added

- **Export to FLAC and MP3.** The export dialog now offers three formats alongside WAV:
  **FLAC** for lossless archives at roughly half the WAV size (16/24-bit), and **MP3**
  for shareable files at a constant bitrate of your choice (128–320 kbps, 320 default).
  The option rows adapt to the format — MP3 swaps bit depth for a bitrate list and
  caps the sample rate at 48 kHz (the format's limit), dither stays a 16-bit-target
  option — and the size estimate follows the chosen format. Normalize (−1 dBTP), the
  release tail and stems export work in every format, and the MCP `export_master` /
  `export_stems` tools accept `format` (`wav` default | `flac` | `mp3`) and
  `bitrateKbps`.

## [0.51.1] — 2026-10-09

### Highlights
- **MPE arrives:** play an MPE controller and every note bends, swells and changes tone on its
  own in the built-in synths; the expression is recorded with each note and can be drawn and
  edited in the piano roll — even on plain MIDI parts.
- **Two new instruments:** Nota Mosaic plays multisamples (build one from a folder of samples, or
  play any installed sample pack, SFZ included), and Nota Keys models electric pianos — tine,
  suitcase, reed and clav, with its own effects chain.
- **Command palette (⌘⇧P / Ctrl+Shift+P):** find any command, track, device, plug-in or preset
  by name or by description ("warm pad", "reverb for vocals"), in English or Russian.
- **Tap tempo** in the transport bar, and the sustain pedal now reaches instruments.
- **A full user manual** in English and Russian, linked from the Help menu and every device.
- **Fixes:** Ctrl shortcuts work on Windows and Linux, the Mixer shows track names, and the
  browser search no longer keeps the keyboard.

### Added
- **Nota Mosaic — a multisample instrument.** Many samples across the keyboard: zones by key and
  velocity, layers with round-robin, release samples that sound when you let go of a key (quieter
  after a long hold), the sustain pedal, up to 128 voices and MPE. The Zones tab draws the map —
  drag a zone to move it, an edge to resize it, play the keyboard under it. Build an instrument
  from a folder: **Create multisample** (right-click a folder in the Files tab, or drop files on
  the card) reads the notes, velocity layers and round-robin steps from the file names, checks
  the octave by ear and shows what needs a look before it saves the presets. Every installed
  sample pack shows up as Mosaic presets under **Packs** (its **SFZ** instruments included), and
  11 factory presets play built-in multisamples (felt piano, mallets, nylon guitar and more).
  Samples are referenced, not copied into the project; if a pack is missing on another computer, the card
  offers to install it.
- **Tap tempo.** A **TAP** cell beside the BPM in the transport bar: tap the beat on it and the
  project tempo follows from the second tap, averaged over the last eight. Four dots count the
  beats as you tap. Change pace mid-series and it picks up the new tempo at once; pause for
  three seconds to start over. Also in the command palette as **Tap Tempo**.
- **Edit MPE in the piano roll.** The lane under the notes now switches between **VEL**,
  **BEND**, **PRES** and **SLIDE**. Pick a note and draw its bend, pressure or slide right over
  its span — hold ⌥ for a straight line — drag a point to reshape it, double-click to add or
  remove a point, or right-click to clear a curve. It works on recorded takes and on notes you
  drew yourself, so you can give a plain MIDI part a bend or a swell without an MPE controller.
- **Command palette — ⌘⇧P (Ctrl+Shift+P on Windows and Linux).** One search field for every
  command, track, device, plug-in and preset, from any window. What you pick goes where you
  opened it: in Devices right after the selected card (⌥Enter replaces it), in Modular onto
  the shown track, elsewhere onto the selected track — and the field tells you where before
  you press Enter. ⌘Enter puts an instrument on a new track; ⇧Enter keeps the palette open
  to add several devices in a row. It understands what you mean as well as names, in English
  and Russian: "warm pad", "reverb for vocals", "компрессор на барабаны", a typo, or a word
  typed in the wrong keyboard layout. Every apply is one undo step.
- **A user manual, in English and Russian** — at https://nota-daw.github.io/nota-docs/, from the
  first track to every knob of every built-in device. **Help ▸ Documentation** opens it (in Russian
  when your system is), the start window links to the first-track tutorial, and every device's
  header menu has a **Documentation** item that opens that device's page.
- **MPE — per-note expression for the built-in synths.** Play an MPE controller (Seaboard,
  LinnStrument, Osmose, Sensel…) and every note bends, swells and changes timbre on its own:
  Nota Synth, Volt, Aurora, Operator, Pentad and Physical respond to per-note pitch bend,
  pressure and slide (CC74). Pressure opens the filter and lifts the level — on Physical it
  bows the bar so a held note sustains; slide sweeps the filter, Aurora's wavetable position or
  Operator's FM depth. Settings ▸ MIDI ▸ MPE switches it and sets the bend range (±48 by
  default; a controller that announces its own range wins). An ordinary keyboard on channel 1
  plays as before — and its pitch wheel and aftertouch now reach Nota's synths and hosted
  plug-ins too. Recording keeps each note's bend, pressure and slide with it: the take plays
  back exactly as performed, the expression moves, copies and quantizes with its note and is
  saved with the project, and the piano roll draws it over the note — bend as the pitch line
  you played, pressure as a shade. (The pitch wheel, channel pressure and sustain pedal
  aren't recorded.)
- **Nota Remote: Expressive keys.** On a track that takes MPE, the Keys screen's Keyboard and
  Scale modes get an **Expressive** switch: a finger keeps its note, sliding sideways bends it,
  the height on the key changes its timbre, and a phone that senses touch force sends pressure.
- **Nota Keys — a modelled electric piano.** Four instruments in one: Tine, Suitcase, Reed and
  Clav. A hammer strikes a tine (with its tone bar), a reed or a string, and the PICKUP graph is
  the very curve the sound passes — drag the point to set symmetry and distance: close and
  off-centre growls (the bark), far and centred stays round; play harder and it barks more. The
  Clav shows its string and two pickups (Upper / Both / Lower). Hammer hardness, velocity →
  hardness and thump, decay, body, brightness and key tracking, damper and release noise, a
  sustain pedal (click it, automate it, or press a keyboard's CC64), age, stretch tuning and 8–64
  voices. The FX tab chains a preamp, a mono or stereo-pan tremolo (free or synced to the
  tempo), a phaser, a chorus and a Suitcase / Combo / DI cabinet. Two sizes: L with Sound and FX
  tabs, S with the model, the pickup and four knobs. MPE: bend, pressure drives the tine harder
  into the pickup, slide shifts its symmetry. 40 factory presets; MCP `read_keys` / `set_keys`.
- **The sustain pedal (CC64) reaches instruments.** A keyboard's pedal now holds Nota Keys' notes
  and reaches hosted plug-ins as CC64.

### Changed
- **The menu, the keyboard shortcuts and the command palette run the same commands**, so a
  shortcut and its menu item can no longer drift apart. Settings ▸ Shortcuts now also lists
  ⌘, (Settings) and the palette keys.
- **Dropping a device and choosing it in the palette put it in the same place:** an instrument
  dropped on the Modular canvas now replaces the shown track's instrument, a drop on the
  Devices panel is one undo step, and a MIDI effect dropped on an audio track says why it
  can't go there.

### Fixed
- **The Mixer shows your track names:** a track renamed to "Drums" used to read "Inst 2" in
  its mixer strip. Strips now carry the same name as the Arrangement — or the instrument's
  name, "Group" or "Return N" — and a group strip's I/O reads "Group in → Master".
- **Menu shortcuts use Ctrl on Windows and Linux:** the menu bar showed File ▸ Save, Undo,
  Record and the rest as Win+S, Win+Z…, and Ctrl+S, Ctrl+Z and most of the others did
  nothing. They now read and work as Ctrl+S, Ctrl+Z, Ctrl+Shift+Z and so on, and Settings ▸ Shortcuts, the Session inspector
  and the other on-screen hints spell keys as Ctrl / Alt / Shift instead of ⌘ ⌥ ⇧.
- **The browser search lets go of the keyboard:** once you had typed into it, clicking the
  Arrangement, the piano roll or the Session grid left the cursor in the field, so Space,
  note keys and shortcuts kept typing into the search. Clicking anywhere outside a text
  field now hands the keyboard back to the app, and Esc in the search leaves it too (the
  query stays).

## [0.50.1] — 2026-10-07

### Highlights
- **Session View, rebuilt:** named, coloured clips with previews, an inspector, launch modes,
  follow actions, scenes with their own tempo, Session recording and a full audio clip editor.
- **Nota Remote:** scan a QR code and your phone plays Nota — pads, keys, XY pad with tilt,
  mixer, macros and the Session grid, over Wi-Fi or a USB cable, with nothing to install.
- **Arrangement ⇄ Session:** copy clips both ways with the clipboard or ⌘⇧C; drag audio clips
  straight into a Sampler, Grain or Drum Rack pad.
- **Nota Shutter gets a Pattern tab** — a tempo-synced, drawable rhythmic gate with 15 presets.
- **Faster editing:** duplicate a time range (⌘⇧D), insert silence (⌘⇧I), a count-in before
  playback and recording, and type exact values into any slider.
- A cleaner main window, and Bluetooth headphones like AirPods no longer go silent on macOS.

### Added
- **Duplicate time (⌘⇧D) and insert silence (⌘⇧I):** select a time range in the Arrangement
  and ⌘⇧D inserts a copy of it right after itself, while ⌘⇧I opens an empty gap of the same
  length at its start. Both act on the whole song: every track's clips and automation after
  that point move right, and clips that cross it are cut. Press ⌘⇧D again to repeat the copy.
  Both are also in the Edit menu and the right-click menu of the range. Import audio no longer
  has a shortcut; use File ▸ Import audio.
- **Audio clips into instruments:** drag an audio clip from the Arrangement onto the row of a
  track with a Sampler, Nota Grain, Drum Rack or Instrument Rack and its audio loads there (a
  Drum Rack takes it on the next free pad). Pull a clip out of the Arrangement and it becomes a
  sample you can drop anywhere a sample goes — a Drum Rack pad, a Grain, a Rhythm voice, a
  Session slot. Rest over an instrument track while dragging and its devices open, so a
  specific pad is one move away. The clip stays where it was; the sample is the part of the
  clip you hear.
- **Nota Shutter · Pattern:** a fourth tab turns the gate into a rhythmic, tempo-synced
  gate. Draw the steps (Draw, Line, Erase, Flip) on an 8, 16 or 32-step grid, flip through
  pattern shapes or roll a new one with the dice and Complexity, and shape the gain with Smooth
  and Swing. Rate runs from a quarter note to 4 bars in Sync (or 4 to 0.25 Hz in Free), Depth
  sets how far an empty step drops, a MIDI note can restart the pattern, and Gated plays it only
  while the threshold gate is open. Target Map leaves the audio alone and sends the pattern out
  as a CV source for the Modular view. Every step and pattern setting can be automated, and 15
  new pattern presets come with it.
- **Clips between the Arrangement and Session:** copy MIDI and audio clips across with the
  clipboard — ⌘C (or ⌘X) on the timeline, then ⌘V on a session slot, and the other way round.
  **⌘⇧C** (and **Copy to Session** / **Copy to Arrangement** in the right-click menus and the
  Edit menu) sends the selection straight across: arrangement clips land in the first scene
  row where they all fit, each track's clips down its column in time order (or from a scene
  you pick via **Copy to Scene**), adding scenes when needed; a session clip, group slot or
  a whole scene lands on the timeline at the playhead without covering existing clips. Notes,
  clip envelopes, names, warp, pitch and gain come along; each copy is one undo step.
- **Type a slider's value:** double-click the number next to a slider in a device card,
  the clip editor or a rack macro and type the value you want — "−6", "1.5k", "250 ms",
  "L 30", "1/16". Return sets it, Esc cancels.
- **Nota Remote — your phone as a controller:** the **Remote** button in the top bar (or
  **View → Connect Phone…**) shows a QR code; scan it with a phone and in five seconds the
  phone plays Nota — pads, keys with the project's scale and chords, an XY pad with tilt, the
  mixer, macros and the Session grid, all over the local Wi-Fi with nothing to install. The
  page Nota serves is a small PWA: "Add to Home Screen" opens it full-screen, and it
  reconnects by itself after a locked screen or a dropped link. Pairing is a four-digit code
  that rotates every two minutes; trusted phones reconnect without one until they are
  forgotten in **Settings → Remote**, which also has the port and what phones may do — play
  notes only, or play and control the project. A phone is one more controller: its notes
  record like the computer keyboard's, faders and macros move Nota's controls (one finger,
  one undo step), and its knobs and XY axes can be mapped through the same MIDI Learn as
  hardware — every connected phone drives the same mappings, and the XY pad and tilt are
  mapped per track, so each track's XY plays its own sound. Several phones can play at once,
  each on its own track, and Nota shows who plays what: the track list and the mixer carry
  the players' names. **USB works too:** a phone on a cable (USB tethering on Android,
  Internet Sharing on the Mac) gets an instant, radio-free link — Nota notices the cable,
  puts its address in the QR and marks the phone "USB" in the list.
- **Session View, rebuilt for real work.** Columns carry the track's name and colour; clips
  have a name, a colour, a note or waveform preview and a length in bars, and their progress
  pie runs on the clip's own clock. Clicking a cell selects it, its triangle launches it, and
  an inspector on the right edits the selected clip, scene or empty slot. Clips get launch
  modes (Trigger, Gate, Toggle, Repeat), their own launch quantize, legato, one-shot (loop
  off), velocity amount and **follow actions** A/B with chances and a time (Next, Again,
  Previous, First, Last, Any, Other, Stop, Jump), with a global **Follow** switch. Scenes have
  names, colours, a tempo and time signature that apply as they launch, and can follow on to
  the next scene after a number of bars. Edit the grid from the keyboard (arrows, Return, ⌘C /
  ⌘X / ⌘V, ⌘D, ⌘I, F2, Delete) or by dragging clips between slots (⌥ copies) and scenes up and
  down the rail; insert, duplicate, capture and move scenes without stopping what plays.
  **Session Rec** records into the armed track at the selected scene — open-ended takes are cut
  to whole bars, or set a **Fixed** length of 1–8 bars. Group tracks show as one launchable
  column that folds its tracks away; returns and the master close the row; the mixer under the
  grid has I/O, Sends and Mixer sections to show or hide. An empty slot's stop button can be
  removed so a scene keeps that track playing, and the **ARR** badge hands one track back to the
  Arrangement. Audio slots are full audio clips now — double-click one for the same clip editor
  as the Arrangement (start / end, warp with markers, pitch, reverse, gain, envelopes, ADSR); a
  warped loop stays in time when the tempo changes, and an Arrangement clip dragged into a slot
  keeps its trim and warp. Right-click a column header, a slot or the empty grid to add an
  instrument, audio or return track (or rename / delete one). All of it is saved with the
  project and reachable over MCP.
- **Count-in:** right-click the metronome button to set 1, 2 or 4 bars of clicks before
  playback starts. Play and Record from stop count in first — the clicks sound even with the
  metronome off, the position readout counts −2.1 … −1.4 up to the start, and Stop cancels it.
  A take begins when the transport rolls, so the count-in is never recorded; exports and
  freezes never count in. The setting is remembered across sessions.

### Changed
- **Import audio** no longer has a shortcut (File ▸ Import audio) — ⌘I now inserts a scene
  in the Session view. Launch quantize lives in the Session toolbar instead of the transport
  bar.
- **A cleaner main window.** The project's name now leads the transport bar. In the
  arrangement, tracks inside a group step their colour stripe in under it, so nesting reads
  at a glance; the Overview strip is slimmer and calmer (a thin line per track, a neutral
  viewport frame); Overview, Sections and the ruler are set apart by clear rules; and the
  horizontal scrollbar is a slim pill. Audio clips draw their waveform as spaced bars —
  **Settings → Appearance → Waveform** brings back the solid look. The Devices panel is now
  an island like the browser and the arrangement, and the status line sits on the window
  ground without a bar.

### Fixed
- A note pressed and released within a few milliseconds (a very quick tap, a fast MIDI roll)
  could keep ringing: its release was played ahead of its press.
- **AirPods and other Bluetooth headphones are no longer silent** as Nota's output on
  macOS. Nota used to force its sample rate onto the headphones, which broke their
  Bluetooth stream (a moment of crackle, then silence, in every app). Nota now leaves the
  rate of Bluetooth devices, and any rate a device doesn't list, alone and converts
  instead.

## [0.43.1] — 2026-10-02

### Highlights
- **Version history:** every save keeps a version of your project, shown as a tree in the
  new History tab — go back to any version or open it as a copy, and nothing is ever lost.
- **Smart samples:** Nota learns the tempo, key and type of every sample, lets you filter by
  them, finds similar sounds, and fits dropped loops to the project's tempo and key.
- **Separate Stems:** split any audio clip into drums, bass, vocals and the rest, right on
  your computer; Convert Melody and Convert Harmony now hear chords too.
- **Free sample packs and AI models** install from Settings → Downloads, and downloads keep
  going after Settings closes.
- **Updates install themselves** with one click from the start screen.
- Faster saves for projects with audio, and the Files tab now handles big sample libraries.

### Added
- **Version history:** every save keeps a version of the project, and the new **History**
  tab in the browser shows them as a tree. Switch back to any version, or open one as a
  separate copy; saving on top of an older version starts a new branch, so nothing is lost.
  Each version describes itself — "Added Bass · Tempo 120.00 → 124.00", "Mix of Vocals" — so
  the list reads without notes. Name, note, star and delete versions from the right-click menu. **File → Save Version with
  Note…** (⌥⌘S) asks what changed. Versions share their audio, so a version costs only what it
  adds. **Save As** takes the whole history to the new project. The tab's menu clears out
  every unnamed version at once (named, starred, noted and branch-tip versions stay). History
  is on by default; **Settings → Library → Version history** turns it off after a warning —
  that erases the open project's history, and other projects' on their next save. Over MCP,
  an AI can list versions, save one with a note before an experiment, switch back, and name,
  note or star versions.
- **Sample packs:** **Settings → Downloads** now has a **Sample Packs** side next to
  Plug-ins. It installs free sample packs — drum kits, a TR-808, sampled basses, guitars,
  pianos, horns and more — into a **Downloaded** folder in your Samples folder, so they show
  up in the browser's Files tab. Every pack is licensed for any music, commercial releases
  included; each downloads from its author's own page and is checked against the registry's
  checksum before it's unpacked. Only the samples and their docs are installed, and Nota
  checks there is room for a pack before downloading it. On both sides the filters and
  search stay at the top while the list scrolls.
- **Smart samples:** Nota now knows what is in your sample library. In the background it
  works out each file's **tempo and key**, and whether it is a **loop or a one-shot**. A
  newly installed pack goes first, and the results are kept, so each file is done once. Tempo
  and key written in a file's name ("Loop_124_Am") come first; a loop's exact tempo comes from
  its length. Rows in the **Files** tab show it at the right edge — `124 · Am` for a loop, the
  note for a tuned hit. New **filter chips** narrow the list: **Loops**, **One-shots**, a
  **BPM** range ("project tempo ±5 %" is one click away) and a **Key**. A key also shows its
  relative, so "A minor" finds C major loops too. Right-click a sample → **Show similar
  sounds** lists the samples that sound most like it.
- **Project key:** a **KEY** cell in the transport bar, saved with the project.
- **Loops fit the project when dropped:** a loop dropped on the arrangement warps to the
  project tempo from the tempo Nota already knows, and the status bar says so ("loop warped
  124 → 120 BPM"). With **Transpose to project key** on (the Files tab's ⋮ menu), it moves to
  the project key the shorter way — an A minor loop lands in C minor 3 semitones up. Over MCP,
  an AI can search the library by kind, tempo, key and name, ask what a file is, find similar
  sounds, and read or set the project key (`search_samples`, `get_sample_info`,
  `find_similar_samples`, `get_project_key`, `set_project_key`).

- **Separate Stems:** right-click an audio clip → **Separate Stems…** splits it into
  **Drums, Bass, Other and Vocals** — a group of four tracks right under the clip's track,
  each clip lined up with the original (warp, reverse, fades and ADSR included). The original
  clip is switched off, not deleted, and the whole thing undoes in one step. It runs on this
  computer with Meta's Demucs model: a three-minute song takes well under a minute, with
  Cancel.
- **Better Convert Melody and Convert Harmony:** with Spotify's basic-pitch model installed
  they hear every note, chords included, with velocities that follow the playing. Without it
  they work as before, and the Convert menu offers the model.
- **AI Models** in **Settings → Downloads**, beside Plug-ins and Sample Packs: install or
  remove the two models. The first one also brings the AI runtime they share (ONNX Runtime);
  removing the last one removes it. Everything is downloaded from its authors, checked
  against a pinned checksum, and runs offline — no audio leaves the computer. Separate Stems
  offers the download the first time you use it.
- **Over MCP**, an AI can list the installed models, separate a clip into stems and
  transcribe a clip into a MIDI track (`list_ai_models`, `separate_stems`,
  `convert_audio_to_midi`). Installing a model stays with you.
- **Updates install themselves.** When a new version is out, the banner on the start screen
  now has an **Update** button: Nota downloads the new version with a progress bar and
  checks it against the release's checksum. Then click **Restart now**, or **Later** to
  install it the next time you quit. Works with the macOS app, the Windows installer and
  the Linux AppImage. Copies that can't replace themselves (for example, one run straight
  from the disk image) still link to the release page.

### Changed
- **Faster saves of projects with audio:** a save now writes only new recordings and
  imports instead of every sample again, and the same audio used in several places is
  stored once. Background autosave no longer rewrites the project's audio either. Older
  projects are converted on their next save.
- **Downloads keep going after Settings closes.** Press Install, close Settings, and the
  download carries on, with its progress in the main window's status bar, a cross to cancel
  it and the outcome when it's done. Click it to open Settings → Downloads again.

### Fixed
- **One-shots dropped on the arrangement are no longer warped:** a short hit used to be
  time-stretched whenever the tempo detector heard a pulse in it.
- **Big sample libraries in the Files tab:** the browser listed only the first 2,000 files of
  the Samples folder; it now lists up to 100,000, and searching them stays fast.

## [0.42.2] — 2026-09-30

### Highlights
- **Smaller Mac downloads:** separate installers for Apple Silicon and Intel Macs, each about
  half the size of the old one.
- **A nicer Mac installer window** that shows you where to drag Nota.

### Changed
- macOS now ships as **two downloads**: `Nota-<version>-arm64.dmg` for Apple Silicon and
  `Nota-<version>-x86_64.dmg` for Intel Macs, each about half the size of the old universal
  `.dmg`. The universal build is gone.
- The macOS installer window has a designed background with a drag-to-Applications arrow.

## [0.42.1] — 2026-09-30

### Highlights
- **Downloads:** install free open-source plug-ins (Surge XT, Dexed, Dragonfly Reverb and
  more) right from Settings, with progress and Cancel. A project with a missing plug-in
  offers to install it.
- **ADSR for audio clips:** shape any clip's attack, decay, sustain and release with handles
  in the arrangement or in the clip editor.
- **Hear it before you load it:** the browser previews presets, drum kits and effects, has a
  new sample player for files, and takes MIDI files — drop one to get its clips.
- **Nota Grain** gets 50 presets that each bring their own sound, and a root note for your
  own samples.
- **All MIDI effects redesigned:** Arp, Chord, Length, Random, Scale and Velocity get two card
  sizes, live views of what they play, 30+ presets each, and no more stuck notes.
- **A fresh look** for Settings, the start window, the quit dialog, the device window and
  plug-in cards, plus editing several tracks at once and ⌘A to select all clips.

### Added
- **Get Plug-ins.** Preferences has a new Get Plug-ins page. It lists open-source VST3
  plug-ins from the Nota plugin registry, among them Surge XT, Dexed, Dragonfly Reverb,
  CHOW Tape Model and Stochas. Install, update or remove one with a click and it shows up
  in the browser. Each plug-in downloads from its own project's GitHub release and is
  checked against the registry before it's unpacked. Nota never runs an installer.
- **Opening a project that uses a missing plug-in** now offers to install it when the
  registry has it, then reopens the project with the plug-in and its saved settings.
- **ADSR for audio clips.** Every audio clip now has attack, decay, sustain and release.
  Hover a clip in the arrangement and drag the handles — the squares in the top corners
  set the attack and release, the dot sets the decay and the sustain level — or open the
  clip editor's new ADSR tab for the same handles and exact sliders. Both places stay in
  sync. A new clip still plays the whole sample at full volume.
- **Nota Grain has 50 factory presets, and each one brings its own sound.** Until now every
  Grain preset played the same built-in pad. Now a preset loads a source made for it: a
  choir, bowed strings, a church bell, a kalimba, a vowel that moves from "a" to "u", a drum
  break, an arpeggio, ocean waves, a radio between stations and more (29 in all). They're
  in nine folders: Basics, Pads, Voices & Choirs, Bass, Keys & Plucks, Bells & Mallets,
  Drones & Atmospheres, Loops & Sequences and Textures & FX. The sources are made on your
  computer the first time a preset needs one, so they don't add to the download. The
  Basics presets still keep whatever sample you dropped in. Previews in the browser play
  each preset with its own source.
- **Nota Grain lets you set the root note of your own sample.** The Pitch tab has a ROOT
  control: the key that plays the sample at its recorded pitch. Step it with − / + or the
  mouse wheel. When you drop a file whose name names a note ("Pad_F#3.wav"), Grain takes
  the root from it; otherwise it's C4. Double-click the root to go back to the one in the
  file name. The root is saved with the project.
- Import MIDI files. `.mid` files now show up in the browser's Files tab, and you can drag
  them from there or straight from Finder / Explorer. Drop one on the arrangement and it
  becomes a MIDI clip at that spot. A file with several parts spreads out: the first part
  goes on the track you dropped on, and each of the others gets its own new track (drum
  parts get a Nota Rhythm). Drop one on a session slot and the whole file becomes that
  slot's clip. Double-clicking a MIDI file in the browser puts it on a new track.
- Preview presets before loading them. The browser's player now also sits under the
  Instruments, Audio Effects, MIDI Effects and Presets tabs. Select a preset, a drum kit or a
  built-in device and press Space or Play to hear it; turn on Auto there to hear each one as
  you select it (it's off by default on these tabs, and the Files tab keeps its own Auto).
  Instruments play a phrase that suits them: a chord for a pad, a riff for a bass, a line for
  a lead. Drum Rack and Nota Rhythm kits play a groove at a tempo that fits the kit. MIDI
  effects play a short phrase through a simple keys sound. Audio effects process a demo
  track: Drums, Keys or Bass on their own, or a short Pop, House, Techno, Hip-Hop, Trap,
  Drum & Bass, Synthwave or Ambient loop. A track that suits the effect is picked for you.
  Choose another with the track button in the player (or scroll over it), including the
  sample you last selected in Files. Sounds are prepared in the background and remembered,
  and the next one is prepared ahead, so ↑ ↓ through a folder plays each one at once. Click **SPEC** in
  the waveform to see a live spectrum instead. Instrument Racks and plug-in presets can't be
  previewed yet.
- A new sample player at the bottom of the browser's Files tab. It shows the file's real
  waveform: click it to play from that point, hover to see the time. It also has Play / Stop,
  a time readout, Loop, Auto (a file plays as soon as you select it) and a preview volume
  fader (double-click it for 0 dB). With the Files list focused, ↑ ↓ move through the
  files and Space plays or stops the selected one. Auto, Loop and the volume are remembered.
  In a narrow browser the player tightens instead of overlapping: Auto becomes just its dot,
  the total time and then Loop hide, and the volume folds into the speaker icon (click it
  for the fader).
- Factory presets in the browser are sorted into folders inside each device, on the
  Instruments, Audio Effects and MIDI Effects tabs. Instruments use Pads, Bass, Leads,
  Keys & Plucks, Bells & Mallets and more. Effects use Vocals, Drums, Mix & Bus, Mastering,
  Ambient, Sidechain and more. MIDI effects have their own folders, such as Triads and
  Sevenths for Chord and Grooves and Ratchets for Arp. An Init preset stays at the top.
  Searching opens the folders that contain a match, and searching a folder name
  (for example "Mastering") lists that folder in every device. Double-click a folder to open it.
- **Remove out of scale** in the MIDI clip editor, next to the Scale key and mode: with
  Scale on it deletes every note outside the scale in one undo step. The button is live
  only while the clip has such notes.
- Dropping an effect from the browser onto Devices puts it where you point: between cards
  (an accent bar marks the spot) or in place of the card under the pointer (the card is
  outlined). Dropping an instrument there replaces the track's instrument. Either way it is
  one undo step.
- Effects and presets can be dropped on a return track or the master in the arrangement.
- Work with several tracks at once. ⇧-click track headers to select them (⇧-click again to
  deselect), or click the headers and press ⌘A to select every track. With the headers in
  focus, ⌘C / ⌘X / ⌘V / ⌘D and Delete copy, cut, paste, duplicate and delete the selected
  tracks. Right-clicking a selection opens a menu for the whole set: group, colour, freeze,
  copy, cut, paste, duplicate and delete. Each command is one undo step.

### Changed
- VST3 and AU plug-ins get a proper device card with two sizes. The header names the
  plug-in. The small card shows its vendor, format, parameter count and latency, with
  Open editor and Save preset. The full card adds every parameter as a knob, with a filter
  and pages (the mouse wheel turns them), and a sidechain source for plug-ins that have
  one. Knobs show the plug-in's own values (such as "−12.0 dB"), and a double-click
  restores the plug-in's default.
- The browser's preview player stays out of the way until you use it. It is hidden at
  launch, appears once you click or arrow through a list (or press Space there), and hides
  again when you drag or double-click an item into the project.
- ⌘A now selects all clips in the arrangement. Automation mode moved to ⌘⇧A.
- Nota Arp has a new look and two sizes: a full card and a small 260-pixel one. Switch
  between them with S / L in the card's header. Both sizes share the same presets, and the
  preset you pick stays selected when you switch size. The Pattern view shows the notes the arp
  will play, one step at a time, and the Groove view has the per-step lanes. As it plays, a
  marker moves across the steps.
- Nota Arp's note orders now use every octave you set. For example, Up · Down over two
  octaves goes up to the top note and back down. There are two new orders, Down · Up and
  Diverge. A ratchet now repeats that step's note.
- New in Nota Arp: Vel Amt sets how much the Velocity lane shapes the notes. Retrig has a
  new Beat mode that starts the pattern again on every bar. Restart starts it from step 1.
- Nota Arp has 30 presets. Switching presets now also resets the steps the new preset
  doesn't set.
- The automation menu lists all of Nota Arp's settings, and every step is under Groove.
  MCP gets new tools for the arp: `get_arp`, `set_arp`, `set_arp_lane`, `set_arp_step` and
  `restart_arp`.
- Nota Chord has a new look in the same two sizes as the arp, a full card and a small
  260-pixel one. Each of the six shifts now has its own on/off switch, a ruler from −12 to
  +12 semitones with the interval's name, and a velocity offset you drag sideways. The
  keyboard shows three octaves and lights the chord as it's strummed: live while you hold a
  key, and once per bar as a preview while the transport runs.
- Nota Chord's Fold in scale can use any key, major or minor (it used the major scale of
  each played note). Spread now opens the chord in two steps: first every other shift goes
  up an octave, then all of them. Velocity offsets are in MIDI steps (−64…+63), and the
  default is Maj7 with a 30 ms strum. Projects and presets from older versions load with the
  same shifts switched on as before.
- Nota Chord has 34 presets. The automation menu lists its settings, and each shift's
  semitones, switch and velocity are under Shifts. MCP gets new tools for it: `get_chord`,
  `set_chord` and `set_chord_shift`.
- Nota Length has a new look in the same two sizes, a full card and a small 260-pixel one.
  The GATE window now shows a bar of five notes and what happens to each: the note played in
  is outlined, the note that comes out is filled, and a band shows how far Random can move
  it. A playhead runs across the bar, and Random picks new lengths on every pass.
- Nota Length's Sync mode has eight lengths, from 1/32 to a whole bar, plus dotted 1/8 and
  triplet 1/4. Vel → Len and Key → Len now go both ways: plus makes loud (or low) notes
  longer, minus makes them shorter. Legato now holds each note until the next one starts.
  Clip length limit stops a note at the end of the bar. Projects and presets from older
  versions load with the same lengths as before.
- Nota Length has 32 presets. The automation menu lists its settings, and MCP gets new tools
  for it: `get_length` and `set_length`.
- Nota Random has a new look in the same two sizes, a full card and a small 260-pixel one.
  The OUTPUT window shows a bar of eight notes: the note played in is dashed, the note that
  comes out is filled (brighter when louder), and a skipped note gets a ×. A playhead runs
  across the bar, and every bar is a new roll. The DICE panel draws the chosen distribution
  from the same dice the device uses.
- Nota Random's Lock now holds the roll you see on screen and repeats it every bar; Reroll
  moves to the next seed. Stay in scale keeps notes in C major. Timing now delays notes by
  up to 100 ms.
- Nota Random has 32 presets. The automation menu lists its settings, and MCP gets new tools
  for it: `get_random` and `set_random`.
- Nota Scale has a new look in the same two sizes, a full card and a small 260-pixel one.
  The NOTE MAP shows C to B as keys: scale notes are filled, the root is outlined, and every
  other note shows where it goes. Click a note to add it or take it out. The note you play
  lights up, along with the note it turns into, and fades out when you let go.
- Nota Scale's Learn is now a mode: while it's on, the notes you play pass through and
  become a new Custom scale. Follow key now finds the key that best fits what you play.
  Clear leaves only the root.
- Nota Scale has 35 presets. The automation menu lists its settings, and each note of the
  Custom scale is under Custom Notes. MCP gets new tools for it: `get_scale`, `set_scale`
  and `set_scale_note`.
- Nota Velocity has a new look in the same two sizes, a full card and a small 260-pixel one.
  The TRANSFER graph shows the curve, the band Random can move a note within, the Out range
  as dashed lines and the last 12 notes as dots. Each new note pops in, and the curve glides
  to its new shape when you change a setting. LAST 12 NOTES shows each note's velocity in as
  an outline and out as a fill.
- Nota Velocity's Random has its own on/off switch, so you can turn it off without losing
  the amount. Random goes up to ±64. Drive now goes from 0.25 to 4 (it stopped at 2). A note
  never comes out at velocity 0. Projects and presets from older versions sound the same.
- Nota Velocity has 32 presets. The automation menu lists its settings, and MCP gets new
  tools for it: `get_velocity` and `set_velocity`.
- Nota Synth now comes in two sizes too: the full card and a small 260-pixel one with the
  filter curve and four knobs (Cutoff, Reso, Attack, Release). Switch with S / L in the card's
  header. A new Synth opens small. The project remembers each Synth's size, and presets
  don't change it.
- **A new look for the start window.** The Nota logo follows the light and dark themes,
  and recent projects sit in one compact list with their dates. Click a project to select
  it and double-click to open it, or use the arrow keys and Return.
- **A new look for the "quit without saving" dialog.** It shows the project's name and how
  long its changes have gone unsaved. Return saves and Escape cancels. A saved project is
  saved right in the dialog, and Nota quits when it's done.
- **A new look for the device window.** This is the window that opens a device from a
  Drum Rack, an Instrument Rack, an Audio Effect Rack or a Nota Rhythm voice. Its title
  bar shows the device, the track, the preset picker and the bypass switch. A two-size
  instrument such as Nota Synth also gets its S / L switch there. A bar at the bottom shows
  where the device sits (pad, chain or voice), its live voice count and its type. On a
  small window, the preset picker moves to its own row. Effects now open at their own
  width with the usual padding, and a bypassed effect is marked in the window.
- **A new look for Settings.** The window is larger, and the sidebar groups its pages
  under Devices, Plug-ins and General, each with an icon. Every page has a short
  description under its title. MIDI inputs and the other on/off options use larger
  switches. Latency shows in milliseconds. Get Plug-ins is now called Downloads, shows how
  many plugins you can still install, counts each filter and lists the download size. The
  theme buttons show a sample of each theme's colour. Shortcuts can be filtered and show
  each key on its own key-cap.
- **Downloads show their progress at the bottom of Settings, and you can cancel them.** A bar
  at the bottom of the window shows the plugin being installed, how much has downloaded and
  a Cancel button. It stays in view while you scroll the list or open another page, and
  shows the result when the install finishes. Cancelling leaves your plugins as they were.
- **The Downloads list is faster and shows where each plugin runs.** Searching and filtering
  the whole registry is instant now. Each plugin shows macOS, Windows and Linux icons for
  the systems it's made for. Hover an icon to see which processors it supports. Plugins your
  computer can't install are listed last, under their own heading, and say why. A progress
  bar shows while the list loads or refreshes.
- "Add track" in a track's right-click menu puts the new track right after that track. On a
  group it adds the track inside the group.
- Copying, duplicating or deleting a group now includes its tracks. Pasted tracks go after
  the selected track, in its group.
- The first time you switch to automation mode, each track that already has automation
  shows its first automated parameter instead of Volume.
- While dragging from the browser over the arrangement, the target track is outlined in its
  header too, and the outline stays visible over the lane's clips.
- **Convert Harmony to New MIDI Track** is much cleaner. Overtones no longer come out as extra
  notes. Held chords no longer break into short fragments. Slightly detuned recordings map to
  the right notes. The shimmer of chorused or detuned sounds no longer adds neighbouring
  semitones. Notes start on the audio's attacks, and a re-struck chord comes out as new notes.

### Fixed
- A project now finds its plug-ins even when they're installed in a different folder than on
  the computer that saved it. Before, such a plug-in counted as missing.
- Rescanning plug-ins removes VST3 plug-ins that were deleted from disk from the browser.
- Space always starts and stops the project, even while a sample or preset is selected in
  the browser. The browser's preview plays and stops with its play button.
- Moving several selected clips at once no longer deletes or shortens some of them. Before,
  a second move of the same clips could make clips disappear or get cut. A group move is
  now also a single undo step.
- Nota Scale no longer leaves notes hanging when you change the scale, root or fold while a
  key is held, or when two held keys land on the same note.
- Nota Length's Gate % below 100 % now shortens notes from a clip. Before, a note always
  lasted at least as long as it was held.
- Nota Length no longer leaves notes hanging when you bypass it while a note is sounding.
- Nota Random's Timing now really moves notes. Before, a shift longer than a few milliseconds
  was cut short, so most notes played on time.
- Nota Random no longer leaves a transposed note hanging when you bypass it while it sounds.
- Nota Chord no longer leaves notes hanging when you change its shifts while a key is held,
  or when two held keys share a note.
- Reordering or removing effects in Devices no longer scrambles their automation: each lane
  stays on its own device and parameter. Removing a device also removes its automation.
- In the piano roll you can now drag a note's left edge to change where it starts; its end
  stays put.
- Stacked notes (a chord) no longer hide each other's velocity. Grab a stem by its cap to
  pick one, or select several notes and drag any of their stems to move them all together.
  ⇧-click a stem to add it to the selection.
- Duplicating notes (⌘D) now replaces the notes the copy lands on, like duplicating a clip in
  the arrangement. Before, the copy was stacked on top of them.
- When you zoom out in the piano roll, the area past the clip's end is darkened and marked
  with a line, so you can see where the clip ends.
- Right-clicking empty space on a track now always opens a menu. It used to show nothing
  when there was no copied clip.

## [0.41.5] — 2026-09-25

### Highlights
- The clip editor has a fresh look: MIDI and audio clips share one layout with a header, an inspector and a cleaner piano roll.
- Paste Bounced Audio (⌘⇧V) renders a range through a track's instrument and effects and pastes it as a new audio clip.
- Input monitoring on audio tracks lets you hear your mic, interface or another track live through the track's effects.
- Importing audio no longer freezes the app, and re-importing a file you've used before is instant.
- Record and Metronome now need ⌘ (⌘R, ⌘M), so they don't toggle by accident while you play.
- Fixes for clip duplication, notes held at the playhead, and track names in sidechain pickers.

### Added
- **Paste Bounced Audio** (⌘⇧V, Ctrl+Shift+V on Windows/Linux; also in the Edit menu),
  like in Ableton Live. Select a range on any audio or MIDI track with Shift+drag, click an
  audio track, and press ⌘⇧V. The range is rendered through the track's instrument and all
  its effects, then pasted there at the playhead as a new audio clip, replacing what was
  under it. You can also right-click an audio track and choose **Paste bounced audio** to
  paste at that spot. The render runs in the background with a progress bar, and one undo
  removes the paste.
- **Input monitoring** on audio tracks: the headphones button right of the track's input
  selector lets you hear the input live through the track's effects and fader, whether or
  not the transport is playing, like Ableton's Monitor "In". The input can be your audio
  interface or microphone, another track, or a return. While monitoring is on, the track
  plays its input instead of its clips. Soloing the monitoring track doesn't mute the track
  it listens to. The Master input can't be monitored because it would feed back, so the
  button is dimmed when Master is selected. Monitoring is saved with the project.
- Preferences → Audio: **Play test tone** plays a 440 Hz sine through the master so you can
  check the output, and **CPU check** measures the audio load for 5 seconds and tells you
  whether the current buffer size leaves enough headroom. The test tone now fades in and out
  instead of clicking.
- **Importing audio no longer freezes the app.** A dropped or imported file (WAV, FLAC,
  MP3) shows up at once as a greyed-out **Processing…** track whose waveform fills in as
  the file loads; tempo detection and warping run in the background, and when it's done
  the track takes its colours and is selected. Deleting the track while it's processing
  cancels the import. Long clips also draw faster when you move or trim them.
- **Analysis cache in the project folder.** Nota remembers each imported file's waveform
  and tempo in the project's `analysis/` folder (not next to your audio, as `.asd` files
  are), so importing the same file again shows its whole waveform right away and skips
  tempo detection.

### Changed
- **The clip editor has a new look.** MIDI and audio clips now share one layout: a header
  with the clip's name and modes, an inspector on the left, and the canvas. The piano-roll
  keyboard is dark, so the notes stand out, and selected notes are brass. The ruler shows
  beats only, with the loop as a brass strip along the top. Clip Tools previews show as
  brass outlines over your notes, and **Apply** lights up only when there is something to
  apply. Envelopes draw over the dimmed notes instead of replacing the roll. In audio
  clips, the on/off buttons are switches, Envelope is a tab next to Sample, warp markers
  have their own strip above the waveform, and the audio past the clip's end is darkened.
- The audio engine now has its own version (starting at 0.2.5, shown in About) instead of a
  fixed 0.1.0; it's bumped with each release that changes the engine.
- Record and Metronome now need ⌘ / Ctrl: **⌘R** toggles Record and **⌘M** the metronome, so
  bare R and M no longer flip them by accident while you play. The Mixer moves to **⌘⇧M**.

### Fixed
- Duplicating a clip (⌘D) now places the copy right after it, even when other clips follow.
  Before, the copy jumped past the last clip on the track. Like dragging, it replaces the
  part of any clip it lands on.
- A MIDI note that is already held at the playhead now sounds when you press Play in the
  middle of it, drag the playhead onto it during playback, or loop back into it. Before,
  only the next note in the clip played. Dragging the playhead during playback also
  releases the notes that were sounding, so they no longer hang.
- Sidechain and source pickers on devices (Compressor, Dynamic EQ-8, Ceiling, Shutter,
  Auto Filter, Auto Shift, Level, Prism, plugins with a sidechain input) and the Mixer's MIDI
  source list now name tracks the same way as the arrangement — e.g. an instrument track you
  haven't renamed shows its instrument's name instead of "Track 2" or "2 · Audio".

## [0.41.0] — 2026-09-24

### Highlights
- **Drum kits grow up.** Nota Rhythm and the Drum Rack now share one library of 25+ kits,
  each with its own per-pad effects and eight ready-made macros (Tune, Decay, Hats, Drive,
  Room, Echo…); Rhythm voices get their own effect chains and the kicks, snares and claps
  are reworked.
- **Four new effects.** Nota Chorus, Phaser and Flanger for movement, and Nota Lens — a
  spectrum analyzer and oscilloscope — to see what your sound is doing.
- **Sampler, Pendulum and Physical redesigned.** New cards with live graphs, grouped
  automation menus and around 30 factory presets each (Rhythm now ships 29 kits).
- **Almost every effect redrawn to show what it does.** Compressor, Auto Filter, Vintage,
  Valve, Utility, Shutter, Auto Shift, Beat Repeat, Ceiling, Crush, the EQs, Level, Forge
  and Orbit now display the signal working, and many gain new controls — Auto Shift becomes
  a full vocal tuner, Orbit syncs to tempo, EQ-8 gets slopes and mid/side.
- **Smaller comforts.** Preset browsing in a rack device's GUI window, a banner on the
  welcome screen when a new Nota version is out, and a batch of fixes for racks, the
  Sampler and several effects.

### Added
- **Presets in a rack chain's GUI window.** Opening **GUI** on an instrument or effect
  inside an Instrument Rack, Drum Rack or a Nota Rhythm voice's effects now shows a header
  with the device's name and the same **‹ preset ▾ ›** picker as the main device cards, so
  you can browse and switch presets right there.
- **New-version notice on the welcome screen.** When a newer Nota release is on GitHub,
  the launcher shows a banner with the version number and a **Download** button that opens
  the release page. Without an internet connection nothing is shown.
- **Macros for the Drum Rack and Nota Rhythm, and every kit comes with its own.** The Drum
  Rack has a new **Macro** tab and Rhythm a **MACRO** mode in its centre panel (click MACRO
  next to VOICE). Each shows eight knobs over the whole kit, each with its name and where it
  goes ("→ Reverb · Snare, Clap"); an unassigned knob shows as an empty dashed slot. The Drum
  Rack's right panel lists the selected macro's receivers, with each range as a band whose
  ends you can drag. In Rhythm, right-click a macro to open the same list. **Map** can target
  a pad's own Volume / Pan / Tune / Decay (or a voice's params, or the kit's Swing / Glue),
  the pad instrument's params, and **the built-in effects on the chain**. "All pads" and
  "Every Reverb" map the same target on every pad in one go. The 25 factory kits load with
  macros made for them: **Tune**, **Decay** (the drums that ring; how short it goes depends
  on the kit), **Hats**, **Drive** (**Tape** on the lo-fi kits: the kick's saturation),
  **Room** (the snare and clap reverbs), **Echo** (**Dub** on *Yard*: the hat and percussion
  delays) and **808**/**Sub** on kits with a bass pad. Every range is built around the value
  the kit loads with, so a freshly loaded kit sounds exactly as before. Macros automate,
  MIDI-learn, save with the project and copy with the track. MCP: `get_rhythm_macros`,
  `set_rhythm_macro`, `map_rhythm_macro`, `unmap_rhythm_macro`; `add_macro_mapping` takes
  device -2 for a pad's own controls.
- **Nota Rhythm and the Drum Rack share one set of kits.** Rhythm's own synth presets are
  gone; the 25 factory drum kits now load onto its eight voices too — from the card's kit
  picker, from the kits listed under Nota Rhythm in the browser, or by dropping a kit on a
  Rhythm track (the steps stay). Each voice takes the kit's pad on its own MIDI note (Kick,
  Snare, Clap, Rim, both hats, the high tom) plus a percussion pad, so a note plays the same
  sound in either instrument. A new Rhythm starts on *Kompakt*; a kit voice shows its
  sample's name in the kit list.
- **Every kit pad comes with its own effects,** as ordinary devices on the pad's chain (or
  the Rhythm voice's): parallel Tube saturation on the kick (Tape on the lo-fi kits), a short
  pre-delayed plate on the snare, a room on the clap, a quiet high-passed 1/16 ping-pong on
  the closed hats and a dotted-1/8 one on the open hat and percussion. Each kit scales its
  space and drive to its style, pads with room already in the sample get less reverb, and
  every effect adds to the hit without changing it (its dry stays at unity; the kick stays
  level-matched). Toms, cymbals and 808 bass stay dry.
- **Nota Rhythm: effects per voice.** Each voice has its own insert chain of built-in
  effects before the kit bus — the voice editor's new **FX** tab shows it with the Drum
  Rack's device slots: click one for the effect's own card, bypass or remove it, add from
  the menu or drop an effect from the browser. The chains save with the project and copy
  with the track; the kit list marks the voices that have effects. MCP:
  `get_rhythm_voice_fx`, `add_rhythm_voice_fx`, `set_rhythm_voice_fx`,
  `remove_rhythm_voice_fx`, and `add_rhythm_kit_track`; `load_drum_kit` also takes a Rhythm.
- **Nota Rhythm's editor is now the almanac's card, with the new mockup's features.** The
  drum machine moves from its 900 px layout onto the 700 × 260 frame: the **kit** on the
  left, the selected **voice** in the middle, a fixed 186 px **Perform** rail, a full-width
  **step** strip and a status line.
  - **Kit** — the eight voices with their hue, SYN / SMP. Clicking a voice selects it and
    plays it; drop a file on it to load a sample; right-click to load, switch source or
    clear its steps.
  - **Voice · Synth** — the **hit** contour (amp over the pitch drop, the pitch and decay
    times in the corner) is a control: drag across for Decay, up / down for Tune. Then Tune,
    Decay, Punch, Tone, Drive, Level.
  - **Voice · Sample** — new per-voice **Start**, **Length** and **Reverse**: the file draws
    in the voice's hue with the played region between two brass lines you drag, and the play
    position in teal. Load file… sits in the header; a fresh sample plays at its own pitch.
  - **Perform** — Swing, Human, Accent as teal sliders, **Master**, and new **Glue**: a bus
    compressor on the whole kit (0 = off) whose makeup never makes a hit louder than it came
    in. An output meter beside them.
  - **Step** — brass steps with their number, bright brass accents and new **quiet steps**
    (a brass outline; ⌥-click), a teal velocity lane, banks A–D in teal. Drag across to
    paint, drag up / down or scroll for velocity; right-click for accent / quiet / velocity,
    fills (beats, 8ths, 16ths, off-beats), shift left / right, reverse and clear. Right-click
    a bank to copy it to another or clear it.
  - The status line reads the voice and its steps ("steps 1 · 5 · 9 accent · 13"); the
    header counts the sounding voices. Edits made over MCP show up on the card at once.
- **MCP: Rhythm tools grow.** `get_rhythm` now returns each voice's sound (with tune and
  decay in units), its sample, the row as text, the groove, the playing step, a summary and
  a parameter guide. New: `set_rhythm_pattern` (rows as text — `x` on, `X` accent, `o`
  quiet), `set_rhythm_voice`, `set_rhythm_perform`, `copy_rhythm_bank`,
  `clear_rhythm_voice`, `select_rhythm_voice` and `audition_rhythm_voice`.
- **Nota Rhythm ships 29 factory kits** (was 6) — classic machines, house / techno / electro,
  hip-hop and breaks, world and brushes, glitch and ambient textures. A kit sets the sound
  and keeps the pattern and each voice's sample region; your own kits can now be saved as
  presets too.
- **Nota Sampler's editor is now the almanac's card, with the new mockup's features.** The card
  moves onto the 700 × 260 frame the other instruments use: a **Sample** / **Pitch** / **Env** /
  **Filter** tab panel with a one-line reading beside the tabs, a fixed 186 px rail and a
  status strip:
  - **Sample** — the waveform with Start / End and the loop (drag them, double-click resets),
    the crossfade zone drawn in, Loop Off / Fwd / Ping / Rev, Crossfade, a new **Gain** (±24 dB
    before the envelope), **Snap to zero** and a new **Trim silence** (Start and End to where
    the sound begins and fades out).
  - **Pitch** — a keyboard C2 … C6 that follows the root: click a key to make it the root; the
    key that plays the sample at its own pitch is outlined and the note sounding now is teal.
    Transpose, Detune, a new pitch **Keytrack** (100 % chromatic … 0 % every key plays the
    root), the root stepper and **Detect from file name** ("Piano_C4.wav" → C4).
  - **Env** — the amp envelope as a graph you drag (attack, decay + sustain, release), with
    the loudest voice riding it in teal; A / D / S / R and a Vel → Vol switch.
  - **Filter** — the filter's real response (the engine's SVF) — drag for cutoff and
    resonance, the cutoff the voice actually hears shown in teal; Type, Cutoff, Reso,
    Keytrack and a new **Env → Cutoff** with its depth (±6 octaves).
  - **Rail** — Poly 16 / Mono / Choke, Volume, Pan, a new **Glide** (a slide from the last note;
    in Mono it is legato — no retrigger, and a released key slides back to the one still
    held), a new **Output** level, Vel → Vol and the output meter.
  The same editor opens for a Sampler inside a Drum Rack pad or an Instrument Rack chain.
- **Nota Sampler ships 30 factory presets** — plucks and keys, looped pads, bass with glide,
  choked drum hits, lo-fi and telephone colours, envelope sweeps. A preset shapes the sound
  and leaves the loaded sample and its Start / End / loop points alone (unless it names them),
  and the Sampler can now be saved as a user preset too.
- **MCP: `read_sampler` and `set_sampler`.** Read a Sampler track — a summary, a guide to every
  parameter, the sample (file name, length), the root its file name suggests, where the sound
  starts and fades out, every setting in real units and the live voice (play position,
  envelope stage, note, the cutoff it hears) — and shape it in seconds, dB, semitones, Hz and
  words ("Ping", "LP", "Mono", root "A3"), including Trim silence, Snap to zero and Detect
  root. `add_sampler_track` / `load_sampler_sample` take `detectRoot`; `get_sampler_info`
  returns the file name.

- **Nota Pendulum's editor is now the almanac's card, and it shows the balls the engine is
  actually swinging.** The card moves onto the 700 × 260 frame the other instruments use — a
  **Balls** / **Voice** tab panel with a one-line reading beside the tabs, a fixed 186 px ball
  rail and a status strip:
  - **Balls** — Free / Sync, the division (or, in Free, the swing time), a bipolar Rate and
    the Motion curve; then **one lane per ball**: x is pitch, low to high, the chord's degrees
    as ticks, the wall the ball came from, the wall it strikes ("hit"), and in teal how long
    until it reaches the wall ahead. Under the lanes, the **bar**: the generated notes land on
    its 1/16 grid — this bar in brass, the last bar's notes ahead of the playhead in deep
    brass — so the lanes say why a note, the bar says when.
  - **Voice** — Keys / Glass / Saw / Sqr / Bell, Tone, Bright, FM and **Length** (the note
    gate, now on the card), the envelope and Volume, with the last generated note and a level
    bar per sounding voice.
  - **Rail** — every ball's division, rate, phase and note, always in view, the one that fired
    last lit. Under it: the ball count, Sort and Quantize, Hold / First note / Reset on Balls;
    the spread (rate, detune, pan and — new on the card — the **Humanize amount**), a
    **Scale** menu (root and mode in one place) and Humanize / Reset on Voice.
  The header shows the ball count. Everything comes from the engine's telemetry, so the lanes
  and the bar follow the audio thread (a Pendulum inside a rack chain swings from its
  parameters instead).
- **MCP: `read_pendulum` and `set_pendulum`.** Read a Nota Pendulum track — a summary, a guide
  to every parameter, the held chord, each ball's phase, position, direction, note and time to
  the wall, and the notes on the bar's grid — and shape it in musical terms: balls, rate in
  percent, division or free seconds, motion, quantize, sort, spread, hold, first note, wave and
  a scale like "A minor penta".
- **Nota Pendulum ships 28 factory presets** (was 6) — music boxes and bells, pentatonic and
  modal patterns (Pentatonic Rain, Dorian Drift, Mixolydian Sun), saw and square arps, FM
  glints, reverse and bouncing patterns, a held pad, and slow free-running swings.

- **Nota Chorus.** A new built-in audio effect (kind 25): modulated delay voices in three modes —
  **Classic** (two voices, left and right, on 8 ± 5 ms), **Ensemble** (three voices 120° apart on
  12 ± 6 ms, the string-machine shimmer) and **Vibrato** (the pitch wobble alone, wet only). The card
  follows the new mockup on the 700 × 260 frame:
  - **LFO.** Hz or Sync, the mode, the rate large with its period, a free rate from 0.02 to 8 Hz or a
    synced note value from 4/1 to 1/16 with triplets (locked to the bar while the transport plays),
    **Offset** — the right voice behind the left, 0–180° (Ensemble spreads its voices on its own) —
    and an **HPF** on the wet input (off, or 20 Hz – 2 kHz) that keeps the lows dry and centred.
  - **Voices.** Every voice over two LFO cycles — its delay (τ) or its detune in cents (ct) — with a
    running head; drag up or down for Amount, double-click resets it. Under it, the stereo field:
    where each voice sits and how far it is detuned right now.
  - **Voice.** Amount, a bipolar Feedback (±90 %), Width (0–200 %: mono to side +6 dB), Warmth (a
    darker, gently saturated bucket-brigade line) and Mix (locked to wet in Vibrato), with the largest
    detune and the delay range. The header names the state: 2 or 3 voices, wet only, or resonant
    past ±60 % feedback. Changing the mode fades instead of jumping the delay.
  - A status line says what you'll hear — the detune and delay range, or a warning when Mix is at
    zero or the feedback rings.
  All eleven controls are device parameters, so automation, MIDI learn, A/B compare and project save
  work as everywhere else. **34 factory presets**, from Wide Duo and Dark BBD to String Machine,
  Solina Strings, Tape Wobble and Rotary Throb.
- **MCP: `read_chorus` and `set_chorus`.** Read what a Nota Chorus is doing (the settings in units,
  each voice's delay and detune now, the sweep and the largest detune) and set it in units — mode,
  rate or division, offset degrees, HPF in Hz, amount, feedback, width, warmth and mix in percent.
- **Nota Phaser.** A new built-in audio effect (kind 24): a chain of all-pass stages whose
  corner an LFO sweeps, cutting moving notches into the spectrum — from a gentle 4-stage swirl to a
  deep, whistling 12-stage sweep. The card follows the new mockup on the 700 × 260 frame:
  - **LFO.** Sine, Tri or Saw; a free rate from 0.02 to 8 Hz or a synced note value from 4/1 to
    1/16 with dotted and triplet values, locked to the bar while the transport plays. The rate
    reads large with its period, and **Stereo** offsets the right channel's sweep by up to 180°.
  - **All-pass response.** The live frequency response of both channels, left in brass and right
    in teal, with the corner dashed and every notch ticked on the top edge. Drag the graph left or
    right to move Center, up or down for Feedback; double-click resets both. Under it, the corner
    frequency of both channels over two LFO cycles with a running head.
  - **Stages.** 2, 4, 6, 8 or 12 stages (half as many notches), Center (50 Hz – 5 kHz), Depth up
    to ±3 octaves, a bipolar Feedback (±95 %) and Mix, plus the range the corner sweeps with the
    first notch and how deep the notches cut. The loop is solved without a unit delay, so the
    sound matches the drawn curve; negative feedback flips the wet polarity, moving and widening
    the notches (one fewer). Changing the stage count fades instead of clicking. The header names
    the mode: positive, negative, resonant or clean.
  - A status line says what you'll hear — stages, notches and the corner's sweep in Hz and
    octaves, or a warning when the phaser whistles or Mix is at zero.
  All ten controls are device parameters, so automation, MIDI learn, A/B compare and project save
  work as everywhere else. **35 factory presets**, from Script 45 and Small Stone to Deep Space,
  Hollow Step, Whistler and Rotary Fast.
- **MCP: `read_phaser` and `set_phaser`.** Read what a Nota Phaser is doing (the settings in units,
  the live corner per channel, the notches and their sweep, the null depth and the peaks) and set
  it in units — stages, waveform, rate or division, stereo degrees, center in Hz, depth in
  octaves, feedback and mix in percent.
- **Nota Flanger.** A new built-in audio effect (kind 23): a comb filter on a short delay
  that an LFO sweeps up and down — the classic jet whoosh, a hollow tube tone, or a metallic
  ring. The card follows the new mockup on the 700 × 260 frame:
  - **LFO.** Sine, Tri or Saw; a free rate from 0.02 to 8 Hz or a synced note value from 2/1
    to 1/16 with dotted and triplet values, locked to the bar while the transport plays. The
    rate reads large with its period, and **Stereo** offsets the right channel's sweep by up
    to 180°.
  - **Comb response.** The live frequency response of both channels, left in brass and right
    in teal, with the first notch marked. Drag the graph left or right to move the notch
    (Delay), up or down for Feedback; double-click resets both. Under it, the delay of both
    channels over two LFO cycles with a running head.
  - **Delay line.** Delay (0.1–8 ms), Depth, a bipolar Feedback (±95 %) with − / 0 / + snaps,
    and Mix, plus the range the first notch sweeps and how deep the notches cut. Negative
    feedback also flips the wet signal's polarity, so the comb mirrors instead of flattening
    out. The header names the mode: positive, negative, resonant or through.
  - A status line says what you'll hear — the notch sweep in Hz and the delay range, or a
    warning when the comb rings or Mix is at zero.
  All nine controls are device parameters, so automation, MIDI learn, A/B compare and project
  save work as everywhere else. **31 factory presets**, from Jet Plane and Hollow Bar to Tin
  Robot, Laser Zap and Vibrato.
- **MCP: `read_flanger` and `set_flanger`.** Read what a Nota Flanger is doing (the settings in
  units, the live delay per channel, the notch and its sweep, the null depth and the peaks)
  and set it in units — waveform, rate or division, stereo degrees, delay in ms, depth,
  feedback and mix in percent.
- **MCP: `read_physical`.** Ask a Nota Physical track what it is: a one-line summary of the
  patch, a guide to every parameter's values, the sounding voices, the last struck pitch, the
  output peak and both resonators' 16 partials as the engine tunes them (Hz, level, ring
  time, whether each one sounds).
- **Nota Lens — analyzer and oscilloscope.** A new built-in audio effect (kind 22) that shows
  you what a track is actually doing. Drop it anywhere in a chain; it passes the audio through
  untouched and adds no latency. One card, three views behind tabs:
  - **Spectrum** — FFT of 512 / 2048 / 4096 / 16384 points with a Hann, Blackman-Harris or
    flat-top window, frame averaging, fractional-octave smoothing, adjustable fall time, a
    pink-noise tilt so a balanced mix reads flat, and a peak-hold trace with its own hold
    time. Move the pointer over the curve to read a frequency, its note and cents, and its
    level. A 0.25 sine reads its own −12.0 dBFS.
  - **Scope** — a triggered oscilloscope that behaves like a bench instrument: the trace is
    pinned to the trigger point and stands still, older passes fade out behind it. Auto /
    Normal / Single triggering on a rising or falling edge, with a level you drag on the
    trace and a holdoff. Time/div from 20 µs to 20 ms, volt/div from 0.02 to 2. A/B cursors
    you drag for Δt, 1/Δt, ΔV and the matching note, and **Export WAV** to write the captured
    window to disk.
  - **Waterfall** — a spectrogram over the last 4, 12 or 60 seconds, with gain, floor,
    contrast and FFT overlap.
  Plus a permanent SCALE rail (dB top and range, or volt/div and time/div), a live status
  line (peak, crest, momentary LUFS, L/R correlation), Freeze, an optional note grid, a
  linear or logarithmic frequency axis, and an L+R / L / R source that can read Mid/Side
  instead. All 37 controls are device parameters, so automation, MIDI learn, A/B compare and
  project save work as they do everywhere else. **32 factory presets** across the three views.
- **MCP: `read_analyzer`.** Ask for what a Nota Lens is measuring and get it back parsed —
  the summary line, the scope measurements, the A/B cursor readings, 31 third-octave band
  levels and the strongest spectral peaks with note names. `get_device_text` on a Lens
  returns the same reports as text.
- **MCP: sidechain routing and `read_dynamics`.** `set_device_sidechain` / `get_device_sidechain`
  route a key into a Compressor (or any device that takes one) — source track, pre/post tap,
  detector gain — so an assistant can set up ducking on its own. `read_dynamics` returns
  what a Nota Compressor is doing: gain reduction, input / output peak and RMS, the key
  level, the effective attack and release, look-ahead latency and how often it kicked in.

### Changed
- **The factory kits' kicks, snares and claps are reworked** (the kits re-render once, on
  the next launch). Kicks sit lower and read as kicks: the upper "knock" is a short tick
  instead of a ~220 Hz ring, the pitch sweep is capped at a few tens of milliseconds, the
  drive is odd-order and the click joins after it, and the kicks tuned at 58–70 Hz come down
  to 50–54. Snares were mostly shell — the wires sat 20–30 dB down; now shell and wires
  share the hit (a spectral centroid around 3–4 kHz instead of 1–2) with a 1.5–3 kHz crack,
  and the dance snares get some body. Claps gain the skin-on-skin air above the band. The
  "analog glue" no longer adds low-mid box to kicks or rolls the top off snares and claps.
- **Nota Rhythm's automation menu is grouped** by voice (Kick › Tune, Closed Hat › Decay),
  **Perform** (Swing, Humanize, Accent) and **Master** (Volume, Glue). Ids are unchanged, so
  existing lanes keep working; projects saved before keep their kits and patterns.
- **Nota Sampler's automation menu is grouped.** Its parameters list under **Sample**, **Loop**,
  **Pitch**, **Env**, **Filter**, **Voice** and **Out** (e.g. Filter › Cutoff, Loop ›
  Crossfade); the ids are unchanged, so existing lanes and projects keep working. The six new
  parameters are appended and default to the old sound.
- **Nota Pendulum's automation menu is grouped.** Its parameters list under **Balls**,
  **Motion**, **Voice**, **Spread** and **Scale** (e.g. Motion › Rate, Spread › Humanize); the
  ids are unchanged, so existing lanes and projects keep working.
- **Nota Level is redrawn as a full leveler.** The card follows the new mockup on the 700 × 260
  frame, in the language of EQ-8 and Forge:
  - **Correction.** Manual / Auto sit over a fader around 0 dB. Auto rides it in teal. In
    Manual you drag it, and switching to Manual starts from the gain Auto was riding. The gain
    applied shows in large type, with the reason when something holds it (max gain, max cut,
    true-peak, silence). **MATCH** (Manual) sets the fader to the distance to the target.
    **RESET** (Auto) restarts the measurement from the loudness now, so the ride catches up at
    once. Target and Trim sit under it. Click the Target value for the standards (−9 … −27
    LUFS: streaming, podcast, EBU R128, ATSC A/85 …) or to match another track's loudness.
  - **Loudness.** Mom / Short / Integ over the last 8 s: the input, the output and the target
    with its ±1 LU band. A dot marks the output now. Drag the line to move the target. Under
    it, IN · OUT · Δ · TP.
  - **Meters and response.** IN and OUT against the target, TP against the ceiling, and the
    correction. Fast / Slow, Window and Max Gain. **True-peak safe** with its ceiling in dBTP
    (drag it). A status strip says what the leveler is doing and shows the sample rate, scale,
    look-ahead and correlation.
  - **Scales.** Momentary 400 ms, Short-term 3 s, Integrated 12 s with BS.1770 gating.
    **Window** is now the glide time: Slow glides over all of it, Fast over a quarter.
  - **Silence holds.** Before the first signal, and while the input is too quiet to level
    (more than 20 LU under its own 12 s level, more than Max Gain + 12 LU under the target, or
    under −70 LUFS), the measurement and the gain hold. Pauses and release tails no longer get
    pumped up into noise.
  - **Look-ahead limiter.** True-peak safe is now a look-ahead limiter (5 ms on Fast, 20 ms on
    Slow) that never lets a true peak through above the ceiling. Its latency is reported, so
    delay compensation keeps the track in time.
  - **Compatibility.** The manual **Gain** is appended (0 dB by default), so projects, racks
    and presets saved before this open. Older projects that had Auto off held the correction
    they had reached. They now apply the manual Gain (0 dB), so press MATCH once.
  - **30 factory presets**, up from six: delivery targets (EBU R128, ATSC A/85, Apple Music,
    YouTube, Audiobook ACX, Cinema Dialogue, Game Audio …), speech riders, music and mixing
    (Gentle Rider, Gain Staging −18, Mix Bus −20, Music Bed −28 …) and static ones (True-Peak
    Guard, Static Boost +6). The six earlier presets keep their names.
  - **MCP: `read_level`, `set_level`, `level_match`.** `read_level` reports the mode and state,
    the target (or the reference), the loudness in and out on every scale, the distance to the
    target, the correction and what holds it, the limiter, true peak and latency. `set_level`
    edits Level in LUFS, dB and seconds and routes a reference. `level_match` is MATCH.
    `get_device_text` gives a summary, a live reading and a parameter guide. `device_action` 0
    is RESET and 1 is MATCH. Every parameter automates, MIDI-learns and saves in a preset.
- **Nota Forge is redrawn, and every stage gets its own shape.** The card follows the new
  mockup on the 700 × 260 frame, in the language of EQ-8:
  - **Stages.** On the left the routing (Serial / Parallel / M/S / Multi) sits over the three
    stages. Each stage shows its on dot, its type and the role it plays: in **M/S** stage 1
    drives the Mid, stage 2 the Side and stage 3 the recombined signal; in **Multi** stage 1
    takes the lows (below 180 Hz), stage 2 the mids and stage 3 the highs (above 2.4 kHz).
    Drag a stage's output dB up or down to trim it. Drive and a teal Feedback sit under it.
    Click a stage to select it.
  - **Shape per stage.** The selected stage gets its type (Tube, Tape, Diode, Fuzz, Fold,
    Digital) and three knobs: **Bias** (asymmetry, ±100 %), **Tone** (a ±12 dB tilt after the
    stage) and **Width** (the stage's stereo image, 0 … 200 %). Before, Bias, Tone and Width
    were shared by all stages.
  - **Transfer and harmonics.** Amount, Wet and Out sit over the transfer curve. In M/S and
    Multi the curve shows the selected stage. Every stage also shows faintly on its own, the
    LFO-modulated curve is dashed teal, and a dot marks where the input sits now. Drag the
    curve for Amount. Under it, harmonics 2 … 9 of a −6 dB sine show odd partials in brass,
    even ones in ink, and the THD with its character (odd-heavy, even-heavy, mixed). The
    curves and harmonics come from the engine's own shapers, so they match what you hear.
  - **Modulation and quality.** LFO → Drive, Env → Tone and Rate, with a Sync switch. Sync
    offers eight divisions from 2 bars to 1/64. Oversampling Off / 2× / 4× / 8×. A status strip
    warns when Digital or Fold runs without oversampling. It also shows the sample rate,
    oversampling, latency and CPU.
  - **Compatibility.** The per-stage Bias / Tone / Width are appended and default to neutral.
    The old shared Bias, Tone and Width stay as master offsets, so projects, racks and presets
    saved before this sound the same. When a master offset is set, the status strip says so.
    Mid/Side and Multiband now follow the stage roles above (Multiband crossovers moved from
    200 Hz / 2 kHz to 180 Hz / 2.4 kHz), so older projects that use these two routings sound
    somewhat different.
  - **32 factory presets**, up from six: warmth, drive, destruction, parallel, mid/side,
    multiband and moving presets (Drum Glue, Warm Master, Wide Air, Low-End Only, Breathing
    Drive …). The six earlier presets keep their names.
  - **Automation** lists the stage params under Stage 1 / 2 / 3 and the LFO in its own group.
  - **MCP: `read_forge`, `set_forge`, `set_forge_stage`.** `read_forge` reports the routing,
    each stage with its role, THD and harmonics, the curve, the modulation, the meters and
    the aliasing warning. `set_forge` and `set_forge_stage` edit Forge in dB, % and names.
    `get_device_text` gives a summary, a live reading and a parameter guide, and
    `device_action` 0 restarts the LFO and resets the meters.
- **Nota Orbit is redrawn, and its LFO can follow the tempo.** The card follows the new mockup on
  the 700 × 260 frame, laid out like Level and EQ-8:
  - **LFO.** Pick the waveform and switch between **Hz** and **Sync**. The rate shows as a large
    readout with its period in ms. Rate and Shape sit under it.
  - **Sync.** The rate becomes a note value from 4/1 to 1/32, with dotted and triplet values.
    While the transport plays, the LFO locks to the song position and restarts on the bar (a
    2/1 or 4/1 cycle restarts every 2 or 4 bars). When the transport stops, it keeps running
    at the synced rate.
  - **Glide on S&H.** On S&H, Shape becomes **Glide**, a slide from one random step to the
    next. The right channel now plays the same steps as the left, one Phase later. At 0° the
    steps move both channels together, as a random tremolo; at 180° they pan.
  - **Gain graph.** Both channels' gain over two cycles (L brass, R teal), with the floor the
    depth reaches in dB and a running head with the gain dots. Drag up / down for Amount and
    left / right for Phase. Double-click resets both. Under the graph, a line shows where the
    sound sits between left and right, and the swing it covers.
  - **Motion.** Amount, Phase and Mix; **0° / 90° / 180°** buttons for the phase; the mode the
    phase makes (tremolo, auto-pan or offset pan); and OUT L / OUT R meters with each
    channel's gain. A status strip explains what you hear and shows the sample rate, tempo and
    whether the LFO is free or synced.
  - The channel gains now glide over about 1 ms, so Square and a jump in the transport no
    longer click.
  - **Compatibility.** Sync and Division are appended and default to Hz, so projects, racks
    and presets saved before this open unchanged.
  - **31 factory presets**, up from six: free and synced pans, tremolos (Chop Trem, Vintage Amp
    Trem, Sidechain Pump, Helicopter), random steps and glides, and subtle motion. The six
    earlier presets keep their names.
  - **MCP: `read_orbit`.** It reports the settings, the rate and period, the mode, each
    channel's gain now, the pan and its swing, whether the LFO is locked to the song, the
    tempo and the levels. `get_device_text` gives a summary, a live reading and a parameter
    guide with the Division table. `device_action` 0 restarts the LFO and 1 resets the
    meters. Every parameter automates, MIDI-learns and saves in a preset.
- **Nota EQ-8 is redrawn with slopes, mid/side and global controls.** The card follows the new
  mockup on the 700 × 260 frame, laid out like Dynamic EQ-8:
  - **Band chips and graph.** A row of eight chips (number, type, channel, frequency) sits over
    the response graph. Drag a node for frequency and gain, use the wheel for Q. Double-click a
    node to switch its band on or off; double-click empty space to switch on a free band there.
    Right-click a node for its type, slope, channel and on.
  - **Slope.** Low cut and high cut now go 12, 24 or 48 dB/oct. The steeper slopes are
    Butterworth, and Q still sets the resonance.
  - **Channel.** Each band works on the stereo signal, the Mid, the Side, or the left or right
    channel alone. When any band works on the Side, the graph draws the Side curve in teal
    next to the Mid.
  - **Global.** Scale multiplies every shelf and bell gain (0 … 200 %). Output is ±12 dB.
    Auto gain takes back the average lift of the shelves and bells, so you hear edits at the
    same loudness.
  - **Analyzer.** The spectra now come from the engine. Pre shows the input; Post shows the
    output over a dimmer input; Off hides both.
  - **Selected band panel.** Type, FREQ / GAIN / Q (RESO on the cuts), SLOPE, CHANNEL and the
    GLOBAL controls. A status strip shows the summary, the output with the auto gain in
    effect, the sample rate and CPU.
  - **Compatibility.** Projects, racks and presets saved before this open unchanged: the new
    params default to 12 dB/oct, stereo, 100 %, 0 dB and auto gain off.
  - **34 factory presets.** They cover mix, vocal, drums, instruments, mid/side, left/right
    and repair (hum removal). The four earlier presets keep their names.
  - **MCP: `read_eq8`, `set_eq8_band` and `set_eq8`.** `read_eq8` reports the settings, every
    band, the in / out peaks and both spectra. `set_eq8_band` edits a band, and `set_eq8` sets
    Scale, Output, Auto gain and the analyzer. Both record like hand edits.
    `get_device_text` gives a summary, a live reading and a parameter guide, and
    `device_action` 0 resets the meters. In the automation menu, the params are grouped by
    band.
- **Nota EQ-3 is redrawn as a DJ isolator.** The card follows the new mockup on the
  700 × 260 frame. The crossover slider row is gone; you now drag the crossovers on the graph:
  - **Band strips.** LOW, MID and HIGH each get a strip in their own colour with the band's
    frequency span, a fader from −24 to +6 dB, the value and a KILL. The fader moves by
    relative drag in 0.5 dB steps with a 0 dB detent; hold Shift for 0.1 dB steps.
    Double-click returns it to 0 dB and lifts the kill.
  - **Graph.** Each band's own curve is drawn thin in its colour, the sum in brass, and the
    output spectrum (now from the engine's FFT) behind them. The two crossovers are dashed
    lines with handles along the top. Drag a handle left or right; the low/mid crossover stays
    at most half the mid/high one. Drag anywhere else to ride the gain of the band under the
    pointer. Double-click a handle or a band to reset it.
  - **Over the graph.** The crossover readouts, Output (drag, double-click resets), Range and
    Slope (24 / 48 dB). A status strip closes the card: slope, crossovers, kills, range,
    output, then sample rate, latency and CPU.
  - **Range** is a new parameter. It picks the fader throw: +6 (−24 … +6 dB, the default for
    a new EQ-3) or ±15 (the classic range). Switching it keeps each band's dB. Projects,
    racks and presets saved before it open in the ±15 range and sound exactly as before.
  - **30 factory presets**: DJ kills, bass swaps and isolations, scoops and smiles, clean-up
    curves, and character presets (telephone, AM radio, megaphone). The six earlier presets
    keep their names.
  - **MCP: `read_eq3` and `set_eq3`.** `read_eq3` reports the settings, each band's gain,
    kill, level and gain now, the in / out peaks and the output spectrum. `set_eq3` plays the
    EQ in dB and Hz in one call, recorded like a hand edit. `get_device_text` gives a summary,
    a live reading and a parameter guide, and `device_action` 0 resets the meters.
- **Nota EQ-3 now sums flat.** The 48 dB/oct slope is now a true Linkwitz-Riley 8.
  Before, it left a 6 dB dip at each crossover. The low band is also phase-aligned with the
  mid/high split, so with every band at 0 dB the output matches the input at any crossover
  setting and either slope.
- **Nota Dynamic EQ-8 is redrawn around its graph, and each band gets its own key.** The card
  follows the new mockup on the 700 × 260 frame: the response graph takes almost the whole
  width, a row of eight band chips sits over it, the selected band is edited in a panel on the
  right, and a status strip closes the card:
  - **Graph** — the live response in brass, the static one as a teal dashed line while they
    differ, the output spectrum under them (from the engine's FFT) and the selected band's own
    curve. Every band is a numbered node, off bands included; a dynamic band grows a whisker
    to where its range can take it, with a dot riding it at the gain it has now. A tooltip by
    the selected node reads the band and, for a dynamic band, its gain now with a 2-second
    history. Drag a node for frequency and gain, the wheel over it for Q, double-click it to
    switch the band on or off, double-click empty space for a new bell there; right-click
    keeps the type / mode / on / solo menu.
  - **Band chips** — number, type and frequency of all eight bands, with a bar showing how
    much of its range each dynamic band uses right now. Click to select, double-click to
    switch a band on or off.
  - **Band panel** — On, the type (HP · LS · Bell · Notch · HS · LP), FREQ / GAIN / Q knobs (Q
    reads RESO on the cuts), the dynamics mode (Static · Duck · Lift), THRESH with the band's
    level marked on it, RANGE, ATTACK, RELEASE, the key and Solo. Range is set by magnitude;
    Duck starts as a cut and Lift as a boost, and the arrow by the value flips it (upward /
    downward expansion).
  - New **Dynamic** master switch: off parks every band on its static gain, to hear what the
    dynamics do. New per-band **Key**: Self, or Ext — the key track (click Ext to pick it). The
    old all-bands Sidechain switch still works and hands over to the per-band keys when a
    band is set back to Self.
  - The **Output** gain now has a control: drag the OUT readout in the status strip.
  - **33 factory presets**, up from six — vocal (de-essers, tame, presence, proximity, air,
    podcast), mix and master (bus air, glue, mud, harshness, loudness contour), drums, bass,
    keyed ducking (kick ducks bass, vocal pocket, voice-over space), instruments, expansion
    and a static cleanup. The new parameters are appended and default to the old sound, so
    older projects and presets open unchanged; the automation menu lists the parameters
    under Band 1 … Band 8. `get_device_text` returns the status line, the live reading and a
    guide to the parameters, the new `read_dynamic_eq` returns every band with its level and
    gain now plus the spectrum, and `set_dynamic_eq_band` edits a band in one call.
- **Nota Crush shows its steps, its spectrum and its transfer curve, and gains Auto gain and a
  DC filter.** The card moves onto the 700 × 260 frame of Ceiling and Beat Repeat — a CRUSH
  column (input and output), a centre panel with **Quantiser**, **Spectrum** and **Transfer**
  tabs, a **Grit** / **Output** panel and a status strip. The slider row over the graph
  becomes Bits / Rate / Drive / Wet knobs under it, Mode a switch over it, Anti-alias moves
  next to it:
  - **Quantiser** — 10 ms of a sine held and quantised to the real hold length, the steps
    over the level grid (enlarged above 4 bits, and it says so). Drag up / down for Bits,
    left / right for Rate. Shows the rate against the project's, one sample of how many is
    kept, and the quantisation noise.
  - **Spectrum** — the output in 40 bands from an FFT in the engine: brass where it is the
    signal, teal where the crush added something — bright above the reduced Nyquist (the
    images); a dashed outline where the post filter took signal away. Drag the Nyquist line
    for Rate and the filter line for the post filter. Shows the images above the Nyquist and
    THD+N.
  - **Transfer** — the input → output curve through Drive, the mode and the real level count,
    with a dot where the signal peaks, next to the form it makes of a sine. Drag for Drive.
    Shows how many times Fold folds the signal.
  - **Grit** holds Dither, Jitter, Noise, the post filter and the gain, with a Result box —
    bits and rate, and whether the filter cuts the images. **Output** measures in, out and
    the crest factor, and holds the new switches.
  - New **Auto gain**: rides the output back to the input's loudness (300 ms RMS, ±24 dB), so
    Bits and Drive stop jumping in level. New **DC filter**: a 10 Hz high-pass on the crushed
    signal.
  - Rate is now a fractional sample and hold, so it sweeps smoothly and automation doesn't
    zipper. Anti-alias is a 4th-order
    Butterworth low-pass instead of a one-pole, so far less folds back into the audible range.
  - **33 factory presets**, up from six — classic lo-fi (tape, sampler, SP-1200, telephone,
    AM, walkie-talkie), retro machines (8-bit, 4-bit, NES, 16-bit console, Game Boy, Speak &
    Spell), subtle texture for buses and hats, destruction (1-bit, aliasing, broken clock,
    bitrot) and folds. The two new parameters are appended and default off, so older projects
    and presets open unchanged. Every parameter automates, MIDI-learns, saves in a preset and
    is reachable over MCP. `get_device_text` returns the status line, the live reading and a
    guide to the parameter values, `device_action` 0 resets the meters, and the new
    `read_crush` returns the settings, the meters, THD+N, the images, the folds, the
    auto-gain correction and the spectrum.
- **Nota Ceiling shows its level, its reduction and its loudness, and gains True Peak, Delta, a
  key high-pass and a loudness target.** The card moves onto the 700 × 260 frame of Beat Repeat
  and Shutter — a LIMIT column (input with the ceiling, reduction, output), a centre panel with
  **Level**, **Reduction** and **Loudness** tabs, a **Meters** / **Detector** panel and a status
  strip. The slider row over the graph becomes Gain / Ceiling / Release knobs under it,
  Character a switch over it, Look-ahead and Link move to the right panel:
  - **Level** — the last 4 s: the input, the part over the ceiling in red and the output, with
    the reduction under it; drag the ceiling line. Shows how far in went to out and how much
    of the time the input was over the ceiling.
  - **Reduction** — the reduction over 4 s, scaled to its depth, with its mean; teal where a
    transient got through to the clip (Punch lets the attack by). Shows the release the auto
    stage is actually using and how many transients reached the clip.
  - **Loudness** — momentary, short-term and integrated LUFS over the last 60 s around a
    **Target** (−23 broadcast … −8 very loud; drag the line for any value), with the loudness
    range (LRA) and PLR. Meters shows the integrated reading against the target.
  - New **True peak**: the detector reads the 4× inter-sample peak, so the ceiling holds in
    dBTP. New **Delta**: hear only what the limiter removes. New **SC HP**: take the lows out
    of the detector so the bass stops pumping the mix. The key source picker stays.
  - Auto release now slows smoothly as the reduction deepens (×1 at 1 dB up to ×5 at 7 dB)
    instead of jumping at 2 dB. Peak holds, max GR and the clip count live in the engine;
    **Reset peaks** clears them, **Reset** on the Loudness tab starts the loudness again.
  - **32 factory presets**, up from six — mastering for streaming, Apple Music, podcast,
    broadcast R128, club and CD, bus and drum limiting, track peak catchers, zero-latency live
    use and squash effects. The four new parameters are appended and default to the old sound,
    so older projects and presets open unchanged. Every parameter automates, MIDI-learns,
    saves in a preset and is reachable over MCP. `get_device_text` returns the status line, the
    live reading and a guide to the parameter values, `device_action` 0 resets the peaks and 1
    the loudness, and the new `read_ceiling` returns the reduction, the peaks and their holds,
    true peak, LUFS M / S / I with the distance to the target, LRA, PLR, the release in use,
    the clip count and both windows.
- **Nota Beat Repeat shows what it captures and repeats, and gains a triplet grid, a filter
  type and a Repeat you can latch.** The card moves onto the 700 × 260 frame of Shutter and
  Auto Shift — a REPEAT column (the input and the repeats' level, the repeat count), a centre
  panel with **Timeline**, **Slices** and **Filter** tabs, a **Character** / **Output** panel
  and a status strip. Interval and Grid move out of the button grid into the row over the
  graph; Chance, Gate, Offset and Variation become knobs under it:
  - **Timeline** — two intervals on the grid, each step a bar of the input level: dry steps
    dim, the captured slice in full brass, every repeat a step dimmer as it decays, with the
    trigger points, bar numbers and the playhead.
  - **Slices** — the last interval's sound with the gate shaded from the offset and the
    captured slice in brass; drag the offset line or the gate's end. New **Triplet** switch
    turns any grid into triplets (the old 1/8T and 1/16T settings still load as they were).
  - **Filter** — the repeat filter's curve, now **LP**, **BP** or **HP**, with Width in real
    octaves; drag the node for the frequency and a band edge for the width. New **Narrow with
    repeats**: each repeat narrows the band and follows the pitch down.
  - **Character / Output** — pitch, pitch decay, decay and volume; a state box (waiting,
    capture, repeat n of N, held); in / repeat / out meters, Mix, **Repeat** and **Reset**.
    New **Latch** makes the Repeat button stay on after a click. Repeat now holds the slice
    it caught until you let go, instead of catching a new one every gate.
  - Bars follow the time signature (1 bar in 3/4 is three beats). Variation now lets the grid
    float up to six doubling / halving steps per trigger. Slice edges are faded so repeats
    don't click.
  - **31 factory presets**, up from six — stutters, glitch, pitch drops (Tape Drop, Dive
    Bomb), filtered repeats, drum and vocal chops, and performance presets for the Repeat
    button. The four new parameters are appended and default to the old sound, so older
    projects open unchanged. Parameter 15 is renamed from *Latch* to **Repeat** (it always
    meant "repeat now"), so a user preset saved with the old *Latch* on now turns on the new
    Latch switch instead. Every parameter automates (the filter's grouped under *Filter* in
    the lane menu), MIDI-learns, saves in a preset and is reachable over MCP.
    `get_device_text` returns the status line, the live reading and a guide to the parameter
    values, `device_action` 0 resets and 1 fires a repeat now, and the new `read_beat_repeat`
    returns the state, the pass, the slice, the repeat's gain / pitch / filter, the levels,
    bar and beat, and the timeline.
- **Nota Auto Shift is a full vocal tuner: it keeps the voice's character, learns the key and
  can follow a MIDI part.** The card moves onto the 700 × 260 frame of Shutter, Utility and
  Valve — a PITCH column (where the voice sits and the correction now), a centre panel with
  **Trace**, **Scale** and **MIDI** tabs, a **Shift** / **Detect** panel and a status strip:
  - **Trace** — the sung pitch and the corrected one over the last two seconds on the
    scale's note lanes, the target lit; key, scale, Auto / Manual / MIDI and Learn above it;
    Amount, Speed, Range and the new **Human**, which keeps vibrato and drift around the
    corrected note instead of flattening them.
  - **Scale** — how long each note was sung (the last ~16 bars) under the scale's notes, and
    twelve note buttons: click one to add or take it out, which makes a **Custom** scale. The
    scale list adds Harmonic and Melodic Minor, Dorian, Phrygian, Lydian, Mixolydian, Blues and
    Whole Tone. **Learn** listens, then sets the key and scale that fit what was sung; **Auto**
    follows it as you go (both match Krumhansl key profiles, with the runner-up shown).
  - **MIDI** — pick an instrument track and the voice is pulled to its notes: the last held
    note or the held notes as a scale, Latch between notes, Oct lock, and **Pitch bend from
    MIDI** with Glide and Bend (steps within the bend range glide, wider leaps jump). The
    guide track can stay muted.
  - **Shift** — Shift, the new **Fine** (±100 ¢), the new **Formant** shift and Mix, the note
    being sung with its frequency and clarity, **Preserve formants**. **Detect** — a voice-type
    source list, the detection range (Low / High), Sensitivity, the Learn result and **Skip
    sibilants** (s, sh and breaths pass unshifted instead of turning metallic).
  - The shifter is new: pitch-synchronous grains taken a whole period apart, so with Preserve
    formants the vowel stays where it was while the pitch moves (a +12 st shift no longer
    sounds like a chipmunk), Formant moves the vowel on its own, the shifted voice keeps its
    level, and with nothing to correct the sound passes through unchanged. The pitch tracker runs on an FFT and only looks inside
    the detection range, so low voices are found and CPU stays low.
  - **34 factory presets**, up from six — correction styles (hard tune, robot, natural, pop,
    R&B, ballad, rap, choir, auto key), scales (blues, dorian, pentatonic …), voice types,
    creative shifts (octaves, chipmunk, monster, gender up / down, doubler, fifth harmony) and
    MIDI targets (harmony lock, melody replace). The 26 new parameters are appended and default
    to the old behaviour, so older projects open unchanged; every one of them automates (the
    scale notes, the detector and the MIDI target are grouped in the lane menu), MIDI-learns,
    saves in a preset and is reachable over MCP. `get_device_text` returns the status line,
    the live reading and a guide to the parameter values, `device_action` 0 resets the
    analysis and 1 runs Learn, `set_device_sidechain` picks the MIDI source, and the new
    `read_auto_shift` returns the pitch, target, correction, scale, sung notes, key guesses,
    the MIDI note and the last two seconds of pitch.
- **Nota Shutter shows the gate working, and gains a shape, trigger mode and a real key
  switch.** The card moves onto the 700 × 260 frame of Utility, Valve and Vintage — a STATE
  column (the input, or the key when a sidechain drives it, with the threshold tick, and the
  reduction), a centre panel with **Signal**, **Envelope** and **Sidechain** tabs, a
  **Detector** / **Meters** panel and a status strip. The threshold and return no longer sit
  in a strip above everything — they are lines on the graph where the gate acts:
  - **Signal** — the input and what passes over the last 250 ms, 1 s or 4 s (click the
    window in the tab bar), with the threshold and the close level to drag up and down, Gate /
    Duck, Lookahead, **Live** to freeze the picture, and how much of the window was open.
  - **Envelope** — one opening drawn from attack, hold, release, shape and floor (upside
    down for Duck); drag the nodes for the times and the floor for the range. New **Shape**:
    Linear ramps, Log (the classic one-pole) or Snap (stays open, then shuts hard). New
    **Retrig**: trigger mode, where each hit fires one attack → hold → release however long
    the sound lasts — for gated reverbs and chopped pads. Openings per bar are counted.
  - **Sidechain** — the key source list, the detector's band-pass (now 12 dB/oct) with its
    HP / LP nodes over the reduction, Listen, and **SC EQ** to switch the band-pass out.
  - **Detector / Meters** — source, threshold, return, floor and a state box (closed, attack,
    open, hold, release with the gain); in / out / GR with the peak, SC HP / LP, range,
    Listen and **Reset**. New switches: **External sidechain** (keep a routed key but listen
    to the track itself) and **Peak hold** (the detector holds peaks, so low notes don't
    chatter the gate).
  - **30 factory presets**, up from six — drums (kick, snare, toms, hats, overheads, room,
    gated reverb, drum trigger), voice (podcast, breaths, dialogue), guitar and bass, pads,
    rhythmic chops and ducking (sidechain pump, bass under kick, voice-over). The five new
    parameters are appended and default to the old behaviour, so older projects open
    unchanged; every one of them automates (the detector's grouped under *Det* in the lane
    menu), MIDI-learns, saves in a preset and is reachable over MCP. `get_device_text`
    returns the status line, the live reading and a guide to the parameter values,
    `device_action` 0 resets the meters and 1 sets the window, and the new `read_shutter`
    returns the state, the gain and reduction, the levels, the open share, the openings per
    bar and the window's history.
- **Nota Physical's editor is now the almanac's card, with a voice mode, a resonator mix and
  the partials it actually rings.** The card moves onto the 700 × 260 frame the other
  instruments use — an **Exciter** / **Resonator** tab panel with a one-line reading of the
  chain beside the tabs, a fixed **Output** rail and a status strip:
  - **Exciter** — the mallet's four knobs › the noise burst: LP / BP / HP, a draggable ADSR
    with its stage times written under it, and level, envelope → filter (in octaves), freq
    and reso.
  - **Resonator** — pick bank 1 or 2, switch bank 2 on, choose its material and the
    structure. The partial window now comes from the engine itself: every partial where the
    last struck note puts it, how loud it is struck and how long it rings, the ones past
    Nyquist left out, the other bank drawn faintly behind, and a count of what sounds. Drag
    it sideways to spread the series (Ratio) and up / down to tilt the highs (Bright). Knobs
    read in real units — decay in seconds, tune in semitones, ratio as its exponent.
  - **Output** — **Poly / Mono**, tune (semitones), fine (cents), note-off, volume, pan and
    the track's meter. The header shows the sounding voices (x/8) or MONO.
- **Nota Physical: Mono and Res Mix.** Two new parameters: **Mono** plays one note at a time
  — a new strike chokes the sounding one with a 4 ms fade, so repeated hits don't smear —
  and **Res Mix** balances resonator 1 against resonator 2 (both at full level in the
  middle, which is how every project saved before sounds). Both automate, save and clone.
- **Nota Physical ships 32 factory presets** (was 6) — mallets (xylophone, glockenspiel,
  bass marimba, soft vibes, balafon), bells (church bell, music box, crystal chime, gamelan,
  singing bowl, wind chimes), percussion (hand drum, steel drum, log drum, cowbell, clave,
  kalimba), plucked, blown and bowed (harp, koto, tine keys, pan flute, blown bottle, bowed
  glass) and textures (metal plate, mono kalimba, sub thump).
- **Instrument automation menus flatten single entries.** A built-in instrument's parameter
  whose name shares its first word with no other one is listed under its full name
  ("Note Off"), not as a one-item submenu.

- **Nota Utility shows where the stereo field and the level go, not just its knobs.** The card
  moves onto the Valve / Vintage / Auto Filter frame — a LEVEL column (input and output meters
  with their level), a centre panel with **Field**, **Mono** and **Levels** tabs, a
  **Routing / Output** panel and a status strip. The goniometer gives way to pictures that say
  which part of the signal does what:
  - **Field** — the output's stereo field by frequency over the last second, lows at the bottom:
    where each band sits between L and R, how far it spreads, and how far the width setting
    spreads an uncorrelated band. Drag sideways for the balance, up and down for the width.
  - **Mono** — the width over frequency as the settings make it, the mono region shaded, against
    the output's measured width. Drag sideways for the mono cutoff, up and down for the width.
  - **Levels** — input and output over the last 8 s in LUFS-S, sample peak or RMS, with the
    target, the delta and the true peak. Drag up and down for the target.
  - **New in the engine:** an **M/S width law** (mid and side are traded, so widening does not get
    louder; 200 % = side only), a **mono-below slope** of 6, 12 or 24 dB/oct with 60 / 120 / 240 Hz
    quick picks, **level matching** — a one-shot **Gain match** and a continuous **Level match**,
    to the input's level or to a **Target**, in the meter's unit, measured before Gain so a
    second press does not chase the first — a zero-latency **true-peak limiter** with its
    ceiling, and LUFS-S, peak, RMS and true-peak metering of both sides. Gain, width and balance
    are now smoothed, so automating them no longer clicks.
  - **30 factory presets**, up from six — width, bass mono, routing and level targets (streaming
    −14, podcast −16, broadcast −23 LUFS …); the six old ones keep their names. The first nine
    parameters keep their order, units and defaults and the eight new ones are appended and
    default to the old sound, so older projects open unchanged. Every one of them automates
    (mono, phase and true-peak params grouped in the lane menu), MIDI-learns, saves in a preset
    and is reachable over MCP. `get_device_text` returns the status line, the live reading and a
    guide to the parameter values, `device_action` 0 gain-matches and 1 resets the meters, and
    the new `read_utility` returns the levels in every unit, the delta, true peak, correlation,
    width, energy balance, the auto-match gain, the limiter's reduction and eight bands of the
    stereo field.
- **Nota Valve shows the amp it runs, not just its knobs.** The card moves onto the Vintage /
  Auto Filter / Lens frame — a STAGE column (gain and output faders), a centre panel with
  **Amp**, **Cab** and **Harmonics** tabs, a **Cabinet / Output** panel and a status strip.
  The seven models are now a list in the tab's head row instead of a row of buttons, and the
  cabinet and mic get a tab of their own with a real response instead of chips with no
  feedback:
  - **Amp** — the tone stack's response (read from the engine, so it is the real one) against
    the stack flat; drag sideways for the middle's frequency, up and down for the middle.
  - **Cab** — the cabinet as the mic hears it against the same mic on axis at the cap, and how
    much the placement costs at 4 kHz; drag sideways to move the mic off axis, up to bring it
    closer.
  - **Harmonics** — the harmonics the preamp adds at the input's level (f … 7f), the THD and an
    estimate of the aliasing at the current oversampling.
  - **New in the engine:** a **sweepable middle** (200 Hz … 2 kHz), **Bright** and **Deep**
    switches, an **even-harmonics-only** preamp, cabinets with their own **low resonance and
    presence peak**, **mic distance** (proximity bass up close, thinner far away) and **cap /
    edge position**, a stronger **off-axis** roll-off, **low and high cuts** and **auto gain
    compensation**. The panel's gate switch turns the gate on at its last threshold.
  - **31 factory presets**, up from six, level-matched to the dry signal — cleans, blues,
    rock, leads, heavy, bass and a few for keys, vocals and drums. The first fourteen
    parameters keep their units and the nine new ones are appended and default to the old
    sound, so older projects open with the same settings (a project that used one of the
    four fixed cabinets or the mic off axis now hears the cab's peaks and the stronger
    off-axis roll-off); every one of them automates (the mic ones grouped
    in the lane menu), MIDI-learns, saves in a preset and is reachable over MCP.
    `get_device_text` returns the status line, the live reading and a guide to the parameter
    values, `device_action` 0 resets the amp, and the new `read_valve` returns the THD with
    the harmonics, the aliasing estimate, the gate state, the auto-comp gain, the cabinet's
    loss at 4 kHz and the tone stack's and cabinet's responses.
- **Nota Vintage shows what the era does to the signal, not just its knobs.** The card moves
  onto the Auto Filter / Lens / Compressor frame — a STATE column (drive and wear faders), a
  centre panel with **Curve**, **Wear** and **Output** tabs, a **Tone / Output** panel and a
  status strip. The six characters are now a list in each tab's head row instead of a grid
  of buttons:
  - **Curve** — the transfer curve the saturation runs (read from the engine, so it is the
    real one), what you hear after Mix, Output and auto-comp, a dot where the input peak sits,
    the THD and the curve's asymmetry. Drag the window for the drive.
  - **Wear** — the pitch drift over the last four seconds in cents, wow in brass and flutter
    in teal. Drag up and down for the depth, sideways for the rate.
  - **Output** — the harmonics the curve adds at the input's level (f … 7f) against the hiss
    floor, with the input / output peaks.
  - **New in the engine:** a **tone model** (Warm — the era's own tilt and head bump, as
    before; Flat; Dark) with **low and high shelves**, **Character** (the era's voicing on or
    off), **wow and flutter rates** (the wow free or synced from 4 bars to 1/8), a **hiss
    high-pass**, **wear that follows the input** (hiss and crackle only under the signal),
    **stereo drift**, a **Tube / Analog output stage**, **even-harmonics-only** saturation and
    **auto gain compensation**. Flutter wanders a little as Wear rises.
  - **30 factory presets**, up from six, level-matched to the dry signal — records, tape
    decks, VHS, tube and console colour, telephone and AM radio. The thirteen new parameters
    are appended and default to the old sound, so older projects open unchanged; every one of
    them automates (the tone and wow ones grouped in the lane menu), MIDI-learns, saves in a
    preset and is reachable over MCP. `get_device_text` returns the status line, the live
    reading and a guide to the parameter values, `device_action` 0 resets the wear, and the
    new `read_vintage` returns the THD with the harmonics, the asymmetry, the wow and flutter
    in cents, the pitch drift's range, the band-limit, the hiss level and the auto-comp gain.
- **Nota Auto Filter shows the cutoff moving, not just where it is set.** The card moves onto
  the Lens / Compressor / Delay frame — a SHAPE column (cutoff and resonance faders, with a
  mark where the modulation has them now), a centre panel with **Filter**, **Envelope** and
  **LFO** tabs, a **Mod / Output** panel and a status strip:
  - **Filter** — the response you drag (sideways for the cutoff, up and down for the
    resonance) over the input's spectrum, the band the envelope and LFO can walk the cutoff
    over, and the response where they have it right now.
  - **Envelope** — the input's envelope and the cutoff it drives over the last 0.6–2 s, so
    attack, hold and release read as shapes; the onsets in the window are counted.
  - **LFO** — the LFO's movement over two bars (or a few cycles in free time) with a playhead
    at its live phase; the right channel is drawn when stereo phase is on.
  - **New in the engine:** a **modulation target** (the cutoff, the resonance or both),
    **Hold** gets a length (12 ms … 400 ms, or ∞ as before), **Smooth** slews the modulation,
    the LFO has a **start phase** and **Retrig** (it restarts on each input onset and at play).
    The envelope's **Up / Down** flips the amount's sign; the sidechain key's source and gain
    live behind its switch.
  - **30 factory presets**, up from six, level-matched to the dry signal — wahs, swells,
    synced wobbles and gates, random steps, stereo swirls and sidechain pumps. The five new
    parameters are appended, so older projects open unchanged and every one of them
    automates (grouped under *Env*, *LFO* and *Mod* in the lane menu), MIDI-learns, saves in
    a preset and is reachable over MCP; `get_device_text` returns the status line, the live
    reading and a guide to the parameter values, `device_action` restarts the LFO or resets
    the envelope, and the new `read_filter_motion` returns the modulated cutoff with its
    note, the envelope and LFO state and the cutoff's range over the last two seconds.
- **Nota Compressor shows its dynamics, not just its settings.** The card moves onto the
  Lens / Delay / Reverb frame — a LEVEL column (threshold against the live key level ·
  make-up), a centre panel with **Curve**, **Motion** and **Sidechain** tabs, a
  **Dynamics / Output** panel and a status strip:
  - **Curve** — the transfer curve you drag (sideways for the threshold, up and down for the
    ratio) beside four seconds of gain-reduction history with its peak, plus the average /
    peak reduction and the crest factor in and out.
  - **Motion** — the reduction envelope against the input over a window short enough to
    read attack and release as shapes, with the effective timings after the character
    voicing and the measured transient and recovery of the last hit.
  - **Sidechain** — pick the key source and its pre/post tap, see the key's spectrum under
    its filters and drag the HP / LP handles (up and down sets Q); **Listen** hears the key.
  - **New in the engine:** an **Auto** detector (RMS body, still catches spikes), 2-pole key
    filters with **Q**, **SC Gain**, **Hold**, an **External key** switch and **Stereo
    link** (off = each channel compresses on its own). **Look-ahead now reports its
    latency**, so delay compensation keeps the other tracks in time.
  - **31 factory presets**, up from six — drums, bus, vocals (with a de-esser), bass and
    instruments, and sidechain ducking. The five new parameters are appended, so older
    projects open unchanged and every one of them automates (grouped under *SC* in the
    lane menu), MIDI-learns, saves in a preset and is reachable over MCP; `get_device_text`
    returns the compressor's status line.

### Fixed
- **A rack chain's pop-out GUI showed a frozen picture.** Opening **GUI** on an effect or
  instrument inside an Instrument Rack, Drum Rack or Audio Effect Rack chain, or on an effect
  on a Nota Rhythm voice, showed its real editor, but its meters, scopes, curves and held keys
  never moved. They now follow that device's own signal live.
- **Rack macro mappings came loose when a chain's effects changed.** Removing or reordering
  an effect in an Instrument Rack, Drum Rack or Audio Effect Rack chain left the macros
  mapped to whichever device now sat at the old position. A mapping now moves with its
  device, and goes away with it.
- **Tempo-synced effects inside a rack ignored the tempo.** A synced Delay, Auto Filter or
  Auto Pan on a Drum Rack pad, an Instrument Rack chain or an Audio Effect Rack chain ran on
  its free time; racks now pass the song tempo down to their chains.
- **A Nota Rhythm sample voice was quietly low-passed and mono.** The synth's Tone setting
  also filtered a loaded one-shot at ~6 kHz (sample mode has no Tone knob), and a stereo
  file was summed to mono. A loaded sample now plays open, and in stereo.
- **A Sampler's loop could change kind on its own.** Reloading a sample turned a ping-pong
  loop into a forward one and a forward loop into a one-shot, and a sampler created with the
  loop flag (e.g. from a kit) played ping-pong instead of forward. The loop kind now survives.
- **A Sampler preset from the browser made a Synth track.** It now makes a Sampler.
- **Nota Dynamic EQ-8's key track did nothing.** The device never stored the sidechain source
  it was given, so a chosen key track was forgotten at once and every band kept listening to
  its own track. The key is now kept, saved with the project and heard by the bands set to
  Ext.
- **Nota Crush's Fold went silent under Drive, and Rate moved in steps.** Fold clamped its
  input at four times the fold point, so with a few dB of Drive whole stretches of the wave
  collapsed to zero; it now folds on for as far as the signal goes, and more Drive means more
  folds. The sample and hold rounded the hold to whole samples, so the upper half of Rate
  jumped between a few rates (22 → 14.7 → 11 kHz); it now holds fractional lengths.
- **Nota Ceiling's integrated loudness and true peak.** The integrated LUFS gated 100 ms
  slices instead of the 400 ms blocks BS.1770 asks for, so quiet passages were weighed wrong;
  it now gates overlapping 400 ms blocks. The true-peak meter interpolated with a spline that
  read inter-sample peaks up to 1 dB low; it now uses a 4× windowed-sinc interpolator.
- **Nota Beat Repeat's first pass and filter width.** With Pitch above 0 the capture pass
  read ahead of the audio just written, so the first slice of every burst played stale audio
  from seconds earlier; the capture now plays through as it is and the pitch applies to the
  repeats. The filter's Width was labelled in octaves but raised the Q, so turning it up made
  the band narrower; it is now the band in octaves (Filtered Chops is retuned to match).
- **Nota Auto Shift's timing, Mix and Follow.** The shifter delayed the voice by about 16 ms
  without telling the engine, so a tuned vocal sat late against the other tracks; the delay is
  now reported and compensated. Mix blended that delayed voice with an undelayed dry one, which
  combed; both are aligned now. Follow scale device wrote the Nota Scale's root into the key as
  a raw number, so it landed on B for any root but C — it now copies the key and the scale. The Speed
  readout showed 1–250 ms while the engine used 2–300 ms.
- **Device commands inside a rack.** A card in a rack chain (Reset on Shutter, Learn on Auto
  Shift) sent its command to the track's own device at the same position instead; it now does
  nothing there.
- **Nota Shutter's detector and Duck.** The detector's follower let go of the key within a
  sample instead of over 3 ms, so the gate leaned on Hold to stay open on low notes; it now
  follows the key as intended, and the level meters decay smoothly. In Duck, Attack now sets
  how fast the signal goes down and Release how fast it comes back (they were swapped).
- **Nota Physical's 1→2 structure no longer blows up.** Resonator 1 fed resonator 2 at full
  gain, so a partial landing on one of resonator 2's rang it up by thousands of times and the
  track clipped. Resonator 2 now works as a set of resonant band-passes at the level of its
  partials, and Res Mix sets how much of resonator 1's own sound comes through with it.

## [0.40.0] — 2026-09-18

### Highlights
- **Clip tools.** A new Tools rail in the piano roll writes and rewrites notes — rhythms,
  chords, Euclidean patterns, arpeggios, ornaments, strums and more — and you hear every
  change before you apply it.
- **Every built-in instrument redesigned.** Synth, Volt, Aurora, Operator, Bass, Flux, Grain
  and the Drum Rack now share one compact card with tabs, live graphs and a status line;
  most gained pitch-bend and mod wheels and new controls, and every synth ships 25 presets.
- **25 drum kits and a step sequencer.** The Drum Rack gets factory kits synthesized on your
  machine, a kit picker, named pads and a Pattern tab for programming beats step by step.
- **Song sections and a Snap switch.** Mark Intro, Verse and Drop over the ruler to jump,
  loop and select by section; switch Snap off to place clips freely.
- **A lighter, cleaner workspace.** A new light theme (Ember Paper), a single-row transport,
  a compact browser and calmer clips and groups give the arrangement more room.
- **Simpler automation and a gamepad as a controller.** Arm Record and move a control to
  write automation — no more modes — and map a game controller's buttons and sticks like
  MIDI (macOS).

### Added
- **Nota Grain's editor is now the almanac's card, with a Dry/Wet knob and a live grain
  cloud.** The vertical tab rail and the separate playhead strip give way to one layout:
  the sample fills the centre as a graph — the Spray band around the dashed read Position,
  each held voice's read head and, new, **every grain the engine is playing** as a teal dot
  at its read position (high for left, low for right, larger the louder its window) — with
  the five tabs (Grain · Pitch · Variation · Filter · Amp) along its top and each tab's
  controls beneath it. **Drag across the sample to move Position**; double-click puts it
  back. The 186 px rail on the right keeps **READ** (Scan / Freeze / Key, Position, Scan
  speed, Spray) and the output — volume, **Dry/Wet** and the track's meter — on screen on
  every tab, and a status strip reads the tab back in words beside the sample, voices and
  live grain count. Knobs now read in the engine's units (grain size in ms, density as an
  overlap, coarse in semitones, fine in cents, cutoff in Hz, envelope times), the header
  shows grains per second, and the built-in pad draws its waveform too.
- **Nota Grain: Dry/Wet.** A new parameter blends the grain cloud with the sample itself,
  played straight from the read position at the note's pitch, before the filter and amp.
  It is appended to the parameter list and defaults fully wet, so older projects and
  presets sound as they did.
- **Nota Grain ships 25 factory presets** (was 6) — clouds and pads, patches that move
  through the file, keys and plucks that put the sample's own attack under the cloud,
  glitch and stutter textures, basses, and Dry/Wet blends down to the plain sample,
  including the six that existed before.
- **Nota Flux's editor is now the almanac's card, and the vector's worlds carry their own
  unison.** The card shrinks from 900 to **700 × 260** and reads left to right: the
  **Vector** field (the four worlds in their graph colours, the vector as a brass dot, and a
  dashed teal ring where Motion and React pull it), **React** (a source picker that lists
  the tracks when it opens, a scope of what Flux hears — envelope, transients and tilt —
  beside the reaction's own level, LISTEN and the four targets) and **Macros** (Age, Motion,
  Filter, Env and Space, then **glide, tune and gain**, which had no control on the card
  before). A status strip reads the patch back in words: the blend of the four worlds, or
  the source, target, **transients per bar** and where the vector is being pulled. FILTER
  now shows the cutoff the engine actually uses at the current vector, and double-clicking
  the field puts the vector back on its default. The "adaptive unison" the card promised is
  real now: each world detunes a twin of the oscillator by its own amount (Warm the most,
  Moog not at all), a little wider with Age. Projects load unchanged — no parameter moved.
- **Nota Flux ships 25 factory presets** (was 6) — pads, keys and plucks, basses, leads and
  a set of reactive patches meant for a drum or bass source, including the six that existed
  before under their old names.
- **The Nota Drum Rack's editor is now the almanac's card, with a kit picker in its header.**
  The header's **‹ Kit ⌄ ›** picker loads any factory kit into the rack in place (it
  replaces the pads) and steps through them; a rack names its kit even after a project is
  reopened or a pad or two is swapped. The body is the 700 × 260 card: **Pads** (the 4 × 4
  grid, pad 1 bottom-left, each pad in its own hue, the choke group on the pad) and
  **Mixer** (the bank's pads as rows: volume, pan, mute · solo · choke) under a strip with
  the bank, swing, humanize and Fold, beside a **selected-pad** panel — its one-shot drawn
  with a playhead, volume, pan, tune and decay, the choke group and a button into its
  instrument — and a status line that reads the selection back in words. New: a **Chain**
  view shows the selected pad's instrument and effects and adds effects to it (the panel's
  *Open chain*), and a right-click on a pad **renames**, **re-chokes** or **removes** it.
  An empty pad now also offers a Sampler.
- **Fifteen new factory drum kits, 25 in all:** *Brass Room* (live rock kit in a big room),
  *Breakline* (jungle break), *Bunker* (warehouse techno), *Pixel* (minimal clicks and
  blips), *Velvet* (jazz brushes), *Circuit* (electro box), *Yard* (dub and reggae),
  *Byte* (8-bit chip), *Lagoon* (amapiano log drums), *Titan* (trailer percussion),
  *Shuffle* (UK garage), *Mirrorball* (70s disco), *Pit* (orchestral percussion), *Hyper*
  (hyperpop) and *Crate* (90s boom bap). Like the first ten they are rendered on your
  machine on first launch, sit on the General MIDI map with the hats choked together,
  and bring their own swing and humanize.
- **Nota Bass grew performance wheels, a Legato switch and an output pan, and its editor
  is now the almanac's card.** A **pitch-bend** wheel with a selectable **range** (±2 / ±5
  / ±12 semitones) and a **mod wheel** that opens the LFO onto the cutoff — a wobble you
  play by hand — sit in a rail that stays on screen on both tabs. **Legato** decides what
  a note played over a held one does in mono: slide into it without a new attack (the
  303 way), or — the default — attack afresh with the glide still sliding the pitch. The
  card shrinks from the full window width to **700 × 260** and lays the synth out as
  **Signal** (Osc, Sub and Filter as three rows: wave chips, shape, pulse width, tuning and
  level; the sub's wave, octave and level with the mix sum; the filter's type and slope,
  its response as a drag pad and cutoff, resonance, drive, env and key amounts) and
  **Mod** (both envelopes drawn and draggable, the LFO with its destinations and the
  velocity amounts), beside a **Global** rail — voice mode, glide, unison, drive, bend
  range, legato, volume, pan and the track's meter — and a status strip that reads the
  patch back in words. Projects saved before this load unchanged: the existing parameters
  keep their index and the new ones start neutral.
- **Nota Bass ships 25 factory presets** (was 6) — subs, plucks, acid lines, wobbles,
  reeses, stabs and slides, including the six that existed before under their old names.
- **Nota Aurora grew performance wheels, eight macros and a switchable FX chain, and its
  editor is now the almanac's card.** A **pitch-bend** wheel with a selectable **range**
  (±2 / ±5 / ±12 semitones) joins the mod wheel in a rail that stays on screen on every
  tab. There are now **eight macros** instead of four, reaching **twelve** destinations
  (warp, osc 2 level, sub level, unison detune and drive on top of the old seven), each
  named after what it drives. **LFO 2** can lock to the tempo like LFO 1. The **unison**
  stack is stereo: detune is its own dial in cents and **spread** widens the stack across
  the field. The FX block became a chain of three switchable blocks: **drive** (Tube / Tape
  / Fold, with a tone tilt), **chorus** (1× / 2× / 4×) and **reverb** (Room / Hall / Plate,
  with size). The output also gets a **pan** control. The card lays the synth out as
  **Osc · Filter · Env · LFO · Mod · FX** tabs over a 186 px rail that switches between
  **Global** and **Macros**, with a status strip that reads the patch back in words.
  Projects saved before this load: the existing parameters keep their index, the new
  ones start at values that sound as before, and a macro saved against the old seven
  destinations still points at the same one. The one exception is unison (see Changed).
- **Nota Aurora ships 25 factory presets** (was 8): pads, keys, bells and plucks, leads,
  basses and motion patches, including the eight that existed before under their old
  names.
- **Nota Volt grew performance wheels and wider macros, and its editor is now the
  almanac's card.** A **pitch-bend** wheel with a selectable **range** (±2 / ±5 / ±12
  semitones) joins the mod wheel in a rail that stays on screen on every tab, and the
  vibrato can be put **on the mod wheel** so the patch's depth becomes the wheel's
  ceiling. A **macro** now reaches **twelve** destinations instead of six — the three
  source levels, Filter 2's cutoff and either LFO's rate on top of pitch, osc 2 pitch,
  cutoff, resonance, level and pan — and names itself after what it drives (*BRIGHT*,
  *DRIVE*, *MOTION*). The card lays the synth out as **Osc · Filter · Env · LFO · Mod ·
  Macro** tabs — the three sources as a table, the selected filter's response as a drag
  pad beside its type, slope and amounts, both envelopes drawn and draggable, the LFOs
  each naming where they land, the matrix as cells you drag up for + and down for −, and
  the eight macros as tiles — over a 186 px rail that switches between **Global** (voice
  mode, bend range, cutoff, resonance, glide, gain, pan and the track's meter) and
  **Voice** (both output amps, unison and the two velocity amounts), with a status strip
  that reads the patch back in words. Projects saved before this load unchanged: the
  existing parameters keep their index, the new ones start neutral, and a macro saved
  against the old six destinations still points at the same one.
- **Nota Volt ships 25 factory presets** (was 8) — basses, leads, pads, keys and motion
  patches, including the eight that existed before under their old names.
- **Nota Operator grew two performance wheels and keyboard tracking, and its editor is now
  the almanac's card.** A **pitch-bend** wheel with a selectable **range** (±2 / ±5 / ±12
  semitones) and a **mod wheel** on the modulation index sit in a rail that stays on screen
  on every tab; the filter gains **keyboard tracking** (0 / ½ / 1 octave per octave) and
  the amplifier a **Vel → Level** amount. The card lays the synth out as **Operators ·
  Algorithm · Filter · Amp** tabs — the four operators as a table that names each one's
  role in words, the eleven topologies as sketches over a routing diagram you can still
  drag to re-route, and the filter response beside the live harmonic spectrum — over a
  186 px rail that switches between **Global** (FM depth, feedback, tone, glide, bend
  range, voice mode, volume and the track's meter) and **Env** (one operator's ADSR, drawn
  and draggable, with key and velocity tracking), and a status strip that reads the patch
  back in words. Projects saved before this load unchanged: the existing parameters keep
  their index and the new ones start at values that sound exactly as before.
- **Nota Operator ships 25 factory presets** (was 6) — keys, bells and mallets, basses,
  leads, pads and percussion, including the six that existed before under their old names.
- **Nota Synth grew an oscillator and a voice section, and its editor is now three tabs.**
  The oscillator gains **pulse width** (on the square), **detune**, **octave** and a
  **unison** stack of 1 / 2 / 4 / 7 voices with a stereo **spread**; the filter gains a
  **type** (Off / LP / HP / BP) and an **Env → Cutoff** amount; the voice section gains
  **Poly 16 / Mono / Legato**, **glide**, **pan** and **Vel → Vol**. The card lays them out
  as **Osc · Env · Filter** tabs — each one showing its graph full size with its knobs under
  it — over a rail that keeps voice mode, volume, pan, glide, spread, velocity tracking and
  the track's meter in view on every tab, and a status strip that reads the patch back in
  words. The envelope's breakpoints and the filter's curve are draggable. Projects saved
  before this load unchanged: the original eight parameters keep their index, and the new
  ones start at values that sound exactly as before.
- **Nota Synth ships 25 factory presets** (was 4) — pads, basses, leads, keys and moving
  patches, including the four that existed before under their old names.
- **Clip tools — generative writing and rewriting in the piano roll.** A **Tools** rail
  opens beside the roll with fifteen tools. Six **generators** write notes: *Rhythm*
  (a pattern weighted toward the strong beats, with density, variation and accent),
  *Seed* (reads the clip's own intervals, note lengths and onset spacing, then writes a
  fresh take in the same voice), *Stacks* (grows every note into a chord — 3rds, 4ths,
  5ths, octaves or clusters, voiced close / open / drop 2 / spread / power), *Euclidean*
  (hits spread as evenly as the steps allow, with rotation and a second Euclidean ride
  picking the accents), *Melodic Steps* (a step sequencer in scale degrees with a contour)
  and *Shape* (a curve traced across the clip). Nine **transformations** rewrite them:
  *Arpeggiate*, *Connect* (runs that walk to the next pitch, carved out of the source note
  when the part is legato), *Ornament* (grace notes, trills, mordents, turns, flams and
  rolls), *Quantize* (with swing and humanize), *Recombine* (pulls pitch and rhythm apart
  and puts them back together differently, in phrase-sized chunks), *Span*, *Strum*,
  *Time Warp* and *Velocity Shaper*.
- **Every change is previewed before you commit to it.** Turning a knob re-runs the tool,
  shows the result in the roll and streams it to the engine, so a generator is audible
  while you shape it. **Apply** keeps it as one undo step; **Revert** drops it without
  leaving anything in the history. A selection scopes a tool to those notes and carries
  the rest of the clip through untouched; output can replace what it was given or be added
  on top. Every tool is seeded, so a result is repeatable and "New seed" re-rolls it — and
  the ones that think in pitch follow the roll's **Set Scale** key, so what they write
  stays in key.
- **Ten factory kits for the Drum Rack.** *Volta* (warm analog boom), *Kompakt* (punchy
  analog house), *Micron* (small vintage rhythm box), *Linnwood* (80s PCM machine, gated
  snare), *Atelier* (acoustic studio kit), *Cellar* (dusty vinyl break), *Neon* (modern
  sub-forward, with tuned 808 bass hits), *Foundry* (industrial metal), *Terra* (hand
  percussion) and *Aether* (ambient, long tails). Each is 16 pads laid out on the General
  MIDI drum map (36–51), with the three hats sharing a choke group and the kit's own swing
  and humanize. Load one from the browser — they sit under **Nota Drum Rack** in the
  Instruments tab — onto a new track, or drop it on an existing Drum Rack to replace its
  pads. The result is an ordinary Drum Rack: every pad is a Sampler you can retune,
  reshape and add effects to.
- **The kits are synthesized on your machine rather than bundled as audio**, so they cost
  the installer nothing: Nota ships the recipes and renders the WAVs once, on first launch,
  in well under a second. They land in Nota's data folder and appear in the browser's Files
  tab under **Nota Kits**, so the individual one-shots can be dragged anywhere a sample
  goes. The synthesis models the instruments rather than sampling them — rung resonators
  for the analog voices, struck bodies with real mode spacing for the acoustic ones — and
  runs at 4× the output rate through a zero-phase decimator, so nothing aliases.
- **Drum Rack pads can be named.** Pads used to read "Nota Sampler" all sixteen times over;
  now a pad carries its own name, shown on the pad, in the mixer view, and as the row label
  in the Pattern grid. Kits name their pads, a dropped sample names its pad after the file,
  and the name travels with the project.
- **A Snap latch in the transport.** Separate from the grid denomination, which only says
  *how far apart*: switch Snap off to position clips freely for a while, instead of holding
  ⌥ for every drag. The grid keeps its spacing, so switching back resumes where you were.
- **A MIDI input light** on the MIDI Learn button, lit by incoming control events — a
  controller that is plugged in but on the wrong port or channel is now visible without
  opening the mappings tab.
- **A Pattern tab for the Drum Rack.** Select a MIDI clip on a Drum Rack track and the
  detail panel offers **Pattern** between Devices and Clip: a drum-machine step grid with
  one row per loaded pad. Click a step to place a hit, shift-click it for an accent, drag
  across the grid to paint a run, and ride the velocity lane under the selected row; click
  a pad name to hear it. The grid runs from 1/4 to 1/32, follows the clip's length (long
  clips page in bar windows), and lights the step being played. The pattern is not a copy —
  the grid *is* the clip, so what you step shows up in the piano roll and notes drawn there
  show up as steps. Tab now cycles Devices → Pattern → Clip.
- **Song sections.** A lane over the ruler holds named spans — Intro, Verse, Drop — so the
  timeline says where you are in the song rather than only which bar you are on. Drag on
  the empty lane to mark one, click it to jump the playhead there, double-click to rename,
  drag its body or edges to move and resize it (always on whole bars). Its menu loops the
  section, selects it as a time range across every track, duplicates it or deletes it.
  Sections travel with the project and can be hidden from View ▸ Toggle sections.
- **View ▸ Clip names** cycles how much of the arrangement prints clip names: every clip,
  the first clip of each run (the default), or none. A clip named by hand always shows it.
- **A gamepad can be mapped like a MIDI controller** (macOS). Arm MIDI Learn, click a
  control, then press a button or move a stick — that control is now driven by the pad.
  A mapped button stops playing its note while every unmapped one keeps the built-in
  layout, so one pad both plays and mixes; nothing is reserved, and mapping the d-pad
  takes it over from octave/velocity.
  - **Sticks and triggers** come along as continuous sources — both axes of each stick and
    the two trigger travels — so a pad can sweep a filter or ride a fader, not just switch
    things. They play no notes and do nothing until mapped. Sticks rest centred behind a
    deadzone so a worn one does not drift a mapped parameter; triggers rest at zero.
  - Gamepad sources share the mapping table with CCs and notes, appear in the browser's
    MIDI Map tab, and travel with the project. Mappings match on the control rather than
    the pad slot, so unplugging and reconnecting a controller does not break them.
- **Light theme.** *Ember Paper* joins *Ember Graphite*: the same design system on a warm
  paper ground, with brass darkened to bronze so marks keep their weight against a light
  background. Preferences → Appearance picks Ember Graphite, Ember Paper or System (which
  follows the OS appearance and switches with it). Switching applies immediately — no
  restart — and the choice is remembered.

### Changed
- **Nota Reverb moves onto the Chamber frame and grows the parts it was missing.** A TAIL
  column (decay · HF damp), a centre panel with **Space** and **Tone · Mod** tabs over a
  live decay-tail window, a **Levels / Output** panel and a status strip. The window
  replays the sound: the impulse flashes at the pre-delay, the early reflections light in
  turn and the RT60 curve draws itself while the reverb is sounding. Drag the teal marker
  for the pre-delay or the tail for the decay.
  - **Decay is now a true RT60**: the number on the knob is the time the tail takes to fall
    60 dB, whatever the size or algorithm. Older projects keep their settings, but long
    decays ring a little differently than before.
  - **Early reflections**, spaced by the algorithm (a hall's walls far apart, a plate's a
    tight cluster) and the size, and an **input diffuser** for a denser onset.
    **Latency comp.** shortens the pre-delay by the diffuser's group delay, so the tail
    starts on the set pre-delay.
  - **Mod on tail** chooses where the modulation goes (the tail itself, or only the early
    part so the tail stays still), and **Vintage** gives it an early-digital colour.
  - **An output stage:** separate **dry level**, **bass mono** on the tail and **Wet only**
    for a return track. **Kill tail** empties the reverb at once, even when frozen.
  - **30 factory presets**, up from four. The seven new parameters are appended, so every
    one of them automates, MIDI-learns, saves in a preset and is reachable over MCP;
    `get_device_text` returns the reverb's status line, and `device_action` kills the tail.
- **Nota Delay is a full delay, not a time-and-feedback box.** The card moves onto the same
  frame as Nota Chamber — a LOOP column (feedback · spread), a centre panel with **Time**
  and **Loop · Wow** tabs over a live repeat window, a **Levels / Output** panel and a
  status strip — and the engine grows the parts that were missing:
  - **A tone stage inside the loop:** a low cut and a high cut you drag on the FILTER
    graph, allpass **Diffuse** that smears the repeats towards reverb, and **Tape mode**,
    which adds head loss and soft saturation and doubles the WOW depth.
  - **Changing the delay time is a choice.** *Fade on change* crossfades to the new tap, so
    dragging a time knob or picking another division stays clean; switched off, the read
    head glides to it and bends the pitch like a tape machine.
  - **An output stage:** a separate **dry level**, stereo **width** and **bass mono** on the
    repeats, **Wet only** for a return track, and **latency compensation** that pulls the
    read pointer back by the diffuser's group delay so each repeat still lands on the beat.
  - **Freeze** now truly holds — the loop bypasses its filters and saturation while it is
    on, so a held loop neither dulls nor grows — and **Clear loop** empties the buffer.
    **Tap tempo** sets the time by ear.
  - The repeat window draws the two channels on a dB scale, lights the repeat that is
    sounding, and reads the same in Ember Paper. **29 factory presets**, up from three.
  - The ten new parameters are appended, so older projects open unchanged and every one of
    them automates, MIDI-learns, saves in a preset and is reachable over MCP;
    `get_device_text` returns the delay's status line, and the new `device_action` tool
    clears the loop.
- **Nota Aurora's unison dials now do what they say.** **Detune** is in cents (0–50) and
  no longer scales with the voice count, and **spread**, which the engine used to ignore,
  now pans the stack across the stereo field. Patches that use unison, including the
  default one, therefore sound wider and more detuned than before. Turn spread down to
  zero to get the old mono stack back.
- **The top chrome is one row instead of two.** The transport bar and the toolbar under it
  were a 48px row and a 34px row mixing four unrelated jobs; they are now a single 60px
  bar, handing 22px back to the arrangement. It reads left to right: which view you are
  in · what plays · the numbers you set · the switches you flip · then, pinned right, what
  the machine is doing. Transport, position and loop share one recessed console so
  playback reads as a single object, and tempo, signature, grid and launch quantize use
  one value-over-label cell so the row scans as a strip of readouts. The position readout
  is now large enough to read across the room and says underneath which clock it is
  showing. The four switches — metronome, follow playhead, snap and automation — are icons
  now instead of words, each drawing the thing it does. Nothing was dropped: the three
  add-track buttons collapse into a **+ Track** menu, launch quantize appears in Session
  where it applies, and Follow playhead is both a button in the row and **View ▸ Follow
  playhead**, which stay in step with each other.
- **Master shows the gain it is applying,** in dB, next to its fader and meter — the
  handle position is no longer the only readout.
- **The arrangement and the modular canvas are islands, and groups stop weighing as much as
  their tracks.** Both now float on the app ground as rounded panels, matching the browser —
  the modular view keeps its toolbar, track rail and status line inside those corners. A group
  row collapses to a 26px titled bar carrying its disclosure, mute/solo and level, and
  opens to the full control set when you select it — so a session of ten tracks under
  three groups reads as three families instead of thirteen equal rows.
- **One hue per group.** A track that has not been given a colour of its own takes its
  group's, varied by shade so siblings stay apart inside the family. An explicitly coloured
  track keeps its colour, and every view — arrangement, mixer, clip editor — agrees.
- **Clips carry a colour band, not a name strip.** The 14px title strip is gone: a clip is
  a 2px band in the track colour over the full-height waveform, and the name appears only
  where a run of clips begins, so a repeated pattern reads as one block rather than the
  same word printed twenty times.
- **The browser is a compact index.** It is now an island panel — rounded, floating on the
  app ground — and its rows are single-line: sectioned into **BUILT-IN** and **PLUG-INS**
  with counts, the repeated "Nota" prefix dropped to tertiary ink so names scan on their
  distinctive word, and the device type moved to the right edge as a quiet tag. The name
  keeps its room: a long one pushes the tag out rather than being truncated by it. A
  plug-in's tag carries its format and vendor, so the AU and VST3 builds of one plug-in are
  no longer two identical rows. The icon rail was redrawn on a 24-unit grid with round caps
  — the glyphs are sized against each other rather than each filling its box — and lost its
  chip backgrounds along with the per-row amber icons; the active tab is marked by a brass
  edge, with a hairline between the device tabs and the library tabs. The panel also opens
  a little wider than before, so a device name and its type both fit on the line.
  - A **⋮ button** beside the search box holds the view options — show type tags, group by
    source, favourites first — and the tag editor, which used to need a chip of its own.
  - The filter chips keep to **one line**; whatever does not fit collapses into a **+N**
    that opens the rest, instead of wrapping and pushing the list down.
  - A **status line** along the bottom counts what the tab is showing.
- **The splitters between the browser, the arrangement and the detail panel are invisible
  now** — 2px transparent grab strips inside the gutter, since the browser island's own
  edge already draws the line.
- **Automation has no record modes any more.** Read / Touch / Latch / Write are gone, and
  the **Automation** button now only shows and edits the lanes. Automation always plays
  back, and recording is contextual, the way Live does it: engage the transport **Record**
  button and move a control, and that parameter's lane records what you do. A control you
  move with the mouse stops writing the moment you let go; a hardware knob, fader, stick
  or trigger keeps writing its last value until the transport stops, because a physical
  control has no release. The per-parameter **REC** arm button on the lane header is gone
  with the Write mode it existed for.
- **Touching an automated parameter while not recording overrides its lane**, so the knob
  answers your hand instead of being dragged back by the envelope on the next block. A
  **Re-enable Automation** button appears in the toolbar while anything is overridden;
  one click hands every overridden lane back to playback.
- The colour tokens in `NotaTheme.axaml` now live in theme dictionaries, and `NotaPalette`
  hands out brushes that re-tint in place, so both the XAML and the custom-drawn layer
  follow the active variant. The ~970 hex literals that had accumulated across the device
  cards, visualisers and editors now route through the palette; colours that are genuinely
  data — tag swatches, Strata layer hues, Drum Rack kit dots — are re-tinted per variant
  at the point of use.
- `WaveformView` was still painted in the pre-Ember cool-slate palette; it now uses the
  tokens its own comments named.

### Fixed
- **Nota Grain: Position is live.** A held note used to read from wherever Position was
  when it started, so moving the knob or automating it did nothing until the next note.
  Held notes now follow it — Scan adds its moving offset to it, Freeze sits on it and Key
  offsets it by the note.
- **Nota Grain: a repeated note no longer cuts itself off.** A note-off released every
  voice of its pitch, so a note that started a hair before the previous one of the same
  pitch ended went silent with it. A note-off now releases only the oldest held one.
- **Nota Flux: with no source assigned, React is off.** It used to listen to Flux's own
  output instead, so a patch aimed at the filter or the vector wobbled with its own chords.
  The React followers now also run on time constants rather than once per audio block at a
  fixed rate, so the reaction feels the same at any buffer size.
- **Nota Flux: a repeated note no longer cuts itself off.** A note-off released every voice
  of its pitch, so a note that started a hair before the previous one of the same pitch
  ended went silent with it. A note-off now releases only the oldest held one.
- **Nota Bass: back-to-back notes no longer drop out.** Two things silenced the next note of
  a tight line. A note-off released *every* note of its pitch, so when a repeated note
  started a sample before the previous one ended (float rounding, a Note Length or arp
  device, notes drawn overlapping) the new note was cut off the moment the old one ended —
  in mono and poly alike. And in mono with glide on, any overlap was taken as legato and
  skipped the attack, so on a plucky patch whose envelope had already decayed the next
  note never sounded. A note-off now releases only the oldest held instance of its pitch,
  and an overlapping note attacks afresh unless the new **Legato** switch is on. A
  retrigger of a still-sounding voice starts from where its envelopes are, so it never
  clicks. Switching Poly → Mono while chords are held no longer leaves those voices
  hanging.
- A MIDI mapping onto a switch (mute, solo, a transport button) fired on every incoming
  message past the half-way point, so sweeping a mapped CC across it made the target
  flutter instead of toggling once. It now fires on the crossing only — which is also what
  makes a mapped gamepad trigger usable.
- Nota Volt's modulation matrix said "drag a cell · up +, down −" but actually took a
  horizontal drag, and drew each route as a small bar that vanished at narrow cell widths.
  It now drags vertically, as it always claimed, and a route lights its whole cell with a
  brass wash that deepens with the amount.
- The filter-response graph shared by Nota Volt, Aurora, Bass and Operator labelled its
  frequency axis `20 · 100 · 1k · 10k · 20k` regardless of where those points actually
  fell, and read the cutoff off Volt's own map on every instrument. It now takes the
  instrument's real cutoff range, so both the scale and the readout say what the engine
  does.

## [0.38.0] — 2026-09-12

### Highlights
- **Two new synths.** *Nota Pentad* is a five-voice Prophet-5 with Poly-Mod and per-voice
  vintage drift; *Nota Consort* is a paraphonic four-oscillator Moog with a 42-point patch
  bay you wire by dragging, a step sequencer and a bucket-brigade delay.
- **Two new effects.** *Nota Chamber* is a hybrid reverb — 16 impulse responses (or your own
  file) blended with four algorithmic modes, with Freeze and a shimmer pitch shifter.
  *Nota Prism* is multiband dynamics, compressing above one threshold and expanding or
  lifting quiet detail below another, per band.
- **Overview.** The whole project sits on one strip above the arrangement: drag it to scroll,
  drag up or down to zoom, click to jump anywhere.
- **Consolidate (⌘J).** Merge a time range or a handful of clips into one clip per track —
  notes merged, audio rendered with gain, transpose, warp, fades and envelopes baked in.
- **Reverse audio clips.** Play a clip backwards from its right-click menu or the clip
  editor. Nothing is re-rendered, so it is instant and free to try, and both waveform views
  flip to match what you hear.
- **More in the right-click menus, and a long list of fixes.** Freeze, Live Freeze and adding
  instrument / audio / return tracks are now in the arrangement's context menus; device cards
  step through presets with ‹ › and keep their preset names; knobs take ⌘ or ⇧ for fine
  steps; and the clip editor now follows clips you resize or move in the arrangement.

### Added
- **Add a track from the arrangement's context menus.** Right-clicking the empty space
  below the tracks now offers `Add instrument track` / `Add audio track` / `Add return
  track` above `Paste track`, and a track's own menu carries the same three under
  `Add track ▸`. They route through the toolbar's handlers, so a track made this way is
  seeded and reported exactly like one made with the `+` buttons.
- **Reverse for audio clips.** A `Reverse` item in a clip's context menu and a DIRECTION
  toggle in the clip editor play a clip backwards. It is non-destructive — the file and
  any warp cache stay in playing order and only the read direction flips — so toggling is
  instant, undoable and free to audition, and it composes with clip gain, pitch, warp and
  the clip envelopes. Both the arrangement and the clip editor draw the waveform the way
  it now sounds — the editor mirrors the whole view, so its Start/End brackets, warp
  markers, BPM chips, beat grid and playback cursor all flip together and the screen still
  reads left-to-right in playing order (the clip envelope is authored in played time, so
  it stays put). Trimming, resizing and splitting a reversed clip mirror too, so the
  audible head and tail follow the edit instead of jumping. Consolidate and Freeze bake
  the reversal in.
- **Overview — a project strip above the arrangement.** The whole project on one band,
  a mini-clip per clip in its track colour (a collapsed group still shows the clips it
  hides), with the visible span drawn as a brass window over it and everything outside it
  dimmed. Drag the window sideways to scroll at a fixed zoom, drag up or down to zoom out
  or in, drag either edge to zoom by resizing it, click anywhere to jump there, double-click
  to fit the whole project
  on screen. The loop region and the playhead show along it, and the header cell reads out
  the visible bar range. View ▸ Toggle overview hides it.
- **Nota Consort — a paraphonic semi-modular synth.** A new built-in instrument (kind 15) in
  the spirit of a four-oscillator paraphonic Moog. Four oscillators (triangle, saw, square or
  pulse with PWM; 32′–2′; oscillator 2 syncs to 1 and 4 to 3) feed a mixer with noise, drive
  and an EXT input that is normalled to the output for the classic feedback growl, then two
  ladder filters — HP→LP in series, or parallel stereo as LP/LP or HP/LP with a Spacing
  offset between them — and two ADSR envelopes. **MONO**, **DUO** and **PARA** share one
  filter and envelope pair the way a paraphonic synth does (each held note gets its own
  oscillators; Multi trig retriggers the envelopes; Unison doubles idle oscillators with a
  detune), and **True poly** gives 16 complete voices instead. Glide per oscillator — linear
  rate, linear time or exponential, optionally legato-only. An LFO with six shapes (free or
  tempo-synced) modulates pitch, cutoff and PWM, and a stereo **bucket-brigade delay** (darker
  as it gets longer, with compander, overload and ping-pong; or a clean digital line) sits at
  the end. A 16-step **sequencer / arpeggiator** with ratchets, ties, rests, swing, forward /
  backward / random order and latch plays in time with the song. The **patch bay** takes up to
  12 cables across 42 points — oscillator, filter, envelope, LFO, keyboard, sequencer and
  utility outputs into pitch, PWM, cutoff, resonance, VCA, delay and LFO-rate inputs, plus
  Gate, Filter, VCA and EXT inputs whose internal connection a cable replaces; feedback loops
  are allowed. Patch it as a matrix, as a strip of jacks inside the Patch tab, or on a
  full-card overlay with every point; drag from jack to jack to connect, ⌥-click to pull a
  cable. Cables are ordinary parameters, so patches are saved with the project and in presets,
  duplicate with the track, and their depths can be automated. 28 factory presets; a freeze
  matches playback exactly.
- **Nota Prism — multiband dynamics.** A new built-in audio effect (kind 21) that splits the
  signal into Low / Mid / High with phase-coherent crossovers — or two bands, or one — and gives
  each band a compressor above a threshold and an expander (or an upward compressor, which lifts
  quiet detail) below a second one, with their own attack and release. Drag the crossovers on
  the live input/output spectrum, drag the threshold dots on the transfer curve, watch each
  band's detector against its threshold on the *Time* tab, and solo a band to hear it alone.
  Amount scales all the dynamics at once; there is Peak / RMS detection, auto release, lookahead
  (latency-compensated), an external sidechain split into the same bands (with Listen), auto
  makeup, Mix for parallel compression, output gain and a soft clip at −0.3 dBFS. The card
  follows the design mockup (Global column, Bands / Band detail / Time and Meters / Output tabs,
  a status line with CPU). 12 factory presets (Bus Glue, Upward Squash, Vocal Control, De-Esser
  and more); every control can be automated, MIDI learned and A/B compared.
- **Nota Chamber — a hybrid reverb.** A new built-in audio effect (kind 20) that runs a
  convolution reverb and an algorithmic reverb side by side, as in Ableton's Hybrid Reverb.
  **Blend** mixes the two — in parallel, or in **Serial** with the convolution feeding the
  algorithm. The convolution engine comes with 16 impulse responses (concert hall, stone
  vault, cathedral, scoring stage, wood chamber, live and drum rooms, tiled bathroom, two
  plates, a spring tank, car park, stairwell, forest, gated room, metal tank), and loads your
  own WAV / FLAC / MP3 file — mono, stereo or 4-channel true stereo — with **Load…** or by
  dropping it on the waveform. Drag the waveform's brass lines to trim the IR (Start / Decay),
  and shape it with Attack, Size (stretch 50–200 %), Reverse and True Stereo; a *Result* lane
  under it shows the IR exactly as it is convolved, after the pre-delay. The engine has
  no latency, and changing the IR re-renders the whole tail without a click. The algorithm
  has four modes — **Dark Hall**, **Plate**, **Quartz** and **Shimmer** — with Decay, Size,
  Diffusion, Damping and separate low / high decay times you drag on the *Decay per band*
  graph — drawn over the algorithm's real, rendered impulse response — plus modulation, **Freeze** (the tail holds forever), **Hold in** (keep layering the
  input into a frozen tail), a **Vintage** colour and a pitch shifter (−12 / +7 / +12, fed
  back into the tail or on top). Each engine has its own pre-delay, free or tempo-synced.
  Around them: a four-band EQ you can place at the input, on the tail or at the output (with
  a drag-handle curve), ducking of the wet while you play, width and bass mono, Dry/Wet with
  a dry level, a **Wet only** switch for send tracks, output gain and meters. The card follows
  the design mockup (Blend column, Convolution / Algorithm / EQ · Mod and Levels / Output
  tabs, a status line with CPU). 22 factory presets; every control can be automated, MIDI
  learned and A/B compared, and a loaded IR is saved inside the project. MCP can add it,
  load an IR file and read the IR names.
- **Nota Pentad — a 5-voice polyphonic synth (Prophet-5).** A new built-in instrument
  (kind 14) modelled on the Prophet-5 Rev 3: Osc A (saw and pulse together, hard sync to
  B) and Osc B (saw, triangle, pulse; Lo-Freq mode; keyboard tracking off), white/pink
  noise, a mixer that overdrives the filter, a 24 dB/oct resonant low-pass that
  self-oscillates as a clean sine and follows the keyboard (off / ½ / full or any amount),
  and filter and amplifier envelopes with analog curves that retrigger from their current
  level. **Poly-Mod** routes the filter envelope and Osc B — at audio rate, for FM, PWM and
  sync sweeps — to Osc A frequency, Osc A pulse width and the cutoff; **Wheel-Mod** mixes
  the LFO (saw/triangle/square, free or tempo-synced) with noise. 5, 10 or 16 voices with
  round-robin or oldest-note stealing (a 4 ms fade, no clicks), Poly / Unison / Mono,
  unison stacks with detune, glide (off / on / legato), the Release switch, velocity and
  aftertouch amounts, pitch-bend range up to ±12. **Vintage Drift** gives every voice its
  own pitch, cutoff and envelope spread plus slow drift, from a seed saved with the
  project, so the same patch always renders the same way and a freeze matches playback
  exactly. Band-limited oscillators and ×2/×4 oversampling keep aliasing below -80 dB.
  A card editor (Wheels column, Oscillators / Filter · Amp / Poly Mod and Mixer / Output
  tabs, a voice-activity strip, meters, a Voice setup flyout), 40 factory presets, and full
  automation, MIDI learn, persistence and MCP support. It also builds as a standalone VST3
  (`-DNOTA_BUILD_PENTAD_VST3=ON`) for testing in other hosts.
- **Consolidate (⌘J).** Merges clips into one, as in Ableton: select a time range, or some
  clips, and press ⌘J (Ctrl+J on Windows and Linux), use **Edit ▸ Consolidate**, or pick
  **Consolidate** from the clip's right-click menu. Each track gets one clip covering the
  whole range, and any clip parts outside it stay as they were. On MIDI tracks the notes are
  merged: notes cut short by a clip's end stay cut, and the velocity envelope is baked into
  the notes. On audio tracks the clips are rendered into a new sample exactly as they play,
  with clip gain, transpose, warping, fades and clip envelopes baked in and silence in the
  gaps. If any of the source clips was warped, the new clip is warped too, so it keeps
  following tempo changes. Deactivated clips count as silence. The new clips are selected,
  and one Undo reverts the whole operation. Also available over MCP as `consolidate_clips`.
- **Shortcuts screen: the missing Edit-menu keys.** ⌘Z / ⌘⇧Z, ⌘D, ⌘E and ⌘L are now listed
  alongside the new ⌘J.
- **Fine knob adjustment.** Hold ⌘ or ⇧ (Ctrl on Windows and Linux) while dragging a device
  knob to change its value in steps ten times finer.
- **MCP: `set_instrument_param_by_id`** sets an instrument parameter by its stable id
  rather than by index.
- **Freeze and Live Freeze from the track's context menu.** Right-clicking a track header in
  the arrangement now offers the whole freeze workflow, not just the Devices panel buttons:
  **Freeze track** and **Live Freeze** on a live track; **Unfreeze track** and **Flatten to
  audio track** on a frozen one; and on either half of a live-freeze pair — the sleeping
  source or its frozen audio track — **Edit source**, or **Done — re-freeze** / **Discard
  edits** while you're editing, plus **Unfreeze (wake source)** and **Flatten (remove
  source)**. Each command selects its track, so the Devices panel follows along; **Edit**
  always jumps to the source, where the notes and devices live.
- **Step through presets from a device card.** The preset box in a card's header now has ‹
  and › buttons on either side that load the previous or next factory preset, wrapping
  around at the ends. The preset list marks the one currently loaded.

### Fixed
- **Resizing a clip in the arrangement now updates its open editor.** Dragging a clip's edge
  left the clip editor showing the old length — its Start/Length read-outs, the piano roll's
  own span and the envelope editor's beat axis all kept the length they had when the editor
  was opened. Moving a clip likewise leaves its Start read-out correct now.
- **Editing a clip in the arrangement no longer throws you out of the Clip tab.** Clicking a
  clip — or grabbing its edge to resize it — selects its track, which used to switch the
  detail panel to Devices. The panel now stays on Clip and follows the clip you picked.
- **Deleting the selected track clears the device panel.** Its instrument and effect cards
  stayed on screen, still editing a track that no longer existed; the Modular view kept the
  removed track's nodes the same way.
- **A device card keeps showing its preset name.** Switching to another track and back no
  longer resets the name to Init. The name stays with its device when devices are
  reordered, deleted or copied, and presets loaded from the browser now show their name on
  the card too.
- Applying a built-in effect's factory preset now resets the parameters the preset doesn't
  name to their defaults, so switching presets no longer keeps leftovers from the last one.
- **Preferences: the end of long sections can be scrolled into view.** The last rows of
  the Shortcuts list sat below the window's edge.
- **Deleting one half of a live-freeze pair no longer leaves the other half stuck.** If the
  frozen track is deleted (or undone away), its source wakes up and plays again. If the
  source is deleted, the frozen audio becomes an ordinary track, and if you were in the middle
  of an edit it is no longer left muted.
- **Flatten during a live-freeze edit no longer leaves a silent track.** The kept audio track
  is unmuted, and its "(frozen)" suffix is dropped, since it's now an ordinary track.
- **Unfreezing a live freeze while its frozen track is selected** now selects the source
  track, instead of leaving the selection on a track that no longer exists.

## [0.37.1] — 2026-08-25

### Highlights
- **Nota is now open source** — released under the GNU AGPLv3 and developed in the open.
- **Play notes from a game controller on macOS** — Xbox, DualShock/DualSense, Switch Pro
  and 8BitDo pads act as a small keyboard.
- **Full third-party credits** — the About window and a new notices file attribute every
  bundled library and its copyright.
- **Removed the in-app "Send Feedback"** — bug reports and requests now live in the public
  issue tracker.

### Added
- **Gamepad as a source of live notes (macOS).** A connected controller (Xbox / DualShock /
  DualSense / Switch Pro / 8BitDo) acts as a small keyboard: the face buttons A/B/X/Y play
  C4 D4 E4 F4, the bumpers and triggers L1/R1/L2/R2 play G4 A4 B4 C5, the D-pad up/down
  shifts the octave and left/right changes velocity. The notes travel the same path as
  typed ones (live play on an armed or auditioned track, recording while Record is on,
  highlighting in the piano roll). Enable it in Preferences → Gamepads, where the
  controller list updates on hot-plug and a live indicator beside each pad shows the last
  button pressed — so you can see at a glance that the controller is connected and
  responding. Unplugging a pad releases any held note. Built on Apple's GameController
  framework, which is why Switch Pro and 8BitDo decode correctly (raw HID reported their
  packet counter as phantom presses and spammed notes).
- **Third-party attribution notices.** The About window now shows the copyright notice and
  points to a new [`LICENSES/THIRD-PARTY-NOTICES.md`](LICENSES/THIRD-PARTY-NOTICES.md) that
  credits every bundled or linked dependency (JUCE, Avalonia, miniaudio, RtMidi, dr_libs,
  Signalsmith, HIIR, …) with its copyright and license.

### Changed
- **Open-sourced under the GNU AGPLv3.** Nota is now a single-license open-source project.
  The separate Pro / commercial edition — and the `NOTA_EDITION` / `NotaEdition` build
  flags, the runtime edition string and the FREE/PRO badge — were removed; every source
  file now carries the `AGPL-3.0-only` SPDX header.

### Removed
- **Send Feedback.** The in-app feedback window, the "Share feedback" title-bar button
  and the Help → Send Feedback… item are gone, along with the HTTP client that submitted
  reports. Nota is developed in the open now, so bugs and requests belong in the public
  issue tracker, where they are visible and can be discussed. This also removes the
  baked-in submit credentials the feature needed.

## [0.37.0] — 2026-08-21
### Added
- **Nota Monolith — a monophonic synth (Minimoog Model D).** A new built-in instrument
  (kind 13): three oscillators (6 waveforms, LO/32'–2' foot ranges, ±7 semitone detune,
  osc 3 with switchable keyboard tracking), a mixer (white/pink noise, external input,
  feedback overdrive), a 24 dB/oct Moog ladder filter with self-oscillation and 1/3·2/3
  tracking, two contours (filter and amplitude, sharing a Decay-release switch), glide,
  Low/High/Last note priority, single and multiple trigger (Legato), unison with detune,
  osc and filter modulation from the wheel, and tuning drift. A card editor (a Wheels
  column plus Osc/Modifiers and Mixer/Output tabs), 20 factory presets, and full
  automation, MIDI learn, persistence and MCP support.
- **Session: audio-slot editor (double-click).** Double-clicking a MIDI slot opened the
  piano roll; an audio slot did nothing. Double-clicking an audio slot now opens a compact
  editor: the take's waveform, **gain** (a fader plus dB, affecting playback) and **loop
  length** (presets 1/2/4/8/16). The engine does not render trim, warp or pitch for
  session audio yet, so those are absent from the editor.
- **Session: empty audio slots are no longer dead.** An empty slot on an audio track shows
  a dim ring ○ (a hint that you can record or drop into it), and on an armed track a red ●
  (click to record). Clicking an empty audio slot now records the input into it in one
  move, arming the track if needed; dropping a file still fills it as before.
- **Session: scene management and deleting slot clips.** The **+ Scene** button now
  actually adds a scene (it used to be an N/A placeholder), and right-clicking a scene row
  offers "Delete scene" (at least one always remains). A slot has a right-click →
  **Delete clip** for any track type; MIDI slots also offer loop length and "Copy to
  arrangement" there. The scene count is saved and restored with the project.
- **Session: Session and Arrangement are separated, plus "Back to Arrangement".**
  Launching a single session clip used to start the global transport and roll the whole
  arrangement under it. A clip launch is now **session-only**: only launched slots play,
  and tracks without an active slot stay silent (live keyboard input still works). The
  main **Play** — or recording into the arrangement — still runs the arrangement, with
  session clips layered on top. The Session panel gained a **Back to Arrangement** button
  that lights up while the session has taken tracks over, and on click stops every session
  clip and returns all tracks to the timeline.
- **Live Freeze (linked freeze) — a live mirror of a track in audio.** A **🔗 Live
  Freeze** button beside the regular Freeze bounces the source into a **separate linked
  audio track** directly beneath it and puts the source to sleep (an implicit mute — the
  engine stops computing its instrument and effects, freeing CPU). Unlike a classic
  freeze, the link stays live: the source grows an **✎ Edit** button — press it and the
  source wakes up and sounds live, you edit notes and devices, then **✓ Done** redraws the
  audio and puts the source back to sleep; **✗** exits without rewriting. Linked tracks are
  marked in the arrangement (🔗 on the sleeping source, ❄ on the frozen one) with icy
  header tints, and the sleeping source's chain is dimmed until you enter Edit. The
  button's context menu offers **Unfreeze** (remove the freeze and wake the source) and
  **Flatten** (turn the frozen track into an ordinary one and delete the source). The link
  **is saved with the project** (as a sidecar), and the source opens already asleep.
  *v1 defers: unloading plugins from RAM, automatic Live/Manual modes, a revision cache,
  cascading through dependent tracks, partial freezing by clip or range, the whole session
  as one undo step, and realtime rendering of an external input.*
- **Track Freeze — bounce to audio to free up CPU.** A **Freeze** button in the Devices
  panel header bounces the selected track's chain (instrument + MIDI FX + effects) into an
  audio buffer that plays instead of the live chain — heavy synths and plugins stop being
  computed, while **the mixer stays live** (volume, pan, sends, mute/solo and the meter all
  keep working). Freezing runs offline with a progress bar, like an export. Clicking again
  **unfreezes** and the live chain returns untouched. A frozen track is marked clearly: a
  **snowflake ❄ and an icy tint** in the arrangement track header, a "Frozen" state on the
  button, and a dimmed device chain (editing is blocked until you unfreeze). A freeze
  **survives saving and reloading the project** — the audio is stored in the project file
  and the track opens already frozen. Right-clicking the button offers **Flatten**, which
  turns the frozen track into a plain audio track holding a single clip (the instrument,
  MIDI and effects are removed; irreversible, with a confirmation).
- **Modular Editor — a graph view of a track's chain with CV modulation.** A new editor
  mode showing a track's device chain as a signal graph: MIDI FX → instrument → effects as
  nodes that can be expanded, bypassed, duplicated, deleted and reordered right on the
  canvas (node positions are saved with the project). There is a **Global view** showing
  tracks as islands, and cross-track connections. The centrepiece is **CV modulation**:
  drag a modulator's CV output onto any device, instrument or MIDI FX parameter to link
  them with a patch cable; clicking an edge edits depth and mode, and edges can be selected
  and deleted. The modulators are **LFO** (with phase), an **envelope follower**,
  **MIDI→CV** (velocity/gate/note), **ADSR** (gated by notes), **Macro** (a manual control
  → CV) and **Math** (two CV inputs → one output). Any parameter can also be a CV source
  (param → param). A **CV Scope** oscilloscope reads any modulator signal. CV ports are
  drawn only where they actually work.
- **Deactivate a clip with the 0 key.** Select one or more clips in the arrangement (audio
  or MIDI) and press **0** — the clip switches off: it stays where it is but plays nothing
  and is drawn dimmed grey. Press 0 again to switch it back on. There is also a
  "Deactivate clip / Activate clip" item in the clip context menu. The state is saved with
  the project. Deactivating while a MIDI note is sounding releases it properly, so no note
  hangs.

### Changed
- **The mixer moved into its own window.** The **Mixer** tab was removed from the view
  switcher (Arrangement · Session · Modular). The mixer now opens as a separate window
  from **View → Mixer** (or **⌘M**), floating above the main window; invoking it again
  closes it. Meters and faders keep updating while the window is open, and stay
  MIDI-mappable.
- **Computer-keyboard layout for typing notes.** Notes start from **A** again (the white
  keys A S D F G H J K = C4…C5, the black keys W E T Y U). **Z / X** shift the octave and
  **C / V** change velocity, with a hint in the status bar. Toggling automation mode moved
  off bare **A** onto **⌘A** in the arrangement; in the piano roll ⌘A still selects all
  notes.
- **Projects with warped clips open instantly — warp caches build in the background with a
  progress bar.** After the move to an offline cache, every clip was stretched immediately
  on load, which stalled opening for a long time (close to a minute on a large project at
  96 kHz). Loading now defers cache building: the arrangement appears at once and the
  caches are computed incrementally in the background (a "Preparing warped clips…" bar in
  the status bar), with the app responsive throughout. Warped clips stay silent until
  their cache is ready, a few seconds; everything else plays immediately. This also
  removed redundant rebuilds: on load each clip used to be stretched several times, once
  per marker, window or pitch edit — now exactly once, cutting the total work several-fold.

### Fixed
- **Device cards: UI fixes.** • **Reverb** — the MOD section no longer overflowed the card:
  MOD became a slim island (Rate/Depth stacked vertically) to the right of the tail graph,
  with SPACE and TONE in their own column. • **Dynamic EQ-8** — the graph and band table
  were no longer clipped at the bottom (the card was squeezed under 260px), and the
  Threshold/Range/Attack/Release knobs became legible when a band is not in dynamic mode
  (dimming 0.35 → 0.5). • **Utility** — the goniometer (phase graph) badly under-used its
  area: instantaneous samples are far quieter than peaks and collapsed to a dot at the
  centre. A display gain (~2.4×) was added, so the signal now fills the scope and peaks
  reach the edges, as a goniometer should.
- **Dynamic EQ-8: the sidechain source was not always saved.** Choosing a key in the combo
  box did not mark the project dirty (`NotifyChanged` was never called), so it could be
  lost. It now marks it, as Ceiling and Compressor already did.
- **Dynamic EQ-8: GR history is no longer permanently empty.** A band defaulted to
  Range = 0, so switching to DUCK/LIFT moved nothing (zero gain → no GR). Enabling
  dynamics on a band with zero Range now fills in a musical default (DUCK −6 dB, LIFT
  +6 dB), both from the chips and from a right-click on a graph point.
- **Session: a batch of interaction fixes.** • Adding an audio or return track now refreshes
  the Session grid (previously only instruments did). • The per-column mini-mixer shows send
  faders **for the number of real return channels** (it used to always show "A", even with
  no returns) and updates when a return is added. • An arrangement clip (MIDI **and audio**)
  can be copied into a slot via right-click → "Copy to session → Scene N". • Recording audio
  into a slot became clearer: **clicking a recording slot stops the recording** (and the take
  loops), and **the global Stop no longer loses the take** — it materialises into the slot.
  • The launch/stop/scene buttons in Session gained hover and press states (they used to look
  dead). • A slot now accepts **audio dragged from the browser and from external
  applications** (Finder and the like), highlighting on hover; previously only internal drags
  from the browser were accepted.
- **Session: audio clips in slots now play.** Launching a slot only worked on instrument
  tracks — audio could be recorded or dropped into a slot (which then showed as filled), but
  clicking it played nothing. `Launch` and `Launch scene` now start audio slots too (the
  engine's render loop was already in place), and an audio take recorded into a slot loops
  back on its own.
- **Session: a slot is no longer lost when saving during playback.** The project saved only
  slots in the "filled" state, skipping playing, queued and recording ones — saving in the
  middle of a jam threw those clips away. Any non-empty slot is now saved.
- **Modular: card and toolbar polish.** Several fixes to the signal-graph editor:
  • a new track now appears in modular immediately, both in the track list and as an island —
  previously the view did not refresh until you switched away and back;
  • a device or instrument card shows **only the knobs that have a CV patch attached**
  (patched ones first), and the ↕ button expands the full list; instruments had no ↕ button
  at all, so one was added (along with double-click to expand), and on effects, VST and AU it
  no longer sits there empty when there is nothing to expand;
  • the modulator buttons (+ LFO / + Env / …) collapsed into a single **+ Add** dropdown;
  • the LFO layout was fixed — the Sync/Free button no longer overflows the edge and moved
  next to the Rate knob;
  • the **+ / −** zoom buttons are visible again (the base button style gave them padding
  that ate the glyph on a narrow button);
  • **each incoming CV connection is drawn as its own input** — with several modulations on
  one card you now see N inputs and N cables, where previously they all converged on a single
  port;
  • **a CV cable is hit-tested along its whole line**, not just on the dashes of the animated
  stroke (the edge layer became hit-testable as a whole);
  • **cross-track modulation can be patched with a cable**: drag a modulator's CV output onto
  the target track in the left-hand list and pick a parameter (the right-click command on a
  knob remains).
- **Audio dropouts ("static freezes") at warped-clip boundaries are gone.** Warping
  (time-stretching) was computed in real time on the audio thread, and at the start of each
  warped clip the stretcher primed itself once inside a single render block. At 96 kHz in
  ComplexPro mode this produced a ~1.6–3.9 ms spike in one block — over the buffer budget,
  so every warped-clip boundary dropped out. A clip is now pre-stretched once into a
  device-rate buffer (the offline stretch model) and the audio thread simply copies from it;
  the peak on the same project fell from 121% of budget (an overrun) to ~13–76%. Changing
  tempo rebuilds the warp caches (so dragging the BPM got heavier with many warped clips),
  and each clip keeps its played window in memory at the device rate.
- **The arrangement follows the playhead again when Follow is on.** While scrolling behind
  the playhead only the timeline moved; the tracks themselves stayed put.

## [0.36.0] — 2026-08-18
### Changed
- **The shortcut list in Preferences is up to date.** The "Shortcuts" section was rewritten
  against the real bindings and grouped (Transport / Arrangement & Editing / Piano roll /
  Play notes / Mouse). It reflects the layout changes: **A** now toggles automation mode,
  computer-keyboard notes play on the **S–K** row (sharps on W E T Y U), and the missing
  commands were added (recording, metronome, grouping, copy/paste, note editing in the
  piano roll).
- **Preferences now follows one design.** The checkboxes (MIDI inputs, WASAPI exclusive,
  enabling MCP) no longer look like system controls — they are the house's compact
  checkboxes with a dark tick on a brass fill, as in the export dialog. The MCP port field
  is styled as a sunken field matching the dropdowns. The checkbox and field styles moved
  into the theme (`NotaTheme.axaml`), so they look right in every window, not just
  Preferences.
### Added
- **MIDI routing between tracks.** An instrument track gained a **"MIDI In"** selector —
  take MIDI from another instrument track and play the same material through your own
  device (layering), mirroring the input selector on audio tracks. The source's MIDI output
  is passed on **after its MIDI effects**, so an arpeggiator (or any other MIDI FX) on the
  source drives the receiver too. The selector appears in three places: the arrangement
  track header, the mixer channel's I/O section, and the context menu. The source keeps
  sounding through its own device; mute it and it goes silent, but the MIDI still flows.
  **Arm the receiving track** and the incoming MIDI is printed into its clip. The setting
  is saved with the project.
- **Progress for long operations.** Long tasks no longer look like a hang: operations that
  block the interface (WAV export, converting a clip to MIDI) show a modal progress dialog
  with a caption, while background ones (audio import) show a thin labelled bar in the
  status bar. Export and conversion report real progress, and the heavy analysis pass in
  conversion moved to a background thread so the window does not freeze.
- **Export: Normalize and Dither actually work.** Two toggles in the export dialog stopped
  being placeholders. **Normalize −1 dBTP** brings the bounce to the target ceiling by true
  (inter-sample) peak, estimated with 4× oversampling: the audio is rendered once to a
  temporary file, the peak is measured from it, then the same samples are rewritten with
  the exact make-up gain — with no risk of overshooting because a second render differed.
  Stems share a single gain (from the full mix peak), so they still sum to −1 dBTP and keep
  their balance. **Dither** adds TPDF dithering before quantizing to 16 bit (offered only
  for 16 bit; 24 bit and float do not need it). The "Add 1-bar release tail" checkbox was
  redrawn to match (a compact checkbox with a dark tick on a brass fill).
### Fixed
- **Warp Complex Pro: formant preservation broke when the sample and device rates
  differed.** In Complex Pro mode formant preservation drifted by the sample-rate ratio
  (`srSR/devSR`) — the tone sounded odd, and differently at different device rates, while
  Complex was fine. The formant multiplier now accounts for that correction: at pitch = 0
  Complex Pro matches Complex at any rate, and with a pitch shift only the musical shift
  remains.
- **Export: clicks at block boundaries are gone, as is speed-up at higher rates.** An
  offline bounce runs in chunks, and the engine re-prepared devices and effects **for every
  chunk** — which reset DSP state (delay buffers, reverbs, plugins) and produced a click at
  each block boundary; on top of that, when the export rate was higher than the current one
  the warp streams stayed at the old rate and played the track faster. Preparation
  (including the master, MIDI effects, racks and warp reconfiguration) now happens once when
  the rate changes: chunked rendering became bit-identical to a single-pass render, and
  warped clips keep their length at any export rate.
- **Automation: live response in draw mode.** (1) Drawn automation changes the device
  parameter in real time while you drag a point or curve, instead of only on release. The
  whole drag remains a single undo step. (2) The automation lane now shows the current
  value: turning a device knob on a non-automated parameter makes the dashed baseline follow
  it live.
- **Changing the sample rate no longer breaks third-party plugins.** When switching SR (to
  96 kHz, say) plugins on the master bus and MIDI effects were not re-prepared for the new
  rate and kept running at the old one — the sound became faster and inharmonic. On an audio
  restart the new rate is now propagated to every node, including the master track and rack
  chains.
- **Recording from an internal bus: growing drift eliminated.** Recording a group, return or
  master output into a new audio track could let the captured audio gradually drift away
  from the source on long takes, and the heavier the project the worse it got. The capture
  ran through a ring buffer drained by the UI thread, and when that stalled, frames were
  lost without a trace, shifting everything recorded after them. Lost frames are now counted
  and padded with silence, so the take stays anchored to the timeline (at worst a short
  local gap instead of a cumulative shift), and the capture buffer was enlarged.
- **Racks: every built-in effect can go into a chain.** Dynamic EQ-8, Ceiling and Strata, as
  well as EQ-3, Forge, Level, Shutter and Crush, could not be created inside Instrument or
  Audio Effect Rack chains — the rack's device factory had fallen behind the main list. They
  can now be added both from the "+ Device" menu and by dragging from the browser.
- **Racks: a device in a chain gained a delete button.** The device card (both collapsed and
  in Series view) got a "✕" that removes the device from the chain.
- **Nota Bass: mono mode no longer swallows the next note.** If a new note was taken while
  the previous one was still releasing, the envelope stayed in its decay phase and the note
  barely sounded. Legato (no retrigger, with a smooth pitch glide) is now applied only when
  held notes genuinely overlap, and a note after a release retriggers properly — it sounds
  immediately, with a smooth pitch transition.
- **Nota Bass: poly mode no longer runs away into resonance.** Every new voice started at
  the previous note's frequency and glided to its own, so in a chord the voices swept through
  each other and beat. Glide is now removed in poly: a voice takes its pitch immediately.
### Changed
- **Racks: macros and controls take part in MIDI Learn.** In MIDI Learn mode the Instrument
  and Audio Effect Rack macro sliders, the rack volume, chain mute/solo and Drum Rack pad
  volume/mute/solo now highlight and accept an assignment from the controller, just like
  ordinary knobs.

## [0.35.0] — 2026-08-14
### Added
- **Linux support.** Nota now builds and runs on Linux: the native engine (audio through
  PulseAudio/ALSA, MIDI through ALSA, VST3 hosting) and a portable AppImage that runs on any
  distribution without installation.
### Changed
- **Linux: native window frames.** On Linux every window — the main one and the dialogs
  (Preferences, Export, feedback, About and so on) — uses the system title bar instead of
  the custom dark strip used on macOS and Windows; the "Send Feedback" button moved into the
  Help menu.
### Fixed
- **Arrangement: stalls on large projects are gone.** Clicking clips and working with the
  loop enabled no longer stutters on long arrangements — the rendering was reworked (the
  playhead and loop moved to their own layer, the selection updates surgically, and
  off-screen tracks are not redrawn).

## [0.34.0] — 2026-08-13
### Fixed
- **Reverb: a random metallic burst is gone.** The occasional loud "ring" that broke through
  now and then (on a Size or algorithm change, or late in a long tail) was eliminated: the
  delay-line length is now smoothed, and the output uses a soft saturator instead of a hard
  clip.
- **The keyboard in the Devices/Clip window.** The detached window now handles transport
  shortcuts (Space play/stop, Enter stop) and the rest (R/M/A, clip copy-paste, typed notes,
  undo/redo) — previously the events bypassed the main window and nothing fired while focus
  was in the popup.
- **Scroll and zoom on a trackpad.** In the arrangement, piano roll and audio-clip editor,
  horizontal wheel scroll and zoom no longer fly to their extremes on a trackpad: gestures
  are normalised per device (mouse vs trackpad) and step-limited, so scrolling became smooth
  and predictable — and independent of the zoom level. The piano roll also understands a
  two-finger horizontal swipe now.
- **Piano roll: notes no longer overlap the keys.** Scrolling right no longer lets notes at
  the left edge climb onto the keyboard — the grid, ruler and velocity lane are clipped to
  their own column.
- **Arrangement: the wheel in the empty area below the tracks.** With only one or two tracks
  added, wheel and trackpad zoom and horizontal scroll now work over the empty space beneath
  them as well (previously nothing happened there). Scroll speed was nudged up at the same
  time.

### Changed
- **One modern window style.** Every secondary window and dialog (Preferences, Export, Send
  Feedback, About, What's New, Edit Tags, prompts, the popup rack editors and the new
  Devices/Clip window) received the same frameless header as the main window: a dark centred
  title, drag by the header, and the macOS traffic lights in a left inset — instead of a grey
  system frame.

### Added
- **MIDI Learn.** The **MIDI** button in the top right (next to CPU) enters learn mode:
  mappable controls light up, you click one and move a knob or fader (or press a note) on the
  MIDI controller, and the binding is made. Mappable targets cover every built-in instrument,
  effect and MIDI effect parameter — now including mode switches, chips and toggles, plus the
  **ADSR** and **filter** editors (each A/D/S/R stage and cutoff/resonance is separately
  addressable) — along with track volume/pan/mute/solo, master volume and the transport
  (play/stop/record). Highlighting works in detached windows too: the **Devices/Clip** panel
  and the popup rack editors (full UI / Params). Rack macros are learnable as well — map a
  parameter to a macro, then learn the macro. A dedicated **Map** tab in the browser shows and
  edits the mappings (range, inversion, deletion); they are saved with the project.
- **MIDI devices and MIDI Learn over MCP.** The MCP server gained tools for hardware
  controllers: listing connected MIDI inputs and toggling listening, surveying which CCs and
  notes a controller sends (turn a knob and see it), plus viewing and editing MIDI Learn
  bindings (range, inversion, deletion) and entering learn mode.
- **Oversampling for nonlinear devices.** **Forge**, **Nota Valve** and **Vintage** gained an
  **OVERSAMPLE** selector (Off/2×/4×/8×): the nonlinear stages (saturation, preamp) are
  computed at a raised rate, removing digital aliasing under heavy drive. Off by default.
- **The Devices/Clip panel in its own window.** The ⧉ button in the bottom panel's header
  detaches it into a separate window, with the selected clip's piano roll on top and the
  device chain below — both at once, with no tab switching. The panel hides in the main
  window meanwhile, and closing the window puts it back. The content moves across as-is:
  edits, meters and graphs keep working in real time.
- **Automation: the lane follows focus.** In automation mode (the `A` key), touching any knob
  or fader on any device — a built-in instrument or effect, a hosted plugin, or the mixer —
  immediately switches the track's automation lane to that parameter; touch another and it
  follows.
- **Automation: already-automated parameters are highlighted.** In the target picker (the pill
  on the lane), parameters that already carry automation are marked with a brass dot and
  gathered into a separate block at the top of the list for quick access.
### Changed
- **Automation: a tidier lane header.** The target pill's text is vertically centred and sized
  to the name so it is no longer clipped, and the record button was redrawn as a recognisable
  REC button (a dot plus "REC", lighting red when armed).

## [0.33.0] — 2026-08-11
### Added
- **Transport: clicking the position readout toggles bars ↔ time** (minutes:seconds).
  Clicking "1.1.00" shows "0:00.000", and clicking again returns to bars.
- **Audio→MIDI: Convert Melody / Harmony / Drums / Slice to New MIDI Track** (right-click an
  audio clip → Convert). *Convert Melody* — monophonic pitch detection (YIN) onto a new Nota
  Synth track (best on clean single-voice lines and vocals). *Convert Harmony* — polyphony
  via STFT plus spectral peak picking with harmonic suppression → chords on a Nota Synth
  (approximate; best on sustained chords and pads). *Slice* cuts the audio at transients (or
  into 16 equal beats) across the pads of a new Drum Rack, plus a MIDI clip in order.
  *Convert Drums* detects hits, roughly classifies them as kick/snare/hat, and assembles a
  3-pad kit out of the loop's own hits plus a MIDI pattern. All the DSP is our own (energy
  onsets, YIN, an in-house FFT) and permissively licensed. The result is aligned to the
  clip's displayed length, so warp and tempo are taken into account.
- **Browser: favourites and tags** for instruments, audio effects and MIDI effects.
  Right-click gives "Add to Favorites" and a "Tags" submenu (assign and clear). Tags are
  edited (title plus colour) in a separate window; the browser header gained filter chips —
  "★ Favorites" and one per tag — and clicking one filters the active tab. Rows show ★ and
  coloured tag dots.
- **Browser → Projects: a context menu** — "Open", "Reveal in Finder" and "Delete…" (with a
  confirmation; moves the `.nota` to the Trash).
- **Browser → Files: a context menu** — "Reveal in Finder" for samples and folders.
- **Browser: hints for empty tabs** — when a list is empty, a centred description explains
  what the tab is and how to put content into it (presets, samples, projects and so on).
- **Transport: a Follow button** — the arrangement follows the playhead (which stays
  centred while the view scrolls).
- **Transport: the time signature is editable** — the numerator and denominator fields drag
  with the mouse (the denominator snaps to a power of two), and the value is saved with the
  project.
- **Browser → Presets: saved device presets** now appear in the Preset tab as a tree:
  category (Instruments / Audio Effects / MIDI Effects) → device → preset (built-in as well
  as VST/AU). Right-click a preset for "Reveal in Finder".

### Changed
- **Browser → Files: tree navigation** — samples are now grouped into expandable and
  collapsible folders instead of one flat list.
- **Browser: favourited devices sort to the top** of their lists (Instr/FX/MIDI).
- **Browser: the presets icon** changed from a star to sliders (faders).
- **Transport: the Q button (launch quantize) is live** — clicking cycles the value (None …
  1/16 … 4 Bars); it applies when launching slots and scenes in Session.
- **Transport: METRO and LOOP are now icons** rather than text (a metronome and a loop);
  LOOP keeps its range beside it.
- **Dropping an instrument from the browser onto an existing track replaces the
  instrument** instead of creating a new track: dragging a synth or plugin onto an
  instrument track swaps its instrument in place, keeping clips, devices and volume. A new
  track is created only when dropping into empty space; racks (Instrument and Drum Rack) are
  not replaced in place.

### Fixed
- **Automation: clicks and edits** — a single click in automation mode no longer drops a
  point: as in the arrangement, it moves the playhead (when stopped) or does nothing (when
  playing). A point is added by double-clicking, including between two existing points, and
  double-clicking a point deletes it. Segment curvature is on Alt+drag. As a result, undo
  (Ctrl/Cmd+Z) after a copy or paste is no longer swallowed by accidental points. Ctrl/Cmd+D
  duplicates a shift-selected automation range.
- **Automation: selection and paste** — a shift-selected range can now start on a point
  (previously clicking a point went into fine-drag, so a range bounded by points could not
  be selected, which is why Ctrl/Cmd+D did not work). Pasting and duplicating no longer
  overwrite the boundary point with a redundant one: a point exactly at the paste position
  is kept, and the pasted fragment's first point, if it coincides, is skipped.
- **Presets: saving built-in synths** — Operator, Bass, Pendulum and Flux (and any new
  fully-parameterised synth) no longer answer "Nothing to save"; they save as presets. The
  capture now excludes only devices holding samples or patterns (Sampler, Grain, Rhythm,
  racks) rather than being limited to an old list of four synths.
- **Transport: Stop returns playback to the launch point.** Put the cursor at 5.1, Play,
  Stop, Play again — playback starts from 5.1, not from where it stopped. A seek sets the
  start anchor that Stop rewinds the playhead to.
- **Transport buttons stopped working intermittently** — Space and Enter are now caught on
  the window during the tunnel phase, so a focused control (a slider, checkbox, combo box, or
  a knob in a built-in device) no longer intercepts the space bar and fires instead of
  Play/Stop.

## [0.32.0] — 2026-08-10
### Added
- **A built-in MCP server** (phase 1) — an AI (Claude Desktop or Claude Code) can now write
  music directly in the open Nota project. The app raises a local MCP server over HTTP
  (loopback only, `127.0.0.1`), and the model drives the live session through a set of
  tools: transport, tempo, time signature, loop and metronome; a full project snapshot
  (`get_overview`); tracks (add, remove, volume, pan, mute, solo, groups, sends);
  instruments (add by kind, read and write parameters); audio effects (add, remove, reorder,
  bypass, parameters); MIDI clips and notes (piano roll — add a clip, read, write, append and
  clear notes, move and split); automation (create a lane, read and write points); MIDI
  effects; and engine status. Every edit goes through undo and appears in the UI at once.
  Enable it in Preferences (Appearance → "AI control (MCP)"); it is off by default.
  Preferences also has a "Copy config" button that copies a ready-made client JSON config,
  with the current port, to the clipboard.
- **MCP server, phase 2** — coverage extended to the session, racks, samples and mixer: the
  clip launcher (a session grid snapshot, create a MIDI or audio slot, read and write slot
  notes, loop length, launch and stop a slot or scene, launch quantization, slot recording,
  slot ↔ arrangement); Instrument and Drum Rack (a chain snapshot, add and remove a chain and
  change its instrument, read and write a chain instrument's parameters, chain mix
  gain/pan/mute/solo, key and velocity zones, trigger note, 8 macros and their mappings, rack
  volume and glide, plus per-pad choke/tune/decay and kit swing/humanize on the Drum Rack);
  sample loading (create a Sampler or Grain with a file, load a sample onto a track or into a
  rack chain, read sample info); and the mixer (sends to returns, the return list, track and
  master meters, record source).
- **MCP server, phase 3** — plugin hosting, presets, the effect rack and export: plugins
  (list the AU/VST3 catalogue, look up by id, add as a track instrument or an insert effect,
  open and close the editor, read and write parameters and state); factory presets (list,
  apply to a new track or in place) and user presets (list, apply, save); the Audio Effect
  Rack (snapshot, Parallel/Series/Select mode, dry/wet, volume, chain-select, add and remove
  a chain, a chain's instrument and parameters, mix, 8 macros and their mappings); and
  exporting the master or stems to WAV (pcm16/pcm24/float32). Opening and saving projects
  stays outside MCP for now, as it needs transport state on the app side.
- **Nota Rhythm** — a built-in drum machine (instrument kind 12): eight voices, each with
  its own electronic-drum synthesis engine (analog and FM kick, noise snare, metallic hats,
  clap, rim, tom, perc), programmed on an internal 16-step sequencer that runs in sync with
  the transport; MIDI notes trigger the voices live as well. Each voice has 7 knobs
  (Tune/Decay/Punch/Tone/Drive/Level/Pan), plus Swing/Humanize/Accent; there are 4 pattern
  banks (A–D), accents (shift+step) and per-step velocity, with a teal playhead. Automation
  (knobs grouped per voice), presets (6 kits: 808/909/Trap/House/Lo-Fi/Techno), persistence
  and cloning are all supported. Any voice can be switched to **Sample** mode and given your
  own one-shot (the Sample button opens a file picker, or drag a sample from the browser or
  Finder onto the voice row) — the sample plays through the same logic with the
  Tune/Decay/Tone/Drive/Level knobs, and samples are saved with the project. The drum
  machine is also reachable over MCP: add a track (kind 12), snapshot the pattern
  (`get_rhythm`), program steps and rows (on/velocity/accent), select and clear a bank,
  switch a voice between synth and sample, and load a one-shot (voice knobs go through the
  common instrument parameters).
- **Windows (x64) support** — Nota now builds and runs on Windows, not only macOS. Audio
  goes through WASAPI, MIDI input through WinMM, and plugin hosting is VST3 (Audio Units
  remain macOS-only). Settings, logs and autosaves are written to `%APPDATA%\Nota`. The
  distributable is an Inno Setup installer (`Nota-Setup-<version>.exe`). The whole engine
  and DSP is shared cross-platform code; the macOS path (CoreAudio/CoreMIDI/AU) is
  unchanged.
- **WASAPI Exclusive Mode (Windows)** — Preferences → Audio gained a "WASAPI exclusive mode"
  toggle. With it on, Nota opens the output device exclusively for minimum latency, and other
  applications cannot play through it meanwhile. A device in exclusive mode dictates its own
  native format (the sample rate and buffer size in Preferences are ignored), so the native
  values apply. If the device is busy or refuses exclusive access, Nota falls back to shared
  mode automatically and says so in the status bar. The option is hidden on macOS, where
  CoreAudio already talks to the device directly.
### Fixed
- **The application icon on Windows** — the .exe and the taskbar/alt-tab entries now show
  Nota's own icon (the .exe had no embedded Win32 icon, and the window showed the default).
  The icon comes from `assets/icons/windows/nota.ico`.
- **The Share feedback button on Windows** — the "Share feedback" pill in the title bar was
  no longer overlapped by the close and minimise buttons: space is now reserved on the right
  for the caption buttons on Windows.
- **The scanner worker on Windows** — "Rescan plugins" in Preferences no longer reports
  "Scanner worker not found": the binary name now accounts for the `.exe` extension on
  Windows.
- **Settings and About in the menus on Windows** — Settings moved into the File menu
  (`Ctrl+,`) and About into Help, because Windows has no "Nota" application menu, which made
  Preferences unreachable.

## [0.31.0] — 2026-08-08
### Added
- **Track groups** (submixes, group tracks): combine tracks into a group (⌘/Ctrl+G or the
  "Group tracks" menu item), and each group gets its own device chain plus
  fader/pan/mute/solo. Groups **nest** (a group inside a group), collapse via the triangle in
  the header (hiding the child tracks), and child rows are shown indented. Dragging a track
  onto a group adds it to that group; dragging to the top level takes it out. Ctrl/Cmd-click
  on headers builds a multi-selection to group; ⌘/Ctrl+Shift+G ungroups. The hierarchy is
  saved with the project.
- Reordering tracks by dragging: grab a track by its name row in the arrangement header and
  drag it to a new position — an accent insertion line shows where it will land. Returns stay
  after regular tracks. The action goes into undo.
- Devices panel: devices can now be dragged by the ⠿ handle to reorder them within their own
  group (MIDI effects / audio effects) — the insertion point is highlighted with an accent
  bar.
- Devices panel: device selection (an accent frame) plus a clipboard — Ctrl/Cmd+C, X, V and
  Delete, along with a context menu on the header (Copy/Cut/Paste/Delete/Save preset). A
  copied device (built-in, plugin or MIDI effect) can be pasted onto another track, and the
  paste lands immediately after the selected one.
- Nota Flux (built-in instrument, kind 11) — a vector-morphing analog synth built to the
  "Nota Flux" design: an XY pad with four "timbre worlds" at the corners
  (WARM/GLASS/MOOG/GRAIN) and its own four-corner radial gradient — you move a point rather
  than turn oscillators. The centrepiece is **React**: the synth listens to another track
  (sidechain) and turns its envelope, transients and spectral tilt into modulation; a Target
  switch chooses what the reaction drives — Filter, Pitch, Space, or the vector itself
  (pulling the point in time). There are five macro knobs (Age — analog wear, Motion —
  tempo-synced drift, Filter, Env — pad⇢pluck, Space), a live sidechain scope, and a "ghost"
  of the point on the pad. Automation, persistence (including the React source), cloning and
  6 factory presets.

## [0.30.0] — 2026-08-07
### Added
- Nota EQ-3 (built-in effect, kind 16) — a three-band DJ-style "performance EQ" built to
  mockup 3j: Low/Mid/High bands, each with a vertical fader with a 0 dB detent and a KILL
  button that removes the band entirely, two crossover frequencies (Low/Mid and Mid/High)
  and a 24/48 dB/oct slope (Linkwitz-Riley). A response curve with a real-time spectrum
  behind it, automation, persistence, cloning and 6 factory presets.
- Nota Forge (built-in effect, kind 17) — a multi-stage saturator built to mockup 3m: three
  saturation stages on screen at once, each with its own algorithm
  (Tube/Diode/Tape/Fuzz/Digital/Fold), drive, output trim and teal feedback (a disabled
  stage dims); four routings — Serial/Parallel/Mid-Side/Multiband — as icons; global
  Amount/Tone/Wet, Bias/Width shaping and LFO→Drive / Env→Tone modulation (free or synced).
  Visualisers: a transfer curve (static brass plus a modulated teal dashed line) and a
  harmonics bar chart (THD, even/odd), with automation, persistence, cloning and 6 factory
  presets.
- Nota Level (built-in effect, kind 18) — an automatic loudness-matching utility (LUFS): it
  measures the input LUFS (ITU-R BS.1770 K-weighting) and applies the gain needed to hit
  TARGET; AUTO tracks a sliding window while MATCH freezes the correction for an honest
  A/B, and a true-peak-safe stage stops a boost from clipping. A sidechain was added: pick a
  reference track and the target follows its loudness (match to reference). Visualisers: a
  loudness history (input/output/target) plus IN/OUT/TP/correlation meters; automation,
  persistence, cloning and 6 factory presets (Stream/Podcast/Broadcast/Club/Fast/Match
  Reference).
- Nota Shutter (built-in effect, kind 19) — a noise gate: the shutter opens when the signal
  crosses Threshold and closes when it falls below Return (hysteresis against chatter);
  Attack/Hold/Release shape each opening, Floor sets the closed-signal level (−∞ = mute,
  higher = ducking), Lookahead opens the gate early, and Flip turns the gate into a ducker.
  The detector keys off its own track or an external sidechain through its own band-pass
  (HP/LP) with Listen monitoring. Visualisers: a signal graph (input level, the gate-gain
  curve, and threshold/return lines) plus IN/GR meters and an open/shut LED; automation,
  persistence, cloning and 6 factory presets (Tight Drums/Gentle/Vocal/Hard Slice/Kick
  Duck/Trance Gate).
### Changed
- Built-in effects renamed for a consistent naming style: **Amplifier → Nota Valve** and
  **Auto Pan → Nota Orbit** (the kind and the parameters are unchanged, so projects open as
  before).
- Clip editor (piano roll):
  - the key being pressed right now (computer S–K or a MIDI keyboard) is highlighted on the
    roll's keyboard and as a bar along its row, regardless of which track is armed;
  - the roll's scroll and zoom are remembered per clip and no longer reset when you return;
    for a new clip the vertical view centres on its notes rather than always on C5;
  - moving a note shows the arrows cursor (⤡), and changing its length shows the resize
    cursor;
  - moving a note or changing its length reaches the engine immediately (live, without
    cluttering undo — one undo step per gesture), so playback follows the edit at once;
  - a MIDI clip trimmed on the arrangement grid now mutes note tails at its real (shortened)
    boundary instead of playing the full note length.

## [0.29.0] — 2026-08-06
### Added
- The computer keyboard plays MIDI straight into a hosted plugin's window: while the plugin
  editor has focus, the S–K row (the note-typing layout) sounds that instrument's notes.
- Audio clip editor: a grid-snap toggle above the waveform (on by default) — the blue trim
  handles of a warped clip land exactly on beats, so cuts stay clean.
- Clicking a clip in the arrangement now also moves the playhead to the click point, as
  clicking an empty track does, in addition to selecting it.
- Shift+drag creates a time range even when the drag starts over a clip (a plain shift-click
  still makes a rectangular clip selection).
- Cmd/Ctrl+L loops exactly the selected time range and enables the loop; with no selection
  it still toggles the loop as before.
- Cmd/Ctrl+E cuts every track inside the time selection at its boundaries, isolating that
  span into separate clips in a single undo step; with no selection it still splits at the
  cursor.
- The track header gained a PAN control — a horizontal bipolar bar (50L … C … 50R) beside
  the volume (one row: 2× volume, 1× pan).
- Double-clicking the volume and pan controls in the track header resets them to their
  defaults (0 dB / centre).

### Changed
- **Nota Utility** was reworked to the new design (mockup 3j, "show what you cannot hear").
  Instead of three controls (Gain/Width/Mono) there is now gain, L/R balance, stereo width
  (mid/side, 0–400%), channel mode (Stereo/Left/Right/Swap), mono below a chosen frequency
  (bass mono), mute, and L/R phase invert. Plus live visualisation: a goniometer/vectorscope
  of the stereo field and a correlation meter with a red "mono risk" zone, input and output
  meters, and a Gain match button. Presets and automation work as on every other built-in
  effect.
- Changing an audio clip's length on a track now shows the material actually being revealed
  or hidden, instead of squeezing or stretching the waveform in place.

### Fixed
- Nota Flux no longer overloads: the output gained polyphony headroom (gain staging like the
  other synths) and a soft tanh limiter — dense chords and drive no longer clip past ±1.
- Nota Reverb no longer produces a periodic "metallic" overdriven roar: a NaN or Inf (from
  the source or from denormals) can no longer latch into the comb and allpass feedback loops
  or the tone filters — a bad sample is damped instead of ringing forever.
- During playback, clicking the arrangement grid no longer jumps the playhead — scrubbing
  happens on the top ruler, where the loop is set.
- The volume and pan controls in the track header now follow automation (they move during
  playback and scrubbing) — previously their positions never updated.
- A hosted plugin's GUI window opens above the others and focused — it used to hide behind
  the Nota window and had to be hunted down.
- A plugin window closes when its track or its device is removed from the chain — it used to
  stay on screen.

## [0.28.0] — 2026-08-06
### Added
- **Nota Strata** — a built-in audio-effect looper (device kind 15): a multi-layer overdub
  looper where each pass is a separate named layer with its own waveform, level and mute. The
  Record / Overdub / Play / Stop transport and Undo / Clear go through a new device command
  channel and are applied quantized to the loop's bar grid; the first Record pass sets the
  loop length and later ones are per layer. Feedback (teal) attenuates the layers already
  recorded, while input gain and speed/reverse work on the audio path. The card follows
  mockup 3n (700×260): a large bar.beat counter with a running cycle bar, four transport
  buttons captioned with the next action, a layer stack, and a LOOP rail (feedback / gain /
  speed / quantize / count-in / set-tempo / reverse · Undo / Export / Clear). Recorded layer
  audio persists into the project (as device blob state) and carries over when a track is
  duplicated; the settings behave as ordinary parameters (presets, automation). A shared
  device command and state ABI was introduced (deviceAction / layerWave / getState-setState
  blob).
- **Nota Ceiling** — a built-in audio effect (device kind 14): a look-ahead brickwall
  limiter with input drive, a ceiling, release (plus auto-release), three characters
  (Clean / Punch / Glue), lookahead and stereo link, plus a sidechain detector. The card
  follows mockup 3o (700×260): a LIVE strip with a large GR figure, a 4-second input/output
  history with the ceiling line and the "eaten" top in red, a separate gain-reduction
  ribbon, and a permanent loudness panel — LUFS-S / LUFS-I (BS.1770) and true peak, with
  peak holds and Reset peaks. Presets, automation and the sidechain work as on the other
  devices.

## [0.27.0] — 2026-08-06
### Added
- **Nota Dynamic EQ-8** — a built-in audio effect (device kind 13): an eight-band
  parametric where every band can react to level, like a personal compressor/expander. On
  top of the static half (type / frequency / gain / Q, as in EQ-8), each band gained a
  **Static / Duck / Lift** mode, a threshold, a signed range ("−" attenuates, "+"
  emphasises) and attack/release. The detector is a band-pass filter at the band's
  frequency.
- A dual curve: the **static** response in brass and the **momentary** one (including the
  current dynamic compensation) as a teal dashed line — the gap between them is the dynamics
  at work. Dynamic bands are marked with a teal handle and a dashed "reach" line showing how
  far the band can travel. Dragging a point sets frequency and gain, the wheel sets Q,
  double-click adds a band, and right-click chooses type and mode.
- A LIVE strip for the selected band: **Freq/Q** in brass, **Thresh/Range/Attack/Release**
  in teal (they modulate gain), plus **Sidechain** (keying from another track) and **Solo
  band**. A table of the eight bands with DYN columns (direction and range) and a live GR
  bar, and below it a 2-second GR history sparkline. Every parameter is an ordinary device
  parameter, so automation, persistence and cloning work as standard. Factory presets:
  De-Ess, De-Harsh Vox, Bass Control, Vocal Presence, Warm Master, Punch Tighten.
### Fixed
- Hosted plugin (AU/VST3) GUI windows open again without crashing. The engine exported its
  own static copy of JUCE, so the symbols coalesced with the plugin's own JUCE and corrupted
  the heap while the editor was being built — only the engine's C ABI is now exposed, and
  each plugin keeps its own JUCE.
- The scan no longer "loses" plugins that write their log to stdout while loading (**Maschine
  2**, for instance): their description was corrupted by the noise and silently discarded.
  The worker's output is now framed with markers and parsed reliably, so after a rescan such
  plugins show up in the browser.
- Hosted plugins sync with the DAW transport again: they receive tempo (BPM), position, play
  state and loop boundaries through the host playhead — synced devices (Maschine, tempo
  delays and LFOs, arps, loopers) run on the project's clock.

## [0.26.1] — 2026-08-05
### Fixed
- The universal `.dmg` now launches on **Intel Macs**. The "universal" build used to work
  only on Apple Silicon: the bundle carried the arm64 build of
  `System.Private.CoreLib.dll` (which cannot be merged with `lipo` — it is PE, not Mach-O),
  so on Intel the runtime died with `BADIMAGEFORMAT` at launch (the app bounced in the Dock
  and quit). The `.app` now carries both complete runtimes (`arm64` and `x64`), with a
  universal launcher as the entry point that starts the right one for the processor.
- The minimum macOS version was lowered to **13.0** and is now consistent across every
  binary. The engine (`libnota_engine.dylib`) and `nota-scanworker` used to be built with
  `minos = 26.0` (the build machine's version), so on older macOS the system refused to
  launch the app ("requires macOS 26.0…") or dyld would not load the engine.

## [0.26.0] — 2026-08-05
### Added
- **Nota Crush** — a built-in bit crusher (audio effect, device kind 12) built to mockup 3l
  (700×260). The core idea: you see the destruction before you hear it. The main display is
  a **quantizer**: a thin line for the source signal, a stepped brass output, and the level
  grid the amplitude is quantized onto. Fewer bits means coarser steps; a lower rate makes
  them wider. Real units instead of percentages: "7.9-bit @ 3.5 kHz", "239 levels", "hold 13
  smp".
- A LIVE strip: **Bit Depth**, **Sample Rate**, **Drive** (pre-crush), **Wet** and an
  **Anti-Alias** toggle. Three modes with character: **Digital** (hard truncate) /
  **Analog** (soft clip) / **Fold** (wavefold).
- A **GRIT** panel (teal spine): **Dither** (TPDF), **Jitter** (sample-rate wobble) and
  **Noise** (a noise floor) — they dirty the quantization separately from the clean path. An
  **OUTPUT** panel: a post filter (lowpass) and output **Gain**. An aliasing spectrum:
  signal in brass, mirror images in teal, and the Nyquist line.
- **Init** (reset to defaults) and **Bypass** buttons. Parameters are normalised 0..1, so
  automation, persistence and cloning work as standard. Factory presets: Broken Radio, 8-Bit
  Arcade, Lo-Fi Warmth, Digital Grit, Folded Crunch, Telephone Line.

## [0.25.0] — 2026-08-02
### Added
- Nota Random (MIDI effect) reworked to mockup 3b (700×260) — the last of the five MIDI
  devices to get its own card instead of generic faders. The LIVE strip carries **Chance**,
  the **Gauss / Even / Walk** distribution and the **Lock seed** / **Re-roll** buttons
  (reproducibility).
- A **WHAT VARIES** panel: one row per dimension — **Note** (± semitones), **Velocity**,
  **Timing** (micro-shift), **Skip** (drop a note) and **Octave** — each with its own
  amount; colour follows the category: pitch brass, timing teal, skip red.
- The right rail: a drawn **Distribution** shape, a **Rate: Per note / Per bar** tempo, and
  a **Stay in scale** toggle (randomness stays diatonic).
- New parameters (append-only, slots 0–1 preserved: Chance/Range): Vel Amt, Time Amt, Skip,
  Oct Amt, Dist, Rate, Stay In Scale, Locked, Seed. Under **Locked** the randomness is keyed
  to the note's position plus pitch, so it reproduces across runs. Factory presets: Human
  Drift, Pitch Roulette, Ghost Notes, Octave Jumps.

## [0.24.0] — 2026-08-02
### Added
- Nota Velocity (MIDI effect) reworked to mockup 3b (700×260): its own card instead of
  generic faders. The LIVE strip carries the **Curve / Compand / Fixed** shape with
  Drive/Fixed and Random.
- An interactive **TRANSFER curve** (input velocity → output): a dashed identity diagonal,
  the brass transfer curve, teal dots for the last notes and a bright dot for the current
  one.
- The right rail: **Out Range** (a two-sided limiter on output velocity), **Random on** plus
  a **Both / Up / Down** direction, and a **Last 12 notes** histogram.
- A new MIDI-effect telemetry channel, **midiScope** (a float buffer), plus reuse of
  midiLastIn/Out for velocity — this feeds the curve, the dots and the histogram.
- New parameters (append-only, old projects load as they are): Mode, Out High, Random Dir
  (slots 0–3 preserved: the old Scale→Drive, Fixed amt→Out Low). Factory presets: Soft
  Hands, Humanize, Compress, Fixed 100.

## [0.23.0] — 2026-08-02
### Added
- Nota Length (formerly Nota Note Length, a MIDI effect) reworked to mockup 3b (700×260):
  its own card instead of generic faders. The LIVE strip carries the **Sync / ms / Gate %**
  length mode (with 1/16 · 1/8 · 1/8D · 1/4 rate chips and a **Length** slider) and an **On
  note-on / On note-off** trigger.
- A **GATE visualiser**: the resulting note length drawn as a bar on a 0…2 s scale; with
  modifiers active it shows the min/max spread.
- A **MODIFIERS** rail: **Vel → Len**, **Key → Len**, **Random** (per-note length
  modulation), **Legato** (retrigger held notes) and **Clip length limit** (the forced note
  is never longer than the one played).
- New parameters (append-only, old projects load as they are — Rate/Gate stay in place):
  Mode, Ms, Percent, Trigger, Vel to Len, Key to Len, Random, Legato, Clip Limit.
- Factory presets: Staccato, Tenuto 1/4, Half Gate, Fixed 120ms.
### Changed
- **Nota Note Length was renamed to Nota Length** (the same MIDI kind 3). The Sync rate
  divisions were reduced to 1/16 · 1/8 · 1/8D · 1/4 — in previously saved projects the Rate
  value may shift (the effect is new and pre-1.0).

## [0.22.0] — 2026-08-02
### Added
- Nota Scale (MIDI effect) reworked to mockup 3b (700×260): its own card instead of generic
  faders. The LIVE strip carries a **Root** stepper, the
  **Major/Minor/Dorian/Phryg/Penta/Custom** scale types and the **Fold: Nearest / Down / Up**
  folding mode.
- An interactive **NOTE MAP**: 12 notes in a 6×2 grid — clicking adds or removes a note from
  the scale (making it Custom); notes outside the scale show an arrow pointing where they
  fold to (per the Fold mode); the root is highlighted; and a counter reads "N of 12
  remapped".
- The right rail: a live **LAST IN → OUT** (the last remapped note plus the distance in
  semitones, through the new MIDI-effect telemetry channel), **Range** (a limiter: notes
  outside the range pass through untouched), **Follow Key** (the root follows the notes
  being played, via a decaying histogram) and **Learn** (build a Custom scale from what was
  played) / **Clear**.
- New parameters (append-only, old projects load as they are): Mask 0–11 (a custom 12-note
  mask, used when Scale = Custom), Fold, Follow Key, Range Low/High, Learn.
- Scale factory presets: **Dorian Up** added, and Penta Minor now uses Fold Down.

## [0.21.0] — 2026-08-02
### Added
- Nota Chord (MIDI effect) reworked to mockup 3b (700×260): its own card instead of generic
  faders. The LIVE strip carries quick chord types **Maj7 / Min7 / Sus4 / 5th / Custom**,
  **Strum** (spreading the notes in time), and **Keep root** and **Fold in scale** toggles.
- A **SHIFTS** stack: six voices, each a semitone offset (a bipolar slider) and a relative
  **velocity**; active voices are highlighted.
- A **RESULT** panel: the resulting chord for a reference C3 as note names plus a two-octave
  **preview keyboard** (played bright / added), a **Voices N of 6** counter and **Spread**
  (opening the voices across octaves).
- New parameters (append-only, old projects load as they are): Voice 6, Strum, Keep Root,
  Spread, Fold, Vel 1–6. Strum is implemented as a queue of deferred note-ons (staggered
  note-ons, with unplayed ones cancelled on release).
- Factory presets: **Maj7 Wide** and **Strummed Guitar** added.
### Note
- Detune (in cents) was deliberately left out — the note stream carries an integer pitch to
  the built-in instruments, so microtuning cannot be represented there.

## [0.20.0] — 2026-08-02
### Added
- Nota Operator reworked to mockup 3g (700×260): a card with an **OPS / ALGO / FILTER** tab
  rail on the left instead of three fixed panels.
- The **OPS** tab: four operator rows naming their role in words (**CARRIER** / **MOD → X**)
  in the role's colour (brass for a carrier, teal for a modulator), with wave · ratio · fine
  · level; beside them a live **SPECTRUM** (the harmonic spectrum of the current patch on
  the note being played) and a **VEL → FM** toggle.
- A separate **ALGO** screen: 11 algorithms as drawn sketch diagrams (a picker, with the
  active one highlighted), a full-width **ROUTING** diagram with real connection lines and
  **drag one operator onto another** to change the route, plus two per-op envelopes (carrier
  and modulator) and **KEY → LEVEL**.
- The **FILTER** tab: LP/HP/BP plus Freq/Reso and Volume, with an interactive response curve.
- New parameters (append-only): **FM Depth**, **Glide** (portamento), **Vel → FM**, **Key →
  Level** and **Mono** (mono mode with legato under glide). Instrument spectrum telemetry
  was added as a new channel (Instrument scope).
### Changed
- Operator's algorithm count grew from 8 to 11. The "Algorithm" parameter value now maps as
  `round(v·10)` — in previously saved Operator projects the algorithm choice may shift to a
  neighbouring one (the instrument is new and pre-1.0; the other parameters are unaffected).

## [0.19.0] — 2026-08-02
### Added
- Nota Beat Repeat reworked to mockup 3h (700×260): a LIVE strip with the **Mix / Insert /
  Gate** mode, Chance, Gate, a **Repeat** button (momentary latching repeat) and a **Latch**
  toggle (hold the repeat).
- A new **TIMELINE** visualiser: the captured slice → decaying repeats → a playhead moving
  in time with the interval, over a beat and bar grid, captioned "capture N bar → M rep",
  showing the BPM, with a legend (captured / repeat·decay / playhead).
- **INTERVAL** and **GRID** rails — button grids that name the musical consequence ("every 1
  bar", "slice 125 ms"); plus Offset and Variation.
- A **REPEAT CHARACTER** rail: Pitch/Pitch Dec/Decay/Volume, a collapsible **FILTER**
  (Freq/Width) and **Mix** (dry/wet). Old projects load as they are (append-only, +2
  parameters: Mix, Latch).

## [0.18.0] — 2026-08-02
### Added
- Nota Auto Shift reworked to mockup 3i (700×260): a LIVE strip with the detected note, the
  cents value and a bipolar cents meter, plus an **Auto / Manual / MIDI in** key source.
- A new **PITCH TRACE** visualiser: two traces — the detected pitch (a teal point cloud) and
  the corrected output (a brass line) — laid over note lanes with the target note
  highlighted, so the amount of correction over the last few seconds is visible.
- A KEY panel (a 6×2 grid) plus a SCALE list and a **Follow scale device** toggle (inheriting
  the key from a Nota Scale on the track); the **Auto** key and **Learn key** are derived from
  the detected pitch.
- A parameter rail: **CORRECT** (Amount/Speed/**Range** ±5 st — in teal) and **SHIFT**
  (Shift/**Formant**/Mix — in brass); Range (protection against octave jumps) and Formant
  (formant compensation) were added. Old projects load as they are (append-only, +4
  parameters).

## [0.17.0] — 2026-08-02
### Added
- Nota Audio Effect Rack reworked to mockup 2r (700×260, sharing the shell with 2p/2q): a
  strip of named macros, a chain list with gain/meter/M·S, horizontal device cards for the
  selected chain, and a rack rail on the right.
- A **MODE — Parallel / Series / Select** switch:
  - Parallel — chains sum in parallel (as before);
  - Series — chains line up into one serial path (the view changes to chain columns);
  - Select — only chains whose zone on the level axis covers the selector are active; the
    axis carries a live input-level marker and an "in −N dB → K chains" counter.
- Rack output: **Dry/Wet + Gain** (instead of volume+glide), a **PDC** switch, **Fold**
  (collapse the device cards) and **Save** (save the rack as a preset).
- Everything is saved with the project (rack blob format v7; old projects load as they are).
- Shared across racks: chains gained a delete button (✕); the **+ Device** field now has a
  dashed outline and highlights on hover and drop, and its menu carries a **Plug-ins**
  submenu with third-party effect plugins alongside the built-in effects.
### Fixed
- The Audio Effect Rack chain list is clickable again and scales correctly (the card was
  stretched to the full shell width — the previous fixed size ate mouse hits).

## [0.16.0] — 2026-08-01
### Added
- Nota Drum Rack reworked to mockup 2q (700×260) with two views:
  - **Pads** — a 4×4 grid with each pad coloured from the track palette, the selected pad
    framed in the accent, the sounding pad highlighted, and a panel for the selected pad:
    the sample waveform, Volume/Pan/Tune/Decay with real values, the choke group and
    Hot-swap.
  - **Mixer** — every loaded pad as a mixer row (volume/pan/M/S/choke), with no scrolling.
  - A LIVE strip: banks C1–C4 (up to 64 pads), Swing, Humanize and Fold (hide empty pads).
- Per-pad shaping in the engine: choke groups (a monophonic cut), Tune (transposing the pad)
  and Decay (the pad's amplitude envelope); kit-level Swing and Humanize shift the timing of
  hits. All of it is saved with the project (rack blob format v6; old projects load as they
  are).

## [0.15.1] — 2026-08-01
### Changed
- Every built-in device is now named consistently with a "Nota" prefix: Nota EQ-8, Nota
  Compressor, Nota Reverb, Nota Delay, Nota Utility, Nota Amp, Nota Auto Filter, as well as
  Nota Instrument Rack, Nota Drum Rack and Nota Audio Effect Rack (some effects and racks
  used to go without the prefix). This affects display names only — old projects and presets
  load as they are.

## [0.15.0] — 2026-08-01
### Added
- Instrument Rack reworked to mockup 2p (700×260): a strip of 8 named macro sliders
  (unmapped ones dimmed), a chain list with key and velocity zones, level (dB), a meter and
  M/S, a row of horizontal device cards (name · type · two buttons: **GUI** for the plugin's
  or built-in's full editor and **Params** for a knob grid · assigned macros), a zone map
  beneath it (chain ranges above a keyboard — drag the bar ends) and a RACK OUT rail
  (Volume · Glide · Macro map · Fold/Save).
- **Key and velocity zones per chain** — a note reaches a chain only inside its key and
  velocity range (a SPLIT Key/Vel switch above the zone map); real note routing, not every
  chain layered together.
- Named macros (double-click a name to rename), rack output (volume affects the sound, glide
  is stored), and a per-chain meter.
- A second **Macro map** view: a macro list plus the selected macro's targets with a
  draggable range and values, a curve choice (Linear/Exp/Log/S) and Unmap all.
### Changed
- Rack blob v4 → v5 (append-only, old projects load): + chain zones, macro names, rack output
  (volume/glide) and the mapping curve. A macro's curve now affects how it is applied
  (Linear/Exp/Log/S).
### Fixed
- Amp, Auto Filter, Vintage, Auto Pan, Auto Shift and Beat Repeat can now be added to a rack
  chain of any type — the rack device factory only knew EQ/Comp/Reverb/Delay/Utility (kinds
  0–4), so the newer effects (6–11) were never created (the menu and a drop from the browser
  silently added nothing).
- The **GUI** button on a built-in instrument in a chain now opens its real editor
  (Volt/Aurora/Operator/…) instead of a parameter grid: the editor is hosted over the chain's
  param surface through a proxy engine (a DispatchProxy redirects plugin-param calls
  (track,−1,i) → (track,chain,i)). Plugins still open their native GUI, and the Sampler its
  tabbed editor.
- A sample file can now be dropped into the Sampler window opened from a chain — from the
  browser or from Finder: it loads into the chain's sampler and the window rebuilds (the
  engine's `rackSetChainSamplerSample` swaps the sample through a state swap, preserving the
  chain's parameters and devices).

## [0.14.0] — 2026-08-01
### Changed
- Drum Rack and Instrument Rack chains: every device (instrument and effects) is now a
  consistent compact card with parameter knobs, and the card header carries a **Full** button
  that opens the device's complete UI in a popup: for the built-in Sampler that is the full
  tabbed editor (Sample/Pitch/Env/Filter, waveform, envelope, filter — through
  `ISamplerAccess`); for a hosted plugin (instrument **or** effect) its native GUI window;
  and for the other built-ins a roomy grid of every knob. (A Sampler in a chain used to
  expand into an unwieldy 700×260 card, breaking the row of compact cards.)
### Fixed
- Hosted effect plugins in a rack chain now open their native window from the Full button
  instead of a parameter grid (the engine gained `rackOpenChainDeviceEditor` →
  `Device::openEditor()` for a chain effect; previously only an instrument plugin could open
  its window).
### Removed
- The old compact `SamplerEditor` was deleted, fully replaced by the reusable
  `SamplerInstrumentCard.BuildEditor`.

## [0.13.0] — 2026-07-31
### Added
- Auto Filter reworked to mockup 2g — from a wide 1440px card down to the shared 700×260
  shell: a LIVE strip (LP/BP/HP/NO type icons · 12/24 slope · Freq/Res sliders ·
  Clean/Analog) above a body of graph | modulation column | output rail. The graph remains
  the centrepiece: a solid brass current response, a dashed teal response at the modulation
  peak, and a teal band covering the whole sweep range. ENV and LFO are two teal lanes (a
  switch plus a shape/graph and three knobs). The output rail carries Drive/Dry-Wet/Gain plus
  a compact sidechain (source and gain).
- Auto Filter: the LFO gained tempo sync (Sync — Rate picks a division from 1/1 to 1/64, with
  the phase locked to the transport) and a stereo phase (Stereo 0…180° — the right channel
  runs its own filter cutoff, giving width).
### Changed
- Auto Filter: 19 → 21 parameters (append-only, old projects load): +LFO Sync, +LFO Stereo.
  The response graph was brought in line with the mockup (brass = current, teal dashes =
  modulated, teal band = the sweep).

## [0.12.0] — 2026-07-31
### Added
- The Sampler was renamed **Nota Sampler** and reworked to mockup 2o — on the shared 700×260
  shell with a LIVE strip (Vol/Pan/Cutoff sliders plus voice modes Poly 16 / Mono / Choke)
  and Sample · Pitch · Env · Filter tabs. The Sample tab holds an editable waveform (green
  start / red end, a brass loop with a timecode, a live cursor, an axis in seconds) plus a
  loop row (Off/Fwd/Ping/Rev, loop crossfade in ms, Snap zero to zero crossings) and an AMP
  ENV rail (curve plus A/D/S/R and Vel→Vol). Pitch holds Transpose/Detune/Root with a mini
  keyboard; Env a large ADSR editor; Filter type/Cutoff/Reso/Key Track with a response graph.
- Nota Sampler gained the capabilities it was missing: voice mode (Poly/Mono/Choke), loop
  crossfade, reverse loop (Rev), filter key-tracking by note, and Vel→Vol.
### Changed
- Nota Sampler: 17 → 21 parameters (append-only, old projects load); the instrument moved to
  the shared shell (it used to have its own SimpleCard). A rack-embedded Sampler (Drum Rack
  pads, chains) keeps the compact editor.
- A Zones tab (multi-sample mapping) was deliberately left out of this rework — the engine is
  single-sample.

## [0.11.0] — 2026-07-31
### Added
- Nota Pendulum reworked to mockup 2l — the pendulum field is now the instrument itself:
  Balls and Voice tabs on the shared 700×260 shell. The Balls tab holds a large field
  labelled with the held chord and lane lines, both swing trajectories (∧ solid, ∨ dimmed
  teal), a dashed trigger line through the apex with a ring, and **trails behind the balls**
  (a fading tail showing direction); the sounding ball is highlighted. On the right is a ball
  list (division · signed rate · phase · direction · note, with the playing row highlighted)
  plus Sort Up/Down, Quantize and Hold / First note / Reset buttons. On the Voice tab the
  field collapses into a 62px strip (so it stays in view) and the centre goes to waveforms
  plus voice and envelope knobs in real units (ATTACK 3 ms, DECAY, RELEASE, DETUNE 4 c,
  VOLUME −1.9 dB, TONE "warm") and a SPREAD rail (Rate/Detune/Pan plus Humanize and a Scale
  choice).
- Nota Pendulum: the envelope gained the Decay it was missing; side parameters Pan Spread,
  Humanize (teal), Hold (latch the chord), First Note (restart the pattern on a new chord),
  Scale (Root plus mode: Off/Major/Minor/Dorian/Mixo/Penta, snapping notes) and Reset.
- Motion became a choice of four swing curves (Linear · Pendulum · Ease · Bounce) instead of
  a percentage; Rate became a bipolar slider with a centre detent and a sign (reverse).
- Pendulum presets were updated (Warm Cascade, Slow Bloom, Fast Sparkle, Reverse Drift, Down
  Runs, Glass Bounce) for the new curves and parameters.
### Changed
- Nota Pendulum: 18 → 26 parameters (append-only, old projects load; Motion is now discrete).
  A new engine query for the held chord (`nota_track_held_notes`) feeds the field labels and
  the ball list with live notes.

## [0.10.0] — 2026-07-31
### Added
- The Compressor was reworked to mockup 2n: five character models
  (Clean/Glue/Punch/Opto/FET), soft knee, look-ahead, Peak/RMS detection, auto-release,
  auto-gain, a Range limit, sidechain HP/LP filters plus Listen, and MIX. A transfer plot (a
  dashed unity diagonal, the threshold line, the knee of the curve, and a draggable operating
  point: X = threshold, Y = ratio) plus a scrolling gain-reduction history in "record red"
  (the colour from the design system) with current and peak values; the labels moved into
  their own strip on top, so they stay legible as the graph fills.
- Compressor presets: Drum Glue, Drum Punch, Vocal Opto, Bus Parallel, FET Slam, Brick
  Limit.
### Changed
- Compressor: 5 → 16 parameters (the names were kept, so old projects load); a 700×260 card
  on the shared shell — a top strip (character models plus Thresh/Ratio/Mix sliders) ·
  graphs (labels drawn on the graph) · TIMING (Auto-release on the right) · a teal sidechain
  (HP/LP sliders in two columns, Listen on the right) · an OUTPUT rail.

## [0.9.0] — 2026-07-31
### Changed
- Nota Arp reworked to mockup 2k: 700×260 on the shared shell — a LIVE strip (Free/Sync plus
  divisions, Gate/Swing and outlined Hold/Retrig toggles), the lanes became a tab rail on the
  left (Velocity/Length/Chance/Ratchet/Transpose plus a STEPS counter at the bottom), a real
  step sequencer in the centre (height = velocity with opacity following the value, shading
  every 4 steps, step numbers under the columns — clicking mutes a step, the playing step is
  highlighted, muted ones are empty cells, ratchets read "×2/×3" in teal above the bar, ⌥
  draws a ramp), and a right rail (Order spelled out in two columns · Oct 1-4 · Dir ↑↓↕? ·
  Transp — each on its own row, fitting into 120px). Toggles are now outlined, and fill
  encodes only value or selection.

## [0.8.0] — 2026-07-31
### Added
- Nota Aurora reworked to mockup 2j — a full wavetable synth: two wavetable oscillators (each
  with its own table, position, warp, level and tuning) plus a sub oscillator and unison
  (voices/detune/spread); warp modes (Off/Sync/Bend/PWM/Fold); two filters with source
  routing (F1/F2/Both/Dry) and parallel/series mode; two envelopes (Env1 amp, Env2 free) and
  two LFOs (one synced); an 8×7 mod matrix plus 4 macros; built-in drive/chorus/reverb
  effects; and Mono/Poly.
- The Aurora card on the shared 700×260 shell with a rail of 6 tabs
  (Osc/Filter/Env/LFO/Mod/FX) and a new 3-D wavetable stack: 16 frames in a pile, with the
  active one highlighted.
- Aurora presets: Glass Choir, Super Saw, Sub Bass, Fold Lead (plus the original 4).
### Changed
- Nota Aurora: 11 → 132 parameters (append-only, old projects load); the wavetable is now 16
  frames per bank instead of 8. The Osc and Filter tabs were brought exactly in line with
  mockup 2j (the 3-D view with overlay labels plus a bank/warp row and oscillator lanes; the
  filter with type and slope in the top strip, and the graph plus knobs and routing below).
- The mod-matrix cells (Aurora and Volt) were redrawn to the mockup: a horizontal bipolar bar
  from a centre line (right +, left −) with a number; editing is a horizontal drag.
### Fixed
- Aurora's 3-D wavetable stack no longer overflows its panel (the geometry fits all 16 frames
  and clips).

## [0.7.0] — 2026-07-31
### Changed
- MIDI effects (Nota Arp, for instance) moved onto the same shared shell as instruments and
  effects: a common header with the on/bypass dot, name, MIDI tag, preset picker, A/B
  comparison, meter, and move/delete/drag buttons. The separate MIDI shell was removed — one
  wrapper card now serves all three chains.

## [0.6.0] — 2026-07-31
### Added
- Reverb reworked to mockup 2h: Hall/Room/Plate/Chamber algorithms, RT60 decay, HF damp,
  pre-delay, size, diffusion, low/high cut, width, tail modulation and Freeze; an interactive
  decay-tail graph (drag the tail for decay, the gap edge for pre-delay) marked with pre-delay
  and RT60. All on the shared 700×260 shell with a LIVE strip.
- Delay reworked to mockup 2h: independent L/R times (ms or tempo-synced 1/16…1/2 with
  triplets and dotted values), Link L/R, feedback, spread, ping-pong, tape WOW modulation and
  Freeze; a per-channel echo-tap graph (L above the axis, R below) with a ruler in bars and
  division buttons instead of a dropdown.
### Changed
- Reverb and Delay: parameters moved to normalised 0..1 (3 raw ones became 14).
### Fixed
- Reverb: a zero pre-delay no longer produces a whole buffer of delay (200 ms) instead of
  passthrough.

## [0.5.0] — 2026-07-31
### Added
- A single shell for device cards: every built-in instrument and effect now shares one
  header — the on/bypass dot, name, subtitle, preset picker, A/B comparison (snapshots of
  every parameter), a small stereo meter with a pinned dB figure, a voice counter (on
  synths), ◀▶ move arrows, ✕ delete and the ⠿ drag handle.
- Preset selection directly in the device header (applied in place) and A/B comparison of
  two parameter snapshots, with a copy of the active slot.
### Changed
- Every built-in synth (Volt, Grain, Synth, Aurora, Operator, Pendulum, Bass, Physical)
  moved onto the single shell: a card supplies only its body and the shared control draws the
  header — bringing every instrument into one visual language.
- Volt's meter moved from the output rail into the shared header (the rail keeps Gain/Pan).

## [0.4.0] — 2026-07-31
### Added
- Nota Volt — a 7×6 modulation matrix: sources (Amp Env, Filter Env, LFO 1/2, Velocity, Key,
  Mod Wheel) route to destinations (Pitch, Osc2 Pitch, Cutoff, Reso, Level, Pan) through
  bipolar cells — drag a cell up (+) or down (−), right-click to reset.
- Nota Volt — 8 macros: each macro knob adds an offset to a chosen matrix destination (the
  button above the knob switches the target).
- Nota Volt — extended LFOs: shape (sin/tri/sqr/S&H), depth, per-note fade-in and tempo sync
  (1/1…1/32); oscillator start phase (retrigger), a 12/24 dB filter slope choice, Mono/Poly
  mode, and an active-voice counter in the header.
### Changed
- Nota Volt was reworked to the new design (`design/`): a compact 700×260 card with a
  vertical tab rail (Osc · Filter · Env · LFO · Mod · Macro), an always-visible LIVE strip
  (Cutoff/Res/Glide plus Poly/Mono) and an output rail (Gain, peak meter, Pan) — matching
  Nota Grain.

## [0.3.0] — 2026-07-30
### Added
- Nota Auto Shift — a built-in real-time vocal pitch-correction effect: pitch detection,
  snapping to a key and scale (Key + Scale), correction amount and speed, a manual shift
  (±12 semitones) and a tuning meter with a scrolling ribbon of the deviation in cents. 6
  presets.
- Nota Auto Pan — a built-in modulation effect: auto-panning and tremolo (an L/R phase shift
  from 0° = tremolo to 180° = pan), 5 LFO shapes, Shape and Mix. 6 presets.
- Nota Vintage — a built-in degradation and saturation effect: 6 era modes (Vinyl, Cassette,
  Reel, VHS, Tube, Analog), wow/flutter, noise and crackle, and wear. 6 presets.

## [0.2.0] — 2026-07-30
### Added
- Semantic versioning for the app with a single source of truth (the `VERSION` file) and a
  changelog in Keep a Changelog format.
- A "What's New" window, showing the new changelog entries once after the first launch on an
  updated version.
- The About window now shows the app version separately from the engine version.

## [0.1.0] — 2026-07-29
### Added
- The first version of Nota: the engine (CoreAudio, C ABI), arrangement, session and mixer,
  the piano roll, the browser, and a set of built-in instruments and effects.
