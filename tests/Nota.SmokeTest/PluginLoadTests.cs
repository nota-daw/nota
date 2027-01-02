// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Hosted plug-ins load after they are inserted (#979, specs/113). The render probe VST3 stands in
// for a copy-protection-wrapped plug-in: with NOTA_RENDER_PROBE_LOAD_DELAY_MS its binary blocks
// while it loads. Run in a child process (the delay only happens on the process's first load of
// the binary, and both environment variables must be there before the engine starts), with its
// own catalog and data dir, so nothing reaches the user's library.

using System.Diagnostics;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using PluginLoadState = Nota.Engine.PluginLoadState;

namespace Nota.SmokeTest;

internal static class PluginLoadTests
{
    private const int LoadDelayMs = 1500, TimeoutMs = 400;

    private static string NativeDir
    {
        get
        {
            if (Environment.GetEnvironmentVariable("NOTA_RENDER_NATIVE_DIR") is { Length: > 0 } path) return path;
            for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir is not null; dir = dir.Parent)
            {
                path = Path.Combine(dir.FullName, "src", "native", "nota.engine", "build");
                if (Directory.Exists(path)) return path;
            }
            throw new DirectoryNotFoundException("Native build directory unavailable for plug-in load tests.");
        }
    }

    // Each child gets one blocking binary load (the probe blocks only on the process's first).
    public static IEnumerable<(bool Ok, string Label)> RunIsolated()
    {
        foreach (var r in Child("--plugin-load", LoadDelayMs, "isolated plug-in load checks (a binary that blocks while it loads)")) yield return r;
        foreach (var r in Child("--plugin-load-removal", RemovalDelayMs, "isolated plug-in load checks (removing a load that doesn't return)")) yield return r;
        foreach (var r in Child("--plugin-load-retry", RetryDelayMs, "isolated plug-in load checks (Try again while the first load is still out)")) yield return r;
    }

    private const int RemovalDelayMs = 3000;

    private static IEnumerable<(bool Ok, string Label)> Child(string mode, int delayMs, string label)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true,
            RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(typeof(PluginLoadTests).Assembly.Location);
        start.ArgumentList.Add(mode);
        start.Environment["NOTA_RENDER_PROBE_LOAD_DELAY_MS"] = delayMs.ToString();
        start.Environment["NOTA_PLUGIN_LOAD_TIMEOUT_MS"] = TimeoutMs.ToString();
        using var child = Process.Start(start)!;
        var stdout = child.StandardOutput.ReadToEndAsync();
        var stderr = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit(TimeSpan.FromMinutes(5)))
        {
            try { child.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            stdout.GetAwaiter().GetResult();
            stderr.GetAwaiter().GetResult();
            yield return (false, label + " (did not finish within 5 minutes, killed)");
            yield break;
        }
        Console.Write(stdout.GetAwaiter().GetResult());
        if (child.ExitCode != 0) Console.Write(stderr.GetAwaiter().GetResult());
        yield return (child.ExitCode == 0, label);
    }

    private static int ScanProbe(string scratch, out string id)
    {
        Nota.Engine.Engine.SetDataDirectory(scratch);
        string fixture = Path.Combine(NativeDir, "nota-render-probe_artefacts", "Release", "VST3");
        string worker = Path.Combine(NativeDir, OperatingSystem.IsWindows() ? "nota-scanworker.exe" : "nota-scanworker");
        if (!Directory.Exists(fixture)) throw new DirectoryNotFoundException("Build nota-render-probe_VST3 before plug-in load tests.");
        PluginHost.Scan(worker, fixture, true);
        int catalog = Enumerable.Range(0, PluginHost.Count)
            .First(i => PluginHost.GetDescription(i)?.StartsWith("Nota Render Probe |") == true);
        id = PluginHost.GetId(catalog) ?? "";
        return catalog;
    }

    // On Linux, glibc's dlopen holds the process-wide loader lock while the probe's static
    // initialiser sleeps, and .NET binds each P/Invoke with dlsym (same lock) on its first call:
    // the first call of an engine function during the blocking load would wait for the whole load,
    // and look like the host blocking on the binary. Bind every one the checks call while a load
    // is out, once, on a throwaway engine (binding is per process). The app's own first-call
    // bindings happen at start-up and while the user works, well before a plug-in's load.
    private static void WarmUpInterop()
    {
        using var w = new Nota.Engine.Engine();
        w.RenderOffline(new float[256], 128, 48000);
        w.RenderOffline(new float[256], 128, sampleRate: null);   // its own entry point: the checks render while a load is out
        var t = w.Tracks.AddAudio();
        int d = t.Devices.AddAudioEffectIndex(0);
        w.ServicePluginLoads();
        w.WaitForPluginLoads(0);
        _ = t.Devices.GetPluginLoadStatus(d);
        t.Devices.PerformPluginLoadAction(d, (int)PluginLoadAction.KeepWaiting);
        t.Devices.GetPluginParameterCount(d);
        _ = t.Devices.AudioEffectCount;
        t.Devices.RemoveAudioEffect(d);
        w.History.Undo();
        Thread.Sleep(1);
        _ = Stopwatch.StartNew().ElapsedMilliseconds;
    }

    // Removing a plug-in whose binary load doesn't come back: the loads behind it end, asking for
    // a restart, instead of waiting for a card that is gone; undo brings it back "couldn't load".
    public static IEnumerable<(bool Ok, string Label)> RunRemoval()
    {
        string scratch = Directory.CreateTempSubdirectory("nota-plugin-load-rm-").FullName;
        try
        {
            int catalog = ScanProbe(scratch, out _);
            WarmUpInterop();   // before the blocking load (Linux: see WarmUpInterop)
            using var e = new Nota.Engine.Engine();
            e.RenderOffline(new float[256], 128, 48000);
            var t = e.Tracks.AddInstrument();
            var clock = Stopwatch.StartNew();
            int stuck = t.Devices.AddAudioPluginIndex(catalog);   // its binary blocks for RemovalDelayMs
            int behind = t.Devices.AddAudioPluginIndex(catalog);
            AwaitLoaderTook(e, t, stuck);
            var stBehind = t.Devices.GetPluginLoadStatus(behind);
            yield return (stBehind.State == PluginLoadState.Waiting
                          && stBehind.ReasonCode == (int)PluginLoadReason.WaitingFor
                          && stBehind.ReasonArgument == "Nota Render Probe",
                "a second load waits for the first, naming it");
            t.Devices.RemoveAudioEffect(stuck);
            behind = 0;   // the chain closed up
            while (clock.ElapsedMilliseconds < RemovalDelayMs - 500 && t.Devices.GetPluginLoadStatus(behind).State == PluginLoadState.Waiting)
            {
                e.ServicePluginLoads();
                Thread.Sleep(20);
            }
            stBehind = t.Devices.GetPluginLoadStatus(behind);
            yield return (stBehind.State == PluginLoadState.Failed
                          && stBehind.ReasonCode == (int)PluginLoadReason.RestartRequired
                          && clock.ElapsedMilliseconds < RemovalDelayMs,
                $"once the removed load is past its deadline the one behind it ends, asking for a restart ({clock.ElapsedMilliseconds} ms)");
            int later = t.Devices.AddAudioPluginIndex(catalog);
            var stLater = t.Devices.GetPluginLoadStatus(later);
            yield return (stLater.State == PluginLoadState.Failed
                          && stLater.ReasonCode == (int)PluginLoadReason.RestartRequired,
                "…as does a new insert while that load is still out");
            e.History.Undo();   // the later insert
            e.History.Undo();   // the removal
            var st0 = t.Devices.GetPluginLoadStatus(0);
            yield return (t.Devices.AudioEffectCount == 2 && st0.State == PluginLoadState.Failed
                          && st0.ReasonCode == (int)PluginLoadReason.Removed,
                "undo brings the removed plug-in back as \"couldn't load\", saying it was removed while loading");
            while (clock.ElapsedMilliseconds < RemovalDelayMs + 500) { e.ServicePluginLoads(); Thread.Sleep(20); }
            t.Devices.PerformPluginLoadAction(0, (int)PluginLoadAction.TryAgain);
            t.Devices.PerformPluginLoadAction(1, (int)PluginLoadAction.TryAgain);
            int left = e.WaitForPluginLoads(10000);
            yield return (left == 0 && t.Devices.GetPluginLoadStatus(0).State == PluginLoadState.Loaded
                          && t.Devices.GetPluginLoadStatus(1).State == PluginLoadState.Loaded,
                "once the load comes back, Try again loads both");
        }
        finally { Nota.Engine.Engine.SetDataDirectory(null); }
    }

    // Removing a loading plug-in, undoing and choosing Try again before its deadline, while the
    // first binary load is still out: that earlier load's result is stale when it comes back, so
    // the device loads exactly once instead of attaching and then failing a second attach.
    public static IEnumerable<(bool Ok, string Label)> RunRetry()
    {
        string scratch = Directory.CreateTempSubdirectory("nota-plugin-load-retry-").FullName;
        try
        {
            int catalog = ScanProbe(scratch, out _);
            WarmUpInterop();   // before the blocking load (Linux: see WarmUpInterop)
            using var e = new Nota.Engine.Engine();
            e.RenderOffline(new float[256], 128, 48000);
            var t = e.Tracks.AddInstrument();
            var clock = Stopwatch.StartNew();
            int fx = t.Devices.AddAudioPluginIndex(catalog);   // its binary blocks for RetryDelayMs
            AwaitLoaderTook(e, t, fx);   // its binary load is in flight, not just queued
            t.Devices.RemoveAudioEffect(fx);
            e.History.Undo();
            var stFx = t.Devices.GetPluginLoadStatus(fx);
            bool removed = stFx.State == PluginLoadState.Failed
                           && stFx.ReasonCode == (int)PluginLoadReason.Removed;
            t.Devices.PerformPluginLoadAction(fx, (int)PluginLoadAction.TryAgain);
            long retriedAt = clock.ElapsedMilliseconds;
            yield return (removed && retriedAt < TimeoutMs, $"removed while loading, undone and tried again before its deadline ({retriedAt} ms)");
            int left = e.WaitForPluginLoads(10000);
            stFx = t.Devices.GetPluginLoadStatus(fx);
            yield return (left == 0 && clock.ElapsedMilliseconds >= RetryDelayMs
                          && stFx.State == PluginLoadState.Loaded && t.Devices.GetPluginParameterCount(fx) > 0,
                $"the retried plug-in loads once, after the first load returns ({stFx.State}, {(PluginLoadReason)stFx.ReasonCode})");
            for (int i = 0; i < 10; i++) { e.ServicePluginLoads(); Thread.Sleep(20); }
            yield return (t.Devices.GetPluginLoadStatus(fx).State == PluginLoadState.Loaded, "…and stays loaded");
        }
        finally { Nota.Engine.Engine.SetDataDirectory(null); }
    }

    private const int RetryDelayMs = 1500;

    // Services loads until the loader thread has taken the device's binary load (it reads
    // Loading): right after an insert the thread may not have woken yet, and the device is
    // then only queued.
    private static void AwaitLoaderTook(Nota.Engine.Engine e, Track track, int device)
    {
        // The first service call prepares the plug-in host before it queues the load.
        e.ServicePluginLoads();
        var sw = Stopwatch.StartNew();
        while (track.Devices.GetPluginLoadStatus(device).State == PluginLoadState.Waiting && sw.ElapsedMilliseconds < 200)
        {
            Thread.Sleep(2);
            e.ServicePluginLoads();
        }
    }

    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        string scratch = Directory.CreateTempSubdirectory("nota-plugin-load-").FullName;
        try
        {
            int catalog = ScanProbe(scratch, out string id);
            yield return (id.Length > 0, "render probe scanned into an isolated catalog");

            // ---- the freeze guard (US3), before anything loads the binary -----------------
            // Nota "ended" while the probe's main-thread step ran: the record is still there.
            File.WriteAllText(Path.Combine(scratch, "plugin-loading.txt"), id + "\nNota Render Probe\n");
            string notice = PluginHost.TakeFrozenPluginNotice();
            yield return (notice == "Nota Render Probe" && PluginHost.TakeFrozenPluginNotice() == "",
                $"a leftover loading record names the plug-in once (got '{notice}')");
            string froze = Path.Combine(scratch, "plugins-froze-nota.txt");
            yield return (!File.Exists(Path.Combine(scratch, "plugin-loading.txt"))
                          && File.Exists(froze) && File.ReadAllText(froze).Contains(id),
                "…and marks it as having frozen Nota");

            using var e = new Nota.Engine.Engine();
            e.RenderOffline(new float[256], 128, 48000);
            var t = e.Tracks.AddInstrument();
            PluginHost.SetAutoloadScope(true);
            int frozen = t.Devices.AddAudioPluginIndex(catalog);
            PluginHost.SetAutoloadScope(false);
            var stFrozen = t.Devices.GetPluginLoadStatus(frozen);
            yield return (frozen >= 0 && stFrozen.State == PluginLoadState.Failed
                          && stFrozen.ReasonCode == (int)PluginLoadReason.FrozeNota,
                $"on project open it comes up \"couldn't load\" without loading ({(PluginLoadReason)stFrozen.ReasonCode})");
            var blob = new byte[] { 7, 0, 255, 1, 42, 9 };
            t.Devices.SetPluginState(frozen, blob);
            yield return (t.Devices.GetPluginState(frozen).SequenceEqual(blob) && t.Devices.GetAudioEffectPluginId(frozen) == id,
                "a device that couldn't load keeps its identity and saved state byte for byte");
            var store = e.ProjectStore();
            var transport = new TransportState(120, 1, false, false);
            string savedFingerprint = store.Fingerprint(transport);
            yield return (store.Fingerprint(transport) == savedFingerprint,
                "#1055 unchanged plug-in state keeps the fingerprint stable");
            t.Devices.SetPluginState(frozen, new byte[] { 7, 0, 255, 1, 42, 10 });
            yield return (store.Fingerprint(transport) != savedFingerprint,
                "#1055 a state-only plug-in edit changes the project fingerprint");
            t.Devices.SetPluginState(frozen, blob);

            // ---- a binary that blocks while it loads (US1) --------------------------------
            WarmUpInterop();   // after the freeze guard: the first engine reads the leftover record
            var sw = Stopwatch.StartNew();
            int fx = t.Devices.AddAudioPluginIndex(catalog);
            long insertMs = sw.ElapsedMilliseconds;
            var first = t.Devices.GetPluginLoadStatus(fx).State;
            yield return (fx >= 0 && insertMs < LoadDelayMs / 2 && first is PluginLoadState.Waiting or PluginLoadState.Loading,
                $"inserting returns at once, the device still loading ({insertMs} ms, {first})");
            yield return (t.Devices.GetPluginParameterCount(fx) == 0, "…with no parameters until it loads");

            var buf = new float[256];
            e.RenderOffline(buf, 128, sampleRate: null);   // the engine renders through the loading device
            bool sawNotResponding = false, kept = false;
            long slowestService = 0;
            sw.Restart();
            while (sw.ElapsedMilliseconds < 20000 && t.Devices.GetPluginLoadStatus(fx).State != PluginLoadState.Loaded)
            {
                var s = Stopwatch.StartNew();
                e.ServicePluginLoads();
                slowestService = Math.Max(slowestService, s.ElapsedMilliseconds);
                if (t.Devices.GetPluginLoadStatus(fx).State == PluginLoadState.NotResponding && !kept)
                {
                    sawNotResponding = true;
                    kept = t.Devices.PerformPluginLoadAction(fx, (int)PluginLoadAction.KeepWaiting)
                           && t.Devices.GetPluginLoadStatus(fx).State == PluginLoadState.Loading;
                }
                Thread.Sleep(20);
            }
            yield return (sawNotResponding && kept, $"past its {TimeoutMs} ms deadline it reads not responding; Keep waiting resumes it");
            yield return (t.Devices.GetPluginLoadStatus(fx).State == PluginLoadState.Loaded && t.Devices.GetPluginParameterCount(fx) > 0,
                $"the load lands after {sw.ElapsedMilliseconds} ms and the plug-in has its parameters");
            // The caller (the UI thread in the app) never waited on the binary.
            yield return (slowestService < LoadDelayMs / 3, $"servicing loads never blocks on the binary (slowest {slowestService} ms)");

            // ---- a lane made while its plug-in loads resolves when it lands (US2) ---------
            int gain = Enumerable.Range(0, t.Devices.GetPluginParameterCount(fx)).First(i => t.Devices.GetPluginParameterName(fx, i) == "Gain");
            string gainId = t.Devices.GetPluginParameterId(fx, gain);
            int fx2 = t.Devices.AddAudioPluginIndex(catalog);
            int lane = t.Automation.AddPluginLane(fx2, gainId);
            int before = t.Automation.TryGetInfo(lane, out var l0) ? l0.ParameterIndex : -2;
            int left = e.WaitForPluginLoads(10000);
            int after = t.Automation.TryGetInfo(lane, out var l1) ? l1.ParameterIndex : -2;
            yield return (left == 0 && before == -1 && after == gain,
                $"a plug-in-param lane made while loading resolves once it loads ({before} → {after})");

            // ---- a CV link onto a hosted instrument that is still loading (project open) ---
            var inst = e.Tracks.AddPluginInstrument(catalog)!;
            var mods = inst.Modulation;
            int modulatorId = mods.AddId(ModulatorKind.Lfo);
            var route = new CvRoute(0, modulatorId, -1, -1, -1, -1, 1, -1, -1, -1, -1, gain, 0.5f, 2);
            bool restored = inst.Devices.GetPluginParameterCount(-1) == 0 && mods.RestoreCvRoute(route, 0.25f);
            var pending = mods.GetCvRoute(0);
            e.WaitForPluginLoads(10000);
            yield return (restored && pending is { Base: 0.25f } && pending.Value.Route == route
                && mods.GetCvRoute(0) == pending && inst.Devices.GetPluginLoadStatus(-1).State == PluginLoadState.Loaded,
                "a restored CV link keeps its saved settings while its hosted target loads");

            // ---- give up, then try again --------------------------------------------------
            int fx3 = t.Devices.AddAudioPluginIndex(catalog);
            bool gaveUp = t.Devices.PerformPluginLoadAction(fx3, (int)PluginLoadAction.GiveUp);
            var st3 = t.Devices.GetPluginLoadStatus(fx3);
            yield return (gaveUp && st3.State == PluginLoadState.Failed
                          && st3.ReasonCode == (int)PluginLoadReason.GaveUp,
                $"Give up leaves a \"couldn't load\" device ({(PluginLoadReason)st3.ReasonCode})");
            Thread.Sleep(200);   // the loader thread comes back from the given-up load
            e.ServicePluginLoads();
            yield return (t.Devices.GetPluginLoadStatus(fx3).State == PluginLoadState.Failed,
                "…and a late result of a given-up load is dropped");
            t.Devices.PerformPluginLoadAction(fx3, (int)PluginLoadAction.TryAgain);
            e.WaitForPluginLoads(10000);
            yield return (t.Devices.GetPluginLoadStatus(fx3).State == PluginLoadState.Loaded, "Try again loads it");

            // Try again on the device held back as having frozen Nota loads it, and unmarks it.
            t.Devices.PerformPluginLoadAction(frozen, (int)PluginLoadAction.TryAgain);
            e.WaitForPluginLoads(10000);
            yield return (t.Devices.GetPluginLoadStatus(frozen).State == PluginLoadState.Loaded && !File.ReadAllText(froze).Contains(id),
                "a plug-in that froze Nota loads when tried again, and is no longer held back");

            // ---- copies load the same way, with the source's state ------------------------
            t.Devices.SetPluginParameter(fx, gain, 0.25f);
            bool copied = t.Devices.CopyAudioEffect(fx);
            int at = copied ? t.Devices.PasteAudioEffect(t.Devices.AudioEffectCount) : -1;
            e.WaitForPluginLoads(10000);
            yield return (at >= 0 && Math.Abs(t.Devices.GetPluginParameter(at, gain) - 0.25f) < 1e-3,
                "a copied plug-in loads with its source's state");

            // ---- grouping a loading plug-in into a rack moves it; its load goes on -----------
            var rt = e.Tracks.AddAudio();
            int rfx = rt.Devices.AddAudioPluginIndex(catalog);   // attaches only when serviced
            bool wasLoading = rt.Devices.GetPluginLoadStatus(rfx).State is PluginLoadState.Waiting or PluginLoadState.Loading;
            int rack = rt.Devices.GroupDevices(-1, 0, false, rfx, 1);
            e.WaitForPluginLoads(10000);
            int back = rack >= 0 ? rt.Devices.UngroupRack((int)DeviceFamily.Audio, rack, out _) : -1;
            yield return (wasLoading && rack >= 0 && back >= 0
                          && rt.Devices.GetPluginLoadStatus(0).State == PluginLoadState.Loaded && rt.Devices.GetPluginParameterCount(0) > 0,
                $"a plug-in grouped into a rack while it loads still loads there ({rt.Devices.GetPluginLoadStatus(0).State})");
        }
        finally { Nota.Engine.Engine.SetDataDirectory(null); }
    }
}
