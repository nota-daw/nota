// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application;

/// <summary>Save/apply of a single device or instrument preset. Listing presets for
/// the browser is <see cref="IPresetLibrary"/>.</summary>
public interface IPresetStore
{
    /// <summary>Where a Custom instrument's script and samples come from and go to (specs/127).</summary>
    IProjectCustomDevices? CustomDevices { get; set; }

    /// <summary>Loads a preset file and applies it to a track. Returns a warning
    /// string ("" = clean).</summary>
    string ApplyFromFile(string path, int targetTrackId);

    /// <summary>Loads an instrument preset file into a track's instrument in place, swapping
    /// the instrument first when the preset is for another one (<paramref name="swapped"/>).
    /// Null — nothing done — when the file isn't an instrument preset; else a warning ("" = clean).</summary>
    string? ApplyInstrumentInPlace(string path, int trackId, out bool swapped);

    /// <summary>Loads a preset file into a device already on a track (index -1 = its instrument),
    /// which must be of the preset's kind. Returns a warning ("" = clean).</summary>
    string ApplyInPlace(Nota.Engine.Track track, int index, string path);

    /// <summary>The device's sound as it is now, to bring back later (specs/159). Null when a preset
    /// cannot hold all of it, or a plug-in refuses to save its state.</summary>
    IDeviceSnapshot? Snapshot(Nota.Engine.Track track, Nota.Engine.PresetSurfaceKind surface, int index);

    /// <summary>What a preset file is for: its type ("builtin-instrument", "builtin-effect",
    /// "builtin-midi-effect", "plugin-instrument", "plugin-effect") and built-in kind (−1 for a
    /// plug-in). Null when the file can't be read.</summary>
    (string Type, int BuiltinKind)? Describe(string path);

    /// <summary>A built-in instrument preset file's params by id (null when the file can't be
    /// read, isn't a built-in instrument preset or names none) — for loading part of a preset,
    /// e.g. one Nota Twin part (specs/055).</summary>
    IReadOnlyDictionary<string, float>? InstrumentParams(string path) => null;

    string ApplyRackInstrumentFileInPlace(Nota.Engine.ChainInstrument instrument, string path,
        Action<Nota.Engine.ChainInstrument>? onReplaced = null);

    /// <summary>Apply a preset to the MIDI effect just added to a rack chain.</summary>
    string ApplyRackMidiFileInPlace(Nota.Engine.DeviceEditTarget target, string path);

    /// <summary>Apply a preset to an existing built-in audio effect in a rack chain.</summary>
    string ApplyRackEffectFileInPlace(Nota.Engine.DeviceEditTarget target, string path);

    /// <summary>Captures a track's device/instrument as a preset and saves it to
    /// <paramref name="folder"/>. Returns false if there was nothing to capture
    /// (e.g. the built-in synth has no state).</summary>
    bool Save(Nota.Engine.Track track, Nota.Engine.PresetSurfaceKind surface, int index, string displayName, string folder);

    /// <summary>Captures a rack chain's instrument as a preset (hosted plugins only).
    /// Returns false if there was nothing to capture (built-in chain instrument).</summary>
    bool SaveRackChainInstrument(Nota.Engine.ChainInstrument instrument, string displayName, string folder);
}

/// <summary>A device's sound at one moment, with the preset it was loaded from.</summary>
public interface IDeviceSnapshot
{
    /// <summary>False once the sound can no longer come back in full.</summary>
    bool CanRestore { get; }

    /// <summary>Brings the sound back as one undo step. Returns a warning ("" = clean).</summary>
    string Restore(Nota.Engine.Mixer mixer);
}
