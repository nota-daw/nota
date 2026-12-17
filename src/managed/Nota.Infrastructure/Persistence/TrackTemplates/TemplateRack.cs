// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;

namespace Nota.Infrastructure;

// Rack state is an opaque engine blob. Record the expected contents separately
// so a tolerant project load cannot silently drop a chain from a template.
internal sealed record TemplateRack(int Track, int Host, int Chain, int Slot, int Kind, string Identity)
{
    internal static IEnumerable<TemplateRack> Describe(Track track, int index)
    {
        var devices = track.Devices;
        if (devices.InstrumentKind is 3 or 4)
        {
            foreach (var item in Audio(devices.EffectRackAt(-1), index, -1, track.Rack))
                yield return item;
        }
        for (int i = 0; i < devices.AudioEffectCount; i++)
            if (devices.GetAudioEffectBuiltinKind(i) == 5)
                foreach (var item in Audio(devices.EffectRackAt(i), index, i, null))
                    yield return item;
        for (int i = 0; i < devices.MidiEffectCount; i++)
        {
            if (devices.GetMidiEffectKind(i) != 6) continue;
            var rack = devices.MidiRackAt(i);
            for (int c = 0; c < rack.ChainCount; c++)
            {
                yield return new(index, -2 - i, c, -1, rack.GetChainDeviceCount(c), "");
                for (int s = 0; s < rack.GetChainDeviceCount(c); s++)
                    yield return new(index, -2 - i, c, s, rack.GetChainDeviceKind(c, s), "");
            }
        }
    }

    private static IEnumerable<TemplateRack> Audio(EffectRack rack, int index, int host, InstrumentRack? instrument)
    {
        for (int c = 0; c < rack.ChainCount; c++)
        {
            int kind = rack.GetChainInstrumentKind(c);
            string id = rack.GetChainInstrumentPluginId(c);
            if (rack.TryGetChainSamplerInfo(c, out var sample) && sample.SampleId > 0) id = "sample";
            yield return new(index, host, c, -1, kind, id);
            for (int s = 0; s < rack.GetChainDeviceCount(c); s++)
            {
                int effect = rack.GetChainDeviceBuiltinKind(c, s);
                yield return new(index, host, c, s, effect, effect < 0 ? rack.GetChainDeviceName(c, s) : "");
            }
            if (instrument is null) continue;
            for (int s = 0; s < instrument.GetChainMidiCount(c); s++)
                yield return new(index, host, c, -2 - s, instrument.GetChainMidiKind(c, s), "");
            if (instrument.GetNestedDrumRack(c) is { } nested)
                foreach (var child in Audio(nested, index, host, null))
                    yield return child;
        }
    }
}
