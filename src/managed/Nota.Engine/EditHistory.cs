// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Structural edit history maintained by the engine.</summary>
public sealed class EditHistory
{
    private readonly Engine _engine;

    internal EditHistory(Engine engine) => _engine = engine;

    public bool CanUndo => NativeMethods.CanUndo(_engine.Handle) != 0;
    public bool CanRedo => NativeMethods.CanRedo(_engine.Handle) != 0;

    public bool Undo() => NativeMethods.Undo(_engine.Handle) == EngineResult.Ok;
    public bool Redo() => NativeMethods.Redo(_engine.Handle) == EngineResult.Ok;
    public void BeginGroup() => NativeMethods.UndoGroupBegin(_engine.Handle);
    public void EndGroup() => NativeMethods.UndoGroupEnd(_engine.Handle);
    public void Clear() => NativeMethods.ClearUndoHistory(_engine.Handle);
}
