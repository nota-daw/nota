// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Nota.App;
using Nota.App.CustomDevices;
using Nota.App.Scripting;
using Nota.Application;
using Nota.Application.Patches;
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

    /// <summary>The scripts service, by name: the harness stays off Nota.Scripting like the app's views.</summary>
    internal static ICustomDeviceEditing Scripts(Engine e, string dir)
    {
        var trust = Activator.CreateInstance(Type.GetType("Nota.Scripting.Trust.TrustStore, Nota.Scripting", true)!, Path.Combine(dir, "trust"))!;
        return (ICustomDeviceEditing)Activator.CreateInstance(Type.GetType("Nota.Scripting.Devices.CustomDeviceService, Nota.Scripting", true)!,
            e.CustomDevices, e.Tracks, trust, null)!;
    }

    internal static void Run(Action<bool, string> check, Action pump, string? captures)
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-device-patch-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        using var e = new Engine();
        var track = e.Tracks.AddAudio();
        int d = track.Devices.AddAudioEffectIndex(CustomDeviceKinds.Audio);
        e.RenderOffline(new float[256], 128, 48000);
        var svc = Scripts(e, dir);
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

        // Convert to code, look at the code, come back: Patch shows that code, not a new patch.
        Call(view, "Convert");
        pump();
        string converted = Working();
        Call(window, "ShowView", 0);
        pump();
        Call(window, "ShowView", 1);
        pump();
        check(!IsPatch(converted) && Working() == converted && !view.IsPatch && Boxes() == 1,
            "after Convert to code, Patch shows the code as one script box, not the starting patch");
        // Where Convert to code was, the toolbar now offers Back to the patch, not Start a patch.
        var back = Get<Button>(view, "_back");
        check(back.IsVisible && !Get<Button>(view, "_start").IsVisible, "after Convert to code the toolbar offers Back to the patch, not Start a patch");
        Call(view, "Back");
        pump();
        check(Working() == tremolo && view.IsPatch && Boxes() == 5, "Back to the patch brings the converted patch back");
        Call(view, "Undo");
        pump();
        check(Working() == converted && back.IsVisible, "Undo after Back returns to the code");
        Call(view, "Undo");
        pump();
        check(Working() == tremolo, "and Undo again is the patch before Convert");

        // The parameter table keeps each field in its column, even with the app theme's 64 px
        // minimum text box width (this harness has no Fluent theme, so it is set here).
        window.Styles.Add(new Avalonia.Styling.Style(x => Avalonia.Styling.Selectors.OfType<TextBox>(x)) { Setters = { new Avalonia.Styling.Setter(Layoutable.MinWidthProperty, 64.0) } });
        window.Width = 1180;
        pump();
        var paramsPanel = Get<DevicePatchParams>(view, "_params");
        var fields = paramsPanel.GetVisualDescendants().OfType<TextBox>().Where(t => t.IsEffectivelyVisible).ToList();
        var spans = fields.Select(t => (Top: t.TranslatePoint(new Point(0, 0), paramsPanel)!.Value, t.Bounds.Width)).ToList();
        bool apart = fields.Count >= 10 && Enumerable.Range(0, spans.Count).All(i => Enumerable.Range(0, spans.Count).All(j =>
        {
            var (a, b) = (spans[i], spans[j]);
            return i == j || Math.Abs(a.Top.Y - b.Top.Y) > 1 || a.Top.X + a.Width <= b.Top.X + 0.5 || b.Top.X + b.Width <= a.Top.X + 0.5;
        }));
        check(apart, $"the parameter fields stay in their columns ({fields.Count} fields)");
        check(!paramsPanel.GetVisualDescendants().OfType<ScrollViewer>().Any(v => !v.GetVisualAncestors().OfType<TextBox>().Any()), "the parameters scroll with the inspector, not on their own");
        if (captures is not null)
        {
            Directory.CreateDirectory(captures);
            window.Width = 1180;
            window.Height = 680;
            pump();
            using var frame = window.CaptureRenderedFrame();
            frame?.Save(Path.Combine(captures, "device-patch.png"));
        }

        // Searching the boxes (T130): the list narrows, the first match is highlighted, and a box
        // already on the board is listed under it; a click on that shows the box.
        var search = Get<TextBox>(view, "_search");
        search.Text = "lfo";
        pump();
        var shown = Get<List<BlockDef>>(view, "_shown");
        check(Get<int>(view, "_hi") == 0, "a search highlights its first match");
        Call(view, "Reveal", "lfo");
        pump();
        check(board.SelectedBox == "lfo", "a box found on the board is picked when shown");
        var inspector = Get<PatchInspector>(view, "_inspector");
        var said = inspector.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        check(said.Contains("lfo") && said.Contains("Formula"), $"the inspector shows the picked box ({string.Join(" | ", said.Take(8))})");
        search.Text = "";
        board.Zoom = 2;
        pump();
        var p0 = board.ToPatch(new Avalonia.Point(200, 100));
        var p1 = board.ToPatch(new Avalonia.Point(300, 100));
        check(Math.Abs(p1.X - p0.X - 50) < 1e-6, $"at 200 % a board pixel is half a patch pixel ({p1.X - p0.X})");
        board.Fit();
        pump();
        check(board.Zoom <= 1.25 && board.Extents().All(b => board.Viewport.Contains(b.Box)), "Fit shows every box");

        // The card (T131): a section titled Shape with a Depth knob and a scope of tap 0; the card
        // shows what was placed, where it was placed.
        Call(window, "ShowView", 2);
        pump();
        var designer = Get<CardDesigner>(view, "_designer");
        check(designer.IsVisible && !board.IsEffectivelyVisible, "Card shows the card designer in place of the board");
        var palette = Get<StackPanel>(designer, "_palette").GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        check(palette.Contains("Knob") && palette.Contains("Scope") && palette.Contains("depth"), "the palette lists the controls and the parameters");
        List<CardControl> placed =
        [
            new(CardControlTypes.Section, 8, 8, 240, 208, Text: "Shape"),
            new(CardControlTypes.Knob, 24, 40, Param: "depth", Size: 44),
            new(CardControlTypes.Scope, 272, 16, 200, 96, Tap: 0),
        ];
        Call(designer, "Commit", placed, 1);
        pump();
        check(Working().Contains("\"controls\"") && Working().Contains("\"Shape\""), "the placed controls are written into the patch's card");
        check(Get<int>(designer, "_selected") == 1, "the control just placed is picked");
        Call(designer, "OnKey", designer, new KeyEventArgs { Key = Key.Right, RoutedEvent = InputElement.KeyDownEvent });
        pump();
        check(Working().Contains("\"x\": 32"), "an arrow nudges the picked control a grid step");
        if (captures is not null)
        {
            using var frame = window.CaptureRenderedFrame();
            frame?.Save(Path.Combine(captures, "device-patch-card.png"));
        }
        Call(window, "Apply");
        pump();
        check(svc.CardJsonOf(track.Id, d, 0)?["controls"] is System.Text.Json.Nodes.JsonArray { Count: 3 }, "the applied device's card has the controls");
        string sectioned = Working();

        // The device card draws them where they were placed: the section, Depth in it, the scope;
        // Rate, not placed, is not on it.
        CustomDeviceUi.Use(() => svc, () => e.CustomDevices);
        var ctx = new DeviceCardContext(track.Id, _ => { }, () => { }, (_, _, _, _) => { }, _ => { }, _ => { }, () => 0, _ => { },
            _ => { }, () => { }, () => { }, _ => { }, () => { }, targetTrack: track);
        var body = new CustomDeviceBody().Build(ctx, d);
        var host = new Window { Width = 700, Height = 260, Content = body };
        host.Show();
        pump();
        var texts = body.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        check(texts.Contains("Shape") && texts.Contains("depth") && !texts.Contains("rate"), $"the card draws what was placed ({string.Join(" | ", texts)})");
        var knob = body.GetVisualDescendants().OfType<Knob>().Single();
        check(Math.Abs(knob.Bounds.Width - 44) < 0.5, $"the knob has the size it was given ({knob.Bounds.Width})");
        check(body.GetVisualDescendants().Any(v => v.GetType().Name == "ScopeView" && v.Bounds.Width > 150), "the card draws the scope");
        if (captures is not null)
        {
            using var frame = host.CaptureRenderedFrame();
            frame?.Save(Path.Combine(captures, "device-card-free.png"));
        }
        host.Close();
        CustomDeviceUi.Use(() => null, () => null);
        Call(view, "Undo");
        Call(view, "Undo");
        pump();
        check(!Working().Contains("\"controls\""), "each card change is one undo step of the patch");
        Call(window, "ShowView", 1);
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
        // The code fills the window's width, also scrolled to lines shorter than the first ones.
        var code = Get<Control>(window, "_code");
        code.GetVisualDescendants().OfType<ScrollViewer>().First().Offset = new Vector(0, 100000);
        pump();
        double full = window.ClientSize.Width;
        check(Math.Abs(code.Bounds.Width - full) < 2, $"the code fills the window's width when scrolled ({code.Bounds.Width:0} of {full:0})");
        if (captures is not null)
        {
            code.GetVisualDescendants().OfType<ScrollViewer>().First().Offset = default;
            pump();
            using var frame = window.CaptureRenderedFrame();
            frame?.Save(Path.Combine(captures, "device-code.png"));
        }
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
