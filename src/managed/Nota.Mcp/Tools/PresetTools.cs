// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MCP tools — presets: the shipped factory library for built-in instruments/effects (apply as a
// new track or in place) and the user's saved presets on disk (list / apply / capture-and-save).

using System.ComponentModel;
using ModelContextProtocol.Server;
using Nota.Application;
using Nota.Application.Samples;
using Nota.Engine;

namespace Nota.Mcp.Tools;

[McpServerToolType]
public sealed class PresetTools(
    TrackCollection tracks, Mixer mixer, EditHistory history, SampleProvenance samples,
    IEngineDispatch dispatch, IArrangementRefresh refresh,
    IFactoryPresets factory, IPresetStore presetStore, IPresetLibrary presetLibrary, ISettingsService settings)
    : ToolGroup(dispatch, refresh, history.BeginGroup, history.EndGroup)
{
    private readonly TrackCollection _tracks = tracks;
    private readonly Mixer _mixer = mixer;
    private readonly EditHistory _history = history;
    private readonly SampleProvenance _samples = samples;
    private readonly IFactoryPresets _factory = factory;
    private readonly IPresetStore _store = presetStore;
    private readonly IPresetLibrary _library = presetLibrary;
    private readonly ISettingsService _settings = settings;

    public sealed record FactoryPreset(string Id, string DisplayName, bool IsInstrument, int BuiltinKind, bool IsMidiEffect, string Category);
    public sealed record UserPreset(string Path, string DisplayName, string Type);
    public sealed record PresetState(string Id, string Name, bool Modified);

    [McpServerTool(Name = "list_factory_presets"), ToolSafety(Safety.Read), Description(
        "List the shipped factory presets (stable id, display name, whether it's an instrument or a MIDI effect, "
        + "the parent built-in kind, and the browser category folder — Pads, Bass, Vocals, Mastering …; \"\" = unfiled). Apply them with apply_factory_preset.")]
    public Task<FactoryPreset[]> ListFactoryPresets() => Read(() =>
    {
        var all = _factory.All();
        var list = new List<FactoryPreset>(all.Count);
        foreach (var p in all) list.Add(new FactoryPreset(p.Id, p.DisplayName, p.IsInstrument, p.BuiltinKind, p.IsMidiEffect, p.Category));
        return list.ToArray();
    });

    [McpServerTool(Name = "apply_factory_preset"), ToolSafety(Safety.Change), Description(
        "Apply a factory preset by id. Instrument presets create a NEW track (targetTrackId ignored); "
        + "effect/MIDI presets are added to targetTrackId. Returns \"\" on success or a warning.")]
    public Task<string> ApplyFactoryPreset(string id, int targetTrackId = 0)
        => Mutate(() => _factory.Apply(_tracks, _history, _samples, id, targetTrackId > 0 ? _tracks.FindById(targetTrackId) : null));

    [McpServerTool(Name = "apply_factory_preset_in_place"), ToolSafety(Safety.Change), Description(
        "Apply a factory preset onto an EXISTING instrument/device (deviceIndex -1 = the track instrument). "
        + "Returns \"\" on success or a warning.")]
    public Task<string> ApplyFactoryPresetInPlace(string id, int trackId, int deviceIndex)
        => Mutate(() =>
        {
            if (_tracks.FindById(trackId) is not { } track) return "Track not found.";
            // One undo step that also names the device after the preset (specs/048).
            var info = _factory.All().Where(p => p.Id == id).Take(1).ToList();
            var surface = deviceIndex < 0 ? PresetSurfaceKind.Instrument
                : info.Count > 0 && info[0].IsMidiEffect ? PresetSurfaceKind.MidiEffect : PresetSurfaceKind.Effect;
            string name = info.Count > 0 ? info[0].DisplayName : id;
            return Nota.Application.Editing.PresetEdit.Apply(track, _mixer, _history, surface, deviceIndex, id, name,
                () => _factory.ApplyInPlace(track, _history, _samples, id, deviceIndex));
        });

    [McpServerTool(Name = "read_preset_state"), ToolSafety(Safety.Read), Description(
        "Which preset a device was loaded from and whether a sound parameter has changed since. "
        + "deviceIndex -1 = the track instrument; midiEffect true for a MIDI effect. An empty name = Init / no preset.")]
    public Task<PresetState> ReadPresetState(int trackId, int deviceIndex, bool midiEffect = false) => Read(() =>
    {
        if (_tracks.FindById(trackId) is not { } track) return new PresetState("", "", false);
        var surface = deviceIndex < 0 ? PresetSurfaceKind.Instrument : midiEffect ? PresetSurfaceKind.MidiEffect : PresetSurfaceKind.Effect;
        var devices = track.Devices;
        var tag = devices.GetPresetTagInfo(devices.GetPresetTag(surface, deviceIndex));
        return new PresetState(tag?.Id ?? "", tag?.Name ?? "", devices.IsPresetModified(surface, deviceIndex) == 1);
    });

    [McpServerTool(Name = "list_user_presets"), ToolSafety(Safety.Read), Description("List the user's saved presets from the app presets folder (path, display name, type).")]
    public Task<UserPreset[]> ListUserPresets() => Read(() =>
    {
        var list = new List<UserPreset>();
        foreach (var p in _library.List(_settings.PresetsFolder())) list.Add(new UserPreset(p.Path, p.DisplayName, p.Type));
        return list.ToArray();
    });

    [McpServerTool(Name = "apply_user_preset"), ToolSafety(Safety.Change), Description("Load a saved preset file and apply it to a track. Returns \"\" on success or a warning.")]
    public Task<string> ApplyUserPreset(string path, int targetTrackId) => Mutate(() => _store.ApplyFromFile(path, targetTrackId));

    [McpServerTool(Name = "save_preset"), ToolSafety(Safety.Destroy), Description(
        "Capture a track's device/instrument (deviceIndex -1 = the instrument) as a named preset in the app presets folder. "
        + "Returns false if there was nothing to capture (e.g. a stateless built-in).")]
    public Task<bool> SavePreset(int trackId, int deviceIndex, string displayName)
        => Mutate(() =>
        {
            if (_tracks.FindById(trackId) is not { } track) return false;
            const int midiEffectBase = -1000; // legacy save_preset wire address
            var (surface, index) = deviceIndex switch
            {
                <= midiEffectBase => (PresetSurfaceKind.MidiEffect, midiEffectBase - deviceIndex),
                < 0 => (PresetSurfaceKind.Instrument, -1),
                _ => (PresetSurfaceKind.Effect, deviceIndex),
            };
            return _store.Save(track, surface, index, displayName, _settings.PresetsFolder());
        });
}
