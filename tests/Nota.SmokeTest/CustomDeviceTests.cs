// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Custom audio effects (specs/127, delivery step 4): the engine module's own checks, the DSP
// compiler's refusals and a fuzz of script text (whatever compiles, the engine accepts), and
// scripts running in the engine — gain, tremolo, a delay, a lowpass, a non-finite fault, apply
// with undo, trust and a project saved and opened again.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --custom-devices`.

using Nota.Engine;
using Nota.Infrastructure;
using Nota.Scripting.Devices;
using Nota.Scripting.Dsp;
using Nota.Scripting.Trust;
using AutomationPoint = Nota.Engine.AutomationPoint;
using AutomationTarget = Nota.Engine.AutomationTarget;

namespace Nota.SmokeTest;

internal static class CustomDeviceTests
{
    private const int Sr = 48000;
    private const int Frames = Sr;   // one second

    public static IEnumerable<(bool, string)> RunAll()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-custom-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var r in SelfTests()) yield return r;
            foreach (var r in Compiler()) yield return r;
            foreach (var r in Golden()) yield return r;
            foreach (var r in Fuzz()) yield return r;
            foreach (var r in Running(dir)) yield return r;
            foreach (var r in Paths(dir)) yield return r;
            foreach (var r in TremoloAndSwap(dir)) yield return r;
            foreach (var r in UndoAndTrust(dir)) yield return r;
            foreach (var r in SaveAndOpen(dir)) yield return r;
            foreach (var r in RackRoundTrip(dir)) yield return r;
            foreach (var r in Assistant(dir)) yield return r;
            foreach (var r in Cost(dir)) yield return r;
            foreach (var r in CustomMidiDeviceTests.Run(dir)) yield return r;
            foreach (var r in CustomInstrumentTests.Run(dir)) yield return r;
            foreach (var r in DevicePatchTests.RunPatchParity(dir)) yield return r;
            foreach (var r in DevicePatchTests.RunPatchErrors(dir)) yield return r;
            foreach (var r in DevicePatchTests.RunCardLayout()) yield return r;
            foreach (var r in DeviceLibraryTests.Run(dir)) yield return r;
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    public static IEnumerable<(bool, string)> RunCost()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-custom-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var r in Cost(dir)) yield return r;
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    // ---- the engine module -----------------------------------------------------------

    private static IEnumerable<(bool, string)> SelfTests()
    {
        using var e = new Nota.Engine.Engine();
        var (failures, report) = CustomDevices.SelfTest();
        if (failures > 0) Console.WriteLine(report);
        yield return (failures == 0 && report.Contains("PASS"), $"custom device module self-tests pass ({failures} failures)");
        var lib = DspIntrinsics.FromJson(e.CustomDevices.IntrinsicsJson(0));
        yield return (lib.Find("lowpass") is { Outputs: 1 } && lib.Find("svf") is { Outputs: 3 } && lib.Find("spin") is null,
            "the DSP library lists the filters and hides test-only intrinsics");
    }

    // ---- golden programs (T078) -------------------------------------------------------

    // Fixtures/custom/*.js compile to the bytes in their .ncdp twins, so the program format
    // only changes on purpose; the engine loads every golden and refuses each broken copy
    // with the right code. NOTA_UPDATE_GOLDEN=1 rewrites the goldens (after a deliberate
    // change to the compiler, the format or the intrinsic catalogue).
    private static IEnumerable<(bool, string)> Golden()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "Nota.sln"))) d = d.Parent;
        if (d is null) { yield return (false, "golden fixtures: repo root not found"); yield break; }
        string dir = Path.Combine(d.FullName, "tests", "Nota.SmokeTest", "Fixtures", "custom");
        bool update = Environment.GetEnvironmentVariable("NOTA_UPDATE_GOLDEN") == "1";
        using var e = new Nota.Engine.Engine();
        var scripts = Directory.GetFiles(dir, "*.js").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        yield return (scripts.Length >= 5, $"golden fixtures found ({scripts.Length})");
        foreach (var js in scripts)
        {
            string name = Path.GetFileNameWithoutExtension(js);
            var res = DspCompiler.Compile(File.ReadAllText(js), Lib());
            string golden = Path.ChangeExtension(js, ".ncdp");
            if (update && res.Ok) File.WriteAllBytes(golden, res.Bytes);
            byte[]? want = File.Exists(golden) ? File.ReadAllBytes(golden) : null;
            string why = res.Ok ? "" : $": {res.Errors[0].Line}:{res.Errors[0].Column} {res.Errors[0].Message}";
            yield return (res.Ok && want is not null && res.Bytes.AsSpan().SequenceEqual(want),
                $"{name}.js compiles to its golden program{why}");
            if (want is null) continue;
            yield return (e.CustomDevices.CheckProgram(want) is null, $"the engine accepts golden {name}");

            int Refused(byte[] bytes) => e.CustomDevices.CheckProgram(bytes)?.Code ?? 0;
            var magic = (byte[])want.Clone();
            magic[0] ^= 0xFF;
            var version = (byte[])want.Clone();
            version[4] = 99;
            var cut = want.AsSpan(0, want.Length / 2).ToArray();
            int code = SectionPayload(want, "CODE") + 4; // after the instruction count
            var opcode = (byte[])want.Clone();
            opcode[code] = 200;
            var register = (byte[])want.Clone();
            register[code + 1] = 255;
            yield return (Refused(magic) == 1 && Refused(version) == 1 && Refused(cut) == 2 && Refused(opcode) == 3
                    && Refused(register) == 4,
                $"broken copies of {name} are refused: magic {Refused(magic)}, version {Refused(version)}, cut {Refused(cut)}, opcode {Refused(opcode)}, register {Refused(register)} (want 1 1 2 3 4)");
        }
    }

    // Where a section's payload starts: after the 15-byte header, each section is a tag, a
    // u32 length and the payload (contracts/device-program.md).
    private static int SectionPayload(byte[] program, string tag)
    {
        int at = 15;
        while (at + 8 <= program.Length)
        {
            string t = System.Text.Encoding.ASCII.GetString(program, at, 4);
            int len = BitConverter.ToInt32(program, at + 4);
            if (t == tag) return at + 8;
            at += 8 + len;
        }
        throw new InvalidOperationException(tag + " not found");
    }

    // ---- the compiler ----------------------------------------------------------------

    private static DspIntrinsics? _lib;
    private static DspIntrinsics Lib()
    {
        if (_lib is null)
        {
            using var e = new Nota.Engine.Engine();
            _lib = DspIntrinsics.FromJson(e.CustomDevices.IntrinsicsJson(0));
        }
        return _lib;
    }

    private static string Device(string body, string extra = "", string parms = "") =>
        $$"""
        {{extra}}
        export default device({
          kind: "audio",
          params: { {{parms}} },
          process(l, r) {
        {{body}}
          },
        });
        """;

    private static IEnumerable<(bool, string)> Compiler()
    {
        var lib = Lib();
        using var e = new Nota.Engine.Engine();
        var starter = DspCompiler.Compile(CustomDeviceService.StarterScript, lib);
        yield return (starter.Ok && e.CustomDevices.CheckProgram(starter.Bytes) is null, "the starter script compiles and the engine accepts it");
        var again = DspCompiler.Compile(CustomDeviceService.StarterScript, lib);
        yield return (again.Bytes.AsSpan().SequenceEqual(starter.Bytes), "compiling is deterministic (same text, same fingerprint)");

        (string Source, string Message, int Line)[] refusals =
        [
            (Device("    let i = 0;\n    while (i < 4) { i++; }\n    return l;"), "This loop has no fixed bound.", 7),
            (Device("    return f(l);", "const f = x => f(x);"), "Recursion is not allowed.", 1),
            (Device("    const o = { a: 1 };\n    return l;"), "Objects cannot be created in a device.", 6),
            (Device("    const s = \"hi\";\n    return l;"), "Text is only allowed in names and labels.", 6),
            (Device("    return [l * nope, r];"), "Unknown name \"nope\".", 6),
            (Device("    return this;"), "this is not available in a device.", 6),
            (Device("    for (let i = 0; i < 1000; i++) { l = l * 0.5; }\n    return l;"), "This loop has no fixed bound of 256 or fewer.", 6),
            (Device("    gain = 1;\n    return l;", parms: "gain: percent(50)"), "\"gain\" is a parameter: the device reads it, the user sets it.", 6),
            (Device("    const [a, b] = lowpass(l, 1000);\n    return a;"), "lowpass gives one value.", 6),
            ("export default device({ kind: \"instrument\" });", "An instrument plays a voice: voice: { process() { … } }.", 1),
        ];
        foreach (var (source, message, line) in refusals)
        {
            var r = DspCompiler.Compile(source, lib);
            var first = r.Errors.FirstOrDefault();
            yield return (!r.Ok && first is not null && first.Message == message && first.Line == line,
                $"refused with \"{message}\" at line {line} (got {first})");
        }

        var svf = DspCompiler.Compile(Device("    const [lo, bp, hi] = svf(l, 800, 2);\n    return [lo + hi, bp];"), lib);
        yield return (svf.Ok && e.CustomDevices.CheckProgram(svf.Bytes) is null, "a three-output intrinsic takes const [a, b, c] = …");
        var helpers = DspCompiler.Compile(Device("    let s = 0;\n    for (let i = 1; i <= 4; i++) { s += half(l) * i; }\n    return s > 0 ? s : -s;",
            "const half = x => x * 0.5;"), lib);
        yield return (helpers.Ok && e.CustomDevices.CheckProgram(helpers.Bytes) is null, "helpers inline, fixed loops, ternaries and compound assignment compile");
    }

    // Whatever the compiler accepts, the engine's verifier accepts too; nothing throws.
    private static IEnumerable<(bool, string)> Fuzz()
    {
        var lib = Lib();
        using var e = new Nota.Engine.Engine();
        string[] seeds =
        [
            CustomDeviceService.StarterScript,
            Device("    const y = d.read(ms(time)) * fb;\n    d.write(l + y);\n    return [l + y, r + y];", "const d = buffer(1, 1);",
                "time: ms(250, 1, 1000), fb: percent(40)"),
            Device("    ph = wrap(ph + rate / sr, 1);\n    const g = 0.5 + 0.5 * sin(tau * ph);\n    return [l * g, r * g];", "let ph = 0;",
                "rate: hz(4, 0.1, 20)"),
            Device("    let acc = 0;\n    for (let k = 0; k < 8; k++) { acc += w[k] * l; }\n    return [lowpass(acc, cut), lowpass(r, cut)];",
                "const w = table(8, i => 1 / (i + 1));", "cut: hz(1200)"),
        ];
        string alphabet = " ()[]{};,.+-*/<>=!?:0123456789lrxyabcdefghijkmnopqstuvw\n";
        var rng = new Random(127);
        int compiled = 0, refusedByEngine = 0, crashed = 0;
        for (int i = 0; i < 10_000; i++)
        {
            var text = new System.Text.StringBuilder(seeds[i % seeds.Length]);
            int edits = 1 + rng.Next(4);
            for (int k = 0; k < edits && text.Length > 0; k++)
            {
                int at = rng.Next(text.Length);
                switch (rng.Next(3))
                {
                    case 0: text.Remove(at, Math.Min(1 + rng.Next(3), text.Length - at)); break;
                    case 1: text.Insert(at, alphabet[rng.Next(alphabet.Length)]); break;
                    default: text[at] = alphabet[rng.Next(alphabet.Length)]; break;
                }
            }
            try
            {
                var r = DspCompiler.Compile(text.ToString(), lib);
                if (!r.Ok) continue;
                compiled++;
                if (e.CustomDevices.CheckProgram(r.Bytes) is { } err)
                {
                    refusedByEngine++;
                    if (refusedByEngine <= 3) Console.WriteLine($"  engine refused: {err.Message}\n{text}");
                }
            }
            catch (Exception ex)
            {
                crashed++;
                if (crashed <= 3) Console.WriteLine($"  compiler threw {ex.GetType().Name}: {ex.Message}\n{text}");
            }
        }
        yield return (crashed == 0, $"10,000 mutated scripts never make the compiler throw ({crashed} threw)");
        yield return (refusedByEngine == 0 && compiled > 50, $"every mutated script that compiles is accepted by the engine ({compiled} compiled, {refusedByEngine} refused)");

        // 10,000 byte strings into the verifier: half random, half the seeds' programs with a
        // few bytes changed. Whatever it accepts must run a block without hanging: the
        // verifier's bounds hold at run time (SC-014).
        var programs = seeds.Select(x => DspCompiler.Compile(x, lib).Bytes).ToArray();
        var track = e.Tracks.AddAudio();
        int t = track.Id;
        int dev = track.Devices.AddAudioEffectIndex(CustomDeviceService.AudioKind);
        e.RenderOffline(new float[256], 128, Sr);
        e.CustomDevices.SetTrusted(t, dev, true);
        var block = new float[512 * 2];
        int accepted = 0, slow = 0;
        double worstMs = 0;
        for (int i = 0; i < 10_000; i++)
        {
            byte[] bytes;
            if (i % 2 == 0)
            {
                bytes = new byte[rng.Next(0, 600)];
                rng.NextBytes(bytes);
                if (bytes.Length >= 6 && rng.Next(2) == 0) { "NCDP"u8.CopyTo(bytes); bytes[4] = 1; bytes[5] = 0; }
            }
            else
            {
                bytes = (byte[])programs[i % programs.Length].Clone();
                for (int k = 1 + rng.Next(4); k > 0; k--) bytes[15 + rng.Next(bytes.Length - 15)] = (byte)rng.Next(256);
            }
            if (e.CustomDevices.CheckProgram(bytes) is not null) continue;
            accepted++;
            e.CustomDevices.SetProgram(t, dev, bytes);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            e.RenderOffline(block, 512, Sr);
            double ms = sw.Elapsed.TotalMilliseconds;
            worstMs = Math.Max(worstMs, ms);
            if (ms > 50) slow++;
            e.CustomDevices.ClearFault(t, dev);
        }
        yield return (slow == 0 && accepted > 100,
            $"10,000 random or mutated programs: {accepted} accepted, each runs a block in bounded time (worst {worstMs:F1} ms)");
    }

    // ---- in the engine ---------------------------------------------------------------

    private static string Wav(string dir)
    {
        var path = Path.Combine(dir, "sine.wav");
        if (File.Exists(path)) return path;
        var inter = new float[Frames * 2];
        for (int i = 0; i < Frames; i++) inter[2 * i] = inter[2 * i + 1] = 0.5f * MathF.Sin(2 * MathF.PI * 440 * i / Sr);
        using (var w = new Nota.Infrastructure.WavWriter(path, Sr, 2, WavBitDepth.Float32)) w.WriteFrames(inter, Frames);
        return path;
    }

    // FR-040 (T154): Scripting is an experimental feature, off by default. With it off its
    // commands, MCP operations and browser entry are gone, and a project that holds a custom
    // device still opens and plays it. The run's own value is put back afterwards.
    public static IEnumerable<(bool, string)> RunFlags()
    {
        const string F = Nota.Application.Features.FeatureFlags.Scripting;
        bool was = Nota.Application.Features.FeatureFlags.IsOn(F);
        string dir = Path.Combine(Path.GetTempPath(), "nota-flags-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Nota.Application.Features.FeatureFlags.Start(new Nota.Application.Settings());
            yield return (!Nota.Application.Features.FeatureFlags.IsOn(F), "experimental: Scripting is off in fresh settings");
            var stored = new Nota.Application.Settings();
            stored.ExperimentalFeatures[F] = true;
            stored.ExperimentalFeatures["no-such-flag"] = true;
            Nota.Application.Features.FeatureFlags.Start(stored);
            yield return (Nota.Application.Features.FeatureFlags.IsOn(F) && !Nota.Application.Features.FeatureFlags.IsOn("no-such-flag"),
                "experimental: a stored switch turns it on; an unknown id is ignored");

            // A project with a custom device, saved while the feature is on.
            string project = Path.Combine(dir, "p.nota");
            string source = Device("    return [l * 0.5, r * 0.5];");
            string fp;
            {
                var (e, t, d) = Make(dir);
                using var _ = e;
                var svc = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust")));
                fp = svc.Apply(t, d, source).Fingerprint;
                var store = e.ProjectStore();
                store.CustomDevices = svc;
                store.Save(new TransportState(120, 1, false, false), project);
            }

            Nota.Application.Features.FeatureFlags.Override(F, false);
            var commands = Nota.Application.Palette.CommandCatalog.Create().Select(c => c.Id).ToHashSet();
            var tools = Nota.Mcp.ToolSafety.Methods().Select(m => m.Name).ToHashSet();
            var held = Nota.Mcp.ToolSafety.HeldBack();
            bool custom = Nota.Application.BuiltinDeviceCatalog.Offered.Any(x => x.Kind == CustomDeviceService.AudioKind && x.Type == Nota.Application.BuiltinDeviceType.AudioEffect);
            var bindings = Nota.Application.Input.KeyActionCatalog.Create().Select(a => a.Id).ToHashSet();
            yield return (!commands.Contains("view.scripts") && !commands.Contains("device.editScript") && !bindings.Contains("view.scripts"),
                "experimental off: no Scripts or Edit script command, nor their keys");
            string[] gated = ["list_user_tools", "read_user_tool", "draft_user_tool", "draft_tool_patch", "list_dsp_library", "read_custom_device", "check_dsp", "draft_custom_device", "list_patch_blocks"];
            yield return (gated.All(n => !tools.Contains(n) && held.Contains(n)) && tools.Contains("add_device"),
                $"experimental off: the {gated.Length} scripting and custom-device MCP operations are held back, the rest stay");
            yield return (!custom, "experimental off: the browser and palette offer no Custom audio effect");
            {
                using var e = new Nota.Engine.Engine();
                var svc = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust")));
                var store = e.ProjectStore();
                store.CustomDevices = svc;
                store.Load(project);
                var (t, d, _) = svc.Devices().Single();
                var dry = new float[512 * 2];
                e.RenderOffline(dry, 512, Sr);
                bool runs = e.CustomDevices.GetFingerprint(t, d, running: true) == fp && e.CustomDevices.GetFault(t, d).State == CustomFaultState.Running;
                string resaved = Path.Combine(dir, "again.nota");
                store.Save(new TransportState(120, 1, false, false), resaved);
                yield return (runs && File.Exists(Path.Combine(resaved, "custom", fp + ".js")),
                    "experimental off: a project's custom device still opens, plays and is saved with its script");
            }

            Nota.Application.Features.FeatureFlags.Override(F, true);
            commands = Nota.Application.Palette.CommandCatalog.Create().Select(c => c.Id).ToHashSet();
            tools = Nota.Mcp.ToolSafety.Methods().Select(m => m.Name).ToHashSet();
            yield return (commands.Contains("view.scripts") && gated.All(tools.Contains) && Nota.Mcp.ToolSafety.HeldBack().Count == 0
                && Nota.Application.BuiltinDeviceCatalog.Offered.Any(x => x.Kind == CustomDeviceService.AudioKind),
                "experimental on: the commands, operations and device are back");
        }
        finally
        {
            Nota.Application.Features.FeatureFlags.Override(F, was);
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    internal static (Nota.Engine.Engine E, int T, int D) Make(string dir)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var track = e.Tracks.AddAudio();
        track.Clips.AddAudio(Wav(dir), 0.0);
        int d = track.Devices.AddAudioEffectIndex(CustomDeviceService.AudioKind);
        e.RenderOffline(new float[256], 128, Sr);   // the device's rate
        return (e, track.Id, d);
    }

    // Render one second from the start: the left channel.
    internal static float[] Render(Nota.Engine.Engine e)
    {
        e.Transport.Seek(0);
        e.Transport.Play();
        var left = new float[Frames];
        var buf = new float[512 * 2];
        for (int at = 0; at < Frames; at += 512)
        {
            e.RenderOffline(buf, 512, Sr);
            for (int i = 0; i < 512 && at + i < Frames; i++) left[at + i] = buf[2 * i];
        }
        e.Transport.Stop();
        return left;
    }

    internal static double Rms(float[] x, int from, int count)
    {
        double s = 0;
        for (int i = from; i < from + count; i++) s += x[i] * x[i];
        return Math.Sqrt(s / count);
    }

    private static IEnumerable<(bool, string)> Running(string dir)
    {
        var (e, t, d) = Make(dir);
        using var _ = e;
        var service = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-a")));
        yield return (e.CustomDevices.GetFault(t, d).State == CustomFaultState.NoProgram, "a new custom device has no program and passes audio through");
        var dry = Render(e);
        double dryRms = Rms(dry, 4800, 38400);
        yield return (dryRms > 0.1, $"the dry signal plays ({dryRms:F3})");

        var folded = service.Apply(t, d, Device("    return [l * fold(3, 1), r * fold(3, 1)];"));
        yield return (folded.Ok && Math.Abs(Rms(Render(e), 4800, 38400) / dryRms - 1) < 0.01,
            "constant fold(3, 1) reflects to -1 and preserves level");
        var gain = service.Apply(t, d, Device("    const g = dbToGain(gain);\n    return [l * g, r * g];", parms: "gain: db(-6.0206, -24, 24)"));
        var half = Render(e);
        double ratio = Rms(half, 4800, 38400) / dryRms;
        yield return (gain.Ok && Math.Abs(ratio - 0.5) < 0.01, $"−6 dB of gain halves the level ({ratio:F3})");
        yield return (Math.Abs(e.CustomDevices.GetParamDisplay(t, d, 0) + 6.0206) < 0.01, $"the parameter reads −6.02 dB ({e.CustomDevices.GetParamDisplay(t, d, 0):F2})");
        e.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 0, 0.5f);   // the middle of −24…24: 0 dB
        double unity = Rms(Render(e), 4800, 38400) / dryRms;
        yield return (Math.Abs(unity - 1) < 0.01, $"setting the parameter changes the level ({unity:F3})");

        var trem = service.Apply(t, d, Device("    ph = wrap(ph + 4 / sr, 1);\n    const g = 0.5 + 0.5 * sin(tau * ph);\n    return [l * g, r * g];", "let ph = 0;"));
        var wet = Render(e);
        double lo = double.MaxValue, hi = 0;
        for (int at = 2400; at + 480 < Frames; at += 480) { double v = Rms(wet, at, 480); lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
        yield return (trem.Ok && hi > 0.8 * dryRms && lo < 0.2 * dryRms, $"a 4 Hz tremolo moves the level ({lo:F3} … {hi:F3})");

        var delay = service.Apply(t, d, Device("    const y = dl.read(ms(50));\n    dl.write(l);\n    return [y, y];", "const dl = buffer(0.2, 1);"));
        var late = Render(e);
        double err = 0;
        for (int i = 4800; i < 4800 + 9600; i++) err = Math.Max(err, Math.Abs(late[i] - dry[i - 2400]));
        yield return (delay.Ok && err < 1e-3, $"a buffer delays the signal by 50 ms (max error {err:E1})");

        var lp = service.Apply(t, d, Device("    return [lowpass(l, 100), lowpass(r, 100)];"));
        double cut = Rms(Render(e), 4800, 38400) / dryRms;
        yield return (lp.Ok && cut < 0.1, $"a 100 Hz lowpass takes most of a 440 Hz tone away ({cut:F3})");

        var nan = service.Apply(t, d, Device("    return [l * exp(800), r * exp(800)];"));
        var stopped = Render(e);
        var fault = e.CustomDevices.GetFault(t, d);
        double through = Rms(stopped, 4800, 38400) / dryRms;
        yield return (nan.Ok && fault.State == CustomFaultState.NonFinite && Math.Abs(through - 1) < 0.01
            && stopped.Take(64).All(x => x == 0f),
            $"a script that makes infinities is stopped: its block silent, then audio passes through ({fault.State}, {through:F3})");
        service.Apply(t, d, CustomDeviceService.StarterScript);
        double back = Rms(Render(e), 4800, 38400) / dryRms;
        yield return (e.CustomDevices.GetFault(t, d).State == CustomFaultState.Running && Math.Abs(back - 1) < 0.01,
            $"applying a working script runs again ({back:F3})");
    }

    // The engine runs a process() a chunk of samples at a time when nothing in it carries from
    // one sample to the next but call-site state, else sample by sample (research R22). Both
    // must sound the same; a ternary without effects stays on the chunk path.
    private static IEnumerable<(bool, string)> Paths(string dir)
    {
        const string Body = "    const g = 1 - smooth(depth) * (0.5 + 0.5 * lfo(rate));\n    const y = lowpass(l * g, 2000);\n";
        const string Parms = "rate: hz(3, 0.1, 20), depth: percent(80)";
        float[] Run(string script, Action<Nota.Engine.Engine, int, int>? during = null)
        {
            var (e, t, d) = Make(dir);
            using var _ = e;
            var svc = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-paths")));
            svc.Apply(t, d, script, checkpoint: false);
            during?.Invoke(e, t, d);
            return Render(e);
        }
        var chunked = Run(Device(Body + "    return [y, r * g];", parms: Parms), (e, t, d) => e.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 1, 0.3f));
        var single = Run(Device(Body + "    last = y;\n    return [y, r * g];", "let last = 0;", Parms), (e, t, d) => e.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 1, 0.3f));
        double diff = 0;
        for (int i = 0; i < Frames; i++) diff = Math.Max(diff, Math.Abs(chunked[i] - single[i]));
        yield return (diff == 0 && Rms(chunked, 4800, 38400) > 0.05,
            $"a chunked process() sounds exactly like the sample-by-sample one (max difference {diff:E1})");

        const string Loop = "    let y = 0; for (let i = 0; i < 2; i++) { y += sine(440); } ";
        var looped = Run(Device(Loop + "return [y, y];"));
        var reference = Run(Device(Loop + "last = y; return [y, y];", "let last = 0;"));
        yield return (looped.SequenceEqual(reference) && Rms(looped, 4800, 38400) > 0.5,
            "a loop advances its oscillator twice per sample in sample order");

        var rect = Run(Device("    return [l > 0 ? l : 0, r];"));
        var dry = Run(Device("    return [l, r];"));
        bool half = true;
        for (int i = 0; i < Frames; i++) half &= rect[i] == Math.Max(dry[i], 0f);
        yield return (half, "a ternary picks per sample (half-wave rectified)");
        var branchy = Run(Device("    return [l > 0 ? lowpass(l, 20000) : 0, r];"));
        yield return (branchy.All(x => x >= 0) && branchy.Any(x => x > 0.1f), "a ternary with a filter in one side runs only that side");
    }

    // Render one second, block by block, the way the audio callback does (not offline).
    private static float[] RenderLive(Nota.Engine.Engine e)
    {
        e.Transport.Seek(0);
        e.Transport.Play();
        var left = new float[Frames];
        var buf = new float[512 * 2];
        for (int at = 0; at < Frames; at += 512)
        {
            e.Diagnostics.RenderDeviceBlock(buf, 512);
            for (int i = 0; i < 512 && at + i < Frames; i++) left[at + i] = buf[2 * i];
        }
        e.Transport.Stop();
        return left;
    }

    // T080, T083: the tremolo against a reference computed here, within −90 dBFS; its Depth
    // follows automation; the same render live and offline; a new script swapped in while
    // playing cross-fades over 10 ms from the next block, with no step beyond the fade.
    private static IEnumerable<(bool, string)> TremoloAndSwap(string dir)
    {
        const double Floor = 3.2e-5; // −90 dBFS
        string tremolo = Device("    const g = 1 - depth * (0.5 + 0.5 * lfo(rate));\n    return [l * g, r * g];",
            parms: "rate: hz(4, 0.1, 20), depth: percent(50)");
        var (e, t, d) = Make(dir);
        using var _ = e;
        var svc = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-trem")));
        var dry = Render(e);
        svc.Apply(t, d, tremolo, checkpoint: false);
        var wet = Render(e);
        double ph = 0, worst = 0;
        for (int i = 0; i < Frames; i++)
        {
            double g = 1 - 0.5 * (0.5 + 0.5 * Math.Sin(2 * Math.PI * ph));
            worst = Math.Max(worst, Math.Abs(wet[i] - dry[i] * g));
            ph += 4.0 / Sr;
            ph -= Math.Floor(ph);
        }
        yield return (worst < Floor, $"the tremolo matches a reference render within −90 dBFS (worst {20 * Math.Log10(Math.Max(worst, 1e-12)):F0} dBFS)");

        // The LFO runs free across renders, so each starts from the program's initial state.
        e.CustomDevices.ClearFault(t, d);
        var live = RenderLive(e);
        e.CustomDevices.ClearFault(t, d);
        var offline = Render(e);
        double apart = 0;
        for (int i = 0; i < Frames; i++) apart = Math.Max(apart, Math.Abs(live[i] - offline[i]));
        yield return (apart < Floor, $"a live render equals the offline export (max difference {apart:E1})");
        // T100: the editor's CPU chip reads the share of each live block the script takes.
        float load = e.CustomDevices.GetLoad(t, d);
        e.CustomDevices.SetTrusted(t, d, false);
        e.RenderOffline(new float[1024], 512, Sr);
        float off = e.CustomDevices.GetLoad(t, d);
        e.CustomDevices.SetTrusted(t, d, true);
        yield return (load > 0 && load < 0.5f && off == 0 && e.CustomDevices.GetLoad(t, 99) == -1,
            $"a running script reports its share of the block ({load * 100:F2} %), a stopped one 0, a missing device −1");

        var track = e.Tracks.FindById(t)!;
        int lane = track.Automation.Add(AutomationTarget.DeviceParameter, d, 1);
        track.Automation.SetPoints(lane, [new AutomationPoint(0, 0f), new AutomationPoint(2, 1f)]);
        var ramp = Render(e);
        double Swing(int from)
        {
            double lo = double.MaxValue, hi = 0;
            for (int at = from; at + 480 <= from + Sr / 4; at += 480)
            {
                double v = Rms(ramp, at, 480) / Math.Max(1e-9, Rms(dry, at, 480));
                lo = Math.Min(lo, v);
                hi = Math.Max(hi, v);
            }
            return lo / hi;
        }
        double early = Swing(0), late = Swing(3 * Sr / 4);
        yield return (early > 0.7 && late < 0.3, $"Depth follows its automation: shallow at the start, deep at the end (low/high {early:F2} → {late:F2})");

        // Swap: half level, then straight through, applied between two blocks while playing.
        var (e2, t2, d2) = Make(dir);
        using var __ = e2;
        var svc2 = new CustomDeviceService(e2.CustomDevices, e2.Tracks, new TrustStore(Path.Combine(dir, "trust-swap")));
        var dry2 = Render(e2);
        svc2.Apply(t2, d2, Device("    return [l * 0.5, r * 0.5];"), checkpoint: false);
        e2.Transport.Seek(0);
        e2.Transport.Play();
        var outL = new float[Frames];
        var buf = new float[512 * 2];
        const int SwapBlock = 10;
        for (int blk = 0; blk * 512 < Frames; blk++)
        {
            if (blk == SwapBlock) svc2.Apply(t2, d2, Device("    return [l, r];"), checkpoint: false);
            e2.RenderOffline(buf, 512, Sr);
            for (int i = 0; i < 512 && blk * 512 + i < Frames; i++) outL[blk * 512 + i] = buf[2 * i];
        }
        e2.Transport.Stop();
        int at0 = SwapBlock * 512, fade = Sr / 100;
        double before = 0, during = 0, after = 0;
        for (int i = 0; i < at0; i++) before = Math.Max(before, Math.Abs(outL[i] - 0.5 * dry2[i]));
        for (int k = 0; k < fade; k++)
        {
            double g = (double)(fade - k) / fade; // the old program's share
            during = Math.Max(during, Math.Abs(outL[at0 + k] - dry2[at0 + k] * ((1 - g) + 0.5 * g)));
        }
        for (int i = at0 + fade; i < Frames; i++) after = Math.Max(after, Math.Abs(outL[i] - dry2[i]));
        yield return (before < Floor && during < Floor && after < Floor,
            $"a script applied while playing is heard from the next block, cross-faded over 10 ms with no step (errors {before:E1} / {during:E1} / {after:E1})");
    }

    private static IEnumerable<(bool, string)> UndoAndTrust(string dir)
    {
        var (e, t, d) = Make(dir);
        using var _ = e;
        string trustDir = Path.Combine(dir, "trust-b");
        var service = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(trustDir));
        double dry = Rms(Render(e), 4800, 38400);
        string halfSrc = Device("    return [l * 0.5, r * 0.5];");
        string quarterSrc = Device("    return [l * 0.25, r * 0.25];");
        var a = service.Apply(t, d, halfSrc);
        var b = service.Apply(t, d, quarterSrc);
        double q = Rms(Render(e), 4800, 38400) / dry;
        yield return (a.Ok && b.Ok && Math.Abs(q - 0.25) < 0.01, $"the second apply runs ({q:F3})");
        bool undone = e.History.Undo();
        bool asks = e.CustomDevices.GetFingerprint(t, d) == a.Fingerprint && e.CustomDevices.GetFingerprint(t, d, running: true) == b.Fingerprint;
        int synced = service.Sync();
        double h = Rms(Render(e), 4800, 38400) / dry;
        yield return (undone && asks && synced == 1 && Math.Abs(h - 0.5) < 0.01,
            $"undo brings back the earlier script, one step per apply ({h:F3}, asked {asks}, synced {synced})");
        yield return (service.SourceOf(t, d) == halfSrc, "after undo the editor's source is the earlier script");
        e.History.Redo();
        service.Sync();
        double r = Rms(Render(e), 4800, 38400) / dry;
        yield return (Math.Abs(r - 0.25) < 0.01 && service.SourceOf(t, d) == quarterSrc, $"redo applies the later script again ({r:F3})");

        // Another Nota (an empty trust store) does not run what it has not allowed.
        var stranger = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-c")));
        ((Nota.Application.IProjectCustomDevices)stranger).Apply(((Nota.Application.IProjectCustomDevices)service).Capture());
        double passthrough = Rms(Render(e), 4800, 38400) / dry;
        yield return (e.CustomDevices.GetFault(t, d).State == CustomFaultState.Untrusted && stranger.UntrustedCount() == 1 && Math.Abs(passthrough - 1) < 0.01,
            $"a script this Nota has not allowed stays off and passes audio through ({passthrough:F3})");
        stranger.Allow(t, d);
        double allowed = Rms(Render(e), 4800, 38400) / dry;
        yield return (e.CustomDevices.GetFault(t, d).State == CustomFaultState.Running && stranger.UntrustedCount() == 0 && Math.Abs(allowed - 0.25) < 0.01,
            $"Allow turns it on ({allowed:F3})");
    }

    private static IEnumerable<(bool, string)> RackRoundTrip(string dir)
    {
        string project = Path.Combine(dir, "rack.nota");
        string source = Device("    return [l * x, r * x];", parms: "x: number(0.5, 0, 1)");
        var trust = new TrustStore(Path.Combine(dir, "trust-rack"));
        string fp;
        {
            var (e, t, d) = Make(dir);
            using var owner = e;
            var svc = new CustomDeviceService(e.CustomDevices, e.Tracks, trust);
            fp = svc.Apply(t, d, source).Fingerprint;
            yield return (fp.Length == 64, "a unitless one-character parameter is accepted");
            int rack = e.Tracks.FindById(t)!.Devices.GroupDevices(-1, 0, false, d, 1);
            yield return (rack >= 0 && svc.Devices().Any(x => x.Chain != 0), "grouped custom effect stays discoverable");
            var store = e.ProjectStore();
            store.CustomDevices = svc;
            store.Save(new TransportState(120, 1, false, false), project);
        }
        using var reopened = new Nota.Engine.Engine();
        var service = new CustomDeviceService(reopened.CustomDevices, reopened.Tracks, trust);
        var loadStore = reopened.ProjectStore();
        loadStore.CustomDevices = service;
        loadStore.Load(project);
        reopened.RenderOffline(new float[256], 128, Sr);
        yield return (File.Exists(Path.Combine(project, "custom", fp + ".js")) &&
            service.Devices().Any(x => x.Chain != 0 && reopened.CustomDevices.GetFingerprint(x.Track, x.Device, true, x.Chain) == fp),
            "a rack child regains its program from the project bundle");
    }

    private static IEnumerable<(bool, string)> SaveAndOpen(string dir)
    {
        string project = Path.Combine(dir, "project.nota");
        string trustDir = Path.Combine(dir, "trust-d");
        string libDir = Path.Combine(dir, "scripting", "devices");
        string source = Device("    const g = dbToGain(gain);\n    return [l * g, r * g];", parms: "gain: db(0, -24, 24)");
        string fp;
        {
            var (e, t, d) = Make(dir);
            using var _ = e;
            var service = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(trustDir), libDir);
            service.Apply(t, d, Device("    return [l, r];", parms: "gain: db(0, -24, 24), mix: percent(50)"));
            service.Apply(t, d, Device("    return [l, r];", parms: "mix: percent(50), gain: db(0, -24, 24)"));
            yield return (service.ParamsOf(t, d) is [{ Slot: 1 }, { Slot: 0 }], "reordering controls preserves automation addresses");
            fp = service.Apply(t, d, source).Fingerprint;
            e.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 0, 0.375f);   // −6 dB
            var store = e.ProjectStore();
            store.CustomDevices = service;
            store.Save(new TransportState(120, 1, false, false), project);
        }
        yield return (File.Exists(Path.Combine(project, "custom", fp + ".js")), "the project keeps the script as custom/<fingerprint>.js");
        {
            using var e = new Nota.Engine.Engine();
            var service = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(trustDir));
            var store = e.ProjectStore();
            store.CustomDevices = service;
            store.Load(project);
            var (t, d, _) = service.Devices().Single();
            e.RenderOffline(new float[256], 128, Sr);
            bool runs = e.CustomDevices.GetFingerprint(t, d, running: true) == fp && e.CustomDevices.GetFault(t, d).State == CustomFaultState.Running;
            yield return (runs && service.SourceOf(t, d) == source, "an opened project's custom device runs its script again");
            double db = e.CustomDevices.GetParamDisplay(t, d, 0);
            yield return (Math.Abs(db + 6) < 0.01, $"and keeps its parameter value ({db:F2} dB)");
            service.Apply(t, d, Device("    return [l, r];", parms: "depth: percent(10), gain: db(0, -24, 24)"));
            yield return (service.ParamsOf(t, d) is [{ Slot: 2 }, { Slot: 0 }], "removed automation slots stay reserved across save and reload");
        }
        // T098: the script also went to the library; a project without it finds it there.
        yield return (File.Exists(Path.Combine(libDir, fp + ".js")), "an applied script is kept in scripting/devices/");
        File.Delete(Path.Combine(project, "custom", fp + ".js"));
        foreach (var withLibrary in new[] { false, true })
        {
            using var e = new Nota.Engine.Engine();
            var service = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(trustDir), withLibrary ? libDir : null);
            var store = e.ProjectStore();
            store.CustomDevices = service;
            store.Load(project);
            var (t, d, _) = service.Devices().Single();
            e.RenderOffline(new float[256], 128, Sr);
            bool runs = e.CustomDevices.GetFingerprint(t, d, running: true) == fp && service.SourceOf(t, d) == source;
            yield return (withLibrary ? runs : !runs && service.SourceOf(t, d) is null,
                withLibrary ? "a project missing a script gets it from the library and runs" : "without the library that device has no script");
        }
    }

    // The Assistant's operations (T104): read the library and a device, check, draft — never run.
    private static IEnumerable<(bool, string)> Assistant(string dir)
    {
        var (e, t, d) = Make(dir);
        using var _ = e;
        var service = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-e")));
        Nota.Mcp.ICustomDeviceAuthoring ai = service;
        service.Apply(t, d, CustomDeviceService.StarterScript);
        yield return (ai.Library().Any(f => f.Name == "lowpass" && f.Args.Contains("q=0.7071")), "list_dsp_library names the functions and their defaults");
        var read = ai.Read(t, d);
        yield return (read.State == "running" && read.Source == CustomDeviceService.StarterScript && read.Params is ["gain = 0.0\u2009dB"],
            $"read_custom_device gives the script, its state and its parameters ({read.State}; {string.Join(", ", read.Params)})");
        yield return (ai.Check(Device("    while (true) {}")) is [var first] && first.Contains("no fixed bound"), "check_dsp names the problem");
        bool refused = false;
        try { ai.Draft(t, d, Device("    return nope;"), "assistant", ""); } catch (ArgumentException) { refused = true; }
        yield return (refused && service.DraftOf(t, d) is null, "draft_custom_device refuses a script that does not compile");
        string quiet = Device("    return [l * 0, r * 0];");
        ai.Draft(t, d, quiet, "assistant", "mute it");
        double level = Rms(Render(e), 4800, 38400);
        yield return (service.DraftOf(t, d)?.Request == "mute it" && level > 0.1, $"a draft waits and does not run ({level:F3})");
        service.Apply(t, d, quiet);
        yield return (service.DraftOf(t, d) is null && Rms(Render(e), 4800, 38400) < 1e-6, "applying the draft runs it and clears it");
    }

    // SC-012 (T085): a script costs at most three times a comparable built-in effect. Eight
    // copies on one track, two seconds rendered, the median of seven runs after warm-up. (The perf gate's
    // harness is also built against older engines, which have no custom devices.)
    private static IEnumerable<(bool, string)> Cost(string dir)
    {
        const int Copies = 8;
        string tremolo = Device("    const g = 1 - depth * (0.5 + 0.5 * lfo(rate));\n    return [l * g, r * g];",
            parms: "rate: hz(4, 0.1, 20), depth: percent(50)");
        string drive = Device("    const k = dbToGain(smooth(amount));\n    return [tanh(l * k) / k, tanh(r * k) / k];", parms: "amount: db(12, 0, 36)");
        double Time(int builtin, string? script)
        {
            var e = new Nota.Engine.Engine();
            using var _ = e;
            e.Transport.SetBpm(120);
            var track = e.Tracks.AddAudio();
            track.Clips.AddAudio(Wav(dir), 0.0);
            var svc = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-perf")));
            for (int i = 0; i < Copies; i++)
            {
                int d = track.Devices.AddAudioEffectIndex(script is null ? builtin : CustomDeviceService.AudioKind);
                if (script is not null) svc.Apply(track.Id, d, script, checkpoint: false);
            }
            var buf = new float[512 * 2];
            e.RenderOffline(buf, 512, Sr);
            var times = new double[7];
            for (int run = -1; run < times.Length; run++)
            {
                e.Transport.Seek(0);
                e.Transport.Play();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int at = 0; at < 2 * Sr; at += 512) e.RenderOffline(buf, 512, Sr);
                if (run >= 0) times[run] = sw.Elapsed.TotalMilliseconds;
                e.Transport.Stop();
            }
            Array.Sort(times);
            return times[times.Length / 2];
        }
        double orbit = Time(9, null), trem = Time(0, tremolo);
        double vintage = Time(8, null), soft = Time(0, drive);
        yield return (trem <= 3.0 * orbit, $"a tremolo script costs {trem / orbit:F2}x Nota Orbit ({trem:F0} vs {orbit:F0} ms for 8 copies, 2 s) — at most 3x (SC-012)");
        yield return (soft <= 3.0 * vintage, $"a soft-drive script costs {soft / vintage:F2}x Nota Vintage ({soft:F0} vs {vintage:F0} ms) — at most 3x (SC-012)");
    }
}
