// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The clip editor's edit tools (specs/125, FR-011–FR-015): which tools an editor offers, and
// the primary / secondary tool state. The primary tool lives for the session (every clip
// editor shares it, docked or detached) and starts as Select; the secondary tool is a
// preference; holding the secondary-tool key makes the secondary tool the active one. Pure, so
// the smoke test drives it.

using System;
using System.Collections.Generic;

namespace Nota.Application.Editing.EditTools;

/// <summary>The palette, in its order: key 1 is Select … key 7 is Mute.</summary>
public enum EditTool { Select, Draw, Paint, Line, Erase, Split, Mute }

/// <summary>Which clip editor asks.</summary>
public enum ToolEditor { Midi, Audio }

public static class EditTools
{
    private static readonly EditTool[] Midi = { EditTool.Select, EditTool.Draw, EditTool.Paint, EditTool.Line, EditTool.Erase, EditTool.Split, EditTool.Mute };
    private static readonly EditTool[] Audio = { EditTool.Select, EditTool.Draw, EditTool.Line, EditTool.Erase, EditTool.Split };

    /// <summary>The tools <paramref name="kind"/>'s palette shows, in palette order.</summary>
    public static IReadOnlyList<EditTool> OfferedBy(ToolEditor kind) => kind == ToolEditor.Midi ? Midi : Audio;

    public static bool Offers(ToolEditor kind, EditTool tool) => Array.IndexOf(kind == ToolEditor.Midi ? Midi : Audio, tool) >= 0;

    /// <summary>The tool's default key, 1–7 in palette order (the same number in both editors).</summary>
    public static int Number(EditTool tool) => (int)tool + 1;

    /// <summary>The key-action id that picks <paramref name="tool"/> as primary (or, with
    /// <paramref name="secondary"/>, as secondary).</summary>
    public static string ActionId(EditTool tool, bool secondary = false) =>
        (secondary ? "clip.tool.secondary." : "clip.tool.") + tool.ToString().ToLowerInvariant();
}

/// <summary>The primary and secondary tool and whether the secondary-tool key is held.</summary>
public sealed class ToolState
{
    public EditTool Primary { get; private set; } = EditTool.Select;
    public EditTool Secondary { get; private set; } = EditTool.Draw;
    public bool SecondaryHeld { get; private set; }

    /// <summary>The primary, the secondary or the hold changed.</summary>
    public event Action? Changed;

    /// <summary>The tool a gesture starting now uses in <paramref name="kind"/>'s editor: the
    /// secondary while its key is held, else the primary. A held secondary the editor does not
    /// offer falls back to the primary; a primary it does not offer, to Select (the pick stays
    /// for the other editor).</summary>
    public EditTool ActiveFor(ToolEditor kind)
    {
        if (SecondaryHeld && EditTools.Offers(kind, Secondary)) return Secondary;
        return EditTools.Offers(kind, Primary) ? Primary : EditTool.Select;
    }

    public void SetPrimary(EditTool tool)
    {
        if (Primary == tool) return;
        Primary = tool;
        Changed?.Invoke();
    }

    public void SetSecondary(EditTool tool)
    {
        if (Secondary == tool) return;
        Secondary = tool;
        Changed?.Invoke();
    }

    public void Hold(bool held)
    {
        if (SecondaryHeld == held) return;
        SecondaryHeld = held;
        Changed?.Invoke();
    }
}
