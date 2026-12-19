# Contract: UI

Follows [`DESIGN.md`](../../../DESIGN.md) (Studio) and the `nota-design` / `nota-instrument` skills. All
strings are localization keys in `Nota.Application/Localization/en.json` (`soundfont.*`,
`preferences.soundfont_*`, `browser.soundfont*`).

## Instrument browser

- Each playable `.sf2` → one top-level row in the Instruments tab, sorted with the built-ins by name.
  - Name: file name without extension. Secondary text: "SoundFont" (or "SoundFont · <folder>" on a name clash).
  - Category chip: Samplers. Favorites, tags, search, drag and drop, double-click, Enter and the command palette behave as for built-ins.
- Rows are rebuilt after a rescan; a removed file's row disappears (tracks using it keep playing).
- Instrument Rack "add chain" and Drum Rack "add pad" menus do not list SoundFont rows (FR-008).

## Device card (kind 21)

Layout mirrors the other built-in instrument cards (Volt as reference), L size:

```text
┌ <File name> ─────────────────────────────── [status] ┐
│ Preset  [ 000:004  Electric Piano 1        ▾ ]        │
│ ┌ Envelope ──────────────────────────────────────┐    │
│ │  drawn curve (representative zone, adjusted)   │    │
│ │  Attack   Decay   Sustain   Release            │    │
│ └────────────────────────────────────────────────┘    │
│  Volume   Pan   Transpose   Fine        [out meter]   │
└───────────────────────────────────────────────────────┘
```

- **Header**: the file name; tooltip with the full path and the bank name (`INAM`).
- **Status** (from telemetry index 0/1/3/7): nothing when Ready; "Loading… 42%"; "File missing" + **Locate…** button; "Can't play this file (<reason>)"; "Saved preset not found — playing <name>".
- **Preset picker** (multi-preset files): a dropdown listing `bank:program  name` for every preset, with a search box when more than 16 presets. Selecting sends a new state (same path, new bank/program) through the undoable state call. Single-preset files show the name without a dropdown arrow.
- **Envelope panel**: the shared `EnvPanel` (A, D, S, R gauge knobs + drawn curve). Attack, Decay and Release are absolute times on a logarithmic 0–3 s scale ("4.8 ms", "300 ms", "1.20 s"; Decay is the time to reach the sustain level), Sustain an absolute level in dB. The knobs start at the representative zone's own values when a file or preset loads; double-click returns a knob to the file's value.
- **Volume / Pan / Transpose / Fine**: shared gauge knobs; Volume in dB, Pan L/C/R, Transpose in semitones, Fine in cents.
- **S size**: preset name, A D S R as a mini row, Volume.
- **Locate…**: file picker filtered to `*.sf2`, starting in the first SoundFont folder; picking a file sends the new path with the saved bank/program and params unchanged.

## Preferences → Plug-ins: SoundFont folders

Same block layout as the plug-in scan folders on that page, placed below them:

- Title "SoundFont folders"; list of paths (value font), Default tag on the default folder, an "unreadable" note on folders that cannot be read.
- Buttons: **Add folder…** (folder picker), **Remove** (selected), **Restore defaults**, **Rescan**.
- Caption under the list: "Nota lists every .sf2 file in these folders and their subfolders as an instrument."
- Rescan status line: "Searching N folders…" then "Found N SoundFonts" (and "M files couldn't be read" when any).
