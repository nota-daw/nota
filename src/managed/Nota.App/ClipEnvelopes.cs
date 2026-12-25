// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The envelopes a clip has and the one being edited (specs/146): an audio clip's Volume and Pan,
// a MIDI clip's Velocity and Volume. Every write is an undoable engine edit; a reset leaves the
// envelope without points, as if it had never been edited (research R6).

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

/// <summary>What one kind of envelope sets, and how it reads on screen.</summary>
/// <param name="Default">What plays without points.</param>
/// <param name="FadeEdges">A Line from a clip edge starts silent: a fade.</param>
/// <param name="InDecibels">Scales in dB unless asked to scale linearly.</param>
/// <param name="Empty">Says what plays without points.</param>
/// <param name="ResetTo">What a reset goes back to, as the menus show it.</param>
internal sealed record EnvelopeKind(string Name, double Min, double Max, double Default, bool FadeEdges, bool InDecibels,
    Func<double, string> Text, string Empty, string Reset, string ResetTo,
    Func<ClipCollection, int, AutomationPoint[]> Read, Action<ClipCollection, int, AutomationPoint[]> Write)
{
    public static EnvelopeKind[] Audio() =>
    [
        new(Loc.T("common.volume"), 0, 1, 1, true, true, v => NotaNum.GainDb(v), Loc.T("clip_envelope.empty_volume"),
            Loc.T("clip_envelope.reset_volume"), Loc.T("clip_envelope.to_0_db"),
            (c, i) => c.GetVolumeEnvelope(i), (c, i, p) => c.SetVolumeEnvelope(i, p)),
        new(Loc.T("common.pan"), -1, 1, 0, false, false, NotaNum.Pan, Loc.T("clip_envelope.empty_pan"),
            Loc.T("clip_envelope.reset_pan"), Loc.T("clip_envelope.to_centre"),
            (c, i) => c.GetPanEnvelope(i), (c, i, p) => c.SetPanEnvelope(i, p)),
    ];

    public static EnvelopeKind[] Midi() =>
    [
        new(Loc.T("common.velocity"), 0, 1, 1, false, false, NotaNum.Pct, Loc.T("clip_envelope.empty_velocity"),
            Loc.T("clip_envelope.reset_velocity"), Loc.F("clip_envelope.to_value", NotaNum.Pct(1)),
            (c, i) => c.GetMidiEnvelope(i, MidiEnvelopeKind.Velocity), (c, i, p) => c.SetMidiEnvelope(i, MidiEnvelopeKind.Velocity, p)),
        new(Loc.T("common.volume"), 0, 1, 1, false, true, v => NotaNum.GainDb(v), Loc.T("clip_envelope.empty_volume"),
            Loc.T("clip_envelope.reset_volume"), Loc.T("clip_envelope.to_0_db"),
            (c, i) => c.GetMidiEnvelope(i, MidiEnvelopeKind.Volume), (c, i, p) => c.SetMidiEnvelope(i, MidiEnvelopeKind.Volume, p)),
    ];
}

internal sealed class ClipEnvelopes(EditHistory history, Track track, Func<int> index, IReadOnlyList<EnvelopeKind> kinds)
{
    public IReadOnlyList<EnvelopeKind> Kinds => kinds;
    /// <summary>The envelope being edited, as an index into <see cref="Kinds"/>.</summary>
    public int Current { get; set; }
    public EnvelopeKind Kind => kinds[Current];

    /// <summary>The edited envelope and the clip it belongs to: a drag stops when either is another one.</summary>
    public (object Owner, AutomationPoint[] Points)? Read()
        => track.IsAvailable && track.Clips.TryGetSnapshot(index(), out var clip) ? (clip, Kind.Read(track.Clips, index())) : null;

    /// <summary>The points of one envelope of the clip, none when the clip is gone.</summary>
    public AutomationPoint[] PointsOf(EnvelopeKind kind) => Read() is null ? [] : kind.Read(track.Clips, index());

    /// <summary>Starts a change of the edited envelope, or null when the clip is gone.</summary>
    public LiveEnvelopeEdit? Hold()
    {
        var kind = Kind;
        return Read() is null ? null : new LiveEnvelopeEdit(history, Read, points => kind.Write(track.Clips, index(), points));
    }

    public bool HasPoints(EnvelopeKind kind) => PointsOf(kind).Length > 0;

    /// <summary>Takes every point of these envelopes as one undo step. False when they have none.</summary>
    public bool Reset(IEnumerable<EnvelopeKind> which)
    {
        var edited = which.Where(HasPoints).ToList();
        if (edited.Count == 0) return false;
        AsOneStep(() => { foreach (var kind in edited) kind.Write(track.Clips, index(), []); });
        return true;
    }

    public void AsOneStep(Action edits)
    {
        history.BeginGroup();
        try { edits(); }
        finally { history.EndGroup(); }
    }
}
