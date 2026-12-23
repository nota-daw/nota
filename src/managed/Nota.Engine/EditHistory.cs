// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>The engine's edit history. Read and modify it on the serialized control thread.</summary>
public sealed class EditHistory
{
    private readonly Engine _engine;

    internal EditHistory(Engine engine) => _engine = engine;

    public bool CanUndo => NativeMethods.CanUndo(_engine.Handle) != 0;
    public bool CanRedo => NativeMethods.CanRedo(_engine.Handle) != 0;

    /// <summary>Undo the last edit. Returns false if the engine could not undo an edit.</summary>
    public bool Undo() => NativeMethods.Undo(_engine.Handle) == EngineResult.Ok;
    /// <summary>Redo the next edit. Returns false if the engine could not redo an edit.</summary>
    public bool Redo() => NativeMethods.Redo(_engine.Handle) == EngineResult.Ok;
    /// <summary>Begin collecting edits into one undo step. Pair each call with
    /// <see cref="EndGroup"/> even if the operation fails. Groups can nest.</summary>
    public void BeginGroup() => NativeMethods.UndoGroupBegin(_engine.Handle);
    /// <summary>Close the innermost group. An empty group adds no undo entry.</summary>
    public void EndGroup() => NativeMethods.UndoGroupEnd(_engine.Handle);

    /// <summary>Cancel the current undo group; returns true if the outermost group was rolled back.</summary>
    public bool CancelGroup() => NativeMethods.UndoGroupCancel(_engine.Handle) != 0;

    /// <summary>How many undoable edits were made so far, those inside a group included. It only
    /// grows, so a gesture can see that another edit came between its own.</summary>
    public ulong EditCount => NativeMethods.EditCount(_engine.Handle);

    /// <summary>Suspend recording new undo steps until <see cref="Resume"/> is called.</summary>
    public void Suspend() => NativeMethods.HistorySuspend(_engine.Handle);

    /// <summary>Resume recording undo steps after a paired <see cref="Suspend"/> call.</summary>
    public void Resume() => NativeMethods.HistoryResume(_engine.Handle);

    /// <summary>Clear undo and redo. The current project state becomes the history baseline.</summary>
    public void Clear() => NativeMethods.ClearUndoHistory(_engine.Handle);
}
