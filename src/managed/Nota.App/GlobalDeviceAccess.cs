// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
// A parameter editor keeps an object's identity, not just the slot it happened to occupy.

using System;
using Nota.Engine;

namespace Nota.App;

internal sealed class GlobalDeviceAccess
{
    private readonly GlobalNode _node;
    private readonly Track? _track;
    private readonly ParameterSurface? _surface;
    private readonly DeviceEditTarget? _rackDevice;

    public GlobalDeviceAccess(TrackCollection tracks, GlobalNode node)
    {
        _node = node;
        _track = tracks.FindById(node.Address.Track);
        if (_track is null || node.ObjectId == 0) return;
        var address = node.Address;
        if (address.Chain >= 0)
        {
            var target = OpenRackDevice(_track, address);
            if (target?.Identity == node.ObjectId) _rackDevice = target;
        }
        else _surface = Open(_track, address);
    }

    private sealed record ParameterSurface(Func<int> Count, Func<int, string> Name, Func<int, float> Min, Func<int, float> Max,
        Func<int, float> Get, Action<int, float> Set, Func<bool>? IsBypassed = null, Action<bool>? SetBypassed = null);

    public bool IsCurrent => _rackDevice?.IsAvailable ?? (_surface is not null && _track is { IsAvailable: true } track
        && track.GetRoutingObjectId(_node.Address.Rack, _node.Address.Chain, (int)_node.Address.Kind, _node.Address.Slot) == _node.ObjectId);

    public int? RackEffectKind => _node.Address.Kind == GlobalNodeKind.AudioEffect ? _rackDevice?.BuiltinKind : null;
    public bool CanBypass => _rackDevice?.CanBypass ?? (_surface?.SetBypassed is not null);
    public int Count => _rackDevice?.ParameterCount ?? (IsCurrent ? _surface!.Count() : 0);
    public string Name(int parameter) => _rackDevice?.GetParameterName(parameter) ?? (IsCurrent ? _surface!.Name(parameter) : "");
    public (float Minimum, float Maximum) Range(int parameter) =>
        _rackDevice?.GetParameterRange(parameter) ?? (IsCurrent ? (_surface!.Min(parameter), _surface.Max(parameter)) : (0f, 1f));
    public float Get(int parameter)
    {
        if (_rackDevice is { } target) return target.TryGetParameter(parameter, out float value) ? value : 0f;
        return IsCurrent ? _surface!.Get(parameter) : 0f;
    }

    public bool Bypassed => _rackDevice?.IsBypassed ?? (IsCurrent && _surface!.IsBypassed?.Invoke() == true);

    public void Set(int parameter, float value)
    {
        if (_rackDevice is { } target) target.TrySetParameter(parameter, value);
        else if (parameter >= 0 && parameter < Count) _surface!.Set(parameter, value);
    }

    public void ToggleBypass()
    {
        if (_rackDevice is { } target) target.TrySetBypassed(!target.IsBypassed);
        else if (IsCurrent && _surface is { SetBypassed: { } set, IsBypassed: { } read }) set(!read());
    }

    // Translate the routing snapshot's rack address when binding the device.
    private static DeviceEditTarget? OpenRackDevice(Track track, GlobalAddress address)
    {
        int chain = address.Chain, slot = address.Slot;
        if (address.Kind == GlobalNodeKind.MidiEffect)
        {
            if (address.Rack == -1) return track.Rack.GetChainMidiTarget(chain, slot);
            return address.Rack is > InstrumentRack.NestedRackBase and <= MidiEffectRack.AddressBase
                ? track.Devices.MidiRackAt(MidiEffectRack.IndexFromAddress(address.Rack)).GetChainDeviceTarget(chain, slot)
                : null;
        }
        if (address.Rack == -1)
            return address.Kind switch
            {
                GlobalNodeKind.Instrument => track.Rack.GetChainInstrumentTarget(chain),
                GlobalNodeKind.AudioEffect => track.Rack.GetChainDeviceTarget(chain, slot),
                _ => null,
            };

        var rack = address.Rack switch
        {
            _ when InstrumentRack.NestedRackChain(address.Rack) is int outerChain => track.Rack.NestedRack(outerChain),
            >= 0 => track.Devices.EffectRackAt(address.Rack),
            _ => null,
        };
        return address.Kind switch
        {
            GlobalNodeKind.Instrument => rack?.GetChainInstrumentTarget(chain),
            GlobalNodeKind.AudioEffect => rack?.GetChainDeviceTarget(chain, slot),
            _ => null,
        };
    }

    private static ParameterSurface Open(Track track, GlobalAddress address)
    {
        int slot = address.Slot;
        var devices = track.Devices;
        if (address.Kind == GlobalNodeKind.Instrument)
            return new(() => devices.GetPluginParameterCount(-1), p => devices.GetPluginParameterName(-1, p), static _ => 0, static _ => 1,
                p => devices.GetPluginParameter(-1, p), (p, value) => devices.SetPluginParameter(-1, p, value),
                () => devices.IsAudioEffectBypassed(-1), bypassed => devices.SetAudioEffectBypassed(-1, bypassed));
        if (address.Kind == GlobalNodeKind.MidiEffect)
            return new(() => devices.GetMidiEffectParameterCount(slot), p => devices.GetMidiEffectParameterName(slot, p),
                p => devices.GetMidiEffectParameterMin(slot, p), p => devices.GetMidiEffectParameterMax(slot, p),
                p => devices.GetMidiEffectParameter(slot, p), (p, value) => devices.SetMidiEffectParameter(slot, p, value),
                () => devices.IsMidiEffectBypassed(slot), bypassed => devices.SetMidiEffectBypassed(slot, bypassed));
        return new(() => devices.GetAudioEffectParameterCount(slot), p => devices.GetAudioEffectParameterName(slot, p),
            p => devices.GetAudioEffectParameterMin(slot, p), p => devices.GetAudioEffectParameterMax(slot, p),
            p => devices.GetAudioEffectParameter(slot, p), (p, value) => devices.SetAudioEffectParameter(slot, p, value),
            () => devices.IsAudioEffectBypassed(slot), bypassed => devices.SetAudioEffectBypassed(slot, bypassed));
    }
}
