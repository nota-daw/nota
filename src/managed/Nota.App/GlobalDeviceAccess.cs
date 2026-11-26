// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// A parameter editor keeps an object's identity, not just the slot it happened to occupy.

using Nota.Application;

namespace Nota.App;

internal sealed class GlobalDeviceAccess(IAudioEngine engine, GlobalNode node)
{
    private GlobalAddress A => node.Address;
    private bool Instrument => A.Kind == GlobalNodeKind.Instrument;
    private bool Midi => A.Kind == GlobalNodeKind.MidiEffect;
    private IRackAccess? _rack;
    private IRackAccess Rack => _rack ??= RackFor(engine, A);
    public bool IsCurrent => node.ObjectId != 0 && engine.RoutingObjectId(A.Track, A.Rack, A.Chain, (int)A.Kind, A.Slot) == node.ObjectId;
    public bool CanBypass => A.Chain < 0 || !Instrument;
    public int Count => !IsCurrent ? 0 : A.Chain < 0
        ? Instrument ? engine.PluginParamCount(A.Track, -1) : Midi ? engine.MidiEffectParamCount(A.Track, A.Slot) : engine.DeviceParamCount(A.Track, A.Slot)
        : Instrument ? Rack.ChainInstrumentParamCount(A.Chain) : Midi ? Rack.ChainMidiParamCount(A.Chain, A.Slot) : Rack.ChainDeviceParamCount(A.Chain, A.Slot);
    public string Name(int p) => A.Chain < 0
        ? Instrument ? engine.PluginParamName(A.Track, -1, p) : Midi ? engine.MidiEffectParamName(A.Track, A.Slot, p) : engine.DeviceParamName(A.Track, A.Slot, p)
        : Instrument ? Rack.ChainInstrumentParamName(A.Chain, p) : Midi ? Rack.ChainMidiParamName(A.Chain, A.Slot, p) : Rack.ChainDeviceParamName(A.Chain, A.Slot, p);
    public float Min(int p) => Instrument ? 0 : A.Chain < 0
        ? Midi ? engine.MidiEffectParamMin(A.Track, A.Slot, p) : engine.DeviceParamMin(A.Track, A.Slot, p)
        : Midi ? Rack.ChainMidiParamMin(A.Chain, A.Slot, p) : Rack.ChainDeviceParamMin(A.Chain, A.Slot, p);
    public float Max(int p) => Instrument ? 1 : A.Chain < 0
        ? Midi ? engine.MidiEffectParamMax(A.Track, A.Slot, p) : engine.DeviceParamMax(A.Track, A.Slot, p)
        : Midi ? Rack.ChainMidiParamMax(A.Chain, A.Slot, p) : Rack.ChainDeviceParamMax(A.Chain, A.Slot, p);
    public float Get(int p) => !IsCurrent ? 0 : A.Chain < 0
        ? Instrument ? engine.PluginParamGet(A.Track, -1, p) : Midi ? engine.MidiEffectGetParam(A.Track, A.Slot, p) : engine.DeviceGetParam(A.Track, A.Slot, p)
        : Instrument ? Rack.ChainInstrumentParamGet(A.Chain, p) : Midi ? Rack.ChainMidiParamGet(A.Chain, A.Slot, p) : Rack.ChainDeviceParamGet(A.Chain, A.Slot, p);
    public void Set(int p, float value)
    {
        if (!IsCurrent || p < 0 || p >= Count) return;
        if (A.Chain < 0)
        {
            if (Instrument) engine.PluginParamSet(A.Track, -1, p, value);
            else if (Midi) engine.MidiEffectSetParam(A.Track, A.Slot, p, value);
            else engine.DeviceSetParam(A.Track, A.Slot, p, value);
        }
        else if (Instrument) Rack.ChainInstrumentParamSet(A.Chain, p, value);
        else if (Midi) Rack.ChainMidiParamSet(A.Chain, A.Slot, p, value);
        else Rack.ChainDeviceParamSet(A.Chain, A.Slot, p, value);
    }
    public bool Bypassed => IsCurrent && (A.Chain < 0
        ? Midi ? engine.MidiEffectBypassed(A.Track, A.Slot) : engine.DeviceBypassed(A.Track, Instrument ? -1 : A.Slot)
        : !Instrument && (Midi ? Rack.ChainMidiBypassed(A.Chain, A.Slot) : Rack.ChainDeviceBypassed(A.Chain, A.Slot)));
    public void ToggleBypass()
    {
        if (!IsCurrent || !CanBypass) return;
        bool value = !Bypassed;
        if (A.Chain < 0)
        {
            if (Midi) engine.SetMidiEffectBypassed(A.Track, A.Slot, value);
            else engine.SetDeviceBypassed(A.Track, Instrument ? -1 : A.Slot, value);
        }
        else if (Midi) Rack.SetChainMidiBypassed(A.Chain, A.Slot, value);
        else Rack.SetChainDeviceBypassed(A.Chain, A.Slot, value);
    }
    public static IRackAccess RackFor(IAudioEngine engine, GlobalAddress a) => a.Rack <= RackMacroMapping.NestedRackBase
        ? new InstrumentRackAccess(NestedRackEngineProxy.Create(engine, RackMacroMapping.NestedRackBase - a.Rack), a.Track)
        : a.Rack <= -1000 ? new MidiRackAccess(engine, a.Track, -1000 - a.Rack)
        : a.Rack < 0 ? new InstrumentRackAccess(engine, a.Track) : new EffectRackAccess(engine, a.Track, a.Rack);
}
