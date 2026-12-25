// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application;
using Nota.Application.Samples;
using Nota.Engine;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>What the on-screen controller plays and shows (specs/151): its track, and one way to
/// end every note it holds. The view draws it; the main window links it to Nota's selection.</summary>
internal sealed class ControllerSession
{
    private readonly TrackCollection _tracks;
    private readonly NoteHolds _holds;
    private readonly Func<IReadOnlyList<int>> _order;
    private readonly Func<MusicalKey?> _key;

    public ControllerSession(TrackCollection tracks, NoteHolds holds, TypedNotePlayer typed, ISettingsService settings,
        Func<IReadOnlyList<int>> order, Func<MusicalKey?> key)
    {
        (_tracks, _holds, Typed, Settings, _order, _key) = (tracks, holds, typed, settings, order, key);
        Surface = new(holds);
        Focus.Leaving += _ => ReleaseAll();
        Focus.Changed += () => { SendTypedNotes(); Changed?.Invoke(); };
        int octave = typed.Octave;
        typed.Changed += () =>
        {
            if (Shown && typed.Octave != octave) ReleaseAll();   // the letters move to other keys
            octave = typed.Octave;
            Changed?.Invoke();
        };
    }

    public ControllerFocusModel Focus { get; } = new();
    public TypedNotePlayer Typed { get; }
    public SurfacePlayer Surface { get; }
    public ISettingsService Settings { get; }
    public MusicalKey? ProjectKey => _key();

    /// <summary>The controller is on screen, so typed notes play its track.</summary>
    public bool Shown { get; private set; }

    /// <summary>The track, the octave, the velocity or what can be played changed.</summary>
    public event Action? Changed;

    public Track? Track => Focus.TrackId > 0 ? _tracks.FindById(Focus.TrackId) : null;
    public string TrackName => Track is null ? "" : TrackNames.Of(_tracks, Focus.TrackId);
    public int ColourIndex => ArrangementView.EffectiveColorIndex(_tracks, Focus.TrackId);

    /// <summary>The track has an instrument.</summary>
    public bool Playable { get; private set; }

    public void SetShown(bool shown)
    {
        if (Shown == shown) return;
        ReleaseAll();
        Shown = shown;
        if (shown) Select(_selected);
        SendTypedNotes();
    }

    private int _selected;

    /// <summary>Nota's track selection. Kept while hidden, and shown when the controller opens.</summary>
    public void Select(int trackId)
    {
        _selected = trackId;
        if (!Shown) return;
        Refresh();   // it may be a track added a moment ago
        Focus.Take(trackId, null, null);
    }

    /// <summary>Read the project's tracks again. Cheap enough for a slow tick.</summary>
    public void Refresh()
    {
        Focus.Update([.. _order().Select(id => new FocusTrack(id, []))]);
        if (CanPlay() == Playable) return;
        ReleaseAll();
        SendTypedNotes();
        Changed?.Invoke();
    }

    public bool IsHeld(int pitch) => _holds.IsHeld(Focus.TrackId, pitch);

    public void ReleaseAll()
    {
        Surface.ReleaseAll();
        _holds.ReleaseAll();
    }

    // A track that cannot play takes the notes and stays silent: they must not reach another one.
    private void SendTypedNotes()
    {
        Playable = Shown && CanPlay();
        Typed.TrackId = !Shown ? NoteHolds.ArmedTracks : Playable ? Focus.TrackId : NoteHolds.Nowhere;
    }

    private bool CanPlay() => Track is { } track && track.TryGetSnapshot(out var info)
                              && info.Kind == TrackKind.Instrument && track.Devices.HasInstrument;
}
