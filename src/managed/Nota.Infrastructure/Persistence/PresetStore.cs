// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Samples;
using Nota.Engine;

namespace Nota.Infrastructure;

/// <summary>IPresetStore over PresetService.</summary>
public sealed class PresetStore(TrackCollection tracks, EditHistory history, SampleProvenance samples, AudioIo audio) : IPresetStore
{
    /// <summary>Custom devices' scripts and samples (specs/127), which a Custom instrument's
    /// preset carries; set by the composition root.</summary>
    public IProjectCustomDevices? CustomDevices { get; set; }

    public string ApplyFromFile(string path, int targetTrackId)
    {
        var doc = PresetService.Load(path);
        return PresetService.Apply(doc, tracks, history, samples, targetTrackId > 0 ? tracks.FindById(targetTrackId) : null,
            CustomDevices);
    }

    public string? ApplyInstrumentInPlace(string path, int trackId, out bool swapped)
    {
        swapped = false;
        if (tracks.FindById(trackId) is not { } track) return null;
        PresetDocument doc;
        try { doc = PresetService.Load(path); }
        catch { return null; }   // ApplyFromFile reports it
        var devices = track.Devices;
        switch (doc.Type)
        {
            case "builtin-instrument":
                if (devices.InstrumentKind != doc.BuiltinKind || devices.InstrumentPluginId.Length > 0)
                {
                    if (!devices.TrySetBuiltinInstrument(doc.BuiltinKind)) return $"Couldn't load {doc.DisplayName}.";
                    swapped = true;
                }
                break;
            case "plugin-instrument":
                if (devices.InstrumentPluginId != doc.PluginId)
                {
                    int idx = PluginHost.FindIndex(doc.PluginId);
                    if (idx < 0) return $"Plugin not installed: {doc.PluginId}";
                    devices.SetInstrumentPlugin(idx);
                    swapped = true;
                }
                break;
            default:
                return null;
        }
        return PresetService.ApplyInPlace(doc, track, history, samples, -1, CustomDevices);
    }

    public string ApplyInPlace(Track track, int index, string path)
    {
        try { return PresetService.ApplyInPlace(PresetService.Load(path), track, history, samples, index, CustomDevices); }
        catch (Exception e) { return $"Couldn't load the preset: {e.Message}"; }
    }

    public IDeviceSnapshot? Snapshot(Track track, PresetSurfaceKind surface, int index)
    {
        try { return DeviceSnapshot.Take(track, surface, index, audio, history, samples, CustomDevices); }
        catch (InvalidOperationException) { return null; }   // a plug-in refused to save its state (#1578)
    }

    public (string Type, int BuiltinKind)? Describe(string path)
    {
        try
        {
            var doc = PresetService.Load(path);
            return (doc.Type, doc.BuiltinKind);
        }
        catch { return null; }
    }

    public IReadOnlyDictionary<string, float>? InstrumentParams(string path)
    {
        try
        {
            var doc = PresetService.Load(path);
            return doc.Type == "builtin-instrument" && doc.NamedParams is { Count: > 0 } named ? named : null;
        }
        catch { return null; }
    }

    public string ApplyRackInstrumentFileInPlace(ChainInstrument instrument, string path, Action<ChainInstrument>? onReplaced = null)
    {
        try { return PresetService.ApplyRackInstrumentInPlace(PresetService.Load(path), instrument, history, samples, onReplaced); }
        catch (Exception e) { return $"Couldn't load the preset: {e.Message}"; }
    }

    public string ApplyRackMidiFileInPlace(DeviceEditTarget target, string path)
    {
        try { return PresetService.ApplyRackMidiInPlace(PresetService.Load(path), target); }
        catch (Exception e) { return $"Couldn't load the preset: {e.Message}"; }
    }

    public string ApplyRackEffectFileInPlace(DeviceEditTarget target, string path)
    {
        try { return PresetService.ApplyRackEffectInPlace(PresetService.Load(path), target); }
        catch (Exception e) { return $"Couldn't load the preset: {e.Message}"; }
    }

    public bool Save(Track track, PresetSurfaceKind surface, int index, string displayName, string folder)
    {
        if (!tracks.Contains(track)) return false;
        var doc = surface switch
        {
            PresetSurfaceKind.Instrument => PresetService.Capture(track, audio, samples, -1, displayName, CustomDevices),
            PresetSurfaceKind.Effect when index >= 0 => PresetService.Capture(track, audio, samples, index, displayName),
            PresetSurfaceKind.MidiEffect when index >= 0 => PresetService.CaptureMidiEffect(track, index, displayName, CustomDevices),
            _ => null,
        };
        if (doc is null) return false;
        PresetService.Save(doc, folder);
        return true;
    }

    public bool SaveRackChainInstrument(ChainInstrument instrument, string displayName, string folder)
    {
        var doc = PresetService.CaptureRackChainInstrument(instrument, displayName);
        if (doc is null) return false;
        PresetService.Save(doc, folder);
        return true;
    }
}
