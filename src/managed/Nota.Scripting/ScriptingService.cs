// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Every script and user tool the app knows (specs/127): the library's and the open project's,
// their trust (FR-014), saving with the declaration read and checked (FR-008, FR-009), runs from
// the panel (FR-004) and AI drafts (FR-011a). Changes raise Changed so the palette, keys, MIDI,
// MCP and the Assistant follow (UserToolRegistry). Message thread, except runs.

using Nota.Application;
using Nota.Engine;
using Nota.Mcp;
using Nota.Mcp.Assistant;
using Nota.Scripting.Library;
using Nota.Scripting.Events;
using Nota.Scripting.Model;
using Nota.Application.Patches;
using Nota.Scripting.Patches;
using Nota.Scripting.Runtime;
using Nota.Scripting.Tools;
using Nota.Scripting.Trust;

namespace Nota.Scripting;

public sealed partial class ScriptingService : IProjectScripts, IToolSharing, IDisposable
{
    private readonly ScriptLibrary _library;
    private readonly List<ScriptItem> _items = [];
    private readonly object _gate = new();

    public ScriptHost Host { get; }
    public TrustStore Trust { get; }
    public UserToolRegistry Tools { get; }

    /// <summary>Items were added, removed, saved, allowed, disabled or a draft came.</summary>
    public event Action? Changed;

    /// <param name="scriptingDir">The data folder's scripting/ (NotaPaths.SubDir("scripting")).</param>
    /// <param name="catalog">The built-in operations (the Assistant's catalogue).</param>
    public ScriptingService(
        string scriptingDir,
        Func<ToolCatalog> catalog,
        TrackCollection tracks,
        Transport transport,
        Mixer mixer,
        EditHistory history,
        IEngineDispatch dispatch,
        IArrangementRefresh refresh)
    {
        _library = new ScriptLibrary(scriptingDir);
        Trust = new TrustStore(scriptingDir);
        _catalog = catalog;
        Host = new ScriptHost(catalog, tracks, transport, mixer, history, dispatch, refresh);
        Events = new EventHub(tracks, transport);
        Host.Events = Events;
        Tools = new UserToolRegistry(this);
        Host.Users = Tools;
        foreach (var item in _library.Load()) Add(item);
        Tools.Rebuild();   // the library's tools are published from the start
        // Listening follows every change (save, allow, off, a project opened or closed).
        Changed += () => _ = dispatch.InvokeAsync(() => { SyncListening(); return true; });
    }

    private readonly Func<ToolCatalog> _catalog;
    private readonly Dictionary<string, CompiledPatch> _compiled = new(StringComparer.Ordinal);

    /// <summary>The project's tracks (id, name) for a track box's picker; the app sets it.</summary>
    public Func<IReadOnlyList<(int Id, string Name)>>? TrackNames { get; set; }

    /// <summary>The boxes a tool patch can use now (the catalogue's operations and the user's tools).</summary>
    public ToolBlocks Blocks() => new(_catalog());

    /// <summary>A tool patch's lowered script, its errors and its line → box map (cached by text).</summary>
    public CompiledPatch CompilePatch(string source)
    {
        lock (_compiled)
            if (_compiled.TryGetValue(source, out var hit)) return hit;
        var (doc, error) = PatchDocument.Parse(source);
        var compiled = doc is null
            ? new CompiledPatch("", [new PatchError(error!)], [])
            : ToolPatchCompiler.Compile(doc, Blocks());
        lock (_compiled)
        {
            if (_compiled.Count > 64) _compiled.Clear();
            _compiled[source] = compiled;
        }
        return compiled;
    }

    /// <summary>What the runtime runs for this text: a script as it is; a tool patch lowered (a
    /// patch that does not compile becomes a script that stops with the first error).</summary>
    public string CodeOf(ScriptKind kind, string source)
    {
        if (kind != ScriptKind.ToolPatch) return source;
        var c = CompilePatch(source);
        return c.Ok ? c.Script + ToolPatchCompiler.Helpers
            : "throw new Error(" + System.Text.Json.JsonSerializer.Serialize(c.Errors[0].ToString()) + ");";
    }

    public string CodeOf(ScriptItem item) => CodeOf(item.Kind, item.Source);

    /// <summary>The box an error line of a tool patch's run came from (US5-3).</summary>
    public string? BlockAt(ScriptItem item, int? line) =>
        item.Kind == ScriptKind.ToolPatch ? CompilePatch(item.Source).BlockAt(line) : null;

    /// <summary>The events listeners get; the app feeds it (position timer, MIDI, selection).</summary>
    public EventHub Events { get; }

    private readonly Dictionary<Guid, string> _listening = new();

    /// <summary>Listen with every item that is allowed, on, has no pending-only text and calls
    /// on(...); stop the others; restart one whose text changed. Called on every change, so
    /// opening a trusted project starts its listeners and closing it stops them (US3-4). A
    /// script turned off or edited while playing first puts back what it moved. UI thread.</summary>
    public void SyncListening()
    {
        // With Scripting off (Settings › Experimental, FR-040) nothing listens.
        bool on = Nota.Application.Features.FeatureFlags.IsOn(Nota.Application.Features.FeatureFlags.Scripting);
        var want = Items.Where(i => on && i.Listens.Count > 0 && TrustOf(i) == ScriptTrustState.Allowed)
            .ToDictionary(i => i.Id);
        foreach (var (id, source) in _listening.ToList())
            if (!want.TryGetValue(id, out var item) || item.Source != source)
            {
                Host.StopListening(id, restore: true);
                _listening.Remove(id);
            }
        foreach (var item in want.Values)
            if (!_listening.ContainsKey(item.Id))
            {
                _listening[item.Id] = item.Source;
                _ = Host.StartListeningAsync(item.Id, CodeOf(item), item.Name, Safety.Change);
            }
    }

    public IReadOnlyList<ScriptItem> Items
    {
        // An embedded copy shadows the library item until the project closes.
        get { lock (_gate) return _items.GroupBy(i => i.Id).Select(g => g.Last()).ToList(); }
    }

    public ScriptItem? Find(Guid id)
    {
        lock (_gate) return _items.LastOrDefault(i => i.Id == id);
    }

    public ScriptTrustState TrustOf(ScriptItem item) =>
        !Trust.IsAllowed(Fingerprint.Of(item.Source)) ? ScriptTrustState.Untrusted
        : item.Enabled ? ScriptTrustState.Allowed : ScriptTrustState.Disabled;

    /// <summary>Make a new script in the library. Trusted: it was written here.</summary>
    public ScriptItem Create(string name, string source = "", ScriptKind kind = ScriptKind.Script)
    {
        if (kind == ScriptKind.ToolPatch && source.Length == 0) source = new PatchDocument("tool", name).ToJson();
        var item = new ScriptItem { Name = UniqueName(name), Source = source, Kind = kind };
        string? problem = Save(item, source, allowRename: false);
        if (problem is not null) item.DeclarationError = problem;
        return item;
    }

    public void SavePatch(ScriptItem item, string source)
    {
        if (TrustOf(item) != ScriptTrustState.Untrusted) { Save(item, source, allowRename: false); return; }
        // Layout edits are not permission to evaluate a project patch.
        item.Source = source;
        item.Version++;
        if (item.Origin == ScriptOrigin.Library) _library.Save(item);
        Changed?.Invoke();
    }

    /// <summary>Save new text for an item (FR-008). Written in this Nota, so it stays allowed. The
    /// declaration is read; a tool whose name clashes is refused (FR-009) and nothing is saved.</summary>
    public string? Save(ScriptItem item, string source, bool allowRename = true)
    {
        var (tool, error, line) = Host.Declare(CodeOf(item.Kind, source), out var listens);
        if (tool is not null && Clash(item.Id, tool) is { } clash) return clash;
        item.Source = source;
        item.Tool = tool;
        item.Listens = listens;
        item.DeclarationError = error is null ? null : line is { } l ? $"Line {l}: {error}" : error;
        if (tool is not null && allowRename) item.Name = tool.Name;
        item.Version++;
        lock (_gate)
            if (!_items.Contains(item)) _items.Add(item);
        Trust.Allow(item.Id, source);
        if (item.Origin == ScriptOrigin.Library) _library.Save(item);
        Changed?.Invoke();
        return null;
    }

    public void Rename(ScriptItem item, string name)
    {
        if (ScriptItem.CheckName(name) is not null) return;
        item.Name = name.Trim();
        if (item.Origin == ScriptOrigin.Library) _library.Save(item);
        Changed?.Invoke();
    }

    /// <summary>Allow an untrusted item as it is now (the trust bar's Allow, FR-014).</summary>
    public void Allow(ScriptItem item)
    {
        Trust.Allow(item.Id, item.Source);
        item.Enabled = true;
        if (item.Tool is null && item.DeclarationError is null) Redeclare(item);
        if (item.Origin == ScriptOrigin.Library) _library.Save(item);
        Changed?.Invoke();
    }

    public void SetEnabled(ScriptItem item, bool on)
    {
        item.Enabled = on;
        if (item.Origin == ScriptOrigin.Library) _library.Save(item);
        Changed?.Invoke();
    }

    public void Delete(ScriptItem item)
    {
        lock (_gate) _items.Remove(item);
        if (item.Origin == ScriptOrigin.Library) _library.Delete(item.Id);
        Changed?.Invoke();
    }

    /// <summary>The draft's Allow: its text becomes the item's (FR-011a).</summary>
    public string? AllowDraft(ScriptItem item)
    {
        if (item.Draft is not { } draft) return null;
        string? problem = Save(item, draft.Source);
        if (problem is null)
        {
            item.Draft = null;
            if (item.Origin == ScriptOrigin.Library) _library.Save(item);
            Changed?.Invoke();
        }
        return problem;
    }

    public void DiscardDraft(ScriptItem item)
    {
        item.Draft = null;
        if (item.Origin == ScriptOrigin.Library) _library.Save(item);
        Changed?.Invoke();
    }

    /// <summary>Run an item from the panel: ceiling destroy, asking once before the first
    /// destroying call; a tool runs with its declared defaults.</summary>
    public Task<RunResult> RunAsync(ScriptItem item, Action<ConsoleLine>? console, Func<string, Task<bool>>? confirmDestroy, CancellationToken ct = default)
    {
        if (TrustOf(item) == ScriptTrustState.Untrusted)
            return Task.FromResult(new RunResult(false, null, "This script is off until you allow it", null, TimeSpan.Zero, false, false));
        var ceiling = item.Tool?.Can ?? Safety.Destroy;
        return Host.RunAsync(new RunRequest(CodeOf(item), item.Name, ceiling, null, ScriptLimits.OneShot, confirmDestroy, console), ct);
    }

    // ---- the open project (format v38) ------------------------------------------------------

    /// <summary>Put the project's embedded items in (replacing the last project's). Each keeps
    /// its id; one whose text is not trusted here stays off until allowed (FR-014).</summary>
    public void SetProjectItems(IEnumerable<ScriptItem> items)
    {
        lock (_gate)
        {
            _items.RemoveAll(i => i.Origin == ScriptOrigin.Project);
            foreach (var item in items)
            {
                item.Origin = ScriptOrigin.Project;
                _items.RemoveAll(i => i.Id == item.Id && i.Origin == ScriptOrigin.Project);
                _items.Add(item);
            }
        }
        foreach (var item in Items.Where(i => i.Origin == ScriptOrigin.Project)) Redeclare(item);
        Changed?.Invoke();
    }

    IReadOnlyList<ProjectScript> IProjectScripts.Capture() => ProjectItems.Select(i => new ProjectScript(
        i.Id, i.Kind == ScriptKind.Script ? "script" : "toolPatch", i.Name, i.Source, i.Version, i.Author, i.Description,
        i.Enabled, i.Draft?.Source, i.Draft?.By, i.Draft?.Request)).ToList();

    void IProjectScripts.Apply(IReadOnlyList<ProjectScript> items) => SetProjectItems(items.Select(s => new ScriptItem
    {
        Id = s.Id,
        Kind = s.Kind == "toolPatch" ? ScriptKind.ToolPatch : ScriptKind.Script,
        Name = s.Name,
        Source = s.Source,
        Version = s.Version,
        Author = s.Author,
        Description = s.Description,
        Enabled = s.Enabled,
        Draft = s.DraftSource is { } d ? new Draft(d, s.DraftBy ?? "", s.DraftRequest ?? "", DateTimeOffset.Now) : null,
    }));

    public IReadOnlyList<ScriptItem> ProjectItems => Items.Where(i => i.Origin == ScriptOrigin.Project).ToList();

    /// <summary>Copy a library item into the project (Embed), or move it back.</summary>
    public void SetOrigin(ScriptItem item, ScriptOrigin origin)
    {
        if (item.Origin == origin) return;
        if (item.Origin == ScriptOrigin.Library) _library.Delete(item.Id);
        item.Origin = origin;
        if (origin == ScriptOrigin.Library) _library.Save(item);
        Changed?.Invoke();
    }

    // ---- helpers ------------------------------------------------------------------------------

    private void Add(ScriptItem item)
    {
        lock (_gate) _items.Add(item);
        Redeclare(item);
    }

    /// <summary>Read the declaration again. Only for text that is trusted: an untrusted script is
    /// not evaluated at all until it is allowed.</summary>
    private void Redeclare(ScriptItem item)
    {
        if (!Trust.IsAllowed(Fingerprint.Of(item.Source))) { item.Tool = null; item.Listens = []; return; }
        var (tool, error, line) = Host.Declare(CodeOf(item), out var listens);
        item.Listens = listens;
        item.Tool = tool is not null && Clash(item.Id, tool) is null ? tool : null;
        item.DeclarationError = error is null ? (tool is not null && item.Tool is null ? Clash(item.Id, tool) : null)
            : line is { } l ? $"Line {l}: {error}" : error;
    }

    /// <summary>Why this tool cannot be published under its name, or null (FR-009).</summary>
    internal string? Clash(Guid id, ToolDeclaration tool)
    {
        // Built-ins only: Find would also return this item's own published tool.
        string slug = tool.ToolName;
        if (ToolSafety.ByName.ContainsKey(tool.Slug) || ToolSafety.ByName.ContainsKey(slug))
            return $"\"{tool.Name}\" is the name of a built-in operation";
        lock (_gate)
            if (_items.Any(i => i.Id != id && i.Tool is { } t && (t.ToolName == slug || string.Equals(t.Name, tool.Name, StringComparison.OrdinalIgnoreCase))))
                return $"There is already a tool called \"{tool.Name}\"";
        return null;
    }

    private string UniqueName(string name)
    {
        string baseName = string.IsNullOrWhiteSpace(name) ? "New script" : name.Trim();
        if (baseName.Length > ScriptItem.MaxNameLength) baseName = baseName[..ScriptItem.MaxNameLength];
        string candidate = baseName;
        for (int n = 2; Items.Any(i => string.Equals(i.Name, candidate, StringComparison.OrdinalIgnoreCase)); n++)
            candidate = $"{baseName} {n}";
        return candidate;
    }

    /// <summary>Store an item's metadata (a draft came) and tell the listeners.</summary>
    internal void SaveMeta(ScriptItem item)
    {
        if (item.Origin == ScriptOrigin.Library) _library.Save(item);
        Changed?.Invoke();
    }

    public void Dispose()
    {
        Host.StopAllListening();
        Host.Dispose();
    }
}
