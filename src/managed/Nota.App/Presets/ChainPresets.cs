// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The presets of a device in a rack chain, for its window. Such a device has no preset tag: the
// last preset loaded into the slot is remembered here for the session.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application;
using Nota.Application.Presets;
using Nota.Engine;

namespace Nota.App.Presets;

/// <param name="slot">The rack's address, the chain, the device and its kind.</param>
/// <param name="apply">Loads one of <paramref name="listed"/> by id, <paramref name="applyFile"/> one of
/// the user's by path; each returns a warning, or "".</param>
/// <param name="applied">After the device changed: the rack shows it.</param>
internal sealed class ChainPresets(string slot, IReadOnlyList<PresetEntry> listed, Func<bool> available,
    Func<string, string> apply, Action<string> status, Action applied, UserPresets? user = null,
    PresetTarget? target = null, Func<string, string>? applyFile = null) : IPresetSource
{
    private static readonly Dictionary<string, string> Loaded = new();

    public string Slot => slot;
    public bool IsAvailable => available();
    public IReadOnlyList<PresetEntry> Listed => listed;
    public UserPresets? User => user;
    public Action? Save => null;
    public bool IsModified => false;
    public bool TracksChanges => false;

    /// <summary>Shows the new values in the window that has these presets.</summary>
    public Action? Refill { get; set; }

    /// <summary>Names the preset the device holds now, for one that knows (Mosaic, by its program).</summary>
    public Func<string>? Held { get; init; }

    /// <summary>The device's parameters, when they are all of its sound: then it can be brought back.</summary>
    public Func<IDeviceSnapshot?>? Sound { get; init; }

    public string Holds => Held?.Invoke() is { Length: > 0 } held ? held : LoadedIn(slot);
    public string Title => Current(listed) is { } own ? Name(own) : Current(Saved()) is { } saved ? Name(saved) : "";
    private static string Name(PresetEntry entry) => entry.Origin == PresetOrigin.Init ? "" : entry.Title;

    public IReadOnlyList<PresetEntry> Saved() => user is not null && applyFile is not null && target is { } t ? user.For(t) : [];
    public void Refresh() { }

    public PresetEntry? Current(IReadOnlyList<PresetEntry> entries)
    {
        string id = Holds;
        return entries.FirstOrDefault(e => id.Length > 0 ? e.Id == id : e.Origin == PresetOrigin.Init);
    }

    public bool Apply(PresetEntry entry)
    {
        if (!IsAvailable) return false;
        string warn = entry.Origin == PresetOrigin.User ? applyFile?.Invoke(entry.Id) ?? "" : apply(entry.Id);
        if (warn.Length > 0) status(warn);
        else Loaded[slot] = entry.Id;
        applied();
        Refill?.Invoke();
        return warn.Length == 0;
    }

    public IDeviceSnapshot? Snapshot() => Sound?.Invoke();

    public void Restore(IDeviceSnapshot sound)
    {
        if (!IsAvailable || sound is not ParameterSnapshot parameters) return;
        parameters.Restore();
        Loaded[slot] = parameters.PresetId;
        applied();
        Refill?.Invoke();
    }

    /// <summary>The preset loaded into the slot now, to go with a snapshot of its sound.</summary>
    public static string LoadedIn(string slot) => Loaded.GetValueOrDefault(slot, "");
}

/// <summary>The sound of a rack chain device that is nothing but parameters.</summary>
internal sealed class ParameterSnapshot : IDeviceSnapshot
{
    private readonly DeviceEditTarget _target;
    private readonly Action<(int Index, float Value)[]> _write;
    private readonly (int Index, float Value)[] _values;

    /// <param name="write">Sets the values, as one undo step where the device has a history.</param>
    public ParameterSnapshot(DeviceEditTarget target, string presetId, Func<int, bool> isSound, Action<(int Index, float Value)[]> write)
    {
        (_target, _write, PresetId) = (target, write, presetId);
        _values = Enumerable.Range(0, target.ParameterCount).Where(isSound)
            .Select(i => (i, target.TryGetParameter(i, out float value) ? value : 0f)).ToArray();
    }

    public string PresetId { get; }
    public bool CanRestore => _target.IsAvailable;

    public string Restore(Mixer mixer) => Restore();

    public string Restore()
    {
        _write(_values);
        return "";
    }
}
