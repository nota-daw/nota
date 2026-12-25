// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The clip clipboard shared by the Arrangement and the Session view. Each view keeps its own
// kind of copy — the arrangement's is the engine's block clipboard (a snapshot, so a cut
// survives), the session's a reference to a slot (a cut moves it on paste) — and the last
// copy or cut decides which one ⌘V takes from in either view. So clips copied on the
// timeline paste into session slots, and a slot copied in the grid pastes onto the timeline.

using System;
using System.Linq;
using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.App;

internal static class ClipTransfer
{
    internal enum Source { None, Arrangement, Session }

    /// <summary>The view the last clip copy / cut came from.</summary>
    public static Source Last { get; private set; }

    private static SlotClipboard<SlotClip>? s_slot;

    /// <summary>The session clipboard: a slot of this project; a cut moves it on paste.</summary>
    public static (int TrackId, int Scene, bool Cut)? SlotOf(Engine.Engine engine)
    {
        LookAtSlots(engine);   // the grid may be hidden, and not have seen an edit
        return Held(engine) is { } slot ? (slot.TrackId, slot.Scene, slot.Cut) : null;
    }

    private static SlotClipboard<SlotClip>? Held(Engine.Engine engine)
        => s_slot is { IsEmpty: false } slot && slot.IsFrom(Project(engine)) ? slot : null;

    private static object Project(Engine.Engine engine) => (engine, engine.ProjectGeneration);

    // Only the Arrangement's keyboard paste competes with the envelope clipboard.
    public static bool AutomationLast { get; private set; }
    public static void TookAutomation() => AutomationLast = true;

    public static void TookFromArrangement()
    {
        AutomationLast = false;
        Last = Source.Arrangement;
    }

    public static void TookSlot(Engine.Engine engine, int trackId, int scene, bool cut)
    {
        AutomationLast = false;
        s_slot = SlotClip.Read(engine, trackId, scene) is { } clip
            ? new(Project(engine), trackId, scene, cut, engine.Session.SceneCount, clip) : null;
        Last = Source.Session;
    }

    /// <summary>After a cut slot was pasted: it now lives at its new place (or nowhere).</summary>
    public static void SlotMoved((int TrackId, int Scene)? to)
    {
        if (to is { } t) s_slot?.Moved(t.TrackId, t.Scene);
        else s_slot = null;
    }

    /// <summary>The grid put another clip into a slot.</summary>
    public static void SlotReplaced(int trackId, int scene) => s_slot?.Replaced(trackId, scene);

    /// <summary>The grid moved its rows: where each scene is now, −1 for a deleted one.</summary>
    public static void RowsMoved(Engine.Engine engine, Func<int, int> map)
        => Held(engine)?.RowsMoved(map, engine.Session.SceneCount);

    /// <summary>The slots may have changed (undo, an agent's edit): the clipboard follows its clip.</summary>
    public static void LookAtSlots(Engine.Engine engine)
    {
        if (Held(engine) is { } slot) slot.Look(s => SlotClip.Read(engine, slot.TrackId, s), engine.Session.SceneCount);
    }

    /// <summary>⌘V should paste the session slot.</summary>
    public static bool FromSession(Engine.Engine engine) => Last == Source.Session && SlotOf(engine) is not null;

    /// <summary>⌘V should paste the arrangement's block clipboard.</summary>
    public static bool FromArrangement(TrackCollection tracks)
        => Last == Source.Arrangement && tracks.ClipboardBlockCount > 0;

    // What tells one slot's clip from another's: its name, length and notes or sample.
    private sealed record SlotClip(string Name, double Length, SessionAudioSlotInfo? Audio, MidiNote[] Notes)
    {
        internal static SlotClip? Read(Engine.Engine engine, int trackId, int scene)
            => engine.Tracks.FindById(trackId) is { } track && engine.Session is var session
                && session.GetSlotState(track, scene) != SlotState.Empty
                ? new(session.GetClipName(track, scene), session.GetSlotLength(track, scene),
                    session.TryGetAudioSlot(track, scene, out var audio) ? audio : null, session.GetNotes(track, scene)) : null;

        public bool Equals(SlotClip? other) => other is not null
            && (Name, Length, Audio) == (other.Name, other.Length, other.Audio) && Notes.SequenceEqual(other.Notes);

        public override int GetHashCode() => HashCode.Combine(Name, Length, Audio, Notes.Length);
    }
}
