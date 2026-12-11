// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// A parameter editor keeps an object's identity, not just the slot it happened to occupy.

using System;
using Nota.Engine;

namespace Nota.App;

internal sealed class GlobalDeviceAccess
{
    private readonly GlobalNode _node;
    private readonly Track? _track;
    private readonly ParameterSurface? _surface;

    public GlobalDeviceAccess(Nota.Engine.Engine engine, GlobalNode node)
    {
        _node = node;
        _track = engine.Tracks.FindById(node.Address.Track);
        if (_track is not null) _surface = Open(_track, node.Address);
    }

    private sealed record ParameterSurface(Func<int> Count, Func<int, string> Name, Func<int, float> Min, Func<int, float> Max,
        Func<int, float> Get, Action<int, float> Set, Func<bool>? IsBypassed = null, Action<bool>? SetBypassed = null);

    public bool IsCurrent => _node.ObjectId != 0 && _track is { IsAvailable: true } track
        && track.GetRoutingObjectId(_node.Address.Rack, _node.Address.Chain, (int)_node.Address.Kind, _node.Address.Slot) == _node.ObjectId;

    public bool CanBypass => _surface?.SetBypassed is not null;
    public int Count => IsCurrent ? _surface?.Count() ?? 0 : 0;
    public string Name(int parameter) => IsCurrent ? _surface?.Name(parameter) ?? "" : "";
    public float Min(int parameter) => IsCurrent ? _surface?.Min(parameter) ?? 0 : 0;
    public float Max(int parameter) => IsCurrent ? _surface?.Max(parameter) ?? 1 : 1;
    public float Get(int parameter) => IsCurrent ? _surface?.Get(parameter) ?? 0 : 0;
    public bool Bypassed => IsCurrent && _surface?.IsBypassed?.Invoke() == true;

    public void Set(int parameter, float value)
    {
        if (parameter >= 0 && parameter < Count) _surface!.Set(parameter, value);
    }

    public void ToggleBypass()
    {
        if (IsCurrent && _surface is { SetBypassed: { } set, IsBypassed: { } read }) set(!read());
    }

    private static ParameterSurface? Open(Track track, GlobalAddress address)
    {
        int chain = address.Chain, slot = address.Slot;
        bool instrument = address.Kind == GlobalNodeKind.Instrument;
        bool midi = address.Kind == GlobalNodeKind.MidiEffect;
        var devices = track.Devices;

        if (chain < 0)
        {
            if (instrument)
                return new(() => devices.GetPluginParameterCount(-1), p => devices.GetPluginParameterName(-1, p), static _ => 0, static _ => 1,
                    p => devices.GetPluginParameter(-1, p), (p, value) => devices.SetPluginParameter(-1, p, value),
                    () => devices.IsAudioEffectBypassed(-1), bypassed => devices.SetAudioEffectBypassed(-1, bypassed));
            if (midi)
                return new(() => devices.GetMidiEffectParameterCount(slot), p => devices.GetMidiEffectParameterName(slot, p),
                    p => devices.GetMidiEffectParameterMin(slot, p), p => devices.GetMidiEffectParameterMax(slot, p),
                    p => devices.GetMidiEffectParameter(slot, p), (p, value) => devices.SetMidiEffectParameter(slot, p, value),
                    () => devices.IsMidiEffectBypassed(slot), bypassed => devices.SetMidiEffectBypassed(slot, bypassed));
            return new(() => devices.GetAudioEffectParameterCount(slot), p => devices.GetAudioEffectParameterName(slot, p),
                p => devices.GetAudioEffectParameterMin(slot, p), p => devices.GetAudioEffectParameterMax(slot, p),
                p => devices.GetAudioEffectParameter(slot, p), (p, value) => devices.SetAudioEffectParameter(slot, p, value),
                () => devices.IsAudioEffectBypassed(slot), bypassed => devices.SetAudioEffectBypassed(slot, bypassed));
        }

        if (address.Rack <= InstrumentRack.NestedRackBase)
            return AudioRack(track.Rack.NestedRack(InstrumentRack.NestedRackBase - address.Rack), chain, slot, instrument, midi);
        if (address.Rack <= MidiTarget.MidiRackBase)
        {
            if (!midi) return null;
            var rack = devices.MidiRackAt(MidiTarget.MidiRackBase - address.Rack);
            return new(() => rack.GetChainDeviceParameterCount(chain, slot), p => rack.GetChainDeviceParameterName(chain, slot, p),
                p => rack.GetChainDeviceParameterMin(chain, slot, p), p => rack.GetChainDeviceParameterMax(chain, slot, p),
                p => rack.GetChainDeviceParameter(chain, slot, p), (p, value) => rack.SetChainDeviceParameter(chain, slot, p, value),
                () => rack.IsChainDeviceBypassed(chain, slot), bypassed => rack.SetChainDeviceBypassed(chain, slot, bypassed));
        }
        if (address.Rack >= 0)
            return AudioRack(devices.EffectRackAt(address.Rack), chain, slot, instrument, midi);

        var instruments = track.Rack;
        if (instrument)
            return new(() => instruments.GetChainInstrumentParameterCount(chain), p => instruments.GetChainInstrumentParameterName(chain, p),
                static _ => 0, static _ => 1, p => instruments.GetChainInstrumentParameter(chain, p),
                (p, value) => instruments.SetChainInstrumentParameter(chain, p, value));
        if (midi)
            return new(() => instruments.GetChainMidiParameterCount(chain, slot), p => instruments.GetChainMidiParameterName(chain, slot, p),
                p => instruments.GetChainMidiParameterMin(chain, slot, p), p => instruments.GetChainMidiParameterMax(chain, slot, p),
                p => instruments.GetChainMidiParameter(chain, slot, p), (p, value) => instruments.SetChainMidiParameter(chain, slot, p, value),
                () => instruments.IsChainMidiBypassed(chain, slot), bypassed => instruments.SetChainMidiBypassed(chain, slot, bypassed));
        return new(() => instruments.GetChainDeviceParameterCount(chain, slot), p => instruments.GetChainDeviceParameterName(chain, slot, p),
            p => instruments.GetChainDeviceParameterMin(chain, slot, p), p => instruments.GetChainDeviceParameterMax(chain, slot, p),
            p => instruments.GetChainDeviceParameter(chain, slot, p), (p, value) => instruments.SetChainDeviceParameter(chain, slot, p, value),
            () => instruments.IsChainDeviceBypassed(chain, slot), bypassed => instruments.SetChainDeviceBypassed(chain, slot, bypassed));
    }

    private static ParameterSurface? AudioRack(EffectRack rack, int chain, int slot, bool instrument, bool midi)
    {
        if (midi) return null;
        if (instrument)
            return new(() => rack.GetChainInstrumentParameterCount(chain), p => rack.GetChainInstrumentParameterName(chain, p),
                static _ => 0, static _ => 1, p => rack.GetChainInstrumentParameter(chain, p),
                (p, value) => rack.SetChainInstrumentParameter(chain, p, value));
        return new(() => rack.GetChainDeviceParameterCount(chain, slot), p => rack.GetChainDeviceParameterName(chain, slot, p),
            p => rack.GetChainDeviceParameterMin(chain, slot, p), p => rack.GetChainDeviceParameterMax(chain, slot, p),
            p => rack.GetChainDeviceParameter(chain, slot, p), (p, value) => rack.SetChainDeviceParameter(chain, slot, p, value),
            () => rack.IsChainDeviceBypassed(chain, slot), bypassed => rack.SetChainDeviceBypassed(chain, slot, bypassed));
    }
}
