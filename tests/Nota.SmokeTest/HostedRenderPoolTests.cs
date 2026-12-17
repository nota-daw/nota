// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Real VST3 instances through the shipped JUCE adapters and engine C ABI. Run in a
// child process with its own catalog, so the fixture never enters the user's library.

using System.Diagnostics;
using System.Text.Json;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using AutomationPoint = Nota.Engine.AutomationPoint;
using AutomationTarget = Nota.Engine.AutomationTarget;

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

    private static int Param(Track track, int device, string name)
    {
        for (int i = 0; i < track.Devices.GetPluginParameterCount(device); i++)
            if (track.Devices.GetPluginParameterName(device, i) == name) return i;
        throw new InvalidOperationException($"Render probe parameter missing: {name}");
    }

    private static Nota.Engine.Engine Session(int catalog, int helpers, int work, bool inserts = false, bool routing = false, int tracks = 4)
    {
        var e = new Nota.Engine.Engine();
        e.Diagnostics.RenderThreads = helpers;
        e.RenderOffline(new float[Block * 2], Block, Rate);
        e.Transport.SetBpm(120);
        var group = routing ? e.Tracks.AddGroup() : null;
        if (routing) e.Tracks.AddReturn();
        Track? previousTrack = null;
        for (int i = 0; i < tracks; i++)
        {
            var t = inserts ? e.Tracks.AddInstrument() : e.Tracks.AddPluginInstrument(catalog);
            int device = inserts ? t.Devices.AddAudioPluginIndex(catalog) : -1;
            e.WaitForPluginLoads(60000); // plug-ins load after they are inserted (specs/113)
            t.SetVolume(0.2f);
            t.SetPan((i - 1.5f) / 4);
            int clip = t.Clips.AddMidi(0, 16);
            t.Clips.SetNotes(clip, [new MidiNote(48 + i * 3, 0, 0.15, 0.8f),
                new MidiNote(60 + i, 0.2, 8, 0.7f)]);
            t.Devices.SetPluginParameter(device, Param(t, device, "Work"), work / 4096f);
            if (routing)
            {
                e.Tracks.SetGroup(t, group); t.SetSend(0, 0.1f);
                int lane = t.Automation.AddPluginLane(device, t.Devices.GetPluginParameterId(device, Param(t, device, "Gain")));
                t.Automation.SetPoints(lane, [new AutomationPoint(0, 0.3f), new AutomationPoint(1, 0.8f)]);
                if (inserts && previousTrack is not null) t.Devices.SetAudioEffectSidechainSource(device, previousTrack.Id);
            }
            previousTrack = t;
        }
        e.Transport.Seek(0); e.Transport.Play(); return e;
    }

    private static float[] Render(Nota.Engine.Engine e, int blocks = 128, Action<int>? edit = null)
    {
        var all = new float[blocks * Block * 2]; var block = new float[Block * 2];
        for (int i = 0; i < blocks; i++)
        {
            edit?.Invoke(i);
            e.RenderOffline(block, Block, sampleRate: null);
            block.CopyTo(all, i * Block * 2);
        }
        return all;
    }

    private sealed record Measurement(double MedianMs, double P95Ms, double CallerMs,
        double WorkerMs, double DeadlinePercent, int Late, int Blocks);

    private static Measurement Measure(Nota.Engine.Engine e, bool device, int blocks = 100, int block = Block, int warmup = 80)
    {
        var buffer = new float[block * 2];
        // Adaptive device scheduling must settle before measuring participation/latency.
        for (int i = 0; i < warmup; i++)
            if (device) e.Diagnostics.RenderDeviceBlock(buffer, block); else e.RenderOffline(buffer, block, sampleRate: null);
        var samples = new double[blocks];
        double workerStart = e.Diagnostics.RenderThreadsCpuSeconds;
        var wall = Stopwatch.StartNew();
        for (int i = 0; i < blocks; i++)
        {
            long before = Stopwatch.GetTimestamp();
            if (device) e.Diagnostics.RenderDeviceBlock(buffer, block); else e.RenderOffline(buffer, block, sampleRate: null);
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
        double workerMs = (e.Diagnostics.RenderThreadsCpuSeconds - workerStart) * 1000;
        double callerMs = samples.Sum(); int late = samples.Count(t => t > block * 1000.0 / Rate);
        Array.Sort(samples);
        return new(samples[blocks / 2], samples[(int)(blocks * 0.95)], callerMs, workerMs,
            callerMs / blocks / (block * 1000.0 / Rate) * 100, late, blocks);
    }

    public static IEnumerable<(bool Ok, string Label)> Run(bool automationOnly = false)
    {
        string scratch = Directory.CreateTempSubdirectory("nota-hosted-render-").FullName;
        Nota.Engine.Engine.SetDataDirectory(scratch);
        try
        {
            string fixture = Path.Combine(NativeDir, "nota-render-probe_artefacts", "Release", "VST3");
            string worker = Path.Combine(NativeDir, OperatingSystem.IsWindows() ? "nota-scanworker.exe" : "nota-scanworker");
            if (!Directory.Exists(fixture)) throw new DirectoryNotFoundException("Build nota-render-probe_VST3 before hosted render tests.");
            PluginHost.Scan(worker, fixture, true);
            int catalog = Enumerable.Range(0, PluginHost.Count)
                .First(i => PluginHost.GetDescription(i)?.StartsWith("Nota Render Probe |") == true);
            yield return (catalog >= 0, "real VST3 fixture scanned into isolated temporary catalog");

            yield return (TemplateRoutingTests.Hosted(catalog, scratch), "track templates: real hosted instrument state round-trips");
            foreach (var result in RackEditTargetChecks(catalog)) yield return result;
            foreach (var result in StoppedStateChecks(catalog)) yield return result;

            // Keep the key down across graph publications. Each edit allocates a fresh
            // expression ID. The VST3 probe exposes the bend on member 2 as a DC offset.
            using (var livePitch = new Nota.Engine.Engine())
            {
                livePitch.Diagnostics.RenderThreads = 0;
                livePitch.RenderOffline(new float[Block * 2], Block, Rate);
                var track = livePitch.Tracks.AddPluginInstrument(catalog);
                livePitch.WaitForPluginLoads(60000);
                int clip = track.Clips.AddMidi(0, 8);
                MidiNote WithBend(float bend) => new MidiNote(57, 0, 8, 0.8f)
                {
                    ExpressionId = livePitch.Midi.CreateNoteExpression([
                        new ExpressionPoint((int)ExpressionDimension.Bend, 0, bend),
                        new ExpressionPoint((int)ExpressionDimension.BendRoute, 0, NoteBendRoute.Encode(0, 48))])
                };
                double Mean() => Render(livePitch, 32).Skip(Block * 32).Average();
                track.Clips.SetNotes(clip, [WithBend(48)]);
                livePitch.Transport.Seek(0);
                livePitch.Transport.Play();
                double initial = Mean();
                track.Clips.SetNotes(clip, [WithBend(-48)], live: true);
                double preview = Mean();
                track.Clips.SetNotes(clip, [WithBend(24)]);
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
                var tracks = Enumerable.Range(0, e.Tracks.Count).Select(i =>
                    e.Tracks.TryGetSnapshot(i, out var track) ? e.Tracks.FindById(track.Id) : null).ToArray();
                int effect = tracks[0]!.Devices.AddAudioPluginIndex(catalog);
                e.WaitForPluginLoads(60000);
                return Render(e, 80, i =>
                {
                    if (i == 8) tracks[0]!.Devices.SetAudioEffectBypassed(effect, true);
                    if (i == 16) tracks[0]!.Devices.SetAudioEffectBypassed(effect, false);
                    if (i == 24) tracks[0]!.Devices.RemoveAudioEffect(effect);
                    if (i == 32) { tracks[1]!.Devices.SetInstrumentPlugin(catalog); e.WaitForPluginLoads(60000); }
                    if (i == 48) e.Tracks.Remove(tracks[2]!);
                    if (i == 56 && !e.History.Undo()) throw new InvalidOperationException("Hosted remove undo failed");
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
                for (int i = 0; i < recovery.Tracks.Count; i++)
                    if (recovery.Tracks.TryGetSnapshot(i, out var tr) && recovery.Tracks.FindById(tr.Id) is { } track)
                        track.Devices.SetPluginParameter(-1, Param(track, -1, "Work"), 0f);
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

            using (var rackSerial = new Nota.Engine.Engine())
            using (var rackParallel = new Nota.Engine.Engine())
            {
                rackSerial.Diagnostics.RenderThreads = 0;
                rackParallel.Diagnostics.RenderThreads = 4;
                static float[] RunHostedRack(Nota.Engine.Engine rack, int cat, out double workerDelta)
                {
                    rack.RenderOffline(new float[Block * 2], Block, Rate);
                    var t = rack.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
                    t.Rack.AddPluginInstrumentChain(cat);
                    rack.WaitForPluginLoads(60000);
                    int clip = t.Clips.AddMidi(0, 16);
                    t.Clips.SetNotes(clip, [new MidiNote(60, 0, 8, 0.8f)]);
                    rack.Transport.Play();
                    double cpu = rack.Diagnostics.RenderThreadsCpuSeconds;
                    var outSamples = new float[64 * Block * 2];
                    var blk = new float[Block * 2];
                    for (int i = 0; i < 64; i++)
                    {
                        rack.Diagnostics.RenderDeviceBlock(blk, Block);
                        blk.CopyTo(outSamples, i * Block * 2);
                    }
                    workerDelta = rack.Diagnostics.RenderThreadsCpuSeconds - cpu;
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
                            live.RenderOffline(block, Block, sampleRate: null);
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
                        var added = live.Tracks.AddPluginInstrument(catalog);
                        int clip = added.Clips.AddMidi(0, 16);
                        added.Clips.SetNotes(clip, [new MidiNote(60, 0, 8, 0.8f)]);
                        Thread.Sleep(2);
                        live.Tracks.Remove(added);
                    }
                }
                finally { Volatile.Write(ref stop, true); render.Join(); }
                yield return (rendered > 0 && finite && renderFailure is null,
                    $"VST3 graph additions/removals during worker renders stay finite and complete ({rendered} blocks)");
            }
            // Stage marker: a crash before this line is the engine's disposal, after it the exit.
            Console.WriteLine("  (render-pool child: live session disposed)");
        }
        finally { Nota.Engine.Engine.SetDataDirectory(null); }
    }

    private static IEnumerable<(bool Ok, string Label)> SleepGateChecks(int catalog)
    {
        Nota.Engine.Engine MakeIdleInstEngine(PluginSleepMode mode, int helpers = 0)
        {
            var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = helpers;
            e.RenderOffline(new float[Block * 2], Block, Rate);
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddPluginInstrument(catalog);
            e.WaitForPluginLoads(60000);
            t.SetVolume(0.5f);
            t.Devices.SetPluginParameter(-1, Param(t, -1, "Work"), 1.0f);
            t.Devices.SetPluginParameter(-1, Param(t, -1, "Gain"), 1.0f);
            t.Devices.SetPluginSleepMode(-1, (int)mode);
            int c1 = t.Clips.AddMidi(0.0, 0.15);
            t.Clips.SetNotes(c1, [new MidiNote(60, 0.0, 0.05, 0.9f)]);
            int c2 = t.Clips.AddMidi(2.0, 0.5);
            t.Clips.SetNotes(c2, [new MidiNote(67, 0.0, 0.4, 0.9f)]);
            e.Transport.Seek(0);
            e.Transport.Play();
            return e;
        }

        // Measure Auto vs Never while silent past the 250 ms hangover (beat 0.2..1.9 = ~640 blocks @ 128 frames).
        static double MeasureQuietRegionMs(int cat, PluginSleepMode mode)
        {
            using var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = 0;
            e.RenderOffline(new float[Block * 2], Block, Rate);
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddPluginInstrument(cat);
            e.WaitForPluginLoads(60000);
            t.Devices.SetPluginParameter(-1, Param(t, -1, "Work"), 0.5f); // 2048 trig ops/sample
            t.Devices.SetPluginSleepMode(-1, (int)mode);
            var buf = new float[Block * 2];
            for (int i = 0; i < 120; i++) e.RenderOffline(buf, Block, sampleRate: null); // settle past 250 ms
            long t0 = Stopwatch.GetTimestamp();
            for (int i = 0; i < 120; i++) e.RenderOffline(buf, Block, sampleRate: null);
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
        using (var fxAuto = new Nota.Engine.Engine())
        using (var fxAutoMt = new Nota.Engine.Engine())
        {
            fxAuto.Diagnostics.RenderThreads = 0;
            fxAutoMt.Diagnostics.RenderThreads = 4;
            static float[] RenderFx(Nota.Engine.Engine e, int cat, float gainDb = 0, float mix = 1, bool onMaster = false)
            {
                e.RenderOffline(new float[Block * 2], Block, Rate);
                e.Transport.SetBpm(120);
                var src = e.Tracks.AddInstrument(InstrumentKind.BassSynth);
                var main = onMaster ? e.MasterTrack : e.Tracks.AddInstrument();
                int eff = main.Devices.AddAudioPluginIndex(cat);
                e.WaitForPluginLoads(60000);
                main.Devices.SetPluginParameter(eff, Param(main, eff, "Work"), 0.0f);
                main.Devices.SetPluginParameter(eff, Param(main, eff, "Gain"), 1.0f);
                main.Devices.SetAudioEffectSidechainSource(eff, src.Id);
                main.Devices.SetAudioEffectSidechainGain(eff, gainDb);
                main.Devices.SetAudioEffectSidechainMix(eff, mix);
                int cSrc = src.Clips.AddMidi(1.5, 0.5); // sidechain wakes sleeping PluginEffect at beat 1.5 (blocks 281..375)
                src.Clips.SetNotes(cSrc, [new MidiNote(48, 0.0, 0.4, 0.9f)]);
                e.Transport.Seek(0);
                e.Transport.Play();
                return Render(e, 450);
            }
            var f0 = RenderFx(fxAuto, catalog);
            var f4 = RenderFx(fxAutoMt, catalog);
            float quietPeak = f0.Skip(150 * Block * 2).Take(120 * Block * 2).Select(Math.Abs).Max();
            float scWakePeak = f0.Skip(281 * Block * 2).Take(94 * Block * 2).Select(Math.Abs).Max();
            yield return (quietPeak == 0f && scWakePeak > 0.001f && f0.SequenceEqual(f4) && f0.All(float.IsFinite),
                $"VST3 PluginEffect sleeps past hangover (quiet={quietPeak:0.0000}) and wakes on sidechain audio (peak={scWakePeak:0.000})");

            using var wetEngine = new Nota.Engine.Engine(); wetEngine.Diagnostics.RenderThreads = 0;
            using var quietEngine = new Nota.Engine.Engine(); quietEngine.Diagnostics.RenderThreads = 0;
            using var dryEngine = new Nota.Engine.Engine(); dryEngine.Diagnostics.RenderThreads = 0;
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
            using var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = 0;
            e.RenderOffline(new float[Block * 2], Block, Rate);
            var source = e.Tracks.AddInstrument(InstrumentKind.BassSynth);
            int clip = source.Clips.AddMidi(0, 1);
            source.Clips.SetNotes(clip, [new MidiNote(48, 0, 0.8, 0.9f)]);
            var master = e.MasterTrack;
            int rack = master.Devices.AddAudioEffectIndex(5);
            var er = master.Devices.EffectRackAt(rack);
            while (er.ChainCount > 0) er.RemoveChain(0);
            int chain = er.AddChain(-1);
            er.DryWet = 1;
            int child = er.AddPluginChainDevice(chain, catalog);
            int result = master.Devices.SetRackChainSidechain(rack, chain, child, new NestedSidechainInfo(-1, false, 0, mix));
            if (result != 0) return float.NaN;
            e.WaitForPluginLoads(60000);
            e.Transport.Seek(0);
            e.Transport.Play();
            return Render(e).Max(Math.Abs);
        }

        float rackDry = RenderRackMix(0);
        float rackWet = RenderRackMix(1);
        yield return (rackDry > 0.001f && Math.Abs(rackWet / rackDry - 0.5f) < 0.002f,
            $"VST3 loaded inside a Master rack honors dry/wet without a key (dry={rackDry:F4}, wet={rackWet:F4})");

        int edCode = PluginHost.RunPluginEditorSleepSelfTest(catalog);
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
        Nota.Engine.Engine Make(AutomationTargetDevice target, out int trackId, bool mapped = false, bool sidechain = true)
        {
            var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = 0;
            e.Transport.SetBpm(120);
            Track track;
            int lane;
            if (target is AutomationTargetDevice.Instrument or AutomationTargetDevice.InstrumentRack)
            {
                if (target == AutomationTargetDevice.InstrumentRack)
                {
                    track = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
                    var ir = track.Rack;
                    int chain = ir.AddPluginInstrumentChain(catalog);
                    e.WaitForPluginLoads(60000);
                    int clip = track.Clips.AddMidi(0, 4);
                    track.Clips.SetNotes(clip,
                    [
                        new MidiNote(69, 319 / 24000.0, .2, .8f),
                        new MidiNote(61, .34, .6, .7f),
                    ]);
                    int gainIdx = Enumerable.Range(0, ir.GetChainInstrumentParameterCount(chain))
                        .First(i => ir.GetChainInstrumentParameterName(chain, i) == "Gain");
                    gainId = ir.GetChainInstrumentParameterId(chain, gainIdx);
                    lane = track.Automation.AddNested(AutomationTarget.PluginParameter, -1, chain, -1, gainIdx, gainId);
                }
                else
                {
                    track = e.Tracks.AddPluginInstrument(catalog);
                    e.WaitForPluginLoads(60000);
                    int clip = track.Clips.AddMidi(0, 4);
                    track.Clips.SetNotes(clip,
                    [
                        new MidiNote(69, 319 / 24000.0, .2, .8f),
                        new MidiNote(61, .34, .6, .7f),
                    ]);
                    gainId = track.Devices.GetPluginParameterId(-1, Param(track, -1, "Gain"));
                    lane = track.Automation.AddPluginLane(-1, gainId);
                }
            }
            else
            {
                var source = e.Tracks.AddAudio();
                source.Clips.AddAudio(path, 0);
                track = target == AutomationTargetDevice.Master ? e.MasterTrack : source;
                if (target == AutomationTargetDevice.EffectRack)
                {
                    int rack = track.Devices.AddAudioEffectIndex(5);
                    int child = track.Devices.EffectRackAt(rack).AddPluginChainDevice(0, catalog);
                    e.WaitForPluginLoads(60000);
                    lane = track.Automation.AddNested(AutomationTarget.PluginParameter, rack, 0, child, -1,
                        gainId ?? throw new InvalidOperationException("VST3 Gain parameter ID was not resolved"));
                }
                else
                {
                    int fx = track.Devices.AddAudioPluginIndex(catalog);
                    e.WaitForPluginLoads(60000);
                    lane = track.Automation.AddPluginLane(fx, track.Devices.GetPluginParameterId(fx, Param(track, fx, "Gain")));
                    if (target == AutomationTargetDevice.PlanarSidechain)
                    {
                        var keyTrack = e.Tracks.AddAudio();
                        keyTrack.Clips.AddAudio(key, 0);
                        if (sidechain) track.Devices.SetAudioEffectSidechainSource(fx, keyTrack.Id);
                        int second = track.Devices.AddAudioPluginIndex(catalog);
                        e.WaitForPluginLoads(60000);
                        track.Devices.SetPluginParameter(second, Param(track, second, "Gain"), 1);
                    }
                }
            }
            trackId = track.Id;
            track.Automation.SetPoints(lane, points);
            if (mapped) e.SetTempoPoints([new TempoPoint(0, 120), new TempoPoint(1, 150)]);
            e.RenderOffline(new float[128], 64, Rate);
            if (mapped) e.Transport.Seek(.33);
            e.Transport.Play();
            return e;
        }

        static float[] Capture(Nota.Engine.Engine e, int block, bool offline)
        {
            const int frames = 32768;
            var samples = new float[frames * 2];
            var buffer = new float[block * 2];
            for (int off = 0; off < frames; off += block)
            {
                int n = Math.Min(block, frames - off);
                if (offline) e.RenderOffline(buffer, n, sampleRate: null);
                else e.Diagnostics.RenderDeviceBlock(buffer, n);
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
                using var engine = new Nota.Engine.Engine();
                engine.Diagnostics.RenderThreads = 0;
                var track = instrument ? engine.Tracks.AddPluginInstrument(catalog) : engine.Tracks.AddAudio();
                int device = instrument ? -1 : track.Devices.AddAudioPluginIndex(catalog);
                engine.WaitForPluginLoads(60000);
                if (instrument)
                {
                    int clip = track.Clips.AddMidi(0, 2);
                    track.Clips.SetNotes(clip, [new MidiNote(69, 319 / 24000.0, .2, .8f)]);
                }
                else track.Clips.AddAudio(path, 0);
                track.Devices.SetPluginParameter(device, Param(track, device, "Partition signal"), encodeCallSize ? 1 : 0);
                engine.RenderOffline(new float[128], 64, Rate);
                engine.Transport.Play();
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
                int heardAt = stepFrame + export.Tracks.FindById(exportTrack)!.Devices.LatencySamples;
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
                frozen.Transport.Play();
                double freezeDelta = PeakDifference(a, Capture(frozen, 251, offline: false));
                yield return (froze && freezeDelta < 2e-6,
                    $"VST3 {target} gain automation matches Freeze (peak difference {freezeDelta:E2})");
            }
        }

        using var mappedLive = Make(AutomationTargetDevice.Insert, out _, mapped: true);
        using var mappedExport = Make(AutomationTargetDevice.Insert, out _, mapped: true);
        double mappedDelta = PeakDifference(Capture(mappedLive, 509, offline: false), Capture(mappedExport, 8192, offline: true));
        yield return (mappedDelta < 2e-6, $"VST3 gain automation follows the tempo map after a seek ({mappedDelta:E2})");

        static Nota.Engine.Engine MakeRackSidechainMacro(int cat, string mainWav, string keyWav, bool enableSidechain)
        {
            var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = 0;
            e.Transport.SetBpm(120);
            var track = e.Tracks.AddAudio();
            track.Clips.AddAudio(mainWav, 0);
            var keyTrack = e.Tracks.AddAudio();
            keyTrack.Clips.AddAudio(keyWav, 0);
            int rack = track.Devices.AddAudioEffectIndex(5); // EffectRack
            var er = track.Devices.EffectRackAt(rack);
            int fx = er.AddPluginChainDevice(0, cat);
            int util = er.AddAudioEffect(0, 4); // Utility
            e.WaitForPluginLoads(60000);
            if (enableSidechain) track.Devices.SetRackChainSidechain(rack, 0, fx, new NestedSidechainInfo(keyTrack.Id, false, 0f, 1f));
            er.AddMacroMapping(0, 0, util, 0, -24f, 0f);
            int macroLane = track.Automation.AddPluginLane(rack, track.Devices.GetPluginParameterId(rack, 0));
            track.Automation.SetPoints(macroLane,
            [
                new AutomationPoint(0, 0f, 0.3f),
                new AutomationPoint(0.37, 0.8f),
                new AutomationPoint(1.2, 0.2f),
            ]);
            e.RenderOffline(new float[128], 64, Rate);
            e.Transport.Play();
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
        foreach (var item in OfflineCallbackWaitChecks(catalog)) yield return item;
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

    private static float AcPeak(float[] interleaved, int startFrame, int count)
    {
        float mean = MeanChannel(interleaved, startFrame, count);
        float peak = 0;
        int end = Math.Min(interleaved.Length / 2, startFrame + count);
        for (int f = startFrame; f < end; f++) peak = Math.Max(peak, Math.Abs(interleaved[f * 2] - mean));
        return peak;
    }

    // Plays two device blocks through the graph and returns (DC mean, AC peak).
    private static (float Offset, float Tone) MeasureRealtimeOffsetAndTone(Nota.Engine.Engine e)
    {
        e.Transport.Seek(0);
        e.Transport.Play();
        var buf = new float[512 * 2];
        e.Diagnostics.RenderDeviceBlock(buf, 512);
        e.Diagnostics.RenderDeviceBlock(buf, 512);
        e.Transport.Stop();
        return (MeanChannel(buf, 128, 384), AcPeak(buf, 128, 384));
    }

    private static float MeasureRealtimeOffset(Nota.Engine.Engine e) => MeasureRealtimeOffsetAndTone(e).Offset;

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

        // Center-panned tracks apply the -3 dB equal-power pan law (1/sqrt(2)); master sits post-pan.
        const float expectedMaster = 0.25f;
        float expectedTrack = 0.25f / MathF.Sqrt(2f);

        // 1) Instrument: ExportMaster (same SR & changed SR), ExportStems, TrackFreezer.Freeze, and BounceRange.
        using (var e = new Nota.Engine.Engine())
        {
            e.Diagnostics.RenderThreads = 0;
            e.Transport.SetBpm(120);
            var track = e.Tracks.AddPluginInstrument(catalog);
            e.WaitForPluginLoads(60000);
            track.SetVolume(1.0f);
            track.Devices.SetPluginParameter(-1, Param(track, -1, "Gain"), 1.0f);
            track.Devices.SetPluginParameter(-1, Param(track, -1, "Offline signal"), 1.0f);
            int clip = track.Clips.AddMidi(0, 4);
            track.Clips.SetNotes(clip, [new MidiNote(69, 0.0, 3.5, 0.8f)]);
            e.RenderOffline(new float[512 * 2], 512, Rate);

            float rtBefore = MeasureRealtimeOffset(e);

            // ExportMaster at 48 kHz (4 beats = 96,000 frames > 11 x 8192 chunks).
            string masterWav = Path.Combine(scratch, "offline-master.wav");
            new AudioExporter(e).ExportMaster(new ExportRequest(masterWav, 4.0, 120.0, Rate, WavBitDepth.Float32,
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
            new AudioExporter(e).ExportMaster(new ExportRequest(srWav, 1.0, 120.0, 44100, WavBitDepth.Float32,
                RestoreLoop: false, RestoreMetronome: false));
            float[] srPcm = ReadFloat32Wav(srWav);
            float srOffMean = MeanChannel(srPcm, 1024, 2048);
            float srRtAfter = MeasureRealtimeOffset(e);
            yield return (Math.Abs(srOffMean - expectedTrack) < 0.015f && Math.Abs(srRtAfter) < 0.01f,
                $"VST3 ExportMaster across sample-rate change enables kOffline and restores realtime (off={srOffMean:F3}, after={srRtAfter:F3})");

            // ExportStems enables kOffline and restores realtime.
            string stemDir = Path.Combine(scratch, "offline-stems");
            int stemCount = new AudioExporter(e).ExportStems(new ExportRequest(stemDir, 1.0, 120.0, Rate, WavBitDepth.Float32,
                RestoreLoop: false, RestoreMetronome: false));
            string? stemFile = Directory.Exists(stemDir) ? Directory.GetFiles(stemDir, "*.wav").FirstOrDefault() : null;
            float stemOffMean = stemFile is not null ? MeanChannel(ReadFloat32Wav(stemFile), 1024, 2048) : 0f;
            float stemRtAfter = MeasureRealtimeOffset(e);
            yield return (stemCount == 1 && Math.Abs(stemOffMean - expectedTrack) < 0.015f && Math.Abs(stemRtAfter) < 0.01f,
                $"VST3 ExportStems enables kOffline and restores realtime (stems={stemCount}, off={stemOffMean:F3}, after={stemRtAfter:F3})");

            // TrackFreezer.Freeze enables kOffline during capture and restores realtime afterwards.
            bool froze = new TrackFreezer().Freeze(e, track.Id, 2.0, restoreLoop: false, restoreMetronome: false);
            e.Transport.Seek(0);
            e.Transport.Play();
            var frozenBuf = new float[2048 * 2];
            e.Diagnostics.RenderDeviceBlock(frozenBuf, 2048);
            e.Transport.Stop();
            float frozenMean = MeanChannel(frozenBuf, 256, 1024);
            track.Unfreeze();
            float unfreezeRt = MeasureRealtimeOffset(e);
            yield return (froze && Math.Abs(frozenMean - expectedTrack) < 0.015f && Math.Abs(unfreezeRt) < 0.01f,
                $"VST3 TrackFreezer.Freeze enables kOffline during capture and restores realtime (frozen={frozenMean:F3}, after={unfreezeRt:F3})");

            // TrackFreezer.BounceRange captures pre-fader (unity gain) in kOffline mode and restores realtime.
            float[]? bounced = new TrackFreezer().BounceRange(e, track.Id, 0.0, 1.0, restoreLoop: false, restoreMetronome: false);
            float bounceMean = bounced is not null ? MeanChannel(bounced, 256, 1024) : 0f;
            float bounceRtAfter = MeasureRealtimeOffset(e);
            yield return (bounced is not null && Math.Abs(bounceMean - expectedMaster) < 0.015f && Math.Abs(bounceRtAfter) < 0.01f,
                $"VST3 TrackFreezer.BounceRange enables kOffline during capture and restores realtime (bounced={bounceMean:F3}, after={bounceRtAfter:F3})");
        }

        // 2) Insert effect, Master effect, and Instrument Rack child plugin all receive kOffline and restore realtime.
        foreach (string kind in new[] { "insert", "master", "rack" })
        {
            using var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = 0;
            e.Transport.SetBpm(120);
            if (kind == "rack")
            {
                var targetTrack = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
                var ir = targetTrack.Rack;
                int chain = ir.AddPluginInstrumentChain(catalog);
                e.WaitForPluginLoads(60000);
                targetTrack.SetVolume(1.0f);
                int offParam = Enumerable.Range(0, ir.GetChainInstrumentParameterCount(chain))
                    .First(i => ir.GetChainInstrumentParameterName(chain, i) == "Offline signal");
                ir.SetChainInstrumentParameter(chain, offParam, 1.0f);
                int clip = targetTrack.Clips.AddMidi(0, 2);
                targetTrack.Clips.SetNotes(clip, [new MidiNote(69, 0.0, 1.5, 0.8f)]);
            }
            else
            {
                var src = e.Tracks.AddAudio();
                src.SetVolume(1.0f);
                var targetTrack = kind == "master" ? e.MasterTrack : src;
                int targetDev = targetTrack.Devices.AddAudioPluginIndex(catalog);
                e.WaitForPluginLoads(60000);
                targetTrack.Devices.SetPluginParameter(targetDev, Param(targetTrack, targetDev, "Gain"), 1.0f);
                targetTrack.Devices.SetPluginParameter(targetDev, Param(targetTrack, targetDev, "Offline signal"), 1.0f);
                string toneWav = Path.Combine(scratch, $"offline-src-{kind}.wav");
                WavWriter.WriteStereo(toneWav, 1.0, Rate, i => (0.01 * Math.Sin(i * 0.05), 0.01 * Math.Sin(i * 0.05)));
                src.Clips.AddAudio(toneWav, 0);
            }
            e.RenderOffline(new float[512 * 2], 512, Rate);

            float rtBefore = MeasureRealtimeOffset(e);
            string wavPath = Path.Combine(scratch, $"offline-{kind}.wav");
            new AudioExporter(e).ExportMaster(new ExportRequest(wavPath, 1.0, 120.0, Rate, WavBitDepth.Float32,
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
        static (Nota.Engine.Engine Engine, Track Track) Probe(int cat)
        {
            var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = 0;
            e.Transport.SetBpm(120);
            var track = e.Tracks.AddPluginInstrument(cat);
            e.WaitForPluginLoads(60000);
            track.SetVolume(1.0f);
            track.Devices.SetPluginParameter(-1, Param(track, -1, "Gain"), 1.0f);
            track.Devices.SetPluginParameter(-1, Param(track, -1, "Offline signal"), 1.0f);
            int clip = track.Clips.AddMidi(0, 4);
            track.Clips.SetNotes(clip, [new MidiNote(69, 0.0, 3.5, 0.8f)]);
            return (e, track);
        }

        // A device (or miniaudio's silent stand-in) is required to exercise the restart itself.
        static bool TryStart(Nota.Engine.Engine e)
        {
            try { e.Audio.Start(); return e.Audio.IsRunning; }
            catch (EngineException) { return false; }
        }

        // 1) Live engine: the export stops it, renders offline, and Audio.Start() must resume realtime.
        var (live, _) = Probe(catalog);
        using (live)
        {
            if (!TryStart(live))
            {
                yield return (false, "VST3 live ExportMaster resumes realtime mode (the engine did not start, so the live path is unverified)");
            }
            else
            {
                int runningErr = 0;
                try { live.SetOfflineRender(true); }
                catch (EngineException ex) { runningErr = ex.ErrorCode; }
                string wav = Path.Combine(scratch, "restore-live.wav");
                bool exported = true;
                try
                {
                    new AudioExporter(live).ExportMaster(new ExportRequest(wav, 1.0, 120.0, Rate,
                        WavBitDepth.Float32, RestoreLoop: false, RestoreMetronome: false));
                }
                catch (Exception) { exported = false; }
                bool resumed = live.Audio.IsRunning; // Audio.Start() reopened a device
                live.Audio.Stop();                   // measure with no audio thread running
                float rt = MeasureRealtimeOffset(live);
                yield return (runningErr == 4 && exported && resumed && Math.Abs(rt) < 0.01f,
                    $"VST3 live ExportMaster rejects SetOfflineRender while running (err={runningErr}) and resumes realtime (resumed={resumed}, rt={rt:F3})");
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
                int restartAttempts = 0;
                var freezer = new TrackFreezer
                {
                    RestartAudioOverride = () =>
                    {
                        restartAttempts++;
                        throw new InvalidOperationException("simulated device restart failure");
                    }
                };
                bool threw = false;
                try
                {
                    freezer.Freeze(restarted, restartTrack.Id, 2.0, restoreLoop: false, restoreMetronome: false);
                }
                catch (InvalidOperationException) { threw = true; }
                // Freeze committed before the restart failed, and the frozen clip holds the
                // captured offline signal: unfreeze so the block measures the plug-in itself.
                restartTrack.Unfreeze();
                bool stopped = !restarted.Audio.IsRunning;
                float rt = MeasureRealtimeOffset(restarted);
                yield return (threw && restartAttempts == 1 && stopped && Math.Abs(rt) < 0.01f,
                    $"VST3 failed restart after Freeze still leaves realtime mode (start={restartAttempts}, threw={threw}, rt={rt:F3})");
            }
        }

        // 3) A render that throws mid-capture: the freeze is cancelled and offline mode cleared.
        var (captured, captureTrack) = Probe(catalog);
        using (captured)
        {
            captured.RenderOffline(new float[512 * 2], 512, Rate);
            int progressCalls = 0;
            bool threw = false;
            try
            {
                new TrackFreezer().BounceRange(captured, captureTrack.Id, 0.0, 1.0,
                    restoreLoop: false, restoreMetronome: false,
                    progress: new ThrowingProgress(() => progressCalls++));
            }
            catch (IOException) { threw = true; }
            float rt = MeasureRealtimeOffset(captured);
            yield return (threw && progressCalls == 1 && Math.Abs(rt) < 0.01f,
                $"VST3 render failure during BounceRange cancels the capture and leaves realtime mode (calls={progressCalls}, threw={threw}, rt={rt:F3})");
        }
    }

    private readonly record struct ProbeHoldTelemetry(
        bool InProcess, bool ConcurrentPrepare, bool AfterExit, int PrepareCount, int ReleaseCount);

    private static IEnumerable<(bool Ok, string Label)> OfflineCallbackWaitChecks(int catalog)
    {
        float expectedTrack = 0.25f / MathF.Sqrt(2f);

        static ProbeHoldTelemetry ReadTelemetry(Track track, int holdIdx)
        {
            string text = track.Devices.GetPluginParameterText(-1, holdIdx);
            bool inProc = false, race = false, after = false;
            int preps = -1, rels = -1;
            foreach (string part in text.Split('|'))
            {
                if (part == "in=1") inProc = true;
                else if (part == "r=1") race = true;
                else if (part == "a=1") after = true;
                else if (part.StartsWith("p=", StringComparison.Ordinal)) int.TryParse(part[2..], out preps);
                else if (part.StartsWith("l=", StringComparison.Ordinal)) int.TryParse(part[2..], out rels);
            }
            return new ProbeHoldTelemetry(inProc, race, after, preps, rels);
        }

        static bool WaitUntilInProcess(Track track, int holdIdx)
        {
            var deadline = Stopwatch.StartNew();
            while (deadline.ElapsedMilliseconds < 10000)
            {
                if (ReadTelemetry(track, holdIdx).InProcess) return true;
                Thread.Sleep(2);
            }
            return false;
        }

        static (Nota.Engine.Engine Engine, Track Track, int HoldIdx) SetupProbe(int cat)
        {
            var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = 0;
            e.Transport.SetBpm(120);
            var track = e.Tracks.AddPluginInstrument(cat);
            e.WaitForPluginLoads(60000);
            track.SetVolume(1.0f);
            track.Devices.SetPluginParameter(-1, Param(track, -1, "Gain"), 1.0f);
            track.Devices.SetPluginParameter(-1, Param(track, -1, "Offline signal"), 1.0f);
            int holdIdx = Param(track, -1, "Callback hold ms");
            int clip = track.Clips.AddMidi(0, 4);
            track.Clips.SetNotes(clip, [new MidiNote(69, 0.0, 3.5, 0.8f)]);
            e.RenderOffline(new float[512 * 2], 512, Rate);
            return (e, track, holdIdx);
        }

        // 1) Argument validation.
        using (var argEngine = new Nota.Engine.Engine())
        {
            int negErr = 0, nanErr = 0;
            try { argEngine.SetOfflineRender(true, -1.0); }
            catch (EngineException ex) { negErr = ex.ErrorCode; }
            try { argEngine.SetOfflineRender(true, double.NaN); }
            catch (EngineException ex) { nanErr = ex.ErrorCode; }
            yield return (negErr == 2 && nanErr == 2,
                $"SetOfflineRender rejects invalid sample rates with InvalidArg (neg={negErr}, nan={nanErr})");
        }

        // 2) Switch waits for an active callback to leave before calling releaseResources/prepareToPlay, then succeeds.
        var (waitEng, waitTrack, waitHoldIdx) = SetupProbe(catalog);
        using (waitEng)
        {
            var (rtBefore, toneBefore) = MeasureRealtimeOffsetAndTone(waitEng);
            var baseline = ReadTelemetry(waitTrack, waitHoldIdx);

            waitTrack.Devices.SetPluginParameter(-1, waitHoldIdx, 500f / 5000f);
            waitEng.Transport.Seek(0);
            waitEng.Transport.Play();
            var cbBuf = new float[64 * 2];
            var renderTask = Task.Run(() => waitEng.Diagnostics.RenderDeviceBlock(cbBuf, 64));

            bool entered = WaitUntilInProcess(waitTrack, waitHoldIdx);
            waitEng.SetOfflineRender(true);
            renderTask.GetAwaiter().GetResult();
            waitEng.Transport.Stop();

            var afterSwitch = ReadTelemetry(waitTrack, waitHoldIdx);
            waitTrack.Devices.SetPluginParameter(-1, waitHoldIdx, 0f);

            waitEng.Transport.Seek(0);
            waitEng.Transport.Play();
            var offBuf = new float[512 * 2];
            waitEng.RenderOffline(offBuf, 512, sampleRate: null);
            waitEng.RenderOffline(offBuf, 512, sampleRate: null);
            waitEng.Transport.Stop();
            float offMean = MeanChannel(offBuf, 128, 384);
            float offTone = AcPeak(offBuf, 128, 384);

            bool ok = entered && Math.Abs(rtBefore) < 0.01f && toneBefore > 0.01f
                      && cbBuf.All(float.IsFinite) && Math.Abs(MeanChannel(cbBuf, 0, 64)) < 0.01f
                      && !afterSwitch.ConcurrentPrepare && afterSwitch.AfterExit
                      && afterSwitch.PrepareCount == baseline.PrepareCount + 1
                      && afterSwitch.ReleaseCount == baseline.ReleaseCount + 1
                      && Math.Abs(offMean - expectedTrack) < 0.015f && offTone > 0.01f;
            yield return (ok,
                $"SetOfflineRender waits for in-flight callback before preparing plug-in and succeeds (entered={entered}, race={afterSwitch.ConcurrentPrepare}, after={afterSwitch.AfterExit}, preps={baseline.PrepareCount}->{afterSwitch.PrepareCount}, off={offMean:F3})");
        }

        // 3) Timed-out wait returns NOTA_ERR_ALREADY_RUNNING (4), never prepares plug-in, preserves realtime mode, and un-suspends callbacks.
        var (timeoutEng, timeoutTrack, timeoutHoldIdx) = SetupProbe(catalog);
        using (timeoutEng)
        {
            var (rtBefore, toneBefore) = MeasureRealtimeOffsetAndTone(timeoutEng);
            var baseline = ReadTelemetry(timeoutTrack, timeoutHoldIdx);

            timeoutTrack.Devices.SetPluginParameter(-1, timeoutHoldIdx, 3200f / 5000f);
            timeoutEng.Transport.Seek(0);
            timeoutEng.Transport.Play();
            var cbBuf = new float[64 * 2];
            var renderTask = Task.Run(() => timeoutEng.Diagnostics.RenderDeviceBlock(cbBuf, 64));

            bool entered = WaitUntilInProcess(timeoutTrack, timeoutHoldIdx);
            int timeoutErr = 0;
            bool stillRunningAtThrow = false;
            try
            {
                timeoutEng.SetOfflineRender(true);
            }
            catch (EngineException ex)
            {
                timeoutErr = ex.ErrorCode;
                stillRunningAtThrow = !renderTask.IsCompleted;
            }
            renderTask.GetAwaiter().GetResult();
            timeoutEng.Transport.Stop();

            var afterTimeout = ReadTelemetry(timeoutTrack, timeoutHoldIdx);
            timeoutTrack.Devices.SetPluginParameter(-1, timeoutHoldIdx, 0f);

            var (rtAfter, toneAfter) = MeasureRealtimeOffsetAndTone(timeoutEng);
            timeoutEng.SetOfflineRender(true);
            var afterRecovery = ReadTelemetry(timeoutTrack, timeoutHoldIdx);
            timeoutEng.Transport.Seek(0);
            timeoutEng.Transport.Play();
            var offBuf = new float[512 * 2];
            timeoutEng.RenderOffline(offBuf, 512, sampleRate: null);
            timeoutEng.RenderOffline(offBuf, 512, sampleRate: null);
            timeoutEng.Transport.Stop();
            float offAfter = MeanChannel(offBuf, 128, 384);

            bool ok = entered && Math.Abs(rtBefore) < 0.01f && toneBefore > 0.01f
                      && timeoutErr == 4 && stillRunningAtThrow && cbBuf.All(float.IsFinite)
                      && !afterTimeout.ConcurrentPrepare
                      && afterTimeout.PrepareCount == baseline.PrepareCount
                      && afterTimeout.ReleaseCount == baseline.ReleaseCount
                      && Math.Abs(rtAfter) < 0.01f && toneAfter > 0.01f
                      && afterRecovery.PrepareCount == baseline.PrepareCount + 1
                      && Math.Abs(offAfter - expectedTrack) < 0.015f;
            yield return (ok,
                $"SetOfflineRender timeout returns AlreadyRunning without preparing or changing mode and recovers (err={timeoutErr}, stillInFlight={stillRunningAtThrow}, preps={baseline.PrepareCount}->{afterTimeout.PrepareCount}->{afterRecovery.PrepareCount}, rt={rtAfter:F3}, tone={toneAfter:F3}, off={offAfter:F3})");
        }

        // 4) Transport.Stop() releases held notes on a real VST3 instrument via explicit Note-Offs.
        var (stopEng, _, _) = SetupProbe(catalog);
        using (stopEng)
        {
            stopEng.Transport.Seek(0);
            stopEng.Transport.Play();
            var buf = new float[512 * 2];
            stopEng.Diagnostics.RenderDeviceBlock(buf, 512);
            float playingTone = AcPeak(buf, 128, 384);
            stopEng.Transport.Stop();
            stopEng.Diagnostics.RenderDeviceBlock(buf, 512);
            stopEng.Diagnostics.RenderDeviceBlock(buf, 512);
            float stoppedPeak = buf.Select(MathF.Abs).Max();
            yield return (playingTone > 0.01f && stoppedPeak < 1e-4f,
                $"Transport.Stop releases held VST3 notes via explicit Note-Off (playing={playingTone:F3}, afterStop={stoppedPeak:F5})");
        }
    }

    private sealed class ThrowingProgress(Action onReport) : IProgress<double>
    {
        public void Report(double value)
        {
            onReport();
            throw new IOException("simulated render failure");
        }
    }

    private static IEnumerable<(bool Ok, string Label)> RackEditTargetChecks(int catalog)
    {
        using var engine = new Nota.Engine.Engine();
        var rack = engine.Tracks.AddInstrument(InstrumentKind.InstrumentRack).Rack;
        int chain = rack.AddChain((int)InstrumentKind.Synth);
        int plugin = rack.AddPluginChainDevice(chain, catalog);
        if (chain < 0 || plugin < 0)
        {
            yield return (false, "VST3 loads in an instrument-rack chain");
            yield break;
        }
        engine.WaitForPluginLoads(60_000);
        var target = rack.GetChainDeviceTarget(chain, plugin);
        yield return (target is not null && rack.GetChainDeviceName(chain, plugin) == "Nota Render Probe"
            && target.TrySetBypassed(true) && rack.IsChainDeviceBypassed(chain, plugin)
            && target.TrySetBypassed(false), "a captured instrument-rack target edits the VST3 bypass");
        int gain = target is null ? -1 : Enumerable.Range(0, target.ParameterCount)
            .FirstOrDefault(index => target.GetParameterName(index) == "Gain", -1);
        yield return (target is not null && gain >= 0 && target.GetParameterRange(gain) == (0f, 1f)
            && target.TrySetParameter(gain, 0.33f) && !target.TrySetParameter(gain, float.NaN)
            && target.TryGetParameter(gain, out float value) ? Math.Abs(value - 0.33f) < 1e-4f : false,
            "a captured VST3 effect reads and edits its normalized Gain parameter");

        int other = rack.AddChainDevice(chain, 4);   // Utility
        engine.History.Clear();
        yield return (target is not null && other >= 0 && rack.MoveChainDevice(chain, plugin, other)
            && !target.TrySetBypassed(true) && !rack.IsChainDeviceBypassed(chain, plugin),
            "a stale VST3 target cannot bypass the replacement effect at its old slot");
        yield return (target is not null && !target.TrySetParameter(gain, 0.8f)
            && rack.GetChainDeviceTarget(chain, other) is { } movedTarget && movedTarget.TryGetParameter(gain, out float movedValue) && Math.Abs(movedValue - 0.33f) < 1e-4f, "a stale target leaves the moved VST3 parameter unchanged");
        yield return (target is not null && engine.History.Undo() && target.TrySetBypassed(true)
            && rack.IsChainDeviceBypassed(chain, plugin), "undo restores the VST3 target");
        engine.Reset();
        yield return (target is { IsAvailable: false }, "reset expires the VST3 target");
    }

    // A VST3 processor takes a parameter edit with its next block, and a stopped track renders none:
    // the saved state has to hold the edit all the same (#1579).
    private static IEnumerable<(bool Ok, string Label)> StoppedStateChecks(int catalog)
    {
        foreach (bool instrument in new[] { true, false })
        {
            using var engine = new Nota.Engine.Engine();
            engine.Diagnostics.RenderThreads = 0;
            var block = new float[Block * 2];
            void Blocks(int count) { for (int i = 0; i < count; i++) engine.Diagnostics.RenderDeviceBlock(block, Block); }
            var track = instrument ? engine.Tracks.AddPluginInstrument(catalog) : engine.Tracks.AddAudio();
            int at = instrument ? -1 : track.Devices.AddAudioPluginIndex(catalog);
            engine.WaitForPluginLoads(60_000);
            int gain = Param(track, at, "Gain");
            string what = instrument ? "instrument" : "effect";
            // The probe then saves only what a block brought, as plug-ins with a separate processor do.
            track.Devices.SetPluginParameter(at, Param(track, at, "State from block"), 1);

            // The state goes back into the plug-in: what it then reads is what was saved.
            float Saved(float edit)
            {
                track.Devices.SetPluginParameter(at, gain, edit);
                Blocks(20);
                byte[] state = track.Devices.GetPluginState(at);
                track.Devices.SetPluginState(at, state);
                return track.Devices.GetPluginParameter(at, gain);
            }

            float never = Saved(0.2f);
            yield return (Math.Abs(never - 0.2f) < 1e-3f, $"VST3 {what}: an edit before the first playback is in the saved state ({never:0.###})");
            engine.Transport.Play();
            Blocks(100);
            float playing = Saved(0.7f);
            yield return (Math.Abs(playing - 0.7f) < 1e-3f, $"VST3 {what}: so is one made while playing ({playing:0.###})");
            engine.Transport.Stop();
            Blocks(Rate * 12 / Block);   // past every tail the engine waits for
            float stopped = Saved(0.4f);
            yield return (Math.Abs(stopped - 0.4f) < 1e-3f, $"VST3 {what}: and one made long after Stop ({stopped:0.###})");
            track.Devices.SetPluginParameter(at, gain, 0.9f);
            var copy = engine.Tracks.Duplicate(track);
            engine.WaitForPluginLoads(60_000);
            float copied = copy?.Devices.GetPluginParameter(at, gain) ?? -1;
            // Saved while another thread renders without a pause, and while the plug-in is held in a block.
            engine.Transport.Play();
            bool stop = false;
            var render = new Thread(() =>
            {
                var live = new float[Block * 2];
                while (!Volatile.Read(ref stop)) { engine.Diagnostics.RenderDeviceBlock(live, Block); Thread.Sleep(1); }
            });
            render.Start();
            int wrong = 0;
            double held;
            try
            {
                for (int i = 0; i < 40; i++)
                {
                    float edit = 0.1f + i * 0.02f;
                    track.Devices.SetPluginParameter(at, gain, edit);
                    byte[] state = track.Devices.GetPluginState(at);
                    track.Devices.SetPluginState(at, state);
                    if (Math.Abs(track.Devices.GetPluginParameter(at, gain) - edit) > 1e-3f) wrong++;
                }
                int hold = Param(track, at, "Callback hold ms");
                track.Devices.SetPluginParameter(at, hold, 1500 / 5000f);
                Thread.Sleep(100);   // in the held block by now
                track.Devices.SetPluginParameter(at, gain, 0.33f);
                var clock = Stopwatch.StartNew();
                track.Devices.GetPluginState(at);
                held = clock.Elapsed.TotalMilliseconds;
                track.Devices.SetPluginParameter(at, hold, 0);
            }
            finally { Volatile.Write(ref stop, true); render.Join(); }
            yield return (wrong == 0, $"VST3 {what}: 40 edits saved at once during a render are all in ({wrong} missing)");
            yield return (held < 700, $"VST3 {what}: saving does not wait for a block that does not return ({held:0} ms)");
            yield return (Math.Abs(copied - 0.9f) < 1e-3f, $"VST3 {what}: and a copy of the track has it ({copied:0.###})");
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
                for (int i = 0; i < eng.Tracks.Count; i++)
                {
                    if (!eng.Tracks.TryGetSnapshot(i, out var tr) || eng.Tracks.FindById(tr.Id) is not { } track) continue;
                    track.Devices.SetPluginSleepMode(-1, (int)PluginSleepMode.Never);
                    if (inserts) track.Devices.SetPluginSleepMode(0, (int)PluginSleepMode.Never);
                }
            }
            smallEngine.Transport.Stop(); largeEngine.Transport.Stop();
            bool clean = true;
            foreach (int frames in new[] { 128, 16, 8192, 64, 1024, 16384, 128 })
            {
                var samples = new float[frames * 2];
                smallEngine.RenderOffline(samples, frames, sampleRate: null);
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
            using var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = threads;
            e.RenderOffline(new float[Block * 2], Block, Rate);
            e.Transport.SetBpm(120);
            for (int t = 0; t < 4; t++)
            {
                var tr = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
                tr.SetVolume(0.2f);
                for (int k = 0; k < 4; k++)
                {
                    int fx = tr.Devices.AddAudioPluginIndex(cat);
                    e.WaitForPluginLoads(60000);
                    tr.Devices.SetPluginParameter(fx, Param(tr, fx, "Work"), 0.02f);
                    tr.Devices.SetPluginParameter(fx, Param(tr, fx, "Gain"), 1.0f);
                }
                int clip = tr.Clips.AddMidi(0, 8);
                tr.Clips.SetNotes(clip, [new MidiNote(48 + t * 2, 0, 2, 0.8f), new MidiNote(60 + t, 0.5, 2, 0.7f)]);
            }
            e.Transport.Seek(0);
            e.Transport.Play();
            double cpu0 = e.Diagnostics.RenderThreadsCpuSeconds;
            // Long enough for the helpers' CPU clock to tick: Windows counts thread time in
            // ~15.6 ms quanta, and 48 light blocks of helper work could read as 0.
            var pcm = Render(e, 384);
            return (pcm, (e.Diagnostics.RenderThreadsCpuSeconds - cpu0) * 1000.0);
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
            Nota.Engine.Engine.SetDataDirectory(scratch);

            int delyIdx = -1, bpasIdx = -1;
            for (int i = 0; i < PluginHost.Count; i++)
            {
                string desc = PluginHost.GetDescription(i) ?? "";
                if (desc.Contains("AUDelay | AudioUnit", StringComparison.Ordinal)) delyIdx = i;
                else if (desc.Contains("AUBandpass | AudioUnit", StringComparison.Ordinal)) bpasIdx = i;
            }
            yield return (delyIdx >= 0 && bpasIdx >= 0, $"Apple system AudioUnits registered into isolated catalog (dely={delyIdx}, bpas={bpasIdx})");

            static (float[] Pcm, double WorkerMs) RenderAuSession(int fxA, int fxB, int threads)
            {
                using var e = new Nota.Engine.Engine();
                e.Diagnostics.RenderThreads = threads;
                e.RenderOffline(new float[512 * 2], 512, Rate);
                e.Transport.SetBpm(120);
                var inserts = new List<(Track Track, int Slot)>();
                for (int t = 0; t < 4; t++)
                {
                    var tr = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
                    tr.SetVolume(0.25f);
                    inserts.Add((tr, tr.Devices.AddAudioPluginIndex(fxA)));
                    inserts.Add((tr, tr.Devices.AddAudioPluginIndex(fxB)));
                    int clip = tr.Clips.AddMidi(0, 8);
                    tr.Clips.SetNotes(clip, [new MidiNote(48 + t * 3, 0, 2, 0.8f), new MidiNote(60 + t, 0.25, 2, 0.7f)]);
                }
                e.WaitForPluginLoads(60000);
                // Dry synth audio alone can pass the render parity check if both inserts failed.
                foreach (var (track, slot) in inserts)
                    if (slot < 0 || track.Devices.GetPluginLoadStatus(slot).State != PluginLoadState.Loaded)
                        throw new InvalidOperationException($"AU insert failed on track {track.Id}, slot {slot}");
                e.Transport.Seek(0);
                e.Transport.Play();
                double cpu0 = e.Diagnostics.RenderThreadsCpuSeconds;
                var all = new float[32 * 512 * 2];
                var buf = new float[512 * 2];
                for (int b = 0; b < 32; b++)
                {
                    e.RenderOffline(buf, 512, Rate);
                    buf.CopyTo(all, b * 512 * 2);
                }
                return (all, (e.Diagnostics.RenderThreadsCpuSeconds - cpu0) * 1000.0);
            }

            var au0 = RenderAuSession(delyIdx, bpasIdx, 0);
            var au4 = RenderAuSession(delyIdx, bpasIdx, 4);
            double maxDiff = 0.0;
            for (int i = 0; i < au0.Pcm.Length; i++) maxDiff = Math.Max(maxDiff, Math.Abs(au0.Pcm[i] - au4.Pcm[i]));
            bool ok = au0.Pcm.Any(v => Math.Abs(v) > 0.001f) && au0.Pcm.All(float.IsFinite) && maxDiff < 1e-5 && au4.WorkerMs > 0.0;
            yield return (ok, $"macOS real AUDelay+AUBandpass planar+parallel 4-track parity (maxDiff={maxDiff:0.0e0}, worker={au4.WorkerMs:0.0} ms)");

            int auEdCode = PluginHost.RunPluginEditorSleepSelfTest(bpasIdx);
            yield return (auEdCode == 0, $"macOS real AudioUnit open editor keeps Audio/Muted/Group/Rack chains active past hangover (code={auEdCode})");

            static float[] RenderAuAutomation(int fx, int blockSize, bool offline, bool withTempoRamp = false)
            {
                using var e = new Nota.Engine.Engine();
                e.Diagnostics.RenderThreads = 0;
                e.Transport.SetBpm(120);
                if (withTempoRamp)
                {
                    int tempoLane = e.MasterTrack.Automation.Add(AutomationTarget.Tempo, -1, -1);
                    e.MasterTrack.Automation.SetPoints(tempoLane,
                    [
                        new AutomationPoint(0, 80f, 0.35f),
                        new AutomationPoint(1.5, 165f),
                    ]);
                }
                var tr = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
                int clip = tr.Clips.AddMidi(0, 4);
                tr.Clips.SetNotes(clip, [new MidiNote(57, 0, 3.5, 0.8f)]);
                int dev = tr.Devices.AddAudioPluginIndex(fx);
                e.WaitForPluginLoads(60000);
                int lane = tr.Automation.AddPluginLane(dev, tr.Devices.GetPluginParameterId(dev, 0));
                tr.Automation.SetPoints(lane,
                [
                    new AutomationPoint(0, 0.05f, 0.4f),
                    new AutomationPoint(0.37, 0.95f),
                    new AutomationPoint(0.37, 0.25f, -0.5f),
                    new AutomationPoint(1.2, 0.9f),
                ]);
                e.RenderOffline(new float[1024], 512, Rate);
                e.Transport.Seek(0);
                e.Transport.Play();
                const int total = 32000;
                var all = new float[total * 2];
                var buf = new float[blockSize * 2];
                for (int done = 0; done < total;)
                {
                    int n = Math.Min(blockSize, total - done);
                    Array.Clear(buf, 0, n * 2);
                    if (offline) e.RenderOffline(buf, n, Rate);
                    else e.Diagnostics.RenderDeviceBlock(buf, n);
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
