// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A stand-in for the script service: items in memory, and runs the test finishes.

using Nota.Application.Patches;
using Nota.Application.Scripts;

namespace Nota.UnitTests.Scripts;

internal sealed class FakeScriptLibrary : IScriptLibrary
{
    private readonly List<ScriptItem> _items = [];
    private TaskCompletionSource<RunResult> _run = new();
    public readonly HashSet<ScriptItem> Untrusted = [];
    public readonly List<(Guid, string)> Saved = [];
    public string? Clash, StoppedAt;
    public IPatchCatalog? Blocks;
    public int Runs, Stops;
    public Func<string, Task<bool>>? Confirm;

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
    public event Action? ListenersChanged;
    public IReadOnlyList<ScriptItem> Items => _items;
    public IReadOnlyList<ScriptItem> ProjectItems => _items.Where(i => i.Origin == ScriptOrigin.Project).ToList();
    public ScriptItem? Find(Guid id) => _items.Find(i => i.Id == id);
    public ScriptItem Create(string name, string source, ScriptKind kind) { var i = Add(name); i.Source = source; i.Kind = kind; Raise(); return i; }
    public string? Save(ScriptItem item, string source, bool allowRename) { if (Clash is null) Saved.Add((item.Id, source)); return Clash; }
    public void SavePatch(ScriptItem item, string source) { item.Source = source; Saved.Add((item.Id, source)); Raise(); }
    public void Rename(ScriptItem item, string name) { item.Name = name; Raise(); }
    public void SetEnabled(ScriptItem item, bool on) => item.Enabled = on;
    public void SetOrigin(ScriptItem item, ScriptOrigin origin) => item.Origin = origin;
    public void Delete(ScriptItem item) => _items.Remove(item);
    public ScriptTrustState TrustOf(ScriptItem item) => Untrusted.Contains(item) ? ScriptTrustState.Untrusted : ScriptTrustState.Allowed;
    public void Allow(ScriptItem item) { Untrusted.Remove(item); Raise(); }
    public string? LastAllowed(Guid id) => null;
    public string? AllowDraft(ScriptItem item)
    {
        if (Clash is not null || item.Draft is not { } draft) return Clash;
        item.Source = draft.Source;
        item.Draft = null;
        Raise();
        return null;
    }
    public void DiscardDraft(ScriptItem item) { item.Draft = null; Raise(); }
    public IPatchCatalog PatchBlocks() => Blocks ?? throw new NotSupportedException();
    public CompiledPatch CompilePatch(string source) => new(source, [], []);
    public string? BlockAt(ScriptItem item, int? line) => StoppedAt;
    public Func<IReadOnlyList<(int Id, string Name)>>? TrackNames => null;
    public Task<RunResult> RunAsync(ScriptItem item, Action<ConsoleLine>? console, Func<string, Task<bool>>? confirmDestroy, CancellationToken ct) { Runs++; Confirm = confirmDestroy; return _run.Task; }
    public Task<RunResult> RunToolAsync(ScriptItem item, System.Text.Json.JsonElement? arguments, Func<string, Task<bool>>? confirmDestroy) => throw new NotSupportedException();
    public void Stop() => Stops++;
    public IReadOnlyList<Guid> Listening { get; set; } = [];
    public void RaiseListeners() => ListenersChanged?.Invoke();
    public IReadOnlyList<(ListenerSpec Spec, long Runs, int Failures, bool Enabled)> ListenerState(Guid id) => [];
    public int MaxListenerFailures => 3;
}
