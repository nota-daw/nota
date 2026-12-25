// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The computer keyboard over a plug-in's editor window (#221). Those windows are native, so
// their keys never reach the main window's handlers: the engine's editor windows catch the keys
// named here — the note map, octave and velocity, as the user bound them — and queue them,
// and each UI tick plays them the way the main window plays the same keys. Every
// other key, every chord and any typing into the plug-in's own fields stays with the plug-in.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Input;
using Nota.Application.Input;
using Nota.Presentation.OnScreenController;

namespace Nota.App.Input;

/// <summary>The typing keys caught over plug-in windows.</summary>
internal sealed class EditorKeys(TypedNotePlayer notes, Action<int> shiftOctave, Action<int> shiftVelocity)
{
    private static readonly string[] TypingControlIds = { "notes.octaveDown", "notes.octaveUp", "notes.velocityDown", "notes.velocityUp" };
    private readonly int[] _codes = new int[64];
    private readonly byte[] _downs = new byte[64];
    private readonly HashSet<Key> _held = new();

    /// <summary>Tell the plug-in windows which keys to catch: the bare keys of the note map and the octave /
    /// velocity actions, as editor key codes — every bare key a binding can name, F2 or an arrow as well as a letter.</summary>
    public void Claim()
    {
        var ids = KeyActionCatalog.NoteKeys.Select(n => n.Id).Concat(TypingControlIds);
        var chars = new List<int>();
        foreach (var id in ids)
            foreach (var slot in new[] { KeySlot.Primary, KeySlot.Alternative })
                if (Keys.Bindings.Current(id, slot) is { Modifiers: ShortcutModifiers.None, Key: { Length: > 0 } k }
                    && EditorKeyCodes.Of(k) is > 0 and var code)
                    chars.Add(code);
        Nota.Engine.PluginHost.SetEditorTypingKeys(chars.Distinct().ToArray());
    }

    /// <summary>Play what was typed since the last tick.</summary>
    public void Drain()
    {
        int n;
        while ((n = Nota.Engine.PluginHost.DrainEditorKeys(_codes, _downs)) > 0)
        {
            for (int i = 0; i < n; i++)
            {
                if (EditorKeyCodes.TokenOf(_codes[i]) is not { } token) continue;
                var key = KeyTokens.ToKey(token);
                if (key == Key.None) continue;
                if (_downs[i] != 0) Down(key);
                else Up(key);
            }
            if (n < _codes.Length) break;
        }
    }

    // As HandleKeyDown's typing keys: a note at the current octave and velocity, or one step
    // of octave / velocity.
    private void Down(Key key)
    {
        if (!_held.Add(key)) return;
        var chord = KeyTokens.Chord(key, KeyModifiers.None, OperatingSystem.IsMacOS());
        if (chord is not { } c) return;
        switch (TypingControlIds.FirstOrDefault(id => Keys.Bindings.Matches(id, c)))
        {
            case "notes.octaveDown": shiftOctave(-1); return;
            case "notes.octaveUp": shiftOctave(+1); return;
            case "notes.velocityDown": shiftVelocity(-10); return;
            case "notes.velocityUp": shiftVelocity(+10); return;
        }
        var map = KeyActionCatalog.NoteKeys;
        for (int i = 0; i < map.Length; i++)
        {
            if (!Keys.Bindings.Matches(map[i].Id, c)) continue;
            notes.KeyDown(new(NoteHand.EditorKey, (int)key), i);
            return;
        }
    }

    /// <summary>Those windows do not say when they lose the keyboard, so their keys end when Nota has it again.</summary>
    public void LetGo()
    {
        Drain();   // a press still in the queue would start its note after this
        _held.Clear();
        notes.ReleaseAll(NoteHand.EditorKey);
    }

    private void Up(Key key)
    {
        _held.Remove(key);
        notes.KeyUp(new(NoteHand.EditorKey, (int)key));
    }
}
