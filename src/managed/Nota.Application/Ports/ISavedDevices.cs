// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application;

/// <summary>A custom device the user saved (specs/127 T137): its kind (0 audio effect, 1 MIDI
/// effect, 2 instrument), name and description.</summary>
public sealed record SavedDeviceInfo(Guid Id, int Kind, string Name, string Description);

/// <summary>The saved custom devices (the browser's Patch section) and saving one from a track.</summary>
public interface ISavedDevices
{
    /// <summary>A device was saved, imported or deleted.</summary>
    event Action? SavedChanged;

    /// <summary>Every saved device, by name.</summary>
    IReadOnlyList<SavedDeviceInfo> Saved();

    /// <summary>The name a track's custom device has (from its source); empty when unknown.</summary>
    string DeviceName(int trackId, int deviceIndex, int chain);

    /// <summary>Save: the device under its name, replacing the saved one of the same kind and
    /// name. Null when the device has no source to save.</summary>
    SavedDeviceInfo? Save(int trackId, int deviceIndex, int chain);

    /// <summary>Save as: rename the device (one undo step) and save it under the new name.</summary>
    SavedDeviceInfo? SaveAs(int trackId, int deviceIndex, int chain, string name);

    /// <summary>True when the saved device of this device's kind and name has other text: the
    /// card then offers its saved version (Update project); Save is Update library (FR-031).</summary>
    bool SavedDiffers(int trackId, int deviceIndex, int chain);

    /// <summary>Update project: the device takes its saved version's text (one undo step).</summary>
    bool UseSaved(int trackId, int deviceIndex, int chain);

    /// <summary>Give a device just added to a track a saved device's source. An imported device
    /// stays untrusted until allowed (FR-014). False when the saved device is gone or does not build.</summary>
    bool Load(int trackId, int deviceIndex, int chain, Guid id);

    /// <summary>Whether a saved device builds, checked before anything on a track changes.</summary>
    bool Loads(Guid id);

    /// <summary>Write a track's custom device to a device file; the error, or null.</summary>
    string? ExportDevice(int trackId, int deviceIndex, int chain, string path);

    /// <summary>Write a saved device to a file; the error, or null.</summary>
    string? Export(Guid id, string path);

    /// <summary>Read a device file into the saved devices; the device, or why it is refused.</summary>
    (SavedDeviceInfo? Device, string? Error) Import(string path);

    void Delete(Guid id);

    /// <summary>The file a saved device is kept in (the app moves it to the trash); null when gone.</summary>
    string? FileOf(Guid id);
}
