// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Engine;

/// <summary>Audio effect operations at a captured rack chain or Rhythm voice position on the serialized control thread.
/// Reads and edits resolve the same identity as the device edit target.</summary>
public sealed class ChainAudioEffect
{
    private readonly DeviceEditTarget _target;
    private readonly EffectRack? _rack;
    private readonly RhythmMachine? _rhythm;
    private readonly DeviceChain _devices;
    private readonly int _chain;
    private readonly int _slot;

    internal ChainAudioEffect(DeviceEditTarget target, EffectRack rack, DeviceChain devices, int chain, int slot)
    {
        _target = target;
        _rack = rack;
        _devices = devices;
        _chain = chain;
        _slot = slot;
    }

    internal ChainAudioEffect(DeviceEditTarget target, RhythmMachine rhythm, DeviceChain devices, int voice, int slot)
    {
        _target = target;
        _rhythm = rhythm;
        _devices = devices;
        _chain = voice;
        _slot = slot;
    }

    public float GetParameterDefault(int parameter) =>
        _target.BuiltinKind is int kind && parameter >= 0 && parameter < _target.ParameterCount
            ? _devices.GetBuiltinDeviceParameterDefault(kind, parameter) : 0f;

    public uint GetParameterFlags(int parameter) =>
        _target.BuiltinKind is int kind && parameter >= 0 && parameter < _target.ParameterCount
            ? _devices.GetBuiltinDeviceParameterFlags(kind, parameter) : 0;

    public int ReadScope(float[] output, int limit)
    {
        if (!_target.IsAvailable) return 0;
        int count = Math.Clamp(limit, 0, output.Length);
        return _rack is { } rack ? rack.ReadChainDeviceScope(_chain, _slot, output, count)
            : _rhythm!.ReadVoiceDeviceScope(_chain, _slot, output, count);
    }

    /// <summary>Reads two cycles of Chorus delay or detune, with three voice slots per frame. Returns the active voice count.</summary>
    public int ReadChorusLfoPreview(bool cents, Span<float> output)
    {
        if (!_target.IsAvailable) return 0;
        return _rack is { } rack ? rack.ReadChorusLfoPreview(_chain, _slot, cents, output)
            : _rhythm!.ReadChorusLfoPreview(_chain, _slot, cents, output);
    }

    /// <summary>Reads two cycles of stereo modulation from this effect.</summary>
    public StereoLfoPreview ReadStereoLfoPreview(Span<float> left, Span<float> right)
    {
        if (!_target.IsAvailable) return default;
        return _rack is { } rack ? rack.ReadStereoLfoPreview(_chain, _slot, left, right)
            : _rhythm!.ReadStereoLfoPreview(_chain, _slot, left, right);
    }

    public AutoFilterLfoPreview ReadAutoFilterLfoPreview(Span<float> raw, Span<float> left, Span<float> right)
    {
        if (!_target.IsAvailable) return default;
        return _rack is { } rack ? rack.ReadAutoFilterLfoPreview(_chain, _slot, raw, left, right)
            : _rhythm!.ReadAutoFilterLfoPreview(_chain, _slot, raw, left, right);
    }

    public int ReadLayerWave(int layer, float[] output, int limit)
    {
        if (!_target.IsAvailable) return 0;
        int count = Math.Clamp(limit, 0, output.Length);
        return _rack is { } rack ? rack.ReadChainDeviceLayerWave(_chain, _slot, layer, output, count)
            : _rhythm!.ReadVoiceDeviceLayerWave(_chain, _slot, layer, output, count);
    }

    public string GetText(int id)
    {
        if (!_target.IsAvailable) return "";
        return _rack is { } rack ? rack.GetChainDeviceText(_chain, _slot, id) : _rhythm!.GetVoiceDeviceText(_chain, _slot, id);
    }

    /// <summary>Returns a detached copy of the captured effect's state, or an empty array
    /// if the effect is unavailable, state is empty, or its size changes during capture.</summary>
    public byte[] CaptureState()
    {
        if (!_target.IsAvailable) return [];
        return _rack is { } rack ? rack.CaptureChainDeviceState(_chain, _slot)
            : _rhythm!.CaptureVoiceDeviceState(_chain, _slot);
    }

    public bool AcceptsSidechain =>
        _rack is { } rack && _target.IsAvailable && _devices.DoesRackChainAcceptSidechain(rack.DeviceAddress, _chain, _slot);

    public bool TrySendAction(int id, int intArg, float floatArg)
    {
        if (!_target.IsAvailable) return false;
        if (_rack is { } rack) rack.SendChainDeviceAction(_chain, _slot, id, intArg, floatArg);
        else _rhythm!.SendVoiceDeviceAction(_chain, _slot, id, intArg, floatArg);
        return true;
    }

    /// <summary>Restores state on the captured effect. An empty blob clears optional state.</summary>
    public bool TrySetState(byte[] data)
    {
        if (!_target.IsAvailable) return false;
        return _rack is { } rack ? rack.SetChainDeviceState(_chain, _slot, data)
            : _rhythm!.SetVoiceDeviceState(_chain, _slot, data);
    }

    public bool LoadFile(string path)
    {
        if (!_target.IsAvailable || string.IsNullOrEmpty(path)) return false;
        return _rack is { } rack ? rack.LoadChainDeviceFile(_chain, _slot, path)
            : _rhythm!.LoadVoiceDeviceFile(_chain, _slot, path);
    }

    /// <summary>Read the current sidechain key and shaping, with defaults for an empty key.</summary>
    public SidechainSettings GetSidechain()
    {
        if (_rack is not { } rack || !_target.IsAvailable) return new(-1, -1, false, 0f, 1f);
        int address = rack.DeviceAddress;
        if (_devices.GetRackChainSidechain(address, _chain, _slot) is not { } settings)
            return new(-1, -1, false, 0f, 1f);
        int part = settings.SourceTrack > 0 ? _devices.GetRackChainSidechainPart(address, _chain, _slot, -1) : -1;
        return new(settings.SourceTrack, part, settings.TapPre, settings.GainDb, settings.Mix);
    }

    /// <summary>Set the key and shaping. Returns zero on success, -2 when the route pool is
    /// full, or -1 when the captured effect is unavailable or the key is invalid.</summary>
    public int SetSidechain(SidechainSettings settings) =>
        _rack is { } rack && _target.IsAvailable
            ? _devices.SetRackChainSidechainKey(rack.DeviceAddress, _chain, _slot,
                new(settings.Source, settings.TapPre, settings.GainDb, settings.Mix), settings.Part)
            : -1;
}
