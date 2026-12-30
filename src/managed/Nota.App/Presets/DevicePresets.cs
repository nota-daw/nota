// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The presets of a device in a track's chain: the factory presets for its kind, or the list its card
// brings (kits, packs), and the user's own. The device's preset tag (specs/048) says which is loaded,
// so undo, copies and saved projects keep the name.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Application.Presets;
using Nota.Application.Samples;
using Nota.Engine;

namespace Nota.App.Presets;

/// <summary>A card's own preset list, in place of the factory presets for its kind — the
/// Drum Rack's kits, which load pads rather than set parameters. <paramref name="Current"/>
/// names the one the device holds now ("" when none fits); <paramref name="Apply"/> loads
/// one by id and returns a warning, or "". <paramref name="Init"/>, when given, puts the
/// device back as freshly added and returns a warning, or "": the list gets an Init entry.</summary>
internal sealed record CardPresets(
    IReadOnlyList<PresetEntry> Items, Func<string> Current, Func<string, string> Apply, Func<string>? Init = null);

/// <summary>The preset name a card remembers for its device.</summary>
internal interface IPresetLabel
{
    string Preset { get; set; }
    string PresetId { get; set; }
}

internal sealed record PresetServices(IFactoryPresets Factory, Mixer? Mixer, EditHistory? History,
    SampleProvenance Samples, UserPresets? User, Action<string> Status);

internal sealed class DevicePresets : IPresetSource
{
    private const string OwnTag = "own:", FileTag = "file:", SavedTag = "user:";

    private readonly PresetServices _services;
    private readonly Track _track;
    private readonly PresetSurfaceKind _surface;
    private readonly int _index;
    private readonly CardPresets? _own;
    private readonly Func<IPresetLabel> _label;
    private readonly Action _applied;
    private readonly bool _factoryList;
    private ulong _identity;
    private bool _tagged;

    /// <param name="own">The card's own list; null = the factory presets for <paramref name="kind"/>.</param>
    /// <param name="applied">After the device changed: the view rebuilds what shows it.</param>
    public DevicePresets(PresetServices services, Track track, PresetSurfaceKind surface, int index, int kind,
        CardPresets? own, Func<IPresetLabel> label, Action applied)
    {
        (_services, _track, _surface, _index, _own, _label, _applied) = (services, track, surface, index, own, label, applied);
        var listed = (own?.Items ?? PresetEntry.Factory(services.Factory, surface, kind)).ToList();
        _factoryList = own is null && listed.Count > 0;
        // Init isn't a preset, it's every default (#57). A list that brings its own needs no second one.
        if (own is not null ? own.Init is not null : _factoryList && listed.TrueForAll(e => e.Origin != PresetOrigin.Init))
            listed.Insert(0, new PresetEntry("", Loc.T("device.card.init"), "", PresetOrigin.Init));
        Listed = listed;
        _identity = Identity();
        Refresh();
    }

    private DeviceChain Devices => _track.Devices;

    public string Slot => $"{_track.Id}:{_surface}:{_index}";
    public IReadOnlyList<PresetEntry> Listed { get; }
    public UserPresets? User => _services.User;
    public Action? Save { get; init; }
    public string Title => _label().Preset;
    public string Holds => Devices.GetPresetTag(_surface, _index).ToString(System.Globalization.CultureInfo.InvariantCulture);
    public bool IsAvailable => _track.IsAvailable && Identity() == _identity;
    public bool IsModified => (_factoryList || _tagged) && Title.Length > 0 && Devices.IsPresetModified(_surface, _index) == 1;

    /// <summary>A device with no presets shows no field, unless it was loaded from one (a plug-in's
    /// preset file).</summary>
    public bool HasField => Listed.Count > 0 || _tagged;

    private ulong Identity() => _surface switch
    {
        PresetSurfaceKind.Instrument => (ulong)Math.Max(0, Devices.InstrumentId),
        PresetSurfaceKind.MidiEffect => Devices.GetMidiEffectIdentity(_index),
        _ => (ulong)Math.Max(0, Devices.GetAudioEffectId(_index)),
    };

    public IReadOnlyList<PresetEntry> Saved() => User?.For(Target()) ?? [];

    private PresetTarget Target()
    {
        // Scripted devices share one kind: only the presets of the same script fit.
        string Script(bool custom, string name) => custom ? name : "";
        return _surface switch
        {
            PresetSurfaceKind.Instrument => new(_surface, Devices.InstrumentKind, Devices.InstrumentKind < 0 ? Devices.InstrumentPluginId : "",
                Script(Devices.InstrumentKind == (int)InstrumentKind.Custom, Devices.GetAudioEffectName(-1))),
            PresetSurfaceKind.MidiEffect => new(_surface, Devices.GetMidiEffectKind(_index), "",
                Script(Devices.GetMidiEffectKind(_index) == CustomDeviceKinds.Midi, Devices.GetMidiEffectName(_index))),
            _ => new(_surface, Devices.GetAudioEffectBuiltinKind(_index), Devices.GetAudioEffectBuiltinKind(_index) < 0 ? Devices.GetAudioEffectPluginId(_index) : "",
                Script(Devices.GetAudioEffectBuiltinKind(_index) == CustomDeviceKinds.Audio, Devices.GetAudioEffectName(_index))),
        };
    }

    public void Refresh()
    {
        var label = _label();
        void Set(string id, string name) => (label.PresetId, label.Preset) = (id, name);
        // What the device holds now wins over what this card last applied: a kit loaded
        // from the browser, or a project reopened, still names its kit.
        if (_own?.Current() is { Length: > 0 } held && Listed.FirstOrDefault(e => e.Id == held) is { } holds)
            Set(holds.Id, holds.Title);
        int tag = Devices.GetPresetTag(_surface, _index);
        var info = tag > 0 ? Devices.GetPresetTagInfo(tag) : null;
        if (_factoryList)
        {
            if (tag >= 0) Set(info?.Id ?? "", info?.Name ?? "");
            return;
        }
        _tagged = tag > 0;
        if (info is null) return;
        // A preset from outside the list (the browser, Save preset) is newer than the list's pick:
        // any later pick from the list tags the device as its own.
        if (!info.Id.StartsWith(OwnTag, StringComparison.Ordinal)) Set(info.Id, info.Name);
        else if (Listed.FirstOrDefault(e => OwnTag + e.Id == info.Id) is { } pick
            && (label.PresetId.Length == 0 || Listed.All(e => e.Id != label.PresetId)))
            Set(pick.Id, pick.Title);
    }

    public PresetEntry? Current(IReadOnlyList<PresetEntry> entries)
    {
        var (id, name) = (_label().PresetId, _label().Preset);
        if (id.Length == 0 && name.Length == 0) return entries.FirstOrDefault(e => e.Origin == PresetOrigin.Init);
        if (id.StartsWith(FileTag, StringComparison.Ordinal)) id = id[FileTag.Length..];
        else if (id.Length == 0 || id.StartsWith(SavedTag, StringComparison.Ordinal))
            return entries.FirstOrDefault(e => e.Origin == PresetOrigin.User && e.Name == name);   // saved under this name
        return entries.FirstOrDefault(e => e.Id == id);
    }

    public bool Apply(PresetEntry entry)
    {
        if (!IsAvailable) return false;
        bool init = entry.Origin == PresetOrigin.Init;
        string id = init ? "" : entry.Origin == PresetOrigin.User ? FileTag + entry.Id : entry.Id, name = init ? "" : entry.Title;
        string warn = entry.Origin == PresetOrigin.User ? AsOneStep(id, name, () => User?.Store.ApplyInPlace(_track, _index, entry.Id) ?? "")
            : _own is { } own ? ApplyOwn(own, entry, name)
            : AsOneStep(id, name, () => ApplyFactory(entry.Id));
        if (warn.Length > 0) _services.Status(warn);
        _identity = Identity();   // some instruments are replaced by the preset
        if (warn.Length == 0) (_label().PresetId, _label().Preset) = (id, name);
        _applied();
        return warn.Length == 0;
    }

    // One undo step that also tags the device (specs/048), so undo brings back the old sound and its
    // name. A preset that didn't apply (a warning back) leaves the tag as it was.
    private string AsOneStep(string id, string name, Func<string> apply) => _services is { Mixer: { } mixer, History: { } history }
        ? PresetEdit.ApplyWhole(_track, mixer, history, _surface, _index, id, name, apply)
        : apply();

    private string ApplyFactory(string id)
    {
        if (_services.History is not { } history) return "";
        return id.Length == 0
            ? _services.Factory.ResetInPlace(_track, history, _services.Samples, _index, _surface == PresetSurfaceKind.MidiEffect)
            : _services.Factory.ApplyInPlace(_track, history, _services.Samples, id, _index);
    }

    // A card's own list (a kit, a program) isn't a parameter change the mix undo can hold, so
    // its pick tags the device directly: the name and the mark follow the pick.
    private string ApplyOwn(CardPresets own, PresetEntry entry, string name)
    {
        string warn = entry.Id.Length == 0 ? own.Init?.Invoke() ?? "" : own.Apply(entry.Id);
        if (warn.Length == 0) Devices.SetPresetTag(_surface, _index, entry.Id.Length == 0 ? "" : OwnTag + entry.Id, name);
        return warn;
    }

    public IDeviceSnapshot? Snapshot() => _services.Mixer is null ? null : User?.Store.Snapshot(_track, _surface, _index);

    public void Restore(IDeviceSnapshot sound)
    {
        if (!IsAvailable || _services.Mixer is not { } mixer) return;
        string warn = sound.Restore(mixer);
        if (warn.Length > 0) _services.Status(warn);
        _identity = Identity();
        Refresh();
        _applied();
    }
}
