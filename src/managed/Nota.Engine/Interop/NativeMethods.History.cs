// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_engine_undo")]
    internal static partial EngineResult Undo(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_redo")]
    internal static partial EngineResult Redo(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_can_undo")]
    internal static partial int CanUndo(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_can_redo")]
    internal static partial int CanRedo(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_undo_group_begin")]
    internal static partial void UndoGroupBegin(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_undo_group_end")]
    internal static partial void UndoGroupEnd(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_undo_group_cancel")]
    internal static partial int UndoGroupCancel(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_edit_count")]
    internal static partial ulong EditCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_history_suspend")]
    internal static partial void HistorySuspend(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_history_resume")]
    internal static partial void HistoryResume(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_clear_undo_history")]
    internal static partial void ClearUndoHistory(EngineHandle engine);
}
