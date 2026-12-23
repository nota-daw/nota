// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The XL card size (specs/085, #540): Nota EQ-8 and Dynamic EQ-8 widen their View param to
// 0 = L, 1 = S, 2 = XL, so XL saves with the project like S / L. Other devices with a View keep
// 0..1. The size stays editor state: a preset applied in place leaves it alone, and a project
// round-trip keeps it. Also runnable alone: `--device-xl`.

using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class DeviceXlTests
{
    private const int Eq8Kind = 0, DynEqKind = 13, Eq3Kind = 16;

    public static IEnumerable<(bool, string)> Run()
    {
        using var e = new Nota.Engine.Engine();
        var track = e.Tracks.AddAudio();
        var devices = track.Devices;
        int eq = devices.AddAudioEffectIndex(Eq8Kind);
        int dyn = devices.AddAudioEffectIndex(DynEqKind);
        int eq3 = devices.AddAudioEffectIndex(Eq3Kind);

        foreach (var (d, name) in new[] { (eq, "EQ-8"), (dyn, "Dynamic EQ-8") })
        {
            int v = DeviceView.Index(devices, d);
            bool fresh = v >= 0 && DeviceView.Size(devices, d) == CardSize.L;
            DeviceView.SetSize(devices, d, CardSize.XL);
            yield return (fresh && devices.GetAudioEffectParameterMax(d, v) == 2f && devices.GetAudioEffectParameter(d, v) == 2f
                          && DeviceView.Size(devices, d) == CardSize.XL && DeviceView.SupportsXlParam(devices, d) && !DeviceView.IsMini(devices, d),
                $"{name} opens in L and its View holds XL (max {(v >= 0 ? devices.GetAudioEffectParameterMax(d, v) : -1)})");
        }

        int v3 = DeviceView.Index(devices, eq3);
        DeviceView.SetSize(devices, eq3, CardSize.XL);   // refused: EQ-3's View stops at S
        yield return (v3 >= 0 && devices.GetAudioEffectParameterMax(eq3, v3) == 1f && DeviceView.Size(devices, eq3) == CardSize.L && !DeviceView.SupportsXlParam(devices, eq3),
            "EQ-3 keeps a two-size View: XL is not written");
        DeviceView.SetMini(devices, eq3, true);
        yield return (DeviceView.IsMini(devices, eq3) && DeviceView.Size(devices, eq3) == CardSize.S, "S still reads as mini");

        // A preset applied in place is sound only: the card stays in XL.
        var plain = new PresetDocument { Type = "builtin-effect", BuiltinKind = Eq8Kind, NamedParams = new() };
        var samples = new Nota.Application.Samples.SampleProvenance(e.Tracks);
        PresetService.ApplyInPlace(plain, track, e.History, samples, eq);
        PresetService.ResetInPlace(track, e.History, samples, eq, false);
        yield return (DeviceView.Size(devices, eq) == CardSize.XL, "a preset or Init leaves EQ-8 in XL");

        // A project round-trip keeps XL.
        var doc = ProjectService.Capture(e.Project(samples), new TransportState(120.0, 1.0, false, false), new List<string>());
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-xl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        bool kept;
        try
        {
            ProjectService.Save(doc, dir, e.Audio);
            doc = ProjectService.Load(dir);
            using var back = new Nota.Engine.Engine();
            ProjectService.Apply(doc, back.Project(), dir);
            var restored = back.Tracks.At(0)?.Devices;
            kept = restored is not null && DeviceView.Size(restored, eq) == CardSize.XL
                && DeviceView.Size(restored, dyn) == CardSize.XL;
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
        yield return (kept, "XL comes back with the project");
    }
}
