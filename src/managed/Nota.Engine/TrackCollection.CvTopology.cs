// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class TrackCollection
{
    /// <summary>Read the project's parameter CV cables and modulator ports on the serialized control thread.</summary>
    public unsafe CvTopology ReadCvTopology()
    {
        Span<NativeMethods.NativeCvTopologyLink> links = stackalloc NativeMethods.NativeCvTopologyLink[16];
        Span<NativeMethods.NativeCvTopologyModulator> modulators = stackalloc NativeMethods.NativeCvTopologyModulator[16];
        NativeMethods.NativeCvTopologySize size;
        while (true)
        {
            fixed (NativeMethods.NativeCvTopologyLink* linkBuffer = links)
            fixed (NativeMethods.NativeCvTopologyModulator* modulatorBuffer = modulators)
                NativeMethods.ReadCvTopology(_engine.Handle, linkBuffer, links.Length, modulatorBuffer, modulators.Length, out size);
            if (size.Links <= links.Length && size.Modulators <= modulators.Length) break;
            if (size.Links > links.Length) links = new NativeMethods.NativeCvTopologyLink[size.Links];
            if (size.Modulators > modulators.Length) modulators = new NativeMethods.NativeCvTopologyModulator[size.Modulators];
        }

        static CvPortAddress Port(NativeMethods.NativeCvPortAddress address) => new(address.Track, address.Rack,
            address.Chain, (CvObjectKind)address.Kind, address.Slot, address.Parameter, new(address.Identity.Track, address.Identity.Object));
        static ModulatorEndpoint Endpoint(NativeMethods.NativeModulatorEndpoint endpoint) =>
            new(endpoint.Track, endpoint.Id, endpoint.Identity, endpoint.TrackIdentity);

        var cables = size.Links == 0 ? [] : new CvTopologyLink[size.Links];
        for (int i = 0; i < cables.Length; i++)
        {
            var link = links[i];
            cables[i] = new(Port(link.Source), Port(link.Target), link.Identity, link.Index);
        }
        var sources = size.Modulators == 0 ? [] : new CvTopologyModulator[size.Modulators];
        for (int i = 0; i < sources.Length; i++)
        {
            var mod = modulators[i];
            sources[i] = new(Endpoint(mod.Endpoint), (ModulatorKind)mod.Kind, (mod.Inputs & 1) != 0, (mod.Inputs & 2) != 0,
                Endpoint(mod.InputA), Endpoint(mod.InputB));
        }
        return new(cables, sources);
    }

    /// <summary>Read the native CV direction flags for every parameter at a bound device.</summary>
    public unsafe CvParameterPort[] ReadCvParameterPorts(CvPortAddress address)
    {
        var native = ToNative(address);
        int count = NativeMethods.ReadCvParameterPorts(_engine.Handle, in native, 0, null, 0);
        if (count == 0) return [];
        var ports = new CvParameterPort[count];
        fixed (CvParameterPort* buffer = ports)
            NativeMethods.ReadCvParameterPorts(_engine.Handle, in native, 0, (byte*)buffer, ports.Length);
        return ports;
    }

    public unsafe CvParameterPort ReadCvParameterPort(CvPortAddress address)
    {
        var native = ToNative(address);
        byte port = 0;
        NativeMethods.ReadCvParameterPorts(_engine.Handle, in native, address.Parameter, &port, 1);
        return (CvParameterPort)port;
    }

    private static NativeMethods.NativeCvPortAddress ToNative(CvPortAddress address) => new(
        new(address.Identity.Track, address.Identity.Object), address.Track, address.Rack, address.Chain, address.Slot,
        address.Parameter, (int)address.Kind);
}

public enum CvObjectKind { Instrument = 0, AudioEffect = 1, MidiEffect = 2, Modulator = 5, Cable = 6 }

[Flags]
public enum CvParameterPort : byte { None = 0, Input = 1, Output = 2 }

public readonly record struct CvPortAddress(int Track, int Rack, int Chain, CvObjectKind Kind, int Slot, int Parameter,
    CvEndpointIdentity Identity);

public readonly record struct CvTopologyLink(CvPortAddress Source, CvPortAddress Target, ulong Identity, int Index);

public readonly record struct CvTopologyModulator(ModulatorEndpoint Endpoint, ModulatorKind Kind,
    bool HasInputA, bool HasInputB, ModulatorEndpoint InputA, ModulatorEndpoint InputB);

public readonly record struct CvTopology(IReadOnlyList<CvTopologyLink> Links, IReadOnlyList<CvTopologyModulator> Modulators);
