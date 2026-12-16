// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Reflection;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Nota.App;
using Nota.App.CustomDevices;
using Nota.App.Scripting;
using Nota.Application;
using Nota.Engine;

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
        int d = track.Devices.AddAudioEffectIndex(CustomDeviceKinds.Audio);
        e.RenderOffline(new float[256], 128, 48000);
        // The scripts service, by name: the harness stays off Nota.Scripting like the app's views.
        var trust = Activator.CreateInstance(Type.GetType("Nota.Scripting.Trust.TrustStore, Nota.Scripting", true)!, Path.Combine(dir, "trust"))!;
        var svc = (ICustomDeviceEditing)Activator.CreateInstance(Type.GetType("Nota.Scripting.Devices.CustomDeviceService, Nota.Scripting", true)!,
            e.CustomDevices, e.Tracks, trust, null)!;
        string starter = svc.StarterScript(d, 0);
        svc.Apply(track.Id, d, starter, false, 0);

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
        check(view.IsPatch && IsPatch(Working()) && Boxes() == 2, "Start a patch draws the device: in wired to out");
        Call(view, "Undo");
        pump();
        check(!view.IsPatch && Working() == starter, "Undo brings the code back");

        // A tremolo with a formula box, applied as the device's source.
        string tremolo = Tremolo("let phase = 0\nphase = wrap(phase + rate / sr, 1)\nout = 1 - depth * (0.5 + 0.5 * sin(tau * phase))");
        Call(window, "SetWorking", tremolo);
        Call(window, "Check");
        pump();
        check(Boxes() == 5 && Get<IReadOnlyDictionary<string, string>>(board, "_errors").Count == 0, "the tremolo patch is drawn with no problem");
        Call(window, "Apply");
        pump();
        check(svc.SourceOf(track.Id, d, 0) == tremolo, "Apply makes the patch the device's source");
        if (captures is not null)
        {
            Directory.CreateDirectory(captures);
            window.Width = 1180;
            window.Height = 680;
            pump();
            using var frame = window.CaptureRenderedFrame();
            frame?.Save(Path.Combine(captures, "device-patch.png"));
        }

        // Card layout (T131): a section holding Depth; the card keeps Rate after the sections.
        var cardBtn = Get<Avalonia.Controls.Primitives.ToggleButton>(view, "_cardBtn");
        var cardEditor = Get<CardLayoutEditor>(view, "_card");
        cardBtn.IsChecked = true;
        pump();
        check(cardEditor.IsVisible && !board.IsVisible, "Card shows the card layout in place of the board");
        Call(cardEditor, "Write", (IReadOnlyList<CustomCardSection>)[new("Shape", ["depth"])]);
        pump();
        check(Working().Contains("\"sections\"") && Working().Contains("\"Shape\""), "a section is written into the patch's card");
        if (captures is not null)
        {
            using var frame = window.CaptureRenderedFrame();
            frame?.Save(Path.Combine(captures, "device-patch-card.png"));
        }
        Call(window, "Apply");
        pump();
        var layout = svc.CardOf(track.Id, d, 0);
        check(layout is [{ Title: "Shape", Params: ["depth"] }], "the applied device's card has the section");
        string sectioned = Working();

        // The device card draws the section with its title and Depth, then Rate after it.
        CustomDeviceUi.Use(() => svc, () => e.CustomDevices);
        var ctx = new DeviceCardContext(track.Id, _ => { }, () => { }, (_, _, _, _) => { }, _ => { }, _ => { }, () => 0, _ => { },
            _ => { }, () => { }, () => { }, _ => { }, () => { });
        var access = new CustomParamAccess(_ => 0.5, _ => 0.5, (_, _) => { }, _ => { }, _ => { }, (_, _, _) => { });
        var body = CustomDeviceCard.Build(ctx, d, 0, access, sections: true, edit: null);
        var host = new Window { Width = 700, Height = 260, Content = body };
        host.Show();
        pump();
        var texts = body.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        int shape = texts.IndexOf("Shape"), depth = texts.IndexOf("depth"), rate = texts.IndexOf("rate");
        check(shape >= 0 && shape < depth && depth < rate, $"the card draws the section, its knob, then the rest ({string.Join(" | ", texts)})");
        if (captures is not null)
        {
            using var frame = host.CaptureRenderedFrame();
            frame?.Save(Path.Combine(captures, "device-card-sections.png"));
        }
        host.Close();
        CustomDeviceUi.Use(() => null, () => null);
        Call(view, "Undo");
        pump();
        check(!Working().Contains("\"sections\""), "a card change is one undo step of the patch");
        cardBtn.IsChecked = false;
        pump();
        Call(window, "SetWorking", sectioned);
        Call(window, "Apply");
        tremolo = sectioned;

        // A formula typo rings the formula box; the applied program keeps playing.
        Call(window, "SetWorking", Tremolo("let phase = 0\nout = sinn(depth)"));
        Call(window, "Check");
        pump();
        var errors = Get<IReadOnlyDictionary<string, string>>(board, "_errors");
        check(errors.TryGetValue("lfo", out var why) && why.Contains("Line 2, col 7"), $"a formula error rings its box with its line and column ({why})");
        check(svc.SourceOf(track.Id, d, 0) == tremolo, "the device keeps the version that compiled");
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
        check(!IsPatch(Working()) && Working().Contains("export default device") && !view.IsVisible
            && svc.Check(Working()).Count == 0, "Convert to code makes the lowered code the source, in the Code view");
        window.Close();
        pump();
        try { Directory.Delete(dir, true); } catch (IOException) { }
    }

    private static bool IsPatch(string text) => text.Contains("\"nota.patch\"", StringComparison.Ordinal);

    // The tremolo of the smoke test's DevicePatchTests, written as the patch's JSON.
    private static string Tremolo(string formula) =>
        new JsonObject
        {
            ["format"] = "nota.patch", ["formatVersion"] = 1, ["kind"] = "audioEffect",
            ["meta"] = new JsonObject { ["name"] = "Tremolo", ["description"] = "" },
            ["params"] = JsonNode.Parse("""
                [ { "id": "rate", "name": "Rate", "min": 0.1, "max": 20, "default": 4, "unit": "Hz", "curve": "log" },
                  { "id": "depth", "name": "Depth", "min": 0, "max": 1, "default": 0.6, "unit": "%" } ]
                """),
            ["blocks"] = new JsonArray(
                Block("in", "audio.in"), Block("p", "param.out"),
                new JsonObject
                {
                    ["id"] = "lfo", ["type"] = "formula", ["params"] = new JsonObject(),
                    ["inputs"] = new JsonArray("rate", "depth"), ["outputs"] = new JsonArray("out"), ["formula"] = formula,
                },
                Block("g", "audio.gain"), Block("out", "audio.out")),
            ["wires"] = new JsonArray(
                Wire("in.out", "g.in"), Wire("p.rate", "lfo.rate"), Wire("p.depth", "lfo.depth"), Wire("lfo.out", "g.amount"), Wire("g.out", "out.in")),
            ["layout"] = JsonNode.Parse("""{ "in": [20, 40], "p": [20, 160], "lfo": [230, 150], "g": [520, 40], "out": [720, 40] }"""),
        }.ToJsonString();

    private static JsonObject Block(string id, string type) => new() { ["id"] = id, ["type"] = type, ["params"] = new JsonObject() };

    private static JsonObject Wire(string from, string to) => new() { ["from"] = from, ["to"] = to };
}
