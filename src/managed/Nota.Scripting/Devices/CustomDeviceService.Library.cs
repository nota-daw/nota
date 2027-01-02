// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Saved custom devices (specs/127 T137): Save and Save as from a card, the browser's Patch
// section, and a saved device put on a track. The files are DeviceLibrary's.

using Nota.Application;
using Nota.Application.Localization;
using Nota.Scripting.Dsp;
using Nota.Scripting.Library;
using Nota.Scripting.Trust;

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
        return Kept(() => lib.Save(source, SaveSlots(trackId, deviceIndex, chain)));
    }

    // A write the data folder refused (full, read-only) saves nothing: the caller says so.
    private static SavedDeviceInfo? Kept(Func<LibraryDevice> save)
    {
        try { return Info(save()); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    // Template samples become library assets only on an explicit device save.
    private string[]? SaveSlots(int trackId, int deviceIndex, int chain)
    {
        var slots = SlotsOf(trackId, deviceIndex, chain);
        if (slots is not null && TemplateFor(trackId) is { } resources)
            foreach (string fp in slots)
                if (resources.Samples.TryGetValue(fp, out var wav)) KeepSample(fp, wav);
        return slots;
    }

    // An instrument's samples by slot ("" for an empty one); null for none or another kind.
    private string[]? SlotsOf(int trackId, int deviceIndex, int chain)
    {
        if (KindAt(deviceIndex, chain) != 2) return null;
        var slots = Enumerable.Range(0, DspCompiler.MaxSamples)
            .Select(s => _custom.GetSampleFingerprint(trackId, InstrumentDevice, s) is var fp && !IsZero(fp) ? fp : "").ToList();
        while (slots.Count > 0 && slots[^1].Length == 0) slots.RemoveAt(slots.Count - 1);
        return slots.Count > 0 ? slots.ToArray() : null;
    }

    public SavedDeviceInfo? SaveAs(int trackId, int deviceIndex, int chain, string name)
    {
        if (SavedLibrary is not { } lib || SourceOf(trackId, deviceIndex, chain) is not { } source) return null;
        if (DeviceNames.Clean(name).Length == 0) return null;
        // A new copy: a name another saved device has gets a number, so that one is kept.
        string renamed = DeviceNames.With(source, lib.FreeName(KindAt(deviceIndex, chain), name));
        // The device takes the new name first (one undo step), so its card and its next Save follow.
        // Renaming allows nothing: text that was not allowed still waits for Allow.
        bool allowed = _trust.IsAllowed(Fingerprint.Of(source));
        if (Kept(() => lib.Save(renamed, SaveSlots(trackId, deviceIndex, chain))) is not { } saved) return null;
        if (renamed != source && !Apply(trackId, deviceIndex, renamed, checkpoint: true, chain, allow: allowed).Ok)
        {
            lib.Delete(saved.Id);   // the device kept its name, so no copy under the new one
            return null;
        }
        return saved;
    }

    public bool SavedDiffers(int trackId, int deviceIndex, int chain) => SavedTwin(trackId, deviceIndex, chain) is not null;

    public bool UseSaved(int trackId, int deviceIndex, int chain) =>
        SavedTwin(trackId, deviceIndex, chain) is { } twin && Apply(trackId, deviceIndex, twin.Source, checkpoint: true, chain, allow: false).Ok;

    private LibraryDevice? SavedTwin(int trackId, int deviceIndex, int chain)
    {
        if (SavedLibrary is not { } lib || SourceOf(trackId, deviceIndex, chain) is not { } source) return null;
        return lib.Named(KindAt(deviceIndex, chain), DeviceNames.Of(source)) is { } d && d.Source != source ? d : null;
    }

    public bool Loads(Guid id) =>
        SavedLibrary?.Find(id) is { } d && DspCompiler.Compile(d.Source, LibraryFor(d.Source), []).Ok;

    public bool Load(int trackId, int deviceIndex, int chain, Guid id)
    {
        if (SavedLibrary?.Find(id) is not { } device || device.Kind != KindAt(deviceIndex, chain)) return false;
        // A device saved here was applied here, so its text is allowed; an imported one is not.
        if (!Apply(trackId, deviceIndex, device.Source, checkpoint: false, chain, allow: false).Ok) return false;
        // An instrument's samples come back into their slots (kept in the data folder).
        foreach (var (fp, slot) in (device.Kind == 2 ? device.Samples ?? [] : []).Select((fp, i) => (fp, i)))
            if (fp.Length > 0 && SampleFor(fp) is { } wav) SetSample(trackId, slot, wav);
        return true;
    }

    public string? Export(Guid id, string path)
    {
        if (SavedLibrary?.Find(id) is not { } device) return Loc.T("library.device.gone");
        try { DeviceLibrary.Export(device, path, SampleFor); return null; }
        catch (IOException e) { return e.Message; }
        catch (UnauthorizedAccessException e) { return e.Message; }
    }

    public string? ExportDevice(int trackId, int deviceIndex, int chain, string path)
    {
        if (SourceOf(trackId, deviceIndex, chain) is not { } source) return Loc.T("device_chain.save_device_failed");
        string name = DeviceNames.Of(source) is { Length: > 0 } n ? DeviceNames.Clean(n) : Loc.T("library.device.unnamed");
        var device = SavedLibrary?.Named(KindAt(deviceIndex, chain), name) is { } known && known.Source == source
            ? known : new LibraryDevice(Guid.NewGuid(), KindAt(deviceIndex, chain), name, source);
        device = device with { Samples = SlotsOf(trackId, deviceIndex, chain) };   // the samples it has now
        try { DeviceLibrary.Export(device, path, fp => SampleFor(fp, trackId)); return null; }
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

    public string? FileOf(Guid id) => SavedLibrary?.FileOf(id);

    private static SavedDeviceInfo Info(LibraryDevice d) => new(d.Id, d.Kind, d.Name, d.Description);
}
