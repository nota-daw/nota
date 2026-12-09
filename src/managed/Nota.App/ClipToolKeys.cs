// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The clip editors' tool keys (specs/125, FR-012/FR-014a), shared by the piano roll and the
// audio editor: a number picks the primary tool, Shift + the number the secondary, and the
// secondary-tool key (Tab by default) makes the secondary active while it is held. A tap of
// that key with no pointer gesture during it keeps today's meaning — the detail panel's tabs
// cycle on release. Esc while it is held picks the primary tool again.

using System;
using Avalonia.Controls;
using Avalonia.Input;
using Nota.App.Input;
using Nota.Application.Editing.EditTools;

namespace Nota.App;

internal static class ClipToolKeys
{
    public const string HoldId = "clip.tool.holdSecondary";

    private static Key _holdKey = Key.None;
    private static bool _gestureDuringHold;

    /// <summary>The main window cycles the detail panel's tabs (a tap of the hold key).</summary>
    public static Action? TapHoldKey { get; set; }

    /// <summary>A key went down in a clip editor of <paramref name="kind"/>: true when it was a tool key (handled).</summary>
    public static bool KeyDown(KeyEventArgs e, ToolEditor kind)
    {
        // Typing in a field inside the editor (a BPM, a velocity) keeps its digits and Tab.
        if (e.Source is TextBox or NumericUpDown) return false;
        var state = ClipToolPrefs.State;
        if (Keys.Owns(e, HoldId))
        {
            if (_holdKey == Key.None)
            {
                _holdKey = e.Key;
                _gestureDuringHold = false;
                state.Hold(true);
            }
            e.Handled = true;   // auto-repeat too; the hold key never moves focus here
            return true;
        }
        if (Keys.Is(e, "edit.cancel") && state.SecondaryHeld)
        {
            _gestureDuringHold = true;   // no tab cycle when the key comes up
            state.Hold(false);
            e.Handled = true;
            return true;
        }
        foreach (var tool in EditTools.OfferedBy(kind))
        {
            if (Keys.Owns(e, EditTools.ActionId(tool))) { state.SetPrimary(tool); e.Handled = true; return true; }
            if (Keys.Owns(e, EditTools.ActionId(tool, secondary: true))) { state.SetSecondary(tool); e.Handled = true; return true; }
        }
        return false;
    }

    /// <summary>A key came up: the hold ends, and a tap with no gesture cycles the detail tabs.</summary>
    public static bool KeyUp(KeyEventArgs e)
    {
        if (_holdKey == Key.None || e.Key != _holdKey) return false;
        _holdKey = Key.None;
        bool held = ClipToolPrefs.State.SecondaryHeld;
        ClipToolPrefs.State.Hold(false);
        if (held && !_gestureDuringHold) TapHoldKey?.Invoke();
        e.Handled = true;
        return true;
    }

    /// <summary>The editor lost the keyboard: a hold cannot outlive it.</summary>
    public static void Release()
    {
        _holdKey = Key.None;
        ClipToolPrefs.State.Hold(false);
    }

    /// <summary>A pointer gesture started: a hold during it is not a tap.</summary>
    public static void GestureStarted()
    {
        if (ClipToolPrefs.State.SecondaryHeld) _gestureDuringHold = true;
    }
}
