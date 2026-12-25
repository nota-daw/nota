// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What the phone's XY pad drives when nothing is mapped to it. Engine-only (no Avalonia), so it
// runs inside the hub's UI-thread tick. Reading and writing a parameter is ControlParams, shared
// with the app (specs/151).

using Nota.Application.Controllers;
using Nota.Engine;

namespace Nota.Remote;

public static class RemoteParams
{
    public const int AutoFilterKind = 7;
    public const int DrumRackKind = 4;
    public const int FluxKind = 11;
    public const int RhythmKind = 12;

    /// <summary>The XY pad's default pair: Nota Flux's vector, else Cutoff × Resonance of the first
    /// Auto Filter in the chain. Null when the track has neither.</summary>
    public static (ControlParam X, ControlParam Y)? DefaultXy(Track track)
    {
        int trackId = track.Id;
        var devices = track.Devices;
        if (devices.InstrumentKind == FluxKind)
        {
            int n = devices.GetPluginParameterCount(-1);
            int xi = -1, yi = -1;
            for (int i = 0; i < n; i++)
            {
                string id = devices.GetPluginParameterId(-1, i);
                if (id == "vecx") xi = i; else if (id == "vecy") yi = i;
            }
            if (xi >= 0 && yi >= 0)
                return (new ControlParam(ControlParamKind.PluginParam, trackId, -1, xi, "Vector X", "Nota Flux"),
                        new ControlParam(ControlParamKind.PluginParam, trackId, -1, yi, "Vector Y", "Nota Flux"));
        }
        int devs = devices.AudioEffectCount;
        for (int d = 0; d < devs; d++)
        {
            if (devices.GetAudioEffectBuiltinKind(d) != AutoFilterKind) continue;
            int n = devices.GetAudioEffectParameterCount(d);
            if (n <= 0) continue;
            int cut = -1, res = -1;
            for (int i = 0; i < n; i++)
            {
                string pn = devices.GetAudioEffectParameterName(d, i).ToLowerInvariant();
                if (cut < 0 && (pn.Contains("cutoff") || pn == "freq" || pn.Contains("frequency"))) cut = i;
                else if (res < 0 && (pn.Contains("reso") || pn == "q")) res = i;
            }
            if (cut < 0) cut = 0;
            if (res < 0) res = Math.Min(1, n - 1);
            string dn = ControlParams.DeviceName(devices, d);
            return (new ControlParam(ControlParamKind.DeviceParam, trackId, d, cut, devices.GetAudioEffectParameterName(d, cut), dn),
                    new ControlParam(ControlParamKind.DeviceParam, trackId, d, res, devices.GetAudioEffectParameterName(d, res), dn));
        }
        return null;
    }
}
