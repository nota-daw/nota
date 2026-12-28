// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The keyboard in a clip envelope (specs/146, research R4). While it has the focus the Edit keys
// act on its points. They stop here even with nothing to act on: Delete with no point selected
// must not remove the clip behind it. The window's Edit commands ask here first too, because on
// macOS the menu takes these keys before any view sees them.

using System;
using Avalonia.Input;
using Nota.App.Input;
using Nota.Application.Palette;

namespace Nota.App;

internal static class EnvelopeKeys
{
    private static readonly string[] Actions =
    [
        "edit.selectAll", "edit.delete", "edit.cut", "edit.copy", "edit.paste", "edit.duplicate",
        "envelope.moveLeft", "envelope.moveRight", "envelope.moveUp", "envelope.moveDown",
        "envelope.moveLeftFine", "envelope.moveRightFine", "envelope.moveUpFine", "envelope.moveDownFine",
    ];

    private static readonly WeakReference<ClipEnvelopeEditor> Last = new(null!);

    /// <summary>The envelope that has the keyboard, or null.</summary>
    public static ClipEnvelopeEditor? Focused => Last.TryGetTarget(out var editor) && editor.HasFocus ? editor : null;

    public static void Took(ClipEnvelopeEditor editor) => Last.SetTarget(editor);

    /// <summary>The envelope being edited, with the keyboard or without, or null.</summary>
    public static ClipEnvelopeEditor? OnScreen => Focused ?? (Drawn.TryGetTarget(out var editor) && editor.IsOnScreen ? editor : null);
    private static readonly WeakReference<ClipEnvelopeEditor> Drawn = new(null!);

    public static void Drew(ClipEnvelopeEditor editor) => Drawn.SetTarget(editor);

    /// <summary>An Edit command of the window: the envelope that has the keyboard, or had it when
    /// the palette opened, gets it first.</summary>
    public static void Run(string id, PaletteContext context, Action otherwise)
    {
        if (Array.IndexOf(Actions, id) >= 0 && context.Envelope is ClipEnvelopeEditor { IsOnScreen: true } editor) Do(editor, id);
        else otherwise();
    }

    public static void KeyDown(ClipEnvelopeEditor editor, KeyEventArgs e)
    {
        if (e.Handled || Keys.Capturing) return;
        if (Keys.OwnedBy(e, Actions) is { } id) Do(editor, id);
        else if (!Keys.Is(e, "edit.cancel") || !(editor.Cancel() || editor.DropPreview() || editor.ClearSelection())) return;
        e.Handled = true;
    }

    private static void Do(ClipEnvelopeEditor editor, string id)
    {
        switch (id)
        {
            case "edit.selectAll": editor.SelectAll(); break;
            case "edit.delete": editor.DeleteSelected(); break;
            case "edit.cut": EnvelopeCopies.Cut(editor); break;
            case "edit.copy": EnvelopeCopies.Copy(editor); break;
            case "edit.paste": EnvelopeCopies.Paste(editor); break;
            case "edit.duplicate": EnvelopeCopies.Duplicate(editor); break;
            case "envelope.moveLeft": editor.Nudge(-1, 0); break;
            case "envelope.moveRight": editor.Nudge(1, 0); break;
            case "envelope.moveUp": editor.Nudge(0, 1); break;
            case "envelope.moveDown": editor.Nudge(0, -1); break;
            case "envelope.moveLeftFine": editor.Nudge(-0.25, 0); break;
            case "envelope.moveRightFine": editor.Nudge(0.25, 0); break;
            case "envelope.moveUpFine": editor.Nudge(0, 0.25); break;
            case "envelope.moveDownFine": editor.Nudge(0, -0.25); break;
        }
    }
}
