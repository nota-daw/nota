// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What key handlers ask (specs/096): "is this press action X?" against the user's bindings,
// instead of comparing Key and KeyModifiers by hand. The handlers keep their own focus gates
// and order; only the comparison moved here. Also the capture latch the Shortcuts editor
// holds while it records a key, and tooltips that name a key and follow it when it changes.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Input;
using Nota.Application;
using Nota.Application.Input;

namespace Nota.App.Input;

public static class Keys
{
    private static KeyBindings? _fallback;

    /// <summary>The app's bindings; the shipped defaults where the app didn't create any
    /// (headless harnesses, tests).</summary>
    public static KeyBindings Bindings =>
        KeyBindings.Instance ?? (_fallback ??= new KeyBindings(KeyActionCatalog.Create(), new Settings()));

    /// <summary>The Shortcuts editor is recording a key: no window runs a shortcut meanwhile.</summary>
    public static bool Capturing { get; set; }

    // The press a focused view last recognised as one of its own actions — whether or not it
    // then had anything to act on (⇧↑ with no notes selected). MainWindow's command fallback
    // leaves such a press alone. Window-level checks (transport, track headers) don't claim: a
    // key they pass on stays available to the command it is bound to.
    private static KeyEventArgs? _claimed;

    /// <summary>True when a focused view on this press's route owned it.</summary>
    public static bool Claimed(KeyEventArgs e) => ReferenceEquals(_claimed, e);

    /// <summary>The key came from something the user types into: its characters and editing shortcuts
    /// stay there (the Scripts editor too, specs/127).</summary>
    public static bool TakesText(object? source) => source is TextBox or NumericUpDown or AvaloniaEdit.Editing.TextArea;

    /// <summary>True when the press is one of action <paramref name="id"/>'s keys.</summary>
    public static bool Is(KeyEventArgs e, string id) => KeyTokens.Chord(e) is { } c && Bindings.Matches(id, c);

    /// <summary>True when the press is any of the actions' keys.</summary>
    public static bool IsAny(KeyEventArgs e, params string[] ids) => Which(e, ids) is not null;

    /// <summary>The first of <paramref name="ids"/> the press belongs to, or null.</summary>
    public static string? Which(KeyEventArgs e, params string[] ids)
    {
        if (KeyTokens.Chord(e) is not { } c) return null;
        foreach (var id in ids) if (Bindings.Matches(id, c)) return id;
        return null;
    }

    /// <summary>As <see cref="Is"/>, for a focused view that owns the key: a match claims the press.</summary>
    public static bool Owns(KeyEventArgs e, string id)
    {
        if (!Is(e, id)) return false;
        _claimed = e;
        return true;
    }

    /// <summary>As <see cref="Which"/>, for a focused view that owns the keys: a match claims the press.</summary>
    public static string? OwnedBy(KeyEventArgs e, params string[] ids)
    {
        if (Which(e, ids) is not { } id) return null;
        _claimed = e;
        return id;
    }

    /// <summary>The note-map action the press plays, or null.</summary>
    public static int NoteIndex(KeyEventArgs e)
    {
        if (KeyTokens.Chord(e) is not { } c) return -1;
        var notes = KeyActionCatalog.NoteKeys;
        for (int i = 0; i < notes.Length; i++) if (Bindings.Matches(notes[i].Id, c)) return i;
        return -1;
    }

    // ---- tooltips that name a key (#60, FR-022) ------------------------------------------

    private static readonly ConditionalWeakTable<Control, Tip> Tips = new();
    private static readonly List<WeakReference<Control>> TipControls = new();
    private static bool _listening;

    private sealed record Tip(string Text, string Id);

    /// <summary>Sets a tooltip whose text names action <paramref name="id"/>'s default key
    /// ("Record (⌘R)"); the key follows the user's binding and is spelled for this platform.</summary>
    public static void SetTip(Control c, string text, string id)
    {
        if (!Tips.TryGetValue(c, out _)) TipControls.Add(new WeakReference<Control>(c));
        Tips.AddOrUpdate(c, new Tip(text, id));
        ToolTip.SetTip(c, TipText(text, id));
        if (_listening) return;
        _listening = true;
        Bindings.Changed += RefreshTips;
    }

    /// <summary>The text with the action's default key swapped for its current key (dropped,
    /// with its brackets, when the action has none), spelled for this platform.</summary>
    public static string TipText(string text, string id)
    {
        if (Bindings.Get(id) is { } a && a.DefaultPrimary is { } d)
        {
            string def = d.ToGlyphs();
            if (Bindings.Shown(id) is { } now) text = text.Replace(def, now.ToGlyphs(), StringComparison.Ordinal);
            else text = text.Replace(" (" + def + ")", "", StringComparison.Ordinal).Replace(" (" + def, " (", StringComparison.Ordinal)
                .Replace(def, "", StringComparison.Ordinal);
        }
        return Shortcut.SpellText(text);
    }

    private static void RefreshTips()
    {
        TipControls.RemoveAll(w => !w.TryGetTarget(out _));
        foreach (var w in TipControls)
            if (w.TryGetTarget(out var c) && Tips.TryGetValue(c, out var t))
                ToolTip.SetTip(c, TipText(t.Text, t.Id));
    }
}
