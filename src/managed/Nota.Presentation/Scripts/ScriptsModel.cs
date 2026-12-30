// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Scripts panel's state (specs/127 T051): the open item, whether its text is edited, whether
// its draft is shown, the run going on, and what waits to be allowed. The panel draws it and
// gives it the typed text.

using Nota.Application.Localization;
using Nota.Application.Scripts;

namespace Nota.Presentation.Scripts;

public enum ScriptTag { NotAllowed, Draft, Error, Off, Destroys, Listens }

/// <param name="ask">A question in the window: title, message, affirmative.</param>
/// <param name="onUi">Runs an action on the UI thread, later.</param>
/// <param name="elapsed">A run's time as the app writes it ("12 ms").</param>
public sealed partial class ScriptsModel(IScriptLibrary library, IDeviceTrust devices,
    Func<string, string, string, Task<bool>> ask, Action<Action> onUi, Func<TimeSpan, string> elapsed)
{
    private Draft? _seenDraft;   // the open item's draft the editor has shown (T054)
    private bool _projectTrustDismissed;
    private CancellationTokenSource? _run;

    /// <summary>The service, for the windows the panel opens.</summary>
    public IScriptLibrary Library { get; } = library;

    /// <summary>The item in the editor.</summary>
    public ScriptItem? Item { get; private set; }
    public bool Dirty { get; private set; }
    public bool ShowingDraft { get; private set; }
    /// <summary>A script is running from this panel.</summary>
    public bool Running => _run is not null;

    /// <summary>The editor's text.</summary>
    public Func<string> Text { get; set; } = () => "";

    public event Action? ListChanged;
    /// <summary>The open item or its state changed; true keeps the text in the editor.</summary>
    public event Action<bool>? ItemChanged;
    public event Action? HeaderChanged;
    /// <summary>What waits to be allowed in the project; null when nothing does or the user keeps it off.</summary>
    public event Action<string?>? ProjectTrustChanged;
    public event Action? ListenersChanged;
    public event Action<string>? Problem;
    public event Action<ConsoleLine>? Console;
    /// <summary>The line a run failed on; null clears it.</summary>
    public event Action<int?>? ErrorLine;
    /// <summary>A status-bar message for the main window.</summary>
    public event Action<string>? Status;
    /// <summary>The user is working in this item (AssistantFocus, research R21).</summary>
    public event Action<ScriptItem?>? Focused;

    /// <summary>Follow the service. Call it once the panel listens.</summary>
    public void Start()
    {
        Library.Changed += () => onUi(Refresh);
        devices.Changed += () => onUi(Refresh);
        Library.ListenerConsole += (id, line) => onUi(() => { if (Item?.Id == id) Console?.Invoke(line); });
        // A listener started, stopped or turned itself off: the inspector's "Listens to" follows.
        Library.ListenersChanged += () => onUi(() => ListenersChanged?.Invoke());
        Refresh();
    }

    // ---- the list ---------------------------------------------------------------------------

    /// <summary>The project's items, then the library's, by name; empty groups are left out.</summary>
    public IReadOnlyList<(string Head, IReadOnlyList<ScriptItem> Items)> Groups(string query)
    {
        var shown = Library.Items.Where(i => query.Length == 0 || i.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        (string, IReadOnlyList<ScriptItem>) Group(string head, ScriptOrigin origin) =>
            (head, shown.Where(i => i.Origin == origin).OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
        return new[] { Group(Loc.T("scripts.in_this_project"), ScriptOrigin.Project), Group(Loc.T("scripts.library"), ScriptOrigin.Library) }
            .Where(g => g.Item2.Count > 0).ToList();
    }

    public ScriptTag? TagOf(ScriptItem item) =>
        Library.TrustOf(item) == ScriptTrustState.Untrusted ? ScriptTag.NotAllowed
        : item.Draft is not null ? ScriptTag.Draft
        : item.DeclarationError is not null ? ScriptTag.Error
        : !item.Enabled ? ScriptTag.Off
        : item.Tool?.Can == Nota.Application.Assistant.Safety.Destroy ? ScriptTag.Destroys
        : item.Listens.Count > 0 ? ScriptTag.Listens
        : null;

    /// <summary>From the library to the project, or back.</summary>
    public void Move(ScriptItem item) =>
        Library.SetOrigin(item, item.Origin == ScriptOrigin.Library ? ScriptOrigin.Project : ScriptOrigin.Library);

    public async Task DeleteAsync(ScriptItem item)
    {
        if (await ask(Loc.T("scripts.menu.delete"), Loc.F("scripts.delete_confirm", item.Name), Loc.T("scripts.menu.delete")))
            Library.Delete(item);
    }

    public ScriptItem NewScript()
    {
        var item = Library.Create(Loc.T("scripts.untitled"), NewScriptText);
        Select(item);
        return item;
    }

    public ScriptItem NewPatch()
    {
        var item = Library.Create(Loc.T("scripts.untitled_patch"), "", ScriptKind.ToolPatch);
        Select(item);
        return item;
    }

    public void Select(ScriptItem item)
    {
        if (ReferenceEquals(item, Item)) return;
        if (Dirty && Item is not null) Save();
        Item = item;
        Dirty = false;
        ShowingDraft = item.Draft is not null;
        _seenDraft = item.Draft;
        ListChanged?.Invoke();
        Show(keepText: false);
        Focused?.Invoke(item);
    }

    // ---- the item ---------------------------------------------------------------------------

    private void Refresh()
    {
        if (Item is not null && Library.Find(Item.Id) is null) Item = null;
        Item ??= Library.Items.FirstOrDefault();
        ListChanged?.Invoke();
        // A new draft for the open item (the Assistant at work, FR-005a) shows at once, unless
        // the user has typed something not yet saved.
        if (Item?.Draft is { } d && !ReferenceEquals(d, _seenDraft) && !Dirty)
        {
            ShowingDraft = true;
            Show(keepText: false);
        }
        else Show(keepText: Dirty);
        _seenDraft = Item?.Draft;
        ShowProjectTrust();
    }

    public void Show(bool keepText)
    {
        if (Item is { Draft: null }) ShowingDraft = false;
        ItemChanged?.Invoke(keepText);
    }

    /// <summary>The user typed in the editor.</summary>
    public void Typed()
    {
        if (ShowingDraft) return;
        Dirty = true;
        HeaderChanged?.Invoke();
    }

    /// <summary>The panel's import and export say how they went.</summary>
    public void Report(string text) => Status?.Invoke(text);

    /// <summary>The user is in the editor.</summary>
    public void Focus() => Focused?.Invoke(Item);

    // A tool patch shows as the script it runs as, read-only (Show as script, FR-018).
    private string Shown(ScriptItem item, string source) =>
        item.Kind != ScriptKind.ToolPatch ? source
        : Library.CompilePatch(source) is { Ok: true } c ? c.Script
        : string.Join("\n", Library.CompilePatch(source).Errors.Select(e => "// " + e));

    public string Source(ScriptItem item) => Shown(item, item.Source);

    public List<DiffLine> DraftDiff(ScriptItem item, Draft draft) => LineDiff.Compute(Shown(item, item.Source), Shown(item, draft.Source));

    /// <summary>Whose draft it is, what was asked for and how much it changes.</summary>
    public string DraftText(ScriptItem item, Draft d)
    {
        var (added, removed) = LineDiff.Count(Shown(item, item.Source), Shown(item, d.Source));
        string from = d.By == "assistant" ? Loc.T("scripts.draft.from_assistant") : Loc.T("scripts.draft.from_mcp");
        return (d.Request.Length > 0 ? $"{from} · “{d.Request}” · " : from + " · ")
               + Loc.F("scripts.draft.lines", added, removed) + " " + Loc.T("scripts.draft.keeps_running");
    }

    /// <summary>The line under the name: the tool and what it can do, where it lives, edited or not.</summary>
    public string Meta(ScriptItem item)
    {
        var parts = new List<string>();
        if (item.Tool is { } t)
            parts.Add(t.ToolName + " · " + (t.Can switch
            {
                Nota.Application.Assistant.Safety.Read => Loc.T("scripts.can.reads"),
                Nota.Application.Assistant.Safety.Destroy => Loc.T("scripts.can.destroys"),
                _ => Loc.T("scripts.can.changes"),
            }));
        parts.Add(item.Origin == ScriptOrigin.Project ? Loc.T("scripts.in_this_project") : Loc.T("scripts.library"));
        if (Dirty) parts.Add(Loc.T("scripts.edited"));
        return string.Join(" · ", parts);
    }

    public bool Untrusted(ScriptItem item) => Library.TrustOf(item) == ScriptTrustState.Untrusted;

    public bool CanRun => Running || (Item is { } item && !ShowingDraft && !Untrusted(item));

    /// <summary>Saves the typed text; false when the tool's name is taken.</summary>
    public bool Save()
    {
        if (Item is not { } item || ShowingDraft || item.Kind == ScriptKind.ToolPatch) return true;
        if (Library.Save(item, Text()) is { } clash)
        {
            Problem?.Invoke(clash);
            return false;
        }
        Dirty = false;
        Status?.Invoke(Loc.F("scripts.saved", item.Name));
        return true;
    }

    /// <summary>Save what is typed, if anything (the project is about to be saved).</summary>
    public void SaveIfEdited()
    {
        if (Dirty && Item is not null) Save();
    }

    private const string NewScriptText = """
        // Runs as one undo step. Press Run (Ctrl+Enter); Ctrl+S saves.
        // nota.<operation>({...}) calls any operation the MCP server has: nota.list() names them.

        const t = nota.get_transport();
        log("Tempo is", t.bpm);
        """;
}
