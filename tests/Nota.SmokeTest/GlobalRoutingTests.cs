// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// Global routing authoring commands must reject bad edits before touching state or history.

using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class GlobalRoutingTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        using var engine = new NotaEngine();
        int a = engine.AddInstrumentTrack(), b = engine.AddInstrumentTrack(), receiver = engine.AddInstrumentTrack();
        int audio = engine.AddAudioTrack();
        engine.ClearUndoHistory();
        yield return (engine.SetTrackMidiSources(receiver, [a, b]) && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }),
            "Global MIDI source list reads back both internal sources (authoring contract)");
        yield return (!engine.SetTrackMidiSources(receiver, [a, a]) && !engine.SetTrackMidiSources(receiver, [receiver])
            && !engine.SetTrackMidiSources(receiver, [audio]) && !engine.SetTrackMidiSources(receiver, [int.MaxValue]),
            "duplicate, self, audio and missing MIDI sources are rejected");
        yield return (engine.Undo() && engine.GetTrackMidiSources(receiver).Length == 0 && !engine.CanUndo,
            "one undo removes the complete MIDI list; rejected commands add no history entries");
        yield return (engine.Redo() && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }),
            "one redo restores the complete MIDI list");
        yield return (engine.SetTrackMidiSources(a, [receiver]) && engine.GetTrackMidiSources(a).SequenceEqual(new[] { receiver }),
            "mutual internal MIDI links retain the existing nonrecursive one-hop model");
        engine.Undo();
        yield return (engine.GetTrackMidiSources(a).Length == 0 && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }),
            "undoing a mutual link leaves the receiver's independent source list unchanged");
        engine.SetTrackMidiSource(receiver, b);
        yield return (engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { b }) && engine.GetTrackMidiSource(receiver) == b,
            "legacy MIDI In setter replaces the internal source list");
        yield return (engine.Undo() && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }),
            "undoing a legacy source pick restores all previous sources");
        engine.AddBuiltinDevice(receiver, 1);
        yield return (engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }),
            "structural device edits preserve the internal source list");
        int fx = engine.AddMidiEffect(receiver, 2);
        ulong identity = engine.RoutingObjectId(receiver, -1, -1, 2, fx);
        engine.AddMidiEffect(receiver, 0); engine.MoveMidiEffect(receiver, fx, 1);
        yield return (identity != 0 && engine.RoutingObjectId(receiver, -1, -1, 2, 1) == identity
            && engine.RoutingObjectId(receiver, -1, -1, 2, 9999) == 0,
            "Global MIDI device identity survives reorder; stale slots do not resolve to another device");
    }
}
