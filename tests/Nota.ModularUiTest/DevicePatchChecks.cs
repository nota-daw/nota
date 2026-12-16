// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Nota.App.CustomDevices;
using Nota.App.Scripting;
using Nota.Engine;
using Nota.Scripting.Devices;
using Nota.Scripting.Patches;
using Nota.Scripting.Trust;

// The device editor's Patch view (specs/127 step 7, T130–T132): a code-written device shows as
// one script box; Start a patch draws it; a patch applies as the device's source; a formula
// error rings its box; Convert to code makes the lowered code the source; boxes changed since
// the applied version are ringed. With a directory argument the window is also captured.
internal static class DevicePatchChecks
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

    private static object? Call(object o, string name, params object?[] args) =>
        o.GetType().GetMethods(Any).First(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(o, args);

    private static T Get<T>(object o, string name) =>
        (T)(o.GetType().GetField(name, Any)?.GetValue(o) ?? o.GetType().GetProperty(name, Any)!.GetValue(o))!;

    internal static void Run(Action<bool, string> check, Action pump, string? captures)
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-device-patch-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        using var e = new Engine();
        var track = e.Tracks.AddAudio();
        int d = track.Devices.AddAudioEffectIndex(CustomDeviceService.AudioKind);
        e.RenderOffline(new float[256], 128, 48000);
        var svc = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust")));
        svc.Apply(track.Id, d, CustomDeviceService.StarterScript, checkpoint: false);

        DeviceEditorWindow.Show(svc, e.CustomDevices, e.Tracks, track.Id, d, null, () => { });
        pump();
        var open = (System.Collections.IDictionary)typeof(DeviceEditorWindow).GetField("Open", Any)!.GetValue(null)!;
        var window = open.Values.Cast<DeviceEditorWindow>().Single();
        var view = Get<DevicePatchView>(window, "_patchView");
        var board = Get<PatchBoard>(view, "_board");
        int Boxes() => Get<System.Collections.IDictionary>(board, "_byId").Count;
        string Working() => Get<string>(window, "Working");

        Call(window, "ShowView", 1);
        pump();
        check(view.IsVisible && !view.IsPatch && Boxes() == 1, "a code-written device shows in Patch as one script box");

        Call(view, "StartPatch");
        pump();
        check(view.IsPatch && PatchDocument.Looks(Working()) && Boxes() == 2, "Start a patch draws the device: in wired to out");
        Call(view, "Undo");
        pump();
        check(!view.IsPatch && Working() == CustomDeviceService.StarterScript, "Undo brings the code back");

        // A tremolo with a formula box, applied as the device's source.
        string tremolo = Tremolo("let phase = 0\nphase = wrap(phase + rate / sr, 1)\nout = 1 - depth * (0.5 + 0.5 * sin(tau * phase))");
        Call(window, "SetWorking", tremolo);
        Call(window, "Check");
        pump();
        check(Boxes() == 5 && Get<IReadOnlyDictionary<string, string>>(board, "_errors").Count == 0, "the tremolo patch is drawn with no problem");
        Call(window, "Apply");
        pump();
        check(svc.SourceOf(track.Id, d) == tremolo, "Apply makes the patch the device's source");
        if (captures is not null)
        {
            Directory.CreateDirectory(captures);
            window.Width = 1180;
            window.Height = 680;
            pump();
            using var frame = window.CaptureRenderedFrame();
            frame?.Save(Path.Combine(captures, "device-patch.png"));
        }

        // A formula typo rings the formula box; the applied program keeps playing.
        Call(window, "SetWorking", Tremolo("let phase = 0\nout = sinn(depth)"));
        Call(window, "Check");
        pump();
        var errors = Get<IReadOnlyDictionary<string, string>>(board, "_errors");
        check(errors.TryGetValue("lfo", out var why) && why.Contains("Line 2, col 7"), $"a formula error rings its box with its line and column ({why})");
        check(svc.SourceOf(track.Id, d) == tremolo, "the device keeps the version that compiled");
        var marks = Get<IReadOnlyDictionary<string, Avalonia.Media.IBrush>>(board, "_marks");
        check(marks.Keys.SequenceEqual(["lfo"]), "the box changed since the applied version is ringed");
        if (captures is not null)
        {
            using var frame = window.CaptureRenderedFrame();
            frame?.Save(Path.Combine(captures, "device-patch-error.png"));
        }

        // Convert to code: the lowered script becomes the source, shown in Code.
        Call(window, "SetWorking", tremolo);
        pump();
        Call(view, "Convert");
        pump();
        check(!PatchDocument.Looks(Working()) && Working().Contains("export default device") && !view.IsVisible
            && svc.Check(Working()).Count == 0, "Convert to code makes the lowered code the source, in the Code view");
        window.Close();
        pump();
        try { Directory.Delete(dir, true); } catch (IOException) { }
    }

    private static string Tremolo(string formula)
    {
        var doc = new PatchDocument("audioEffect", "Tremolo");
        doc.SetParams([
            new PatchParam("rate", "Rate", 0.1, 20, 4, "Hz", "log", []),
            new PatchParam("depth", "Depth", 0, 1, 0.6, "%", "linear", []),
        ]);
        doc.AddBlock("audio.in", 20, 40, id: "in");
        doc.AddBlock("param.out", 20, 160, id: "p");
        doc.AddBlock("formula", 230, 150, id: "lfo");
        doc.SetFormula("lfo", ["rate", "depth"], ["out"], formula);
        doc.AddBlock("audio.gain", 520, 40, id: "g");
        doc.AddBlock("audio.out", 720, 40, id: "out");
        foreach (var (a, b) in new[] { ("in.out", "g.in"), ("p.rate", "lfo.rate"), ("p.depth", "lfo.depth"), ("lfo.out", "g.amount"), ("g.out", "out.in") })
            doc.AddWire(PatchWire.Parse(a, b)!);
        return doc.ToJson();
    }
}
