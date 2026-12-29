// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Scripts panel's state over a stand-in library: what is saved and when, drafts, runs, and
// what waits to be allowed (specs/128, package 067).

using Nota.Application.Patches;
using Nota.Application.Scripts;
using Nota.Presentation.Scripts;
using Xunit;

namespace Nota.UnitTests.Scripts;

public sealed class ScriptsModelTests
{
    private readonly Library _library = new();
    private readonly Devices _devices = new();
    private readonly List<string> _asked = [];
    private bool _answer = true;
    private string _text = "";

    private ScriptsModel Model()
    {
        var model = new ScriptsModel(_library, _devices,
            (title, message, yes) => { _asked.Add(message); return Task.FromResult(_answer); },
            action => action(), time => $"{time.TotalMilliseconds:0} ms") { Text = () => _text };
        return model;
    }

    [Fact]
    public void Opens_the_first_item_and_lists_the_project_before_the_library()
    {
        _library.Add("Zebra");
        _library.Add("apple");
        _library.Add("Song tool", ScriptOrigin.Project);
        var model = Model();
        model.Start();

        Assert.Equal("Zebra", model.Item?.Name);
        var groups = model.Groups("");
        Assert.Equal(["Song tool"], groups[0].Items.Select(i => i.Name));
        Assert.Equal(["apple", "Zebra"], groups[1].Items.Select(i => i.Name));
        Assert.Equal(["apple"], Assert.Single(model.Groups("APP")).Items.Select(i => i.Name));
        Assert.Empty(model.Groups("nothing like it"));
    }

    [Fact]
    public void Typed_text_is_saved_when_another_item_opens_and_only_then()
    {
        var first = _library.Add("First");
        var second = _library.Add("Second");
        var model = Model();
        model.Start();
        model.Select(second);
        Assert.Empty(_library.Saved);

        model.Typed();
        _text = "typed";
        Assert.True(model.Dirty);
        model.Select(first);
        Assert.Equal([(second.Id, "typed")], _library.Saved);
        Assert.False(model.Dirty);
        model.SaveIfEdited();
        Assert.Single(_library.Saved);
    }

    [Fact]
    public void A_taken_tool_name_keeps_the_text_unsaved_and_the_run_does_not_start()
    {
        _library.Add("One");
        _library.Clash = "taken";
        var model = Model();
        string? problem = null;
        model.Problem += p => problem = p;
        model.Start();
        model.Typed();

        Assert.True(model.RunOrStopAsync().IsCompletedSuccessfully);
        Assert.Equal("taken", problem);
        Assert.True(model.Dirty);
        Assert.Equal(0, _library.Runs);
    }

    [Fact]
    public void A_new_draft_shows_at_once_unless_something_is_typed()
    {
        var item = _library.Add("Mine");
        var model = Model();
        var kept = new List<bool>();
        model.ItemChanged += kept.Add;
        model.Start();

        item.Draft = new Draft("a\nb", "assistant", "louder", DateTimeOffset.Now);
        _library.Raise();
        Assert.True(model.ShowingDraft);
        Assert.False(kept[^1]);
        Assert.False(model.CanRun);
        model.ToggleDraft();
        Assert.False(model.ShowingDraft);

        model.Typed();
        item.Draft = new Draft("c", "mcp", "", DateTimeOffset.Now);
        _library.Raise();
        Assert.False(model.ShowingDraft);
        Assert.True(kept[^1]);

        item.Draft = null;
        model.Show(keepText: true);
        Assert.False(model.ShowingDraft);
    }

    [Fact]
    public async Task A_run_reports_its_result_its_error_line_and_can_be_stopped()
    {
        _library.Add("Tool");
        var model = Model();
        var console = new List<ConsoleLine>();
        var lines = new List<int?>();
        model.Console += console.Add;
        model.ErrorLine += lines.Add;
        model.Start();

        var run = model.RunOrStopAsync();
        Assert.True(model.Running && model.CanRun);
        _library.Finish(new RunResult(true, "3", null, null, TimeSpan.FromMilliseconds(12), true, false));
        await run;
        Assert.False(model.Running);
        Assert.Equal(ConsoleKind.Summary, console[^1].Kind);
        Assert.Contains("12 ms", console[^1].Text);
        Assert.EndsWith(" · 3", console[^1].Text);

        run = model.RunOrStopAsync();
        _ = model.RunOrStopAsync();
        Assert.Equal(1, _library.Stops);
        _library.Finish(new RunResult(false, null, "stopped", 4, TimeSpan.Zero, false, true));
        await run;
        Assert.Equal(ConsoleKind.Error, console[^1].Kind);
        Assert.Equal([null, null, 4], lines);
    }

    [Fact]
    public async Task What_came_with_the_project_is_allowed_together_after_a_yes()
    {
        var script = _library.Add("Script", ScriptOrigin.Project);
        _library.Untrusted.Add(script);
        _devices.List.Add(new WaitingDevice(2, 0, 0, "Fuzz"));
        var model = Model();
        string? bar = null;
        model.ProjectTrustChanged += t => bar = t;
        model.Start();
        Assert.NotNull(bar);
        Assert.Equal(ScriptTag.NotAllowed, model.TagOf(script));

        model.KeepProjectOff();
        Assert.Null(bar);

        _answer = false;
        await model.AllowProjectAsync();
        Assert.Contains("Script, Fuzz", Assert.Single(_asked));
        Assert.Contains(script, _library.Untrusted);

        _answer = true;
        await model.AllowProjectAsync();
        Assert.Empty(_library.Untrusted);
        Assert.Empty(_devices.List);
        Assert.Null(bar);

        // Kept off once, the bar comes back for the next thing that waits.
        _library.Untrusted.Add(script);
        _library.Raise();
        Assert.NotNull(bar);
    }

    private sealed class Devices : IDeviceTrust
    {
        public readonly List<WaitingDevice> List = [];
        public event Action? Changed;
        public IReadOnlyList<WaitingDevice> Waiting() => List.ToList();
        public void Allow(WaitingDevice device) { List.Remove(device); Changed?.Invoke(); }
    }

    private sealed class Library : IScriptLibrary
    {
        private readonly List<ScriptItem> _items = [];
        private TaskCompletionSource<RunResult> _run = new();
        public readonly HashSet<ScriptItem> Untrusted = [];
        public readonly List<(Guid, string)> Saved = [];
        public string? Clash;
        public int Runs, Stops;

        public ScriptItem Add(string name, ScriptOrigin origin = ScriptOrigin.Library)
        {
            var item = new ScriptItem { Name = name, Origin = origin };
            _items.Add(item);
            return item;
        }

        public void Raise() => Changed?.Invoke();
        public void Finish(RunResult result) { var run = _run; _run = new(); run.SetResult(result); }

        public event Action? Changed;
        public event Action<Guid, ConsoleLine>? ListenerConsole { add { } remove { } }
        public event Action? ListenersChanged { add { } remove { } }
        public IReadOnlyList<ScriptItem> Items => _items;
        public IReadOnlyList<ScriptItem> ProjectItems => _items.Where(i => i.Origin == ScriptOrigin.Project).ToList();
        public ScriptItem? Find(Guid id) => _items.Find(i => i.Id == id);
        public ScriptItem Create(string name, string source, ScriptKind kind) { var i = Add(name); i.Source = source; i.Kind = kind; Raise(); return i; }
        public string? Save(ScriptItem item, string source, bool allowRename) { if (Clash is null) Saved.Add((item.Id, source)); return Clash; }
        public void SavePatch(ScriptItem item, string source) => item.Source = source;
        public void Rename(ScriptItem item, string name) => item.Name = name;
        public void SetEnabled(ScriptItem item, bool on) => item.Enabled = on;
        public void SetOrigin(ScriptItem item, ScriptOrigin origin) => item.Origin = origin;
        public void Delete(ScriptItem item) => _items.Remove(item);
        public ScriptTrustState TrustOf(ScriptItem item) => Untrusted.Contains(item) ? ScriptTrustState.Untrusted : ScriptTrustState.Allowed;
        public void Allow(ScriptItem item) { Untrusted.Remove(item); Raise(); }
        public string? LastAllowed(Guid id) => null;
        public string? AllowDraft(ScriptItem item) => null;
        public void DiscardDraft(ScriptItem item) { item.Draft = null; Raise(); }
        public IPatchCatalog PatchBlocks() => throw new NotSupportedException();
        public CompiledPatch CompilePatch(string source) => new(source, [], []);
        public string? BlockAt(ScriptItem item, int? line) => null;
        public Func<IReadOnlyList<(int Id, string Name)>>? TrackNames => null;
        public Task<RunResult> RunAsync(ScriptItem item, Action<ConsoleLine>? console, Func<string, Task<bool>>? confirmDestroy, CancellationToken ct) { Runs++; return _run.Task; }
        public Task<RunResult> RunToolAsync(ScriptItem item, System.Text.Json.JsonElement? arguments, Func<string, Task<bool>>? confirmDestroy) => throw new NotSupportedException();
        public void Stop() => Stops++;
        public IReadOnlyList<Guid> Listening => [];
        public IReadOnlyList<(ListenerSpec Spec, long Runs, int Failures, bool Enabled)> ListenerState(Guid id) => [];
        public int MaxListenerFailures => 3;
    }
}
