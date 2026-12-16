// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Saved custom devices (specs/127 T137): Save and Save as from a card, the browser's Patch
// section, and a saved device put on a track. The files are DeviceLibrary's.

using Nota.Application;
using Nota.Application.Localization;
using Nota.Scripting.Library;

namespace Nota.Scripting.Devices;

public sealed partial class CustomDeviceService : ISavedDevices
{
    private DeviceLibrary? _saved;

    /// <summary>The saved devices; null when this service keeps no files (tests without a data folder).</summary>
    public DeviceLibrary? SavedLibrary => _saved ??= _libraryDir is null ? null : Hook(new DeviceLibrary(_libraryDir));

    private DeviceLibrary Hook(DeviceLibrary library)
    {
        library.Changed += () => SavedChanged?.Invoke();
        return library;
    }

    public event Action? SavedChanged;

    public IReadOnlyList<SavedDeviceInfo> Saved() => SavedLibrary?.Load().Select(Info).ToList() ?? [];

    public string DeviceName(int trackId, int deviceIndex, int chain) =>
        SourceOf(trackId, deviceIndex, chain) is { } s ? DeviceNames.Of(s) : "";

    public SavedDeviceInfo? Save(int trackId, int deviceIndex, int chain)
    {
        if (SavedLibrary is not { } lib || SourceOf(trackId, deviceIndex, chain) is not { } source) return null;
        return Info(lib.Save(source));
    }

    public SavedDeviceInfo? SaveAs(int trackId, int deviceIndex, int chain, string name)
    {
        if (SavedLibrary is not { } lib || SourceOf(trackId, deviceIndex, chain) is not { } source) return null;
        if (DeviceNames.Clean(name).Length == 0) return null;
        string renamed = DeviceNames.With(source, name);
        // The device takes the new name first (one undo step), so its card and its next Save follow.
        if (renamed != source && !Apply(trackId, deviceIndex, renamed, checkpoint: true, chain).Ok) return null;
        return Info(lib.Save(renamed));
    }

    public bool Load(int trackId, int deviceIndex, int chain, Guid id)
    {
        if (SavedLibrary?.Find(id) is not { } device || device.Kind != KindAt(deviceIndex, chain)) return false;
        // A device saved here was applied here, so its text is allowed; an imported one is not.
        return Apply(trackId, deviceIndex, device.Source, checkpoint: false, chain, allow: false).Ok;
    }

    public string? Export(Guid id, string path)
    {
        if (SavedLibrary?.Find(id) is not { } device) return Loc.T("library.device.gone");
        try { DeviceLibrary.Export(device, path); return null; }
        catch (IOException e) { return e.Message; }
        catch (UnauthorizedAccessException e) { return e.Message; }
    }

    public (SavedDeviceInfo? Device, string? Error) Import(string path)
    {
        if (SavedLibrary is not { } lib) return (null, Loc.T("library.device.gone"));
        var (device, error) = lib.Import(path);
        return (device is null ? null : Info(device), error);
    }

    public void Delete(Guid id) => SavedLibrary?.Delete(id);

    private static SavedDeviceInfo Info(LibraryDevice d) => new(d.Id, d.Kind, d.Name, d.Description);
}
