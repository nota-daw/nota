// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Real VST3 instances through the shipped JUCE adapters and engine C ABI. Run in a
// child process with its own catalog, so the fixture never enters the user's library.

using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class HostedRenderPoolTests
{
    private const int Rate = 48000, Block = 128;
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
            throw new DirectoryNotFoundException("Native build directory unavailable for hosted render tests.");
        }
    }

    public static IEnumerable<(bool Ok, string Label)> RunIsolated()
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true,
            RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(typeof(HostedRenderPoolTests).Assembly.Location);
        start.ArgumentList.Add("--hosted-render-pool");
        // The child has crashed natively on Linux CI after every check passed (exit code, no
        // [FAIL], no managed exception). Have the runtime write a crash report with the native
        // stacks when it does, so the next failure says where (see ReportChildCrash).
        string dumpDir = Path.Combine(Path.GetTempPath(), "nota-render-pool-crash-" + Guid.NewGuid().ToString("N"));
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(dumpDir);
            start.Environment["DOTNET_DbgEnableMiniDump"] = "1";
            start.Environment["DOTNET_DbgMiniDumpType"] = "1"; // mini: the report is what's read
            start.Environment["DOTNET_DbgMiniDumpName"] = Path.Combine(dumpDir, "child.%p.dmp");
            start.Environment["DOTNET_EnableCrashReport"] = "1";
        }
        using var child = Process.Start(start)!;
        // A native hang in the child must fail this module, not stall the whole
        // smoke suite: drain both streams while a timeout runs (ReadToEnd blocks,
        // so a timeout after it would never fire), then kill the child's tree.
        var stdout = child.StandardOutput.ReadToEndAsync();
        var stderr = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit(TimeSpan.FromMinutes(10)))
        {
            try { child.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { } // already exited between the timeout and the kill
            stdout.GetAwaiter().GetResult();
            stderr.GetAwaiter().GetResult();
            yield return (false, "isolated real VST3 render-pool regressions (did not finish within 10 minutes, killed)");
            yield break;
        }
        Console.Write(stdout.GetAwaiter().GetResult());
        if (child.ExitCode != 0)
        {
            Console.Write(stderr.GetAwaiter().GetResult());
            ReportChildCrash(child.ExitCode, dumpDir);
        }
        try { if (Directory.Exists(dumpDir)) Directory.Delete(dumpDir, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        yield return (child.ExitCode == 0, child.ExitCode == 0
            ? "isolated real VST3 render-pool regressions"
            : $"isolated real VST3 render-pool regressions (child exit code {child.ExitCode})");

        if (OperatingSystem.IsMacOS())
        {
            var auStart = new ProcessStartInfo("dotnet")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            auStart.ArgumentList.Add(typeof(HostedRenderPoolTests).Assembly.Location);
            auStart.ArgumentList.Add("--hosted-au-pool");
            using var auChild = Process.Start(auStart)!;
            var auOut = auChild.StandardOutput.ReadToEndAsync();
            var auErr = auChild.StandardError.ReadToEndAsync();
            if (!auChild.WaitForExit(TimeSpan.FromMinutes(3)))
            {
                try { auChild.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                auOut.GetAwaiter().GetResult();
                auErr.GetAwaiter().GetResult();
                yield return (false, "isolated macOS AU render-pool regressions (timed out, killed)");
                yield break;
            }
            Console.Write(auOut.GetAwaiter().GetResult());
            if (auChild.ExitCode != 0) Console.Write(auErr.GetAwaiter().GetResult());
            yield return (auChild.ExitCode == 0, "isolated macOS real AudioUnit planar + parallel regressions");
        }
    }

    // Where a failed child ended: its exit code (on Linux and macOS 128 + N for a signal), the
    // last stage it printed, and — when the runtime wrote one — the crash report's stacks: the
    // crashed thread in full, every other thread's top frames (a race shows up there).
    private static void ReportChildCrash(int exitCode, string dumpDir)
    {
        Console.WriteLine($"  child exit code {exitCode}"
            + (!OperatingSystem.IsWindows() && exitCode > 128 && exitCode < 160 ? $" (signal {exitCode - 128})" : ""));
        if (!Directory.Exists(dumpDir)) return;
        var reports = Directory.GetFiles(dumpDir, "*.crashreport.json");
        if (reports.Length == 0)
        {
            Console.WriteLine("  no crash report was written (the child exited on its own, or createdump couldn't run)");
            return;
        }
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(reports[0]));
            if (!doc.RootElement.TryGetProperty("payload", out var payload)
                || !payload.TryGetProperty("threads", out var threads) || threads.ValueKind != JsonValueKind.Array)
            {
                Console.WriteLine("  crash report has no threads");
                return;
            }
            static string Str(JsonElement e, string name)
                => e.TryGetProperty(name, out var v) ? (v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString()) : "";
            static void Frames(JsonElement thread, int max)
            {
                if (!thread.TryGetProperty("stack_frames", out var frames) || frames.ValueKind != JsonValueKind.Array) return;
                int n = 0;
                foreach (var f in frames.EnumerateArray())
                {
                    if (n++ >= max) { Console.WriteLine("      …"); break; }
                    string name = Str(f, "method_name") is { Length: > 0 } m ? m : Str(f, "unmanaged_name");
                    Console.WriteLine($"      {Str(f, "filename")}!{(name.Length > 0 ? name : "?")} +{Str(f, "native_image_offset")}");
                }
            }
            var all = threads.EnumerateArray().ToList();
            foreach (var t in all.Where(t => Str(t, "crashed") is "true" or "True"))
            {
                Console.WriteLine($"  crashed thread {Str(t, "native_thread_id")} {Str(t, "managed_exception_type")}:");
                Frames(t, 60);
            }
            foreach (var t in all.Where(t => Str(t, "crashed") is not ("true" or "True")).Take(40))
            {
                Console.WriteLine($"  thread {Str(t, "native_thread_id")}:");
                Frames(t, 8);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException)
        {
            Console.WriteLine($"  crash report unreadable: {ex.Message}");
        }
    }

    private static int Param(NotaEngine e, int track, int device, string name)
    {
        for (int i = 0; i < e.PluginParamCount(track, device); i++)
            if (e.PluginParamName(track, device, i) == name) return i;
        throw new InvalidOperationException($"Render probe parameter missing: {name}");
    }

    private static NotaEngine Session(int catalog, int helpers, int work, bool inserts = false, bool routing = false, int tracks = 4)
    {
        var e = new NotaEngine { RenderThreads = helpers };
        e.RenderOffline(new float[Block * 2], Block, Rate);
        e.SetBpm(120);
        int group = routing ? e.AddGroupTrack() : -1;
        if (routing) e.AddReturnTrack();
        int previousTrack = -1;
        for (int i = 0; i < tracks; i++)
        {
            int t = inserts ? e.AddInstrumentTrack() : e.AddPluginInstrumentTrack(catalog);
            int device = inserts ? e.AddTrackEffectPlugin(t, catalog) : -1;
            e.WaitPluginLoads(60000); // plug-ins load after they are inserted (specs/113)
            e.SetTrackVolume(t, 0.2f);
            e.SetTrackPan(t, (i - 1.5f) / 4);
            int clip = e.AddMidiClip(t, 0, 16);
            e.SetClipNotes(t, clip, [new NotaNote(48 + i * 3, 0, 0.15, 0.8f),
                new NotaNote(60 + i, 0.2, 8, 0.7f)]);
            e.PluginParamSet(t, device, Param(e, t, device, "Work"), work / 4096f);
            if (routing)
            {
                e.SetTrackGroup(t, group); e.SetTrackSend(t, 0, 0.1f);
                int lane = e.AddPluginAutomationLane(t, device, e.PluginParamId(t, device, Param(e, t, device, "Gain")));
                e.SetAutomationPoints(t, lane, [new AutomationPoint(0, 0.3f), new AutomationPoint(1, 0.8f)]);
                if (inserts && previousTrack >= 0) e.SetDeviceSidechainSource(t, device, previousTrack);
            }
            previousTrack = t;
        }
        e.Seek(0); e.Play(); return e;
    }

    private static float[] Render(NotaEngine e, int blocks = 128, Action<int>? edit = null)
    {
        var all = new float[blocks * Block * 2]; var block = new float[Block * 2];
        for (int i = 0; i < blocks; i++)
        {
            edit?.Invoke(i);
            e.RenderOffline(block, Block);
            block.CopyTo(all, i * Block * 2);
        }
        return all;
    }

    private sealed record Measurement(double MedianMs, double P95Ms, double CallerMs,
        double WorkerMs, double DeadlinePercent, int Late, int Blocks);

    private static Measurement Measure(NotaEngine e, bool device, int blocks = 100, int block = Block, int warmup = 80)
    {
        var buffer = new float[block * 2];
        // Adaptive device scheduling must settle before measuring participation/latency.
        for (int i = 0; i < warmup; i++)
            if (device) e.RenderDeviceBlock(buffer, block); else e.RenderOffline(buffer, block);
        var samples = new double[blocks];
        double workerStart = e.RenderThreadsCpuSeconds;
        var wall = Stopwatch.StartNew();
        for (int i = 0; i < blocks; i++)
        {
            long before = Stopwatch.GetTimestamp();
            if (device) e.RenderDeviceBlock(buffer, block); else e.RenderOffline(buffer, block);
            samples[i] = Stopwatch.GetElapsedTime(before).TotalMilliseconds;
            if (buffer.Any(v => !float.IsFinite(v))) throw new InvalidOperationException("Reentrant/non-finite plugin render");
            if (device)
            {
                double due = (i + 1) * block * 1000.0 / Rate;
                double ahead = due - wall.Elapsed.TotalMilliseconds;
                if (ahead > 1) Thread.Sleep(TimeSpan.FromMilliseconds(ahead - 0.5));
                while (wall.Elapsed.TotalMilliseconds < due) Thread.SpinWait(25);
            }
        }
        double workerMs = (e.RenderThreadsCpuSeconds - workerStart) * 1000;
        double callerMs = samples.Sum(); int late = samples.Count(t => t > block * 1000.0 / Rate);
        Array.Sort(samples);
        return new(samples[blocks / 2], samples[(int)(blocks * 0.95)], callerMs, workerMs,
            callerMs / blocks / (block * 1000.0 / Rate) * 100, late, blocks);
    }

    public static IEnumerable<(bool Ok, string Label)> Run(bool automationOnly = false)
    {
        string scratch = Directory.CreateTempSubdirectory("nota-hosted-render-").FullName;
        NotaEngine.SetDataDir(scratch);
        try
        {
            string fixture = Path.Combine(NativeDir, "nota-render-probe_artefacts", "Release", "VST3");
            string worker = Path.Combine(NativeDir, OperatingSystem.IsWindows() ? "nota-scanworker.exe" : "nota-scanworker");
            if (!Directory.Exists(fixture)) throw new DirectoryNotFoundException("Build nota-render-probe_VST3 before hosted render tests.");
            NotaEngine.ScanPlugins(worker, fixture, true);
            int catalog = Enumerable.Range(0, NotaEngine.PluginCount)
                .First(i => NotaEngine.PluginDescription(i)?.StartsWith("Nota Render Probe |") == true);
            yield return (catalog >= 0, "real VST3 fixture scanned into isolated temporary catalog");

            // Keep the key down across graph publications. Each edit allocates a fresh
            // expression ID. The VST3 probe exposes the bend on member 2 as a DC offset.
            using (var livePitch = new NotaEngine { RenderThreads = 0 })
            {
                livePitch.RenderOffline(new float[Block * 2], Block, Rate);
                int track = livePitch.AddPluginInstrumentTrack(catalog);
                livePitch.WaitPluginLoads(60000);
                int clip = livePitch.AddMidiClip(track, 0, 8);
                NotaNote WithBend(float bend) => new NotaNote(57, 0, 8, 0.8f)
                {
                    ExprId = livePitch.CreateNoteExpression([
                        new NotaExprPoint(NoteExpressionDim.Bend, 0, bend),
                        new NotaExprPoint(NoteExpressionDim.BendRoute, 0, NoteBendRoute.Encode(0, 48))])
                };
                double Mean() => Render(livePitch, 32).Skip(Block * 32).Average();
                livePitch.SetClipNotes(track, clip, [WithBend(48)]);
                livePitch.Seek(0);
                livePitch.Play();
                double initial = Mean();
                livePitch.SetClipNotesLive(track, clip, [WithBend(-48)]);
                double preview = Mean();
                livePitch.SetClipNotes(track, clip, [WithBend(24)]);
                double committed = Mean();
                yield return (initial > 0.02 && preview < -0.02 && committed > 0.01 && committed < initial * 0.8,
                    $"VST3 live pitch follows expression replacements on a held member ({initial:F3}, {preview:F3}, {committed:F3})");
            }

            foreach (var result in AutomationChecks(catalog, scratch)) yield return result;
            if (automationOnly) yield break;
            foreach (var result in BufferChecks(catalog)) yield return result;

            foreach (bool inserts in new[] { false, true })
            {
                using var one = Session(catalog, 0, 32, inserts, routing: true);
                using var many = Session(catalog, 4, 32, inserts, routing: true);
                var a = Render(one); var b = Render(many);
                yield return (a.Any(v => Math.Abs(v) > 0.001) && a.All(float.IsFinite) && a.SequenceEqual(b),
                    $"VST3 {(inserts ? "inserts/sidechains" : "instruments")}: MIDI, automation, group/return output is sample-identical with helpers");
            }

            float[] Edited(int helpers)
            {
                using var e = Session(catalog, helpers, 32);
                var ids = Enumerable.Range(0, e.TrackCount).Select(i =>
                    e.TryGetTrackInfo(i, out var track) ? track.Id : -1).ToArray();
                int effect = e.AddTrackEffectPlugin(ids[0], catalog);
                e.WaitPluginLoads(60000);
                return Render(e, 80, i =>
                {
                    if (i == 8) e.SetDeviceBypassed(ids[0], effect, true);
                    if (i == 16) e.SetDeviceBypassed(ids[0], effect, false);
                    if (i == 24) e.RemoveDevice(ids[0], effect);
                    if (i == 32) { e.SetTrackInstrumentPlugin(ids[1], catalog); e.WaitPluginLoads(60000); }
                    if (i == 48) e.RemoveTrack(ids[2]);
                    if (i == 56 && !e.Undo()) throw new InvalidOperationException("Hosted remove undo failed");
                });
            }
            yield return (Edited(0).SequenceEqual(Edited(4)),
                "VST3 bypass, insert removal, instrument replacement and track undo preserve serial output");

            using (var effects = Session(catalog, 4, 1024, inserts: true))
            {
                var measured = Measure(effects, false, 40);
                yield return (measured.WorkerMs > 1, $"real VST3 insert adapters use helpers ({measured.WorkerMs:0.0} ms CPU)");
            }

            using (var inline = Session(catalog, 0, 1024))
            using (var parallel = Session(catalog, 4, 1024))
            {
                var serial = Measure(inline, false); var many = Measure(parallel, false);
                yield return (many.WorkerMs > 1, $"VST3 offline helpers participate ({many.WorkerMs:0.0} ms worker CPU)");
                yield return TimingBudget.Check(true, many.MedianMs < serial.MedianMs * 0.9,
                    $"four VST3 tracks: offline median {many.MedianMs:0.000} ms vs serial {serial.MedianMs:0.000} ms");
                yield return TimingBudget.Check(true, many.CallerMs + many.WorkerMs < serial.CallerMs * 3,
                    "VST3 parallel processing keeps total render CPU work bounded");
                Console.WriteLine("HOSTED_OFFLINE " + JsonSerializer.Serialize(new { serial, parallel = many }));
            }

            // The deadline probe is sized to this machine: one instance takes ~40 % of the callback
            // period alone, so four overload one thread (the pool must join) while each still fits
            // a lane. A fixed Work=2048 took ~77 % of the period on a slower machine; four of them
            // on every core at once run at the all-core clock, past the period, whatever the pool
            // does. Machines where 2048 is already that light keep it.
            double devicePeriodMs = Block * 1000.0 / Rate;
            int deviceWork;
            using (var cal = Session(catalog, 0, 2048, tracks: 1))
                deviceWork = Math.Clamp((int)(2048 * 0.4 * devicePeriodMs / Measure(cal, true, 40).MedianMs), 256, 2048);
            using (var inline = Session(catalog, 0, deviceWork))
            using (var parallel = Session(catalog, 4, deviceWork))
            {
                var serial = Measure(inline, true); var many = Measure(parallel, true);
                yield return (many.WorkerMs > 1, $"VST3 overloaded device helpers participate ({many.WorkerMs:0.0} ms worker CPU)");
                yield return TimingBudget.Check(true, many.MedianMs < serial.MedianMs * 0.9,
                    $"four VST3 tracks: device median {many.MedianMs:0.000} ms vs serial {serial.MedianMs:0.000} ms");
                // At the smallest Work a single instance may still not fit the period on a very
                // slow machine, where no helper count can save the deadline: the gate is skipped.
                bool oneInstanceFits;
                using (var cal = Session(catalog, 0, deviceWork, tracks: 1))
                    oneInstanceFits = Measure(cal, true, 40).MedianMs <= 0.6 * devicePeriodMs;
                yield return TimingBudget.Check(true, !oneInstanceFits || many.Late <= 1,
                    !oneInstanceFits
                        ? $"one VST3 probe render (Work {deviceWork}) takes over 60 % of a {devicePeriodMs:0.00} ms period on this machine; the late-block gate is skipped ({many.Late}/{many.Blocks} late with helpers)"
                        : $"four indivisible VST3 jobs (Work {deviceWork}): {many.Late}/{many.Blocks} device deadlines missed after warm-up (<= 1)");
                Console.WriteLine("HOSTED_DEVICE " + JsonSerializer.Serialize(new { serial, parallel = many }));
                if (Environment.GetEnvironmentVariable("NOTA_RENDER_REPORT") is { Length: > 0 } report)
                    File.WriteAllText(report, JsonSerializer.Serialize(new { serial, parallel = many }, new JsonSerializerOptions { WriteIndented = true }));
            }

            using (var light = Session(catalog, 4, 0))
            {
                var measured = Measure(light, true, 150);
                yield return (measured.WorkerMs < 15, $"light VST3 device workload leaves helpers parked ({measured.WorkerMs:0.0} ms CPU)");
            }

            using (var recovery = Session(catalog, 4, 2048))
            {
                var joined = Measure(recovery, true, 120, warmup: 40);
                for (int i = 0; i < recovery.TrackCount; i++)
                    if (recovery.TryGetTrackInfo(i, out var tr))
                        recovery.PluginParamSet(tr.Id, -1, Param(recovery, tr.Id, -1, "Work"), 0f);
                Measure(recovery, true, 320, block: 512, warmup: 0);
                var parked = Measure(recovery, true, 60, block: 512, warmup: 0);
                yield return (joined.WorkerMs > 1 && parked.WorkerMs < 15,
                    $"VST3 workload relief exits parallel mode and re-parks helpers ({joined.WorkerMs:0.0} ms -> {parked.WorkerMs:0.0} ms)");
            }

            using (var oneHeavy = Session(catalog, 0, 1024, tracks: 1))
            using (var fourHeavy = Session(catalog, 4, 1024))
            {
                var one = Measure(oneHeavy, true, block: 512);
                var four = Measure(fourHeavy, true, block: 512);
                yield return TimingBudget.Check(true, four.MedianMs <= one.MedianMs * 1.6,
                    $"512-frame large VST3 jobs reserve headroom: four {four.MedianMs:0.000} ms vs one {one.MedianMs:0.000} ms (<= 1.6x)");
                yield return TimingBudget.Check(true, four.CallerMs + four.WorkerMs <= one.CallerMs * 4 * 2,
                    "512-frame VST3 headroom keeps caller/worker work proxy bounded (<= 2x four serial tracks)");
                Console.WriteLine("HOSTED_HEADROOM " + JsonSerializer.Serialize(new { frames = 512, one, four }));
            }

            using (var rackSerial = new NotaEngine { RenderThreads = 0 })
            using (var rackParallel = new NotaEngine { RenderThreads = 4 })
            {
                static float[] RunHostedRack(NotaEngine rack, int cat, out double workerDelta)
                {
                    rack.RenderOffline(new float[Block * 2], Block, Rate);
                    int t = rack.AddInstrumentRackTrack();
                    rack.RackAddPluginInstrumentChain(t, cat);
                    rack.WaitPluginLoads(60000);
                    int clip = rack.AddMidiClip(t, 0, 16);
                    rack.SetClipNotes(t, clip, [new NotaNote(60, 0, 8, 0.8f)]);
                    rack.Play();
                    double cpu = rack.RenderThreadsCpuSeconds;
                    var outSamples = new float[64 * Block * 2];
                    var blk = new float[Block * 2];
                    for (int i = 0; i < 64; i++)
                    {
                        rack.RenderDeviceBlock(blk, Block);
                        blk.CopyTo(outSamples, i * Block * 2);
                    }
                    workerDelta = rack.RenderThreadsCpuSeconds - cpu;
                    return outSamples;
                }
                var a = RunHostedRack(rackSerial, catalog, out _);
                var b = RunHostedRack(rackParallel, catalog, out double rackWorkers);
                yield return (a.Any(v => Math.Abs(v) > 0.001) && a.SequenceEqual(b) && rackWorkers < 0.01,
                    "hosted instrument rack retains serial fallback and sample-identical device output");
            }

            foreach (var result in SleepGateChecks(catalog)) yield return result;

            foreach (var result in PlanarPluginChainChecks(catalog)) yield return result;

            using (var live = Session(catalog, 4, 32))
            {
                bool stop = false, finite = true;
                int rendered = 0;
                Exception? renderFailure = null;
                var render = new Thread(() =>
                {
                    try
                    {
                        var block = new float[Block * 2];
                        while (!Volatile.Read(ref stop))
                        {
                            live.RenderOffline(block, Block);
                            finite &= block.All(float.IsFinite);
                            Interlocked.Increment(ref rendered);
                        }
                    }
                    catch (Exception ex) { renderFailure = ex; }
                });
                render.Start();
                try
                {
                    for (int i = 0; i < 8; i++)
                    {
                        int added = live.AddPluginInstrumentTrack(catalog);
                        int clip = live.AddMidiClip(added, 0, 16);
                        live.SetClipNotes(added, clip, [new NotaNote(60, 0, 8, 0.8f)]);
                        Thread.Sleep(2);
                        live.RemoveTrack(added);
                    }
                }
                finally { Volatile.Write(ref stop, true); render.Join(); }
                yield return (rendered > 0 && finite && renderFailure is null,
                    $"VST3 graph additions/removals during worker renders stay finite and complete ({rendered} blocks)");
            }
            // Stage marker: a crash before this line is the engine's disposal, after it the exit.
            Console.WriteLine("  (render-pool child: live session disposed)");
        }
        finally { NotaEngine.SetDataDir(null); }
    }

    private static IEnumerable<(bool Ok, string Label)> SleepGateChecks(int catalog)
    {
        NotaEngine MakeIdleInstEngine(PluginSleepMode mode, int helpers = 0)
        {
            var e = new NotaEngine { RenderThreads = helpers };
            e.RenderOffline(new float[Block * 2], Block, Rate);
            e.SetBpm(120);
            int t = e.AddPluginInstrumentTrack(catalog);
            e.WaitPluginLoads(60000);
            e.SetTrackVolume(t, 0.5f);
            e.PluginParamSet(t, -1, Param(e, t, -1, "Work"), 1.0f);
            e.PluginParamSet(t, -1, Param(e, t, -1, "Gain"), 1.0f);
            e.SetPluginSleepMode(t, -1, mode);
            int c1 = e.AddMidiClip(t, 0.0, 0.15);
            e.SetClipNotes(t, c1, [new NotaNote(60, 0.0, 0.05, 0.9f)]);
            int c2 = e.AddMidiClip(t, 2.0, 0.5);
            e.SetClipNotes(t, c2, [new NotaNote(67, 0.0, 0.4, 0.9f)]);
            e.Seek(0);
            e.Play();
            return e;
        }

        // Measure Auto vs Never while silent past the 250 ms hangover (beat 0.2..1.9 = ~640 blocks @ 128 frames).
        static double MeasureQuietRegionMs(int cat, PluginSleepMode mode)
        {
            using var e = new NotaEngine { RenderThreads = 0 };
            e.RenderOffline(new float[Block * 2], Block, Rate);
            e.SetBpm(120);
            int t = e.AddPluginInstrumentTrack(cat);
            e.WaitPluginLoads(60000);
            e.PluginParamSet(t, -1, Param(e, t, -1, "Work"), 0.5f); // 2048 trig ops/sample
            e.SetPluginSleepMode(t, -1, mode);
            var buf = new float[Block * 2];
            for (int i = 0; i < 120; i++) e.RenderOffline(buf, Block); // settle past 250 ms
            long t0 = Stopwatch.GetTimestamp();
            for (int i = 0; i < 120; i++) e.RenderOffline(buf, Block);
            return Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        }

        double autoMs = MeasureQuietRegionMs(catalog, PluginSleepMode.Auto);
        double neverMs = MeasureQuietRegionMs(catalog, PluginSleepMode.Never);
        yield return (autoMs < neverMs * 0.2,
            $"VST3 PluginInstrument sleeps on silence vs Never ({autoMs:0.00} ms vs {neverMs:0.00} ms)");

        using (var a0 = MakeIdleInstEngine(PluginSleepMode.Auto, 0))
        using (var a4 = MakeIdleInstEngine(PluginSleepMode.Auto, 4))
        {
            const int blocks = 550; // > 1.46 s @ 128 frames: beat 0 hit -> >0.9s silence -> beat 2..2.5 wake (blocks 375..469)
            var r0 = Render(a0, blocks);
            var r4 = Render(a4, blocks);
            float quietPeak = r0.Skip(200 * Block * 2).Take(160 * Block * 2).Select(Math.Abs).Max();
            float wakePeak = r0.Skip(375 * Block * 2).Take(94 * Block * 2).Select(Math.Abs).Max();
            yield return (quietPeak == 0f && wakePeak > 0.005f && r0.SequenceEqual(r4) && r0.All(float.IsFinite),
                $"VST3 PluginInstrument sleeps on quiet gap (quiet={quietPeak:0.0000}) and wakes cleanly (wakePeak={wakePeak:0.000})");
        }

        // VST3 PluginEffect: settles on silence, wakes cleanly on sidechain and main audio input.
        using (var fxAuto = new NotaEngine { RenderThreads = 0 })
        using (var fxAutoMt = new NotaEngine { RenderThreads = 4 })
        {
            static float[] RenderFx(NotaEngine e, int cat, float gainDb = 0, float mix = 1, bool onMaster = false)
            {
                e.RenderOffline(new float[Block * 2], Block, Rate);
                e.SetBpm(120);
                int src = e.AddBassSynthTrack();
                int main = onMaster ? e.MasterTrackId : e.AddInstrumentTrack();
                int eff = e.AddTrackEffectPlugin(main, cat);
                e.WaitPluginLoads(60000);
                e.PluginParamSet(main, eff, Param(e, main, eff, "Work"), 0.0f);
                e.PluginParamSet(main, eff, Param(e, main, eff, "Gain"), 1.0f);
                e.SetDeviceSidechainSource(main, eff, src);
                e.SetDeviceSidechainGain(main, eff, gainDb);
                e.SetDeviceSidechainMix(main, eff, mix);
                int cSrc = e.AddMidiClip(src, 1.5, 0.5); // sidechain wakes sleeping PluginEffect at beat 1.5 (blocks 281..375)
                e.SetClipNotes(src, cSrc, [new NotaNote(48, 0.0, 0.4, 0.9f)]);
                e.Seek(0);
                e.Play();
                return Render(e, 450);
            }
            var f0 = RenderFx(fxAuto, catalog);
            var f4 = RenderFx(fxAutoMt, catalog);
            float quietPeak = f0.Skip(150 * Block * 2).Take(120 * Block * 2).Select(Math.Abs).Max();
            float scWakePeak = f0.Skip(281 * Block * 2).Take(94 * Block * 2).Select(Math.Abs).Max();
            yield return (quietPeak == 0f && scWakePeak > 0.001f && f0.SequenceEqual(f4) && f0.All(float.IsFinite),
                $"VST3 PluginEffect sleeps past hangover (quiet={quietPeak:0.0000}) and wakes on sidechain audio (peak={scWakePeak:0.000})");

            using var wetEngine = new NotaEngine { RenderThreads = 0 };
            using var quietEngine = new NotaEngine { RenderThreads = 0 };
            using var dryEngine = new NotaEngine { RenderThreads = 0 };
            var wet = RenderFx(wetEngine, catalog, onMaster: true);
            var quiet = RenderFx(quietEngine, catalog, -6, 1, onMaster: true);
            var dry = RenderFx(dryEngine, catalog, 0, 0, onMaster: true);
            float wetContribution = wet.Zip(dry, (w, d) => Math.Abs(w - d)).Max();
            float quietContribution = quiet.Zip(dry, (q, d) => Math.Abs(q - d)).Max();
            float expectedRatio = MathF.Pow(10, -6f / 20);
            yield return (wetContribution > 0.001f && Math.Abs(quietContribution / wetContribution - expectedRatio) < 0.002f,
                $"VST3 PluginEffect uses graph-owned sidechain gain and dry/wet (0 dB={wetContribution:F4}, -6 dB={quietContribution:F4})");
        }

        float RenderRackMix(float mix)
        {
            using var e = new NotaEngine { RenderThreads = 0 };
            e.RenderOffline(new float[Block * 2], Block, Rate);
            int source = e.AddBassSynthTrack();
            int clip = e.AddMidiClip(source, 0, 1);
            e.SetClipNotes(source, clip, [new NotaNote(48, 0, 0.8, 0.9f)]);
            int master = e.MasterTrackId;
            int rack = e.AddBuiltinDevice(master, 5);
            while (e.RackDevChainCount(master, rack) > 0) e.RackDevRemoveChain(master, rack, 0);
            int chain = e.RackDevAddChain(master, rack, -1);
            e.RackDevSetDryWet(master, rack, 1);
            int child = e.RackDevAddPluginChainDevice(master, rack, chain, catalog);
            int result = e.RackChainSetSidechain(master, rack, chain, child, new NestedSidechain(-1, false, 0, mix));
            if (result != 0) return float.NaN;
            e.WaitPluginLoads(60000);
            e.Seek(0);
            e.Play();
            return Render(e).Max(Math.Abs);
        }

        float rackDry = RenderRackMix(0);
        float rackWet = RenderRackMix(1);
        yield return (rackDry > 0.001f && Math.Abs(rackWet / rackDry - 0.5f) < 0.002f,
            $"VST3 loaded inside a Master rack honors dry/wet without a key (dry={rackDry:F4}, wet={rackWet:F4})");

        int edCode = NotaEngine.PluginEditorSleepSelfTest(catalog);
        yield return (edCode == 0,
            $"VST3 open editor keeps PluginInstrument, Audio/Muted/Group PluginEffect, Hybrid Auto, and Racks awake (code={edCode})");
    }

    private enum AutomationTargetDevice { Instrument, InstrumentRack, Insert, PlanarSidechain, Master, EffectRack }

    private static IEnumerable<(bool Ok, string Label)> AutomationChecks(int catalog, string scratch)
    {
        string path = Path.Combine(scratch, "automation-source.wav");
        string key = Path.Combine(scratch, "automation-key.wav");
        WavWriter.WriteStereo(path, 2, Rate, _ => (.2, .14));
        WavWriter.WriteStereo(key, 2, Rate, i => (.2 * Math.Sin(.081 * i), .14 * Math.Cos(.023 * i)));
        const int stepFrame = 4709;
        const double stepBeat = stepFrame / 24000.0;
        var points = new[]
        {
            new AutomationPoint(0, .2f),
            new AutomationPoint(stepBeat, .2f),
            new AutomationPoint(stepBeat, .8f, .4f),
            new AutomationPoint(1.2, .45f),
        };
        string? gainId = null;
        NotaEngine Make(AutomationTargetDevice target, out int track, bool mapped = false, bool sidechain = true)
        {
            var e = new NotaEngine { RenderThreads = 0 };
            e.SetBpm(120);
            int lane;
            if (target is AutomationTargetDevice.Instrument or AutomationTargetDevice.InstrumentRack)
            {
                if (target == AutomationTargetDevice.InstrumentRack)
                {
                    int rackTrack = e.AddInstrumentRackTrack();
                    track = rackTrack;
                    int chain = e.RackAddPluginInstrumentChain(rackTrack, catalog);
                    e.WaitPluginLoads(60000);
                    int clip = e.AddMidiClip(rackTrack, 0, 4);
                    e.SetClipNotes(rackTrack, clip, new[]
                    {
                        new NotaNote(69, 319 / 24000.0, .2, .8f),
                        new NotaNote(61, .34, .6, .7f),
                    });
                    int gainIdx = Enumerable.Range(0, e.RackChainInstrumentParamCount(rackTrack, chain))
                        .First(i => e.RackChainInstrumentParamName(rackTrack, chain, i) == "Gain");
                    gainId = e.RackChainInstrumentParamId(rackTrack, chain, gainIdx);
                    lane = e.AddNestedAutomationLane(rackTrack, AutomationTarget.PluginParam, -1, chain, -1, gainIdx, gainId);
                }
                else
                {
                    track = e.AddPluginInstrumentTrack(catalog);
                    e.WaitPluginLoads(60000);
                    int clip = e.AddMidiClip(track, 0, 4);
                    e.SetClipNotes(track, clip, new[]
                    {
                        new NotaNote(69, 319 / 24000.0, .2, .8f),
                        new NotaNote(61, .34, .6, .7f),
                    });
                    gainId = e.PluginParamId(track, -1, Param(e, track, -1, "Gain"));
                    lane = e.AddPluginAutomationLane(track, -1, gainId);
                }
            }
            else
            {
                int source = e.AddAudioTrack();
                e.AddAudioClip(source, path, 0);
                track = target == AutomationTargetDevice.Master ? e.MasterTrackId : source;
                if (target == AutomationTargetDevice.EffectRack)
                {
                    int rack = e.AddBuiltinDevice(track, 5);
                    int child = e.RackDevAddPluginChainDevice(track, rack, 0, catalog);
                    e.WaitPluginLoads(60000);
                    lane = e.AddNestedAutomationLane(track, AutomationTarget.PluginParam, rack, 0, child, -1,
                        gainId ?? throw new InvalidOperationException("VST3 Gain parameter ID was not resolved"));
                }
                else
                {
                    int fx = e.AddTrackEffectPlugin(track, catalog);
                    e.WaitPluginLoads(60000);
                    lane = e.AddPluginAutomationLane(track, fx, e.PluginParamId(track, fx, Param(e, track, fx, "Gain")));
                    if (target == AutomationTargetDevice.PlanarSidechain)
                    {
                        int keyTrack = e.AddAudioTrack();
                        e.AddAudioClip(keyTrack, key, 0);
                        if (sidechain) e.SetDeviceSidechainSource(track, fx, keyTrack);
                        int second = e.AddTrackEffectPlugin(track, catalog);
                        e.WaitPluginLoads(60000);
                        e.PluginParamSet(track, second, Param(e, track, second, "Gain"), 1);
                    }
                }
            }
            e.SetAutomationPoints(track, lane, points);
            if (mapped) e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(1, 150)]);
            e.RenderOffline(new float[128], 64, Rate);
            if (mapped) e.Seek(.33);
            e.Play();
            return e;
        }

        static float[] Capture(NotaEngine e, int block, bool offline)
        {
            const int frames = 32768;
            var samples = new float[frames * 2];
            var buffer = new float[block * 2];
            for (int off = 0; off < frames; off += block)
            {
                int n = Math.Min(block, frames - off);
                if (offline) e.RenderOffline(buffer, n);
                else e.RenderDeviceBlock(buffer, n);
                Array.Copy(buffer, 0, samples, 2 * off, 2 * n);
            }
            return samples;
        }
        static double PeakDifference(float[] a, float[] b)
            => a.Zip(b, (x, y) => Math.Abs((double)x - y)).Max();

        foreach (bool instrument in new[] { true, false })
        {
            float[] CaptureProbe(int block, bool offline, bool encodeCallSize)
            {
                using var engine = new NotaEngine { RenderThreads = 0 };
                int track = instrument ? engine.AddPluginInstrumentTrack(catalog) : engine.AddAudioTrack();
                int device = instrument ? -1 : engine.AddTrackEffectPlugin(track, catalog);
                engine.WaitPluginLoads(60000);
                if (instrument)
                {
                    int clip = engine.AddMidiClip(track, 0, 2);
                    engine.SetClipNotes(track, clip, [new NotaNote(69, 319 / 24000.0, .2, .8f)]);
                }
                else engine.AddAudioClip(track, path, 0);
                engine.PluginParamSet(track, device, Param(engine, track, device, "Partition signal"), encodeCallSize ? 1 : 0);
                engine.RenderOffline(new float[128], 64, Rate);
                engine.Play();
                return Capture(engine, block, offline);
            }
            var reference = CaptureProbe(64, false, true);
            var control = CaptureProbe(64, false, false);
            var odd = CaptureProbe(509, false, true);
            var bounce = CaptureProbe(8192, true, true);
            double oddDelta = PeakDifference(reference, odd), bounceDelta = PeakDifference(reference, bounce);
            yield return (PeakDifference(reference, control) > 1e-5 && oddDelta == 0 && bounceDelta == 0,
                $"Partition-sensitive VST3 {(instrument ? "instrument" : "insert")} receives consistent calls (PCM deltas {oddDelta:E2}, {bounceDelta:E2})");
        }

        foreach (var target in Enum.GetValues<AutomationTargetDevice>())
        {
            using var live = Make(target, out _);
            using var export = Make(target, out int exportTrack);
            float[] a = Capture(live, 509, offline: false);
            float[] b = Capture(export, 8192, offline: true);
            double delta = PeakDifference(a, b);
            yield return (delta < 2e-6 && a.Any(x => Math.Abs(x) > .005f),
                $"VST3 {target} gain automation matches playback and export (peak difference {delta:E2})");
            if (target == AutomationTargetDevice.Insert)
            {
                int heardAt = stepFrame + export.TrackLatencySamples(exportTrack);
                float ratio = b[2 * heardAt] / b[2 * (heardAt - 1)];
                yield return (Math.Abs(ratio - 4f) < .001f,
                    $"VST3 gain step at {stepFrame} reaches the output at its compensated sample {heardAt} (ratio {ratio:F3})");
            }
            if (target == AutomationTargetDevice.PlanarSidechain)
            {
                using var unlinked = Make(target, out _, sidechain: false);
                double sidechainSignal = PeakDifference(b, Capture(unlinked, 8192, offline: true));
                yield return (sidechainSignal > .005, $"VST3 planar automation fixture has an audible sidechain ({sidechainSignal:E2})");
            }
            if (target is AutomationTargetDevice.Instrument or AutomationTargetDevice.InstrumentRack or AutomationTargetDevice.EffectRack)
            {
                using var frozen = Make(target, out int track);
                bool froze = new TrackFreezer().Freeze(frozen, track, 4, restoreLoop: false, restoreMetronome: false);
                frozen.Play();
                double freezeDelta = PeakDifference(a, Capture(frozen, 251, offline: false));
                yield return (froze && freezeDelta < 2e-6,
                    $"VST3 {target} gain automation matches Freeze (peak difference {freezeDelta:E2})");
            }
        }

        using var mappedLive = Make(AutomationTargetDevice.Insert, out _, mapped: true);
        using var mappedExport = Make(AutomationTargetDevice.Insert, out _, mapped: true);
        double mappedDelta = PeakDifference(Capture(mappedLive, 509, offline: false), Capture(mappedExport, 8192, offline: true));
        yield return (mappedDelta < 2e-6, $"VST3 gain automation follows the tempo map after a seek ({mappedDelta:E2})");

        static NotaEngine MakeRackSidechainMacro(int cat, string mainWav, string keyWav, bool enableSidechain)
        {
            var e = new NotaEngine { RenderThreads = 0 };
            e.SetBpm(120);
            int track = e.AddAudioTrack();
            e.AddAudioClip(track, mainWav, 0);
            int keyTrack = e.AddAudioTrack();
            e.AddAudioClip(keyTrack, keyWav, 0);
            int rack = e.AddBuiltinDevice(track, 5); // EffectRack
            int fx = e.RackDevAddPluginChainDevice(track, rack, 0, cat);
            int util = e.RackDevAddChainDevice(track, rack, 0, 4); // Utility
            e.WaitPluginLoads(60000);
            if (enableSidechain) e.RackChainSetSidechain(track, rack, 0, fx, new NestedSidechain(keyTrack, false, 0f, 1f));
            e.RackDevAddMacroMapping(track, rack, 0, 0, util, 0, -24f, 0f);
            int macroLane = e.AddPluginAutomationLane(track, rack, e.PluginParamId(track, rack, 0));
            e.SetAutomationPoints(track, macroLane, new[]
            {
                new AutomationPoint(0, 0f, 0.3f),
                new AutomationPoint(0.37, 0.8f),
                new AutomationPoint(1.2, 0.2f),
            });
            e.RenderOffline(new float[128], 64, Rate);
            e.Play();
            return e;
        }
        using var rackScLive = MakeRackSidechainMacro(catalog, path, key, enableSidechain: true);
        using var rackScExport = MakeRackSidechainMacro(catalog, path, key, enableSidechain: true);
        using var rackScMuted = MakeRackSidechainMacro(catalog, path, key, enableSidechain: false);
        float[] rackScLivePcm = Capture(rackScLive, 509, offline: false);
        float[] rackScExportPcm = Capture(rackScExport, 8192, offline: true);
        float[] rackScMutedPcm = Capture(rackScMuted, 509, offline: false);
        double rackScErr = PeakDifference(rackScLivePcm, rackScExportPcm);
        double rackScAudible = PeakDifference(rackScLivePcm, rackScMutedPcm);
        yield return (rackScErr < 2e-6 && rackScAudible > 1e-3,
            $"VST3 EffectRack with automated macro keeps sidechain key and matches export (err={rackScErr:E2}, key={rackScAudible:E2})");

        foreach (var item in OfflineRenderModeChecks(catalog, scratch)) yield return item;
        foreach (var item in OfflineRestoreChecks(catalog, scratch)) yield return item;
    }

    // Mean of the left channel over a window: once its DC offset is gone a sustained note reads
    // ~0, while a plug-in left in offline mode adds the probe's 0.25 marker to every sample.
    private static float MeanChannel(float[] interleaved, int startFrame, int count)
    {
        double sum = 0;
        int end = Math.Min(interleaved.Length / 2, startFrame + count);
        int n = Math.Max(1, end - startFrame);
        for (int f = startFrame; f < end; f++) sum += interleaved[f * 2];
        return (float)(sum / n);
    }

    // Plays two device blocks through the graph and returns the left-channel mean.
    private static float MeasureRealtimeOffset(NotaEngine e)
    {
        e.Seek(0);
        e.Play();
        var buf = new float[512 * 2];
        e.RenderDeviceBlock(buf, 512);
        e.RenderDeviceBlock(buf, 512);
        e.StopTransport();
        return MeanChannel(buf, 128, 384);
    }

    private static IEnumerable<(bool Ok, string Label)> OfflineRenderModeChecks(int catalog, string scratch)
    {
        static float[] ReadFloat32Wav(string wavPath)
        {
            byte[] bytes = File.ReadAllBytes(wavPath);
            int pos = 12;
            while (pos + 8 <= bytes.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(bytes, pos, 4);
                int size = BitConverter.ToInt32(bytes, pos + 4);
                pos += 8;
                if (id == "data" && size > 0 && pos + size <= bytes.Length)
                {
                    var samples = new float[size / 4];
                    Buffer.BlockCopy(bytes, pos, samples, 0, size);
                    return samples;
                }
                pos += size + (size & 1);
            }
            return [];
        }

        static float AcPeak(float[] interleaved, int startFrame, int count)
        {
            float mean = MeanChannel(interleaved, startFrame, count);
            float peak = 0;
            int end = Math.Min(interleaved.Length / 2, startFrame + count);
            for (int f = startFrame; f < end; f++) peak = Math.Max(peak, Math.Abs(interleaved[f * 2] - mean));
            return peak;
        }

        // Center-panned tracks apply the -3 dB equal-power pan law (1/sqrt(2)); master sits post-pan.
        const float expectedMaster = 0.25f;
        float expectedTrack = 0.25f / MathF.Sqrt(2f);

        // 1) Instrument: ExportMaster (same SR & changed SR), ExportStems, TrackFreezer.Freeze, and BounceRange.
        using (var e = new NotaEngine { RenderThreads = 0 })
        {
            e.SetBpm(120);
            int track = e.AddPluginInstrumentTrack(catalog);
            e.WaitPluginLoads(60000);
            e.SetTrackVolume(track, 1.0f);
            e.PluginParamSet(track, -1, Param(e, track, -1, "Gain"), 1.0f);
            e.PluginParamSet(track, -1, Param(e, track, -1, "Offline signal"), 1.0f);
            int clip = e.AddMidiClip(track, 0, 4);
            e.SetClipNotes(track, clip, [new NotaNote(69, 0.0, 3.5, 0.8f)]);
            e.RenderOffline(new float[512 * 2], 512, Rate);

            float rtBefore = MeasureRealtimeOffset(e);

            // ExportMaster at 48 kHz (4 beats = 96,000 frames > 11 x 8192 chunks).
            string masterWav = Path.Combine(scratch, "offline-master.wav");
            new AudioExporter().ExportMaster(e, new ExportRequest(masterWav, 4.0, 120.0, Rate, WavBitDepth.Float32,
                RestoreLoop: false, RestoreMetronome: false));
            float[] masterPcm = ReadFloat32Wav(masterWav);
            float offlineMean = MeanChannel(masterPcm, 1024, 4096);
            float lateChunkMean = MeanChannel(masterPcm, 40000, 4096);
            float earlyTone = AcPeak(masterPcm, 1024, 2048);
            float lateTone = AcPeak(masterPcm, 40000, 2048);
            float rtAfter = MeasureRealtimeOffset(e);
            yield return (Math.Abs(rtBefore) < 0.01f
                          && Math.Abs(offlineMean - expectedTrack) < 0.015f && Math.Abs(lateChunkMean - expectedTrack) < 0.015f
                          && earlyTone > 0.01f && lateTone > 0.01f
                          && Math.Abs(rtAfter) < 0.01f,
                $"VST3 ExportMaster enables kOffline without breaking sustained notes and restores realtime (rt={rtBefore:F3}, off={offlineMean:F3}/{lateChunkMean:F3}, tone={earlyTone:F3}/{lateTone:F3}, after={rtAfter:F3})");

            // ExportMaster with sample-rate change (48 kHz -> 44.1 kHz).
            string srWav = Path.Combine(scratch, "offline-master-44k.wav");
            new AudioExporter().ExportMaster(e, new ExportRequest(srWav, 1.0, 120.0, 44100, WavBitDepth.Float32,
                RestoreLoop: false, RestoreMetronome: false));
            float[] srPcm = ReadFloat32Wav(srWav);
            float srOffMean = MeanChannel(srPcm, 1024, 2048);
            float srRtAfter = MeasureRealtimeOffset(e);
            yield return (Math.Abs(srOffMean - expectedTrack) < 0.015f && Math.Abs(srRtAfter) < 0.01f,
                $"VST3 ExportMaster across sample-rate change enables kOffline and restores realtime (off={srOffMean:F3}, after={srRtAfter:F3})");

            // ExportStems enables kOffline and restores realtime.
            string stemDir = Path.Combine(scratch, "offline-stems");
            int stemCount = new AudioExporter().ExportStems(e, new ExportRequest(stemDir, 1.0, 120.0, Rate, WavBitDepth.Float32,
                RestoreLoop: false, RestoreMetronome: false));
            string? stemFile = Directory.Exists(stemDir) ? Directory.GetFiles(stemDir, "*.wav").FirstOrDefault() : null;
            float stemOffMean = stemFile is not null ? MeanChannel(ReadFloat32Wav(stemFile), 1024, 2048) : 0f;
            float stemRtAfter = MeasureRealtimeOffset(e);
            yield return (stemCount == 1 && Math.Abs(stemOffMean - expectedTrack) < 0.015f && Math.Abs(stemRtAfter) < 0.01f,
                $"VST3 ExportStems enables kOffline and restores realtime (stems={stemCount}, off={stemOffMean:F3}, after={stemRtAfter:F3})");

            // TrackFreezer.Freeze enables kOffline during capture and restores realtime afterwards.
            bool froze = new TrackFreezer().Freeze(e, track, 2.0, restoreLoop: false, restoreMetronome: false);
            e.Seek(0);
            e.Play();
            var frozenBuf = new float[2048 * 2];
            e.RenderDeviceBlock(frozenBuf, 2048);
            e.StopTransport();
            float frozenMean = MeanChannel(frozenBuf, 256, 1024);
            e.UnfreezeTrack(track);
            float unfreezeRt = MeasureRealtimeOffset(e);
            yield return (froze && Math.Abs(frozenMean - expectedTrack) < 0.015f && Math.Abs(unfreezeRt) < 0.01f,
                $"VST3 TrackFreezer.Freeze enables kOffline during capture and restores realtime (frozen={frozenMean:F3}, after={unfreezeRt:F3})");

            // TrackFreezer.BounceRange captures pre-fader (unity gain) in kOffline mode and restores realtime.
            float[]? bounced = new TrackFreezer().BounceRange(e, track, 0.0, 1.0, restoreLoop: false, restoreMetronome: false);
            float bounceMean = bounced is not null ? MeanChannel(bounced, 256, 1024) : 0f;
            float bounceRtAfter = MeasureRealtimeOffset(e);
            yield return (bounced is not null && Math.Abs(bounceMean - expectedMaster) < 0.015f && Math.Abs(bounceRtAfter) < 0.01f,
                $"VST3 TrackFreezer.BounceRange enables kOffline during capture and restores realtime (bounced={bounceMean:F3}, after={bounceRtAfter:F3})");
        }

        // 2) Insert effect, Master effect, and Instrument Rack child plugin all receive kOffline and restore realtime.
        foreach (string kind in new[] { "insert", "master", "rack" })
        {
            using var e = new NotaEngine { RenderThreads = 0 };
            e.SetBpm(120);
            int targetTrack;
            int targetDev;
            if (kind == "rack")
            {
                targetTrack = e.AddInstrumentRackTrack();
                int chain = e.RackAddPluginInstrumentChain(targetTrack, catalog);
                e.WaitPluginLoads(60000);
                e.SetTrackVolume(targetTrack, 1.0f);
                int offParam = Enumerable.Range(0, e.RackChainInstrumentParamCount(targetTrack, chain))
                    .First(i => e.RackChainInstrumentParamName(targetTrack, chain, i) == "Offline signal");
                e.RackChainInstrumentParamSet(targetTrack, chain, offParam, 1.0f);
                int clip = e.AddMidiClip(targetTrack, 0, 2);
                e.SetClipNotes(targetTrack, clip, [new NotaNote(69, 0.0, 1.5, 0.8f)]);
            }
            else
            {
                int src = e.AddAudioTrack();
                e.SetTrackVolume(src, 1.0f);
                targetTrack = kind == "master" ? e.MasterTrackId : src;
                targetDev = e.AddTrackEffectPlugin(targetTrack, catalog);
                e.WaitPluginLoads(60000);
                e.PluginParamSet(targetTrack, targetDev, Param(e, targetTrack, targetDev, "Gain"), 1.0f);
                e.PluginParamSet(targetTrack, targetDev, Param(e, targetTrack, targetDev, "Offline signal"), 1.0f);
                string toneWav = Path.Combine(scratch, $"offline-src-{kind}.wav");
                WavWriter.WriteStereo(toneWav, 1.0, Rate, i => (0.01 * Math.Sin(i * 0.05), 0.01 * Math.Sin(i * 0.05)));
                e.AddAudioClip(src, toneWav, 0);
            }
            e.RenderOffline(new float[512 * 2], 512, Rate);

            float rtBefore = MeasureRealtimeOffset(e);
            string wavPath = Path.Combine(scratch, $"offline-{kind}.wav");
            new AudioExporter().ExportMaster(e, new ExportRequest(wavPath, 1.0, 120.0, Rate, WavBitDepth.Float32,
                RestoreLoop: false, RestoreMetronome: false));
            float offMean = MeanChannel(ReadFloat32Wav(wavPath), 1024, 2048);
            float rtAfter = MeasureRealtimeOffset(e);
            float expected = kind == "master" ? expectedMaster : expectedTrack;
            yield return (Math.Abs(rtBefore) < 0.01f && Math.Abs(offMean - expected) < 0.015f && Math.Abs(rtAfter) < 0.01f,
                $"VST3 {kind} plug-in receives kOffline during export and restores realtime (rt={rtBefore:F3}, off={offMean:F3}, after={rtAfter:F3})");
        }
    }

    // Restore paths the checks above cannot reach, because every engine there was never started:
    // a live engine that must come back in realtime, a device that fails to reopen, and a render
    // that throws while a capture is armed.
    private static IEnumerable<(bool Ok, string Label)> OfflineRestoreChecks(int catalog, string scratch)
    {
        static (NotaEngine Engine, int Track) Probe(int cat)
        {
            var e = new NotaEngine { RenderThreads = 0 };
            e.SetBpm(120);
            int track = e.AddPluginInstrumentTrack(cat);
            e.WaitPluginLoads(60000);
            e.SetTrackVolume(track, 1.0f);
            e.PluginParamSet(track, -1, Param(e, track, -1, "Gain"), 1.0f);
            e.PluginParamSet(track, -1, Param(e, track, -1, "Offline signal"), 1.0f);
            int clip = e.AddMidiClip(track, 0, 4);
            e.SetClipNotes(track, clip, [new NotaNote(69, 0.0, 3.5, 0.8f)]);
            return (e, track);
        }

        // A device (or miniaudio's silent stand-in) is required to exercise the restart itself.
        static bool TryStart(NotaEngine e)
        {
            try { e.Start(); return e.IsRunning; }
            catch (NotaEngineException) { return false; }
        }

        // 1) Live engine: the export stops it, renders offline, and Start() must resume realtime.
        var (live, _) = Probe(catalog);
        using (live)
        {
            if (!TryStart(live))
            {
                yield return (false, "VST3 live ExportMaster resumes realtime mode (the engine did not start, so the live path is unverified)");
            }
            else
            {
                var (engine, faults) = RestoreFaultEngine.Wrap(live);
                string wav = Path.Combine(scratch, "restore-live.wav");
                bool exported = true;
                try
                {
                    new AudioExporter().ExportMaster(engine, new ExportRequest(wav, 1.0, 120.0, Rate,
                        WavBitDepth.Float32, RestoreLoop: false, RestoreMetronome: false));
                }
                catch (Exception) { exported = false; }
                bool resumed = live.IsRunning; // Start() reopened a device
                live.Stop();                   // measure with no audio thread running
                float rt = MeasureRealtimeOffset(live);
                yield return (exported && faults.StartCalls == 1 && resumed && Math.Abs(rt) < 0.01f,
                    $"VST3 live ExportMaster resumes realtime mode (start={faults.StartCalls}, resumed={resumed}, rt={rt:F3})");
            }
        }

        // 2) A restart that fails: the finally still has to clear offline mode.
        var (restarted, restartTrack) = Probe(catalog);
        using (restarted)
        {
            if (!TryStart(restarted))
            {
                yield return (false, "VST3 failed restart after Freeze still leaves realtime mode (the engine did not start, so the live path is unverified)");
            }
            else
            {
                var (engine, faults) = RestoreFaultEngine.Wrap(restarted,
                    startFault: new InvalidOperationException("simulated device restart failure"));
                bool threw = false;
                try
                {
                    new TrackFreezer().Freeze(engine, restartTrack, 2.0, restoreLoop: false, restoreMetronome: false);
                }
                catch (InvalidOperationException) { threw = true; }
                // Freeze committed before the restart failed, and the frozen clip holds the
                // captured offline signal: unfreeze so the block measures the plug-in itself.
                restarted.UnfreezeTrack(restartTrack);
                bool stopped = !restarted.IsRunning;
                float rt = MeasureRealtimeOffset(restarted);
                yield return (threw && faults.StartCalls == 1 && stopped && Math.Abs(rt) < 0.01f,
                    $"VST3 failed restart after Freeze still leaves realtime mode (start={faults.StartCalls}, threw={threw}, rt={rt:F3})");
            }
        }

        // 3) A render that throws mid-capture: the freeze is cancelled and offline mode cleared.
        var (captured, captureTrack) = Probe(catalog);
        using (captured)
        {
            var (engine, faults) = RestoreFaultEngine.Wrap(captured, renderFaultAt: 0);
            bool threw = false;
            try
            {
                new TrackFreezer().BounceRange(engine, captureTrack, 0.0, 1.0, restoreLoop: false, restoreMetronome: false);
            }
            catch (IOException) { threw = true; }
            float rt = MeasureRealtimeOffset(captured);
            yield return (threw && faults.RenderCalls == 1 && Math.Abs(rt) < 0.01f,
                $"VST3 render failure during BounceRange cancels the capture and leaves realtime mode (renders={faults.RenderCalls}, threw={threw}, rt={rt:F3})");
        }
    }

    // Passes every call through to the real engine except the two the restore checks fault.
    private class RestoreFaultEngine : DispatchProxy
    {
        private IAudioEngine _inner = null!;
        private Exception? _startFault;
        private int _renderFaultAt = -1;

        public int StartCalls { get; private set; }
        public int RenderCalls { get; private set; }

        public static (IAudioEngine Engine, RestoreFaultEngine Faults) Wrap(IAudioEngine inner,
            Exception? startFault = null, int renderFaultAt = -1)
        {
            var engine = Create<IAudioEngine, RestoreFaultEngine>();
            var faults = (RestoreFaultEngine)(object)engine;
            faults._inner = inner;
            faults._startFault = startFault;
            faults._renderFaultAt = renderFaultAt;
            return (engine, faults);
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(method);
            switch (method.Name)
            {
                case "Start":
                    StartCalls++;
                    if (_startFault is not null) throw _startFault;
                    break;
                case "RenderOffline":
                    if (RenderCalls++ == _renderFaultAt) throw new IOException("simulated render failure");
                    break;
            }
            try
            {
                return method.Invoke(_inner, args);
            }
            catch (TargetInvocationException ex) when (ex.InnerException is not null)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }
    }

    private static IEnumerable<(bool Ok, string Label)> BufferChecks(int catalog)
    {
        foreach (bool inserts in new[] { false, true })
        {
            using var smallEngine = Session(catalog, 0, 0, inserts);
            using var largeEngine = Session(catalog, 0, 0, inserts);
            foreach (var eng in new[] { smallEngine, largeEngine })
            {
                for (int i = 0; i < eng.TrackCount; i++)
                {
                    if (!eng.TryGetTrackInfo(i, out var tr)) continue;
                    eng.SetPluginSleepMode(tr.Id, -1, PluginSleepMode.Never);
                    if (inserts) eng.SetPluginSleepMode(tr.Id, 0, PluginSleepMode.Never);
                }
            }
            smallEngine.StopTransport(); largeEngine.StopTransport();
            bool clean = true;
            foreach (int frames in new[] { 128, 16, 8192, 64, 1024, 16384, 128 })
            {
                var samples = new float[frames * 2];
                smallEngine.RenderOffline(samples, frames);
                clean &= samples.All(v => float.IsFinite(v) && Math.Abs(v) < 1e-7);
            }
            string adapter = inserts ? "insert" : "instrument";
            yield return (clean, $"VST3 {adapter}: changing callback sizes leave no stale main/sidechain input");
            var small = Measure(smallEngine, false, 400);
            var large = Measure(largeEngine, false, 40, block: 8192, warmup: 8);
            yield return TimingBudget.Check(true, small.MedianMs * 32 < large.MedianMs,
                $"56-channel VST3 {adapter}: 128-frame cost {small.MedianMs:0.0000} ms scales below 1/32 of 8192-frame cost {large.MedianMs:0.0000} ms");
            Console.WriteLine("HOSTED_BUFFER " + JsonSerializer.Serialize(new { adapter, channels = 56, small, large }));
        }
    }

    private static IEnumerable<(bool Ok, string Label)> PlanarPluginChainChecks(int catalog)
    {
        static (float[] Pcm, double WorkerMs) RenderPlanarChain(int cat, int threads)
        {
            using var e = new NotaEngine { RenderThreads = threads };
            e.RenderOffline(new float[Block * 2], Block, Rate);
            e.SetBpm(120);
            for (int t = 0; t < 4; t++)
            {
                int tr = e.AddVoltSynthTrack();
                e.SetTrackVolume(tr, 0.2f);
                for (int k = 0; k < 4; k++)
                {
                    int fx = e.AddTrackEffectPlugin(tr, cat);
                    e.WaitPluginLoads(60000);
                    e.PluginParamSet(tr, fx, Param(e, tr, fx, "Work"), 0.02f);
                    e.PluginParamSet(tr, fx, Param(e, tr, fx, "Gain"), 1.0f);
                }
                int clip = e.AddMidiClip(tr, 0, 8);
                e.SetClipNotes(tr, clip, [new NotaNote(48 + t * 2, 0, 2, 0.8f), new NotaNote(60 + t, 0.5, 2, 0.7f)]);
            }
            e.Seek(0);
            e.Play();
            double cpu0 = e.RenderThreadsCpuSeconds;
            // Long enough for the helpers' CPU clock to tick: Windows counts thread time in
            // ~15.6 ms quanta, and 48 light blocks of helper work could read as 0.
            var pcm = Render(e, 384);
            return (pcm, (e.RenderThreadsCpuSeconds - cpu0) * 1000.0);
        }

        var c0 = RenderPlanarChain(catalog, 0);
        var c4 = RenderPlanarChain(catalog, 4);
        bool ok = c0.Pcm.Any(v => Math.Abs(v) > 0.001f) && c0.Pcm.All(float.IsFinite) && c0.Pcm.SequenceEqual(c4.Pcm) && c4.WorkerMs > 0.0;
        yield return (ok, $"VST3 contiguous 4-plugin planar chain: 0 vs 4 threads sample-identical (worker={c4.WorkerMs:0.0} ms)");
    }

    public static IEnumerable<(bool Ok, string Label)> RunAuMacOs()
    {
        if (!OperatingSystem.IsMacOS()) yield break;

        string scratch = Directory.CreateTempSubdirectory("nota-hosted-au-").FullName;
        try
        {
            string auBundle = Path.Combine(NativeDir, "nota-render-probe_artefacts", "Release", "AU", "Nota Render Probe.component");
            yield return (Directory.Exists(auBundle), $"macOS AU fixture bundle built at {auBundle}");

            string worker = Path.Combine(NativeDir, "nota-scanworker");
            string ProbeAuXml(string identifier)
            {
                var psi = new ProcessStartInfo(worker)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("AudioUnit");
                psi.ArgumentList.Add(identifier);
                using var p = Process.Start(psi)!;
                string stdout = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                int s = stdout.IndexOf("<PLUGIN", StringComparison.Ordinal);
                int e = stdout.LastIndexOf("</plugins>", StringComparison.Ordinal);
                if (s < 0 || e < s) throw new InvalidOperationException($"Failed to probe macOS AU '{identifier}'");
                return stdout[s..e].Trim();
            }

            string delyXml = ProbeAuXml("AudioUnit:Effects/aufx,dely,appl");
            string bpasXml = ProbeAuXml("AudioUnit:Effects/aufx,bpas,appl");
            File.WriteAllText(Path.Combine(scratch, "plugins.xml"),
                $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<KNOWNPLUGINS>\n{delyXml}\n{bpasXml}\n</KNOWNPLUGINS>\n");
            NotaEngine.SetDataDir(scratch);

            int delyIdx = -1, bpasIdx = -1;
            for (int i = 0; i < NotaEngine.PluginCount; i++)
            {
                string desc = NotaEngine.PluginDescription(i) ?? "";
                if (desc.Contains("AUDelay | AudioUnit", StringComparison.Ordinal)) delyIdx = i;
                else if (desc.Contains("AUBandpass | AudioUnit", StringComparison.Ordinal)) bpasIdx = i;
            }
            yield return (delyIdx >= 0 && bpasIdx >= 0, $"Apple system AudioUnits registered into isolated catalog (dely={delyIdx}, bpas={bpasIdx})");

            static (float[] Pcm, double WorkerMs) RenderAuSession(int fxA, int fxB, int threads)
            {
                using var e = new NotaEngine { RenderThreads = threads };
                e.RenderOffline(new float[512 * 2], 512, Rate);
                e.SetBpm(120);
                for (int t = 0; t < 4; t++)
                {
                    int tr = e.AddVoltSynthTrack();
                    e.SetTrackVolume(tr, 0.25f);
                    e.AddTrackEffectPlugin(tr, fxA);
                    e.AddTrackEffectPlugin(tr, fxB);
                    int clip = e.AddMidiClip(tr, 0, 8);
                    e.SetClipNotes(tr, clip, [new NotaNote(48 + t * 3, 0, 2, 0.8f), new NotaNote(60 + t, 0.25, 2, 0.7f)]);
                }
                e.WaitPluginLoads(60000);
                e.Seek(0);
                e.Play();
                double cpu0 = e.RenderThreadsCpuSeconds;
                var all = new float[32 * 512 * 2];
                var buf = new float[512 * 2];
                for (int b = 0; b < 32; b++)
                {
                    e.RenderOffline(buf, 512, Rate);
                    buf.CopyTo(all, b * 512 * 2);
                }
                return (all, (e.RenderThreadsCpuSeconds - cpu0) * 1000.0);
            }

            var au0 = RenderAuSession(delyIdx, bpasIdx, 0);
            var au4 = RenderAuSession(delyIdx, bpasIdx, 4);
            double maxDiff = 0.0;
            for (int i = 0; i < au0.Pcm.Length; i++) maxDiff = Math.Max(maxDiff, Math.Abs(au0.Pcm[i] - au4.Pcm[i]));
            bool ok = au0.Pcm.Any(v => Math.Abs(v) > 0.001f) && au0.Pcm.All(float.IsFinite) && maxDiff < 1e-5 && au4.WorkerMs > 0.0;
            yield return (ok, $"macOS real AUDelay+AUBandpass planar+parallel 4-track parity (maxDiff={maxDiff:0.0e0}, worker={au4.WorkerMs:0.0} ms)");

            int auEdCode = NotaEngine.PluginEditorSleepSelfTest(bpasIdx);
            yield return (auEdCode == 0, $"macOS real AudioUnit open editor keeps Audio/Muted/Group/Rack chains active past hangover (code={auEdCode})");

            static float[] RenderAuAutomation(int fx, int blockSize, bool offline, bool withTempoRamp = false)
            {
                using var e = new NotaEngine { RenderThreads = 0 };
                e.SetBpm(120);
                if (withTempoRamp)
                {
                    int tempoLane = e.AddAutomationLane(e.MasterTrackId, AutomationTarget.Tempo, -1, -1);
                    e.SetAutomationPoints(e.MasterTrackId, tempoLane, new[]
                    {
                        new AutomationPoint(0, 80f, 0.35f),
                        new AutomationPoint(1.5, 165f),
                    });
                }
                int tr = e.AddVoltSynthTrack();
                int clip = e.AddMidiClip(tr, 0, 4);
                e.SetClipNotes(tr, clip, [new NotaNote(57, 0, 3.5, 0.8f)]);
                int dev = e.AddTrackEffectPlugin(tr, fx);
                e.WaitPluginLoads(60000);
                int lane = e.AddPluginAutomationLane(tr, dev, e.PluginParamId(tr, dev, 0));
                e.SetAutomationPoints(tr, lane, new[]
                {
                    new AutomationPoint(0, 0.05f, 0.4f),
                    new AutomationPoint(0.37, 0.95f),
                    new AutomationPoint(0.37, 0.25f, -0.5f),
                    new AutomationPoint(1.2, 0.9f),
                });
                e.RenderOffline(new float[1024], 512, Rate);
                e.Seek(0);
                e.Play();
                const int total = 32000;
                var all = new float[total * 2];
                var buf = new float[blockSize * 2];
                for (int done = 0; done < total;)
                {
                    int n = Math.Min(blockSize, total - done);
                    Array.Clear(buf, 0, n * 2);
                    if (offline) e.RenderOffline(buf, n, Rate);
                    else e.RenderDeviceBlock(buf, n);
                    Array.Copy(buf, 0, all, done * 2, n * 2);
                    done += n;
                }
                return all;
            }
            float[] auLive = RenderAuAutomation(delyIdx, 509, offline: false);
            float[] auExport = RenderAuAutomation(delyIdx, 8192, offline: true);
            double auAutoErr = auLive.Zip(auExport, (x, y) => Math.Abs((double)x - y)).Max();
            bool auAutoOk = auLive.Any(v => Math.Abs(v) > 0.001f) && auLive.All(float.IsFinite) && auAutoErr < 2e-5;
            yield return (auAutoOk, $"macOS real AUDelay automation playback/export parity ({auAutoErr:E2})");

            float[] auRampLive = RenderAuAutomation(delyIdx, 509, offline: false, withTempoRamp: true);
            float[] auRampExport = RenderAuAutomation(delyIdx, 8192, offline: true, withTempoRamp: true);
            double auRampErr = auRampLive.Zip(auRampExport, (x, y) => Math.Abs((double)x - y)).Max();
            bool auRampOk = auRampLive.Any(v => Math.Abs(v) > 0.001f) && auRampLive.All(float.IsFinite) && auRampErr < 2e-5;
            yield return (auRampOk, $"macOS real AUDelay tempo ramp automation parity ({auRampErr:E2})");
        }
        finally
        {
            if (Directory.Exists(scratch)) Directory.Delete(scratch, true);
        }
    }
}
