// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Patch editor's state (specs/127 US5, T072): the patch, its undo steps, the draft that is
// shown and where the last run stopped. Every change is one undo step and is saved at once.

using Nota.Application.Localization;
using Nota.Application.Patches;
using Nota.Application.Scripts;

namespace Nota.Presentation.Scripts;

/// <summary>The patch checked: what it compiles to, what is wrong with each box, and the message under the board.</summary>
public sealed record PatchCheck(CompiledPatch Compiled, IReadOnlyDictionary<string, string> Errors, string Problem);

/// <param name="ask">A question in the window: title, message, affirmative.</param>
/// <param name="onUi">Runs an action on the UI thread, later.</param>
public sealed class PatchModel : IDisposable
{
    private readonly IScriptLibrary _library;
    private readonly Func<string, string, string, Task<bool>> _ask;
    private readonly Action<Action> _onUi;
    private readonly Stack<string> _undo = new(), _redo = new();
    private (string? Box, string Error)? _stopped;   // the box a failed run stopped at, and why
    private bool _saving;

    public PatchModel(IScriptLibrary library, ScriptItem item, Func<string, string, string, Task<bool>> ask, Action<Action> onUi)
    {
        _library = library;
        _ask = ask;
        _onUi = onUi;
        Item = item;
        Document = PatchDocument.Parse(item.Source).Doc ?? new PatchDocument("tool", item.Name);
        Blocks = library.PatchBlocks();
        library.Changed += OnLibraryChanged;
        library.ListenersChanged += OnListenersChanged;
    }

    public void Dispose()
    {
        _library.Changed -= OnLibraryChanged;
        _library.ListenersChanged -= OnListenersChanged;
    }

    public ScriptItem Item { get; }
    public PatchDocument Document { get; private set; }
    /// <summary>The boxes the patch can use now.</summary>
    public IPatchCatalog Blocks { get; private set; }
    public bool ShowingDraft { get; private set; }
    public bool CanUndo => !ShowingDraft && _undo.Count > 0;
    public bool CanRedo => !ShowingDraft && _redo.Count > 0;

    /// <summary>Something the window shows changed.</summary>
    public event Action? Changed;
    /// <summary>The boxes may be others (the user's tools changed).</summary>
    public event Action? BlocksChanged;
    /// <summary>The item was deleted.</summary>
    public event Action? Gone;
    /// <summary>A draft could not be allowed, and why.</summary>
    public event Action<string>? Problem;

    // ---- the document -----------------------------------------------------------------------

    /// <summary>One change: kept for Undo and saved.</summary>
    public void Edit(Action<PatchDocument> change)
    {
        if (ShowingDraft) return;
        string before = Document.ToJson();
        var next = Document.Clone();
        change(next);
        if (next.ToJson() == before) return;
        _undo.Push(before);
        _redo.Clear();
        Commit(next);
    }

    public void Undo()
    {
        if (CanUndo) Step(_undo, _redo);
    }

    public void Redo()
    {
        if (CanRedo) Step(_redo, _undo);
    }

    private void Step(Stack<string> from, Stack<string> to)
    {
        to.Push(Document.ToJson());
        Commit(PatchDocument.Parse(from.Pop()).Doc!);
    }

    private void Commit(PatchDocument document)
    {
        Document = document;
        _stopped = null;
        _saving = true;
        try { _library.SavePatch(Item, document.ToJson()); }
        finally { _saving = false; }
        Changed?.Invoke();
    }

    /// <summary>Names the patch and its item; false when there is nothing to change.</summary>
    public bool Rename(string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name == Document.Name || ShowingDraft) return false;
        Edit(d => d.Name = name);
        _library.Rename(Item, name);
        return true;
    }

    private void OnLibraryChanged()
    {
        if (!_saving) _onUi(Refresh);
    }

    private void OnListenersChanged() => _onUi(() => Changed?.Invoke());

    private void Refresh()
    {
        if (_library.Find(Item.Id) is null)
        {
            Gone?.Invoke();
            return;
        }
        Blocks = _library.PatchBlocks();
        // Text written to the item elsewhere (the Assistant allowed, the panel) replaces what is shown.
        if (!ShowingDraft && Item.Source != Document.ToJson() && PatchDocument.Parse(Item.Source).Doc is { } d) Document = d;
        BlocksChanged?.Invoke();
        Changed?.Invoke();
    }

    // ---- the draft --------------------------------------------------------------------------

    public void ToggleDraft()
    {
        ShowingDraft = !ShowingDraft;
        Reload();
    }

    public void DiscardDraft()
    {
        _library.DiscardDraft(Item);
        ShowingDraft = false;
        Reload();
    }

    public void AllowDraft()
    {
        if (_library.AllowDraft(Item) is { } clash)
        {
            Problem?.Invoke(clash);
            return;
        }
        ShowingDraft = false;
        _undo.Clear();
        _redo.Clear();
        Reload();
    }

    private void Reload()
    {
        if (Item.Draft is null) ShowingDraft = false;
        if (PatchDocument.Parse(ShowingDraft ? Item.Draft!.Source : Item.Source).Doc is { } d) Document = d;
        Changed?.Invoke();
    }

    public static string DraftText(Draft draft)
    {
        string from = draft.By == "assistant" ? Loc.T("scripts.draft.from_assistant") : Loc.T("scripts.draft.from_mcp");
        return draft.Request.Length > 0 ? $"{from} · “{draft.Request}”" : from;
    }

    // ---- what the window says ---------------------------------------------------------------

    public PatchCheck Check()
    {
        var compiled = Blocks.Compile(Document);
        var errors = new Dictionary<string, string>();
        foreach (var e in compiled.Errors)
            if (e.Block is { } b) errors.TryAdd(b, e.Message);
        if (_stopped is { Box: { } box } s) errors[box] = s.Error;
        string problem = compiled.Errors.Count > 0 ? compiled.Errors[0].ToString()
            : _stopped is { } stopped ? Loc.F("patch.run_failed", stopped.Error) : "";
        return new PatchCheck(compiled, errors, problem);
    }

    /// <summary>The line next to the name: boxes, the tool's name, whether it listens, where it is kept.</summary>
    public string Meta()
    {
        var parts = new List<string> { Loc.Plural("patch.boxes", Document.Blocks.Count) };
        if (Item.Tool is { } t) parts.Add(t.ToolName);
        if (Item.Listens.Count > 0) parts.Add(_library.Listening.Contains(Item.Id) ? Loc.T("patch.listening") : Loc.T("scripts.inspector.not_listening"));
        parts.Add(Item.Origin == ScriptOrigin.Project ? Loc.T("scripts.in_this_project") : Loc.T("scripts.library"));
        return string.Join(" · ", parts);
    }

    public bool CanRun(CompiledPatch compiled) =>
        !ShowingDraft && Item.Tool is not null && compiled.Ok && _library.TrustOf(Item) == ScriptTrustState.Allowed;

    public async Task RunAsync()
    {
        try
        {
            var r = await _library.RunAsync(Item, null, what => ScriptQuestion.DestroyAsync(_ask, _onUi, () => Item.Name, what));
            _stopped = r.Ok ? null : (_library.BlockAt(Item, r.ErrorLine), r.Error ?? "");
        }
        finally { Changed?.Invoke(); }
    }
}
