// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Engine;

public enum DeviceEditFamily { Instrument, AudioEffect, MidiEffect }

/// <summary>A device at its captured address in one project. Use on the engine's serialized
/// control thread. A change at that address invalidates edits until the original device
/// occupies it again. A project reset invalidates the target permanently.</summary>
public sealed class DeviceEditTarget
{
    private readonly Engine _engine;
    private readonly Track _track;
    private readonly long _generation;
    private readonly Func<ulong> _readIdentity;
    private readonly Func<int> _count;
    private readonly Func<int, string> _name;
    private readonly Func<int, float> _get;
    private readonly Func<int, float, bool> _set;
    private readonly Func<int, (float Minimum, float Maximum)>? _range;
    private readonly Func<bool>? _readBypassed;
    private readonly Action<bool>? _setBypassed;
    private readonly Action? _openEditor;

    internal DeviceEditTarget(Engine engine, Track track, ulong identity, DeviceEditFamily family, int kind, Func<ulong> readIdentity,
        Func<int> count, Func<int, string> name, Func<int, float> get, Func<int, float, bool> set,
        Func<int, (float Minimum, float Maximum)>? range = null, Func<bool>? readBypassed = null,
        Action<bool>? setBypassed = null, Action? openEditor = null,
        Func<DeviceEditTarget, ChainAudioEffect>? bindAudioEffect = null,
        Func<DeviceEditTarget, ChainInstrument>? bindInstrument = null)
    {
        _engine = engine;
        _track = track;
        _generation = engine.ProjectGeneration;
        _readIdentity = readIdentity;
        _count = count;
        _name = name;
        _get = get;
        _set = set;
        _range = range;
        _readBypassed = readBypassed;
        _setBypassed = setBypassed;
        _openEditor = openEditor;
        Identity = identity;
        Family = family;
        BuiltinKind = kind < 0 ? null : kind;
        AudioEffect = bindAudioEffect?.Invoke(this);
        Instrument = bindInstrument?.Invoke(this);
    }

    /// <summary>Device identity used by routing snapshots in the owning project.</summary>
    public ulong Identity { get; }
    public DeviceEditFamily Family { get; }
    public int? BuiltinKind { get; }
    public ChainAudioEffect? AudioEffect { get; }
    public ChainInstrument? Instrument { get; }
    public bool IsAvailable => _engine.ProjectGeneration == _generation && _track.IsAvailable && _readIdentity() == Identity;
    public bool CanBypass => _setBypassed is not null;
    public bool IsBypassed => _readBypassed is not null && IsAvailable && _readBypassed();

    /// <summary>The parameter count for a current device. Hosted devices expose parameters once loaded.</summary>
    public int ParameterCount => IsAvailable ? _count() : 0;
    public string GetParameterName(int index) => HasParameter(index) ? _name(index) : "";

    /// <summary>Hosted parameters use the normalized range [0, 1].</summary>
    public (float Minimum, float Maximum) GetParameterRange(int index) =>
        _range is not null && HasParameter(index) ? _range(index) : (0f, 1f);

    public bool TryGetParameter(int index, out float value)
    {
        value = default;
        if (!HasParameter(index)) return false;
        value = _get(index);
        return true;
    }

    public bool TrySetParameter(int index, float value) =>
        float.IsFinite(value) && HasParameter(index) && _set(index, value);

    public bool TrySetBypassed(bool bypassed)
    {
        if (_setBypassed is null || !IsAvailable) return false;
        _setBypassed(bypassed);
        return true;
    }

    /// <summary>Request the hosted device's native editor on the UI thread.</summary>
    public bool TryOpenPluginEditor()
    {
        if (_openEditor is null || !IsAvailable) return false;
        _openEditor();
        return true;
    }

    private bool HasParameter(int index) => index >= 0 && index < ParameterCount;
}
