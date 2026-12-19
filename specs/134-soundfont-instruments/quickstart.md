# Quickstart: validating SoundFont Instruments

How to prove the feature works end-to-end. Details live in [data-model.md](data-model.md) and
[contracts/](contracts/); this guide only says what to run and what to expect.

## Prerequisites

- A working Windows/macOS/Linux build environment (see [`BUILD.md`](../../BUILD.md)). On
  Windows: VS 2022 Build Tools (C++), .NET 10 SDK, PowerShell 7, run from an environment where
  `cl` and `ninja` are on PATH (e.g. after `vcvars64.bat`).
- For manual checks: one or two real SF2 files (a single-preset instrument and a General MIDI
  set). Automated checks generate their own files and need none.

## 1. Automated gate

```powershell
pwsh scripts/build-win.ps1
```

Expected:
- Native build and `test_devices` (including the SoundFont reader/region tests) pass.
- `tests/Nota.SmokeTest` prints `[PASS]` lines for the SoundFont group, among them: loads a generated SF2 and reports Ready; a note at the root key plays at the expected pitch; a preset change switches the sound without a click; Volume automation changes the level; save → reopen restores path, preset and params; duplicate track plays the same file and shares its samples; a missing file keeps settings and recovers after locate; every broken-file variant is refused without a crash; controller pages resolve for `soundfont`.
- `tests/Nota.UnitTests` passes the `Sf2Header` and index tests.

## 2. Manual: play a SoundFont (US1)

1. Copy a single-preset `.sf2` into the default folder (Preferences → Plug-ins → SoundFont folders shows its path; "Default").
2. Restart Nota or press **Rescan**.
3. Instruments tab → the file appears by name, next to Nota Volt. Drag it to the arrangement.
4. Play the computer keyboard. Expected: brief silence while loading on a large file, then the sound plays in tune across the keyboard.

## 3. Manual: shape the sound (US2)

1. Device tab → the card shows the envelope panel, Volume, Pan, Transpose, Fine.
2. Turn Release up while holding notes → longer tails, no clicks. Double-click → back to "as file".
3. Automation menu → the card's controls are listed; draw a Volume lane → level follows.
4. Duplicate the track; save; reopen. Expected: both tracks, same file, preset and settings.

## 4. Manual: pick a preset (US3)

1. Insert a General MIDI SoundFont. Expected: plays bank 0 program 0, name shown on the card.
2. Open the picker, search "bass", pick one. Expected: the sound changes; held notes finish without a click. Save and reopen → still selected.

## 5. Manual: folders (US4)

1. Add a second folder with SF2 files; Rescan → they appear. Remove it; Rescan → they disappear; an existing track using one keeps playing.
2. Restore defaults → only the default folder remains.

## 6. Manual: edge cases

- Rename a used `.sf2` and reopen the project → card says "File missing" with **Locate…**; locate it → plays as before with the same settings.
- Put a renamed text file `fake.sf2` and an SF3 file in a folder; Rescan → neither becomes a playable instrument; Nota stays responsive.
- Set the project to 48 kHz with a 44.1 kHz SoundFont → still in tune.
