// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// One run = one undo step (FR-004, research R4). The group opens on the UI thread before the
// run's first change; success closes it, an error, a limit or Stop reverts everything: the
// journal puts back what undo does not cover, then the group is cancelled. Inside another open
// group (a user tool called by the Assistant or by another tool) the cancel only closes this
// one: the enclosing request decides.

using Nota.Application;
using Nota.Mcp;

namespace Nota.Scripting.Runtime;

public sealed class RunTransaction(IAudioEngine engine, IEngineDispatch dispatch, IArrangementRefresh refresh, bool undoable = true)
{
    private bool _open;

    public EditJournal Journal { get; } = new(engine);

    public IAudioEngine Engine => engine;

    /// <summary>Whether anything was changed (the group was opened).</summary>
    public bool Changed => _open;

    /// <summary>Whether a change went into engine undo — not only settings the journal covers
    /// (mute, sends, tempo…), which Nota does not keep as undo steps.</summary>
    public bool Undoable { get; set; }

    /// <summary>Called on the UI thread right before a changing call.</summary>
    public void BeforeChangeOnUiThread()
    {
        if (_open || !undoable) { _open = true; return; }
        engine.BeginUndoGroup();
        _open = true;
    }

    public Task CommitAsync(RunTransaction? parent = null)
    {
        if (!_open) return Task.CompletedTask;
        return dispatch.InvokeAsync(() =>
        {
            if (undoable) engine.EndUndoGroup();
            if (parent is not null)
            {
                parent.Journal.Absorb(Journal);
                parent.Undoable |= Undoable;
            }
            Journal.Clear();
            refresh.Refresh();
            return true;
        });
    }

    /// <summary>Put everything back. True when the whole run was undone here (not nested).</summary>
    public Task<bool> RevertAsync()
    {
        if (!_open) return Task.FromResult(true);
        return dispatch.InvokeAsync(() =>
        {
            Journal.Revert();
            bool whole = !undoable || engine.CancelUndoGroup();
            refresh.Refresh();
            return whole;
        });
    }
}
