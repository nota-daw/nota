// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Scripts panel in a real window (specs/128, package 067): the picker, saving, a run that
// changes the project as one undo step, a run that fails, a draft, and a project's untrusted script.

using System.Reflection;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.App.Scripting;
using Nota.Application;
using Nota.Application.Scripts;
using Nota.Presentation;

internal static class ScriptsPanelChecks
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    public static void Run(Action<bool, string> check, Action pump)
    {
        var services = App.Services;
        var settings = services.GetRequiredService<ISettingsService>();
        settings.Current.McpEnabled = settings.Current.RemoteEnabled = false;
        var vm = services.GetRequiredService<MainWindowViewModel>();
        vm.Engine.Audio.Stop();
        var window = new MainWindow { DataContext = vm, Width = 1400, Height = 900 };
        window.Show();
        pump();
        typeof(MainWindow).GetMethod("ShowScripts", Private)!.Invoke(window, null);
        pump();
        var panel = window.GetVisualDescendants().OfType<ScriptsPanel>().Single();
        T Part<T>(string name) => (T)typeof(ScriptsPanel).GetField(name, Private)!.GetValue(panel)!;
        var editor = Part<CodeEditor>("_editor");
        var run = Part<Button>("_runBtn");
        var picker = Part<object>("_pick");
        var list = (StackPanel)picker.GetType().GetField("_list", Private)!.GetValue(picker)!;
        var rows = (StackPanel)Part<object>("_console").GetType().GetField("_rows", Private)!.GetValue(Part<object>("_console"))!;
        Border Bar(string name) => ((ValueTuple<Border, TextBlock>)typeof(ScriptsPanel).GetField(name, Private)!.GetValue(panel)!).Item1;
        string Lines() => string.Join(" | ", rows.Children.OfType<Panel>().Select(r => r.Children.OfType<SelectableTextBlock>().Single().Text));
        string Names() => string.Join(", ", list.Children.OfType<Border>().Select(b => ((Panel)b.Child!).Children.OfType<TextBlock>().Single().Text));
        void RunScript()
        {
            int before = rows.Children.Count;
            run.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            for (long end = Environment.TickCount64 + 10_000; Environment.TickCount64 < end && (panel.Running || rows.Children.Count == before); Thread.Sleep(10)) pump();
            pump();
        }

        // ---- a new script is picked, typed in and saved
        panel.NewScript();
        pump();
        var item = panel.Current!;
        check(editor.Text == item.Source && item.Source.Contains("get_transport"), "a new script opens with the template");
        check(Names() == item.Name, $"the picker lists it ({Names()})");
        editor.Text = "nota.add_audio_track();\nnota.add_audio_track();";
        pump();
        check(Part<TextBlock>("_meta").Text!.Contains(" · "), $"typing marks it edited ({Part<TextBlock>("_meta").Text})");
        panel.SaveIfEdited();
        pump();
        check(item.Source == editor.Text && item.Source.Contains("add_audio_track"), $"saving keeps the text (version {item.Version})");
        check(!Part<TextBlock>("_meta").Text!.Contains(" · "), $"saving clears the edited mark ({Part<TextBlock>("_meta").Text})");

        // ---- a run changes the project as one undo step; a failing one says where
        int tracks = vm.Engine.Tracks.Count;
        RunScript();
        check(vm.Engine.Tracks.Count == tracks + 2, $"the run added two tracks ({tracks} -> {vm.Engine.Tracks.Count}): {Lines()}");
        vm.Engine.History.Undo();
        check(vm.Engine.Tracks.Count == tracks, $"one undo takes both back ({vm.Engine.Tracks.Count})");
        editor.Text = "log('one');\nthrow new Error('no');";
        pump();
        RunScript();
        check(item.Source == editor.Text, "Run saves first");
        RunScript();   // saved already, so nothing reloads the editor while it runs
        check(editor.ErrorLine == 2 && Lines().Contains(": no · "), $"a failed run marks its line ({editor.ErrorLine}): {Lines()}");

        // ---- a draft shows at once and can be compared and discarded
        var library = (IScriptLibrary)Part<object>("_model").GetType().GetProperty("Library")!.GetValue(Part<object>("_model"))!;
        item.Draft = new Draft("log('two');", "assistant", "shorter", DateTimeOffset.Now);
        library.SetEnabled(item, true);   // the service says something changed
        pump();
        check(Bar("_draft").IsVisible && !run.IsEnabled, "a draft shows its bar, and Run waits for a decision");
        library.DiscardDraft(item);
        pump();
        check(!Bar("_draft").IsVisible && run.IsEnabled && editor.Text == item.Source, "discarded, the user's text is back");

        // ---- a tool patch shows as the script it runs as
        var patch = library.Create("Patch", "", ScriptKind.ToolPatch);
        panel.Focus(patch);
        pump();
        check(Bar("_patch").IsVisible && editor.IsReadOnly && panel.Current == patch, "a tool patch is read-only here and offers the Patch editor");
        check(list.Children.OfType<Border>().Count() == 2, $"the picker lists both ({Names()})");

        // ---- the Patch editor: its boxes, one undo step a change, saved at once, closed with its item
        typeof(ScriptsPanel).GetMethod("OpenPatch", Private)!.Invoke(panel, null);
        pump();
        var editors = (System.Collections.IDictionary)typeof(PatchEditor).GetField("Open", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var patches = (PatchEditor)editors[patch.Id]!;
        T Of<T>(string name) => (T)typeof(PatchEditor).GetField(name, Private)!.GetValue(patches)!;
        var model = Of<Nota.Presentation.Scripts.PatchModel>("_model");
        void Click(string button) { Of<Button>(button).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); pump(); }
        check(Of<StackPanel>("_browser").Children.Count > 20, $"the Patch editor lists the boxes ({Of<StackPanel>("_browser").Children.Count} rows)");
        typeof(PatchEditor).GetMethod("Place", Private)!.Invoke(patches, [model.Blocks.All[0], new Avalonia.Point(40, 40)]);
        pump();
        check(patch.Source == model.Document.ToJson() && model.Document.Blocks.Count == 1 && Of<Button>("_undoBtn").IsEnabled, "a box placed on the board is saved and can be undone");
        Click("_undoBtn");
        check(model.Document.Blocks.Count == 0 && patch.Source == model.Document.ToJson() && Of<Button>("_redoBtn").IsEnabled && !Of<Button>("_undoBtn").IsEnabled, "Undo takes it back and saves that");
        Click("_scriptBtn");
        check(Of<Border>("_scriptPane").IsVisible, "Show as script opens the script");
        Of<TextBox>("_name").Text = "Louder";
        typeof(PatchEditor).GetMethod("Rename", Private)!.Invoke(patches, null);
        pump();
        check(patch.Name == "Louder" && patches.Title!.Contains("Louder"), $"a new name reaches the item and the title ({patches.Title})");
        library.Delete(patch);
        pump();
        check(!patches.IsVisible && editors.Count == 0, "deleting the patch closes its editor");
        check(panel.Current == item, "deleting the open item goes back to the first one");

        // ---- a tool's form: a row for each kind of parameter, with its default as the argument
        ToolParam P(string name, ParamType type, string? def = null, double? min = null, double? max = null, IReadOnlyList<string>? options = null) => new(name, type, def is null ? null : JsonNode.Parse(def), min, max, null, options);
        var form = new UserToolForm("All", new ToolDeclaration("All", "", Nota.Application.Assistant.Safety.Read,
        [
            P("amount", ParamType.Number, "0.25", 0, 1), P("steps", ParamType.Int, "99", 1, 16), P("on", ParamType.Bool, "true"),
            P("mode", ParamType.Choice, "\"b\"", options: ["a", "b"]), P("target", ParamType.Track), P("other", ParamType.Track, "7"),
            P("clip", ParamType.Clip, "3"), P("free", ParamType.Number), P("title", ParamType.Text, "\"x\""),
        ]), [(5, "Bass"), (7, "Keys")]);
        string args = form.Arguments().ToJsonString();
        check(args == """{"amount":0.25,"steps":16,"on":true,"mode":"b","other":7,"clip":3,"title":"x"}""", $"a tool's form gives each kind of value its default ({args})");

        typeof(MainWindow).GetField("_closeConfirmed", Private)!.SetValue(window, true);
        window.Close();
        pump();
    }
}
