// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application.Tools;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Mcp.Devices;
using Nota.Mcp.Tools;
using AutomationPoint = Nota.Engine.AutomationPoint;

namespace Nota.SmokeTest;

// Nota Transient (specs/151): kind 31 on a real track, end to end through the engine.
internal static class TransientTests
{
    private const int Rate = 48000, Kind = 31, Params = 15;
    private const int Attack = 0, Sustain = 1, Focus = 4, DryWet = 11, Rise = 13, Lookahead = 14;

    public static IEnumerable<(bool, string)> Run()
    {
        string dir = Directory.CreateTempSubdirectory("nota-transient-").FullName;
        try
        {
            string file = Path.Combine(dir, "hits.wav");
            WriteHits(file);
            using var engine = new Nota.Engine.Engine();
            var track = engine.Tracks.AddAudio();
            int device = track.Devices.AddAudioEffectIndex(Kind);
            yield return (device >= 0 && track.Devices.GetAudioEffectBuiltinKind(device) == Kind
                && track.Devices.GetAudioEffectParameterCount(device) == Params
                && track.Devices.GetAudioEffectParameterName(device, Attack) == "Attack"
                && track.Devices.GetAudioEffectParameterName(device, DryWet) == "Dry/Wet",
                "Transient inserts on an audio track with its 15 parameters");
            if (device < 0) yield break;
            track.Devices.SetAudioEffectParameter(device, Sustain, -40f);
            var copy = engine.Tracks.Duplicate(track);
            yield return (track.Devices.GetAudioEffectParameter(device, Sustain) == -40f
                && copy?.Devices.GetAudioEffectParameter(device, Sustain) == -40f,
                "Transient keeps a value and the duplicate track copies it");

            var dry = Render(file);
            var punchy = Render(file, (Attack, 50f));
            yield return (punchy.All(float.IsFinite) && Peak(punchy) > .01f, "Transient renders a drum loop finite and non-silent");
            yield return (Peak(punchy) > Peak(dry) * 1.25f, "Attack +50 % raises the rendered peak");

            // SC-008: every factory preset loads and plays.
            var catalog = new FactoryPresetCatalog();
            var presets = catalog.All().Where(p => p.Id.StartsWith("transient/", StringComparison.Ordinal)).ToArray();
            var silent = presets.Where(p => RenderPreset(file, catalog, p.Id) is not { } v || !v.All(float.IsFinite) || Peak(v) < .01f)
                .Select(p => p.DisplayName).ToArray();
            yield return (presets.Length >= 16 && silent.Length == 0,
                $"Transient's {presets.Length} factory presets load and render finite, non-silent audio ({string.Join(", ", silent)})");

            yield return (Recall(Path.Combine(dir, "recall.nota")), "Transient keeps every parameter and its key source through save and reload");
            yield return AutomatedAttack(file);
            yield return LookaheadLatency(file);
            yield return LookaheadAligned(file);
            foreach (var r in Mcp()) yield return r;
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static float[]? RenderPreset(string file, FactoryPresetCatalog catalog, string id)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var track = e.Tracks.AddAudio();
        track.Clips.AddAudio(file, 0);
        int device = track.Devices.AddAudioEffectIndex(Kind);
        if (catalog.ApplyInPlace(track, e.History, new Nota.Application.Samples.SampleProvenance(e.Tracks), id, device).Length != 0) return null;
        return Play(e, Rate);
    }

    // Every parameter away from its default (View too) and a key from another track.
    private static bool Recall(string bundle)
    {
        float[] values = [55, -35, 7, 240, 1, 180, 120, 0, 0, -2.5f, 1, 70, 1, 8, 1];
        using var e = new Nota.Engine.Engine();
        var target = e.Tracks.AddAudio();
        var key = e.Tracks.AddAudio();
        var chain = target.Devices;
        int slot = chain.AddAudioEffectIndex(Kind);
        for (int i = 0; i < values.Length; i++) chain.SetAudioEffectParameter(slot, i, values[i]);
        if (chain.SetAudioEffectSidechainKey(slot, key.Id, SidechainKey.WholeTrack) != 0) return false;
        ProjectService.Save(ProjectService.Capture(e.Project(), new TransportState(120, 1, false, false), []), bundle, e.Audio);
        using var restored = new Nota.Engine.Engine();
        var warnings = ProjectService.Apply(ProjectService.Load(bundle), restored.Project(), bundle);
        return warnings.Count == 0 && restored.Tracks.TryGetSnapshot(0, out var track)
            && restored.Tracks.TryGetSnapshot(1, out var source)
            && restored.Tracks.FindById(track.Id)?.Devices is { } devices
            && devices.GetAudioEffectSidechainSource(slot) == source.Id
            && Enumerable.Range(0, values.Length).All(i => devices.GetAudioEffectParameter(slot, i) == values[i]);
    }

    // Attack swept −100 → +100 → 0 by automation: no sample jump beyond what a fixed +100 gives.
    private static (bool, string) AutomatedAttack(string file)
    {
        float[] Run(bool automate)
        {
            using var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            var track = e.Tracks.AddAudio();
            track.Clips.AddAudio(file, 0);
            int device = track.Devices.AddAudioEffectIndex(Kind);
            if (automate)
            {
                int lane = track.Automation.Add(AutomationTarget.DeviceParameter, device, Attack);
                track.Automation.SetPoints(lane,
                    [new AutomationPoint(0, -100f), new AutomationPoint(1.3, 100f), new AutomationPoint(2.1, 100f), new AutomationPoint(2.2, 0f)]);
            }
            else
                track.Devices.SetAudioEffectParameter(device, Attack, 100f);
            return Play(e, Rate * 2);
        }
        static float MaxStep(float[] v)
        {
            float m = 0;
            for (int i = 2; i < v.Length; i++) m = Math.Max(m, Math.Abs(v[i] - v[i - 2]));
            return m;
        }
        var swept = Run(true);
        float bound = MaxStep(Run(false)) * 1.5f, step = MaxStep(swept);
        return (swept.All(float.IsFinite) && step <= bound,
            $"Automating Attack plays without clicks (largest step {step:0.000}, bound {bound:0.000})");
    }


    // Research R10: Lookahead reports 20 ms, the track's latency follows it, and off it is 0 again.
    private static (bool, string) LookaheadLatency(string file)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var track = e.Tracks.AddAudio();
        track.Clips.AddAudio(file, 0);
        int device = track.Devices.AddAudioEffectIndex(Kind);
        e.RenderOffline(new float[512], 256, Rate);
        int before = track.Devices.LatencySamples;
        track.Devices.SetAudioEffectParameter(device, Rise, 8f);
        track.Devices.SetAudioEffectParameter(device, Lookahead, 1f);
        int on = track.Devices.LatencySamples;
        var played = Play(e, Rate);
        track.Devices.SetAudioEffectParameter(device, Lookahead, 0f);
        int off = track.Devices.LatencySamples;
        return (before == 0 && on == Rate / 50 && off == 0 && played.All(float.IsFinite) && Peak(played) > .01f,
            $"Transient's Lookahead sets the track latency to 20 ms and back (latency {before} / {on} / {off} samples)");
    }

    // SC-005: with Lookahead on, delay compensation keeps the loop through Transient in time with
    // the same loop on a plain track, so the mix is two plain tracks' mix, at most 20 ms later.
    // Were the tracks 20 ms apart, the hits would not line up and neither lag would match.
    private static (bool, string) LookaheadAligned(string file)
    {
        float[] Mix(bool lookahead)
        {
            using var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            var shaped = e.Tracks.AddAudio();
            shaped.Clips.AddAudio(file, 0);
            if (lookahead) shaped.Devices.SetAudioEffectParameter(shaped.Devices.AddAudioEffectIndex(Kind), Lookahead, 1f);
            var plain = e.Tracks.AddAudio();
            plain.Clips.AddAudio(file, 0);
            return Play(e, Rate * 2);
        }
        var reference = Mix(false);
        var through = Mix(true);
        float Diff(int lag)
        {
            float worst = 0;
            for (int i = 0; i < through.Length; i++)
                worst = Math.Max(worst, Math.Abs(through[i] - (i < 2 * lag ? 0f : reference[i - 2 * lag])));
            return worst;
        }
        int look = Rate / 50;
        int lag = Diff(0) <= Diff(look) ? 0 : look;
        float diff = Diff(lag);
        return (diff < 1e-4f && Peak(through) > .01f,
            $"Transient's Lookahead track stays in time with a plain track (mix {lag} samples late, largest difference {diff:0.000000})");
    }
    // contracts/mcp.md: the profile read returns every readout, and a raw edit sets a parameter.
    private static IEnumerable<(bool, string)> Mcp()
    {
        using var e = new Nota.Engine.Engine();
        var services = new ServiceCollection();
        AssistantToolTests.AddCapabilities(services, e);
        services.AddSingleton<IEngineDispatch>(new SyncDispatch());
        services.AddSingleton<IArrangementRefresh>(new NoRefresh());
        using var sp = services.BuildServiceProvider();
        var tools = ActivatorUtilities.CreateInstance<DeviceInterfaceTools>(sp);
        var track = e.Tracks.AddAudio();
        int device = track.Devices.AddAudioEffectIndex(Kind);
        var at = new DeviceRef(track.Id, "audio", device);
        string[] readouts = ["summary", "live", "attackGainDb", "sustainGainDb", "gainDb", "mostBoostDb", "mostCutDb", "inputDb",
            "outputDb", "keyDb", "externalKey", "keySourceTrackId", "clipping", "focus", "sampleRate", "history"];
        var state = tools.GetDeviceState(at).Result;
        var node = JsonSerializer.SerializeToNode(state.Readouts, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.AsObject();
        var missing = readouts.Where(r => node is null || !node.ContainsKey(r)).ToArray();
        yield return (state.Identity.Profile == "nota-transient" && missing.Length == 0 && state.Summary.Length > 0,
            $"Transient's MCP state has the nota-transient profile and every readout ({string.Join(", ", missing)})");
        tools.SetDeviceParams(at, raw: [new DeviceInterfaceTools.RawEdit(Index: Attack, Value: 60f),
            new DeviceInterfaceTools.RawEdit(Index: Focus, Value: 1f)]).Wait();
        var after = JsonSerializer.SerializeToNode(tools.GetDeviceState(at).Result.Readouts,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))?.AsObject();
        yield return (track.Devices.GetAudioEffectParameter(device, Attack) == 60f && (string?)after?["focus"] == "Low",
            "Transient takes MCP raw edits in its units and reads the new Focus back");
    }

    private static float[] Play(Nota.Engine.Engine e, int frames)
    {
        float[] result = new float[frames * 2], block = new float[512];
        e.RenderOffline(block, 256, Rate);
        e.Transport.Seek(0);
        e.Transport.Play();
        for (int i = 0; i < frames; i += 256)
        {
            int n = Math.Min(256, frames - i);
            e.RenderOffline(block, n, null);
            Array.Copy(block, 0, result, 2 * i, n * 2);
        }
        return result;
    }

    // Two seconds of identical decaying hits, one every 500 ms.
    internal static void WriteHits(string file) =>
        WavWriter.WriteStereo(file, 2, Rate, i =>
        {
            double t = i % (Rate / 2) / (double)Rate;
            double x = .4 * Math.Sin(Math.Tau * 180 * t) * Math.Exp(-t / .08);
            return (x, x);
        });

    internal static float Peak(float[] v) => v.Length == 0 ? 0 : v.Max(Math.Abs);

    internal static float[] Render(string file, params (int Slot, float Value)[] edits)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var track = e.Tracks.AddAudio();
        track.Clips.AddAudio(file, 0);
        int device = track.Devices.AddAudioEffectIndex(Kind);
        foreach (var (slot, value) in edits) track.Devices.SetAudioEffectParameter(device, slot, value);
        float[] result = new float[Rate * 4], block = new float[512];
        e.RenderOffline(block, 256, Rate);
        e.Transport.Seek(0);
        e.Transport.Play();
        for (int i = 0; i < Rate * 2; i += 256)
        {
            int n = Math.Min(256, Rate * 2 - i);
            e.RenderOffline(block, n, null);
            Array.Copy(block, 0, result, 2 * i, n * 2);
        }
        return result;
    }
}
