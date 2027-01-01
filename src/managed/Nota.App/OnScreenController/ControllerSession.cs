// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application;
using Nota.Application.Controllers;
using Nota.Application.Samples;
using Nota.Engine;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>What the on-screen controller plays and shows (specs/151): its track, and one way to
/// end every note it holds. The view draws it; the main window links it to Nota's selection.</summary>
internal sealed class ControllerSession
{
    /// <param name="Device">Its focused device; null when Nota has none there.</param>
    /// <param name="Page">The page a hardware controller is on; null without one.</param>
    internal readonly record struct Selection(int TrackId, DeviceAddress? Device, int? Page);

    private readonly TrackCollection _tracks;
    private readonly NoteHolds _holds;
    private readonly Func<IReadOnlyList<int>> _order;
    private readonly Func<MusicalKey?> _key;
    private readonly Func<Selection> _nota;
    private bool _stepping;
    private long _project;

    /// <param name="nota">What Nota has selected.</param>
    /// <param name="stepped">Selects in Nota what was stepped to here.</param>
    /// <param name="control">Sends a controller's value to a track.</param>
    public ControllerSession(TrackCollection tracks, ControllerDevices devices, NoteHolds holds, TypedNotePlayer typed, ISettingsService settings,
        Func<IReadOnlyList<int>> order, Func<MusicalKey?> key, Func<Selection> nota, Action<ControllerFocusModel> stepped,
        Action<int, int, float> control)
    {
        (_tracks, _holds, Typed, Settings, _order, _key) = (tracks, holds, typed, settings, order, key);
        (Devices, _nota) = (devices, nota);
        Surface = new(holds);
        Expression = new(control);
        _project = devices.Project;
        Focus.Leaving += _ => ReleaseAll();
        Focus.Changed += () => { ReadDevice(); SendTypedNotes(); Changed?.Invoke(); };
        Focus.Stepped += () =>
        {
            // Selecting it raises what FollowNota listens to, half way through.
            _stepping = true;
            try { stepped(Focus); }
            finally { _stepping = false; }
        };
        int octave = typed.Octave;
        typed.Changed += () =>
        {
            if (Shown && typed.Octave != octave) ReleaseNotes();   // the letters move to other keys
            octave = typed.Octave;
            Changed?.Invoke();
        };
    }

    public ControllerFocusModel Focus { get; } = new();
    public ControllerDevices Devices { get; }
    public TypedNotePlayer Typed { get; }
    public SurfacePlayer Surface { get; }
    public PlayExpression Expression { get; }
    public ISettingsService Settings { get; }
    public MusicalKey? ProjectKey => _key();

    /// <summary>The controller is on screen, so typed notes play its track.</summary>
    public bool Shown { get; private set; }

    /// <summary>The track, the octave, the velocity or what can be played changed.</summary>
    public event Action? Changed;

    public Track? Track => Focus.TrackId > 0 ? _tracks.FindById(Focus.TrackId) : null;
    public string TrackName => Track is null ? "" : TrackNames.Of(_tracks, Focus.TrackId);
    public int ColourIndex => ArrangementView.EffectiveColorIndex(_tracks, Focus.TrackId);

    /// <summary>The shown device with its pages, as of the last tick; null when the track has none.</summary>
    public WalkedDevice? Device { get; private set; }

    /// <summary>The track has an instrument.</summary>
    public bool Playable { get; private set; }

    public void SetShown(bool shown)
    {
        if (Shown == shown) return;
        ReleaseAll();
        Shown = shown;
        FollowNota();
        SendTypedNotes();
    }

    /// <summary>Nota's selection moved. While hidden it is not followed; opening reads it.</summary>
    public void FollowNota()
    {
        if (!Shown || _stepping) return;
        Refresh();   // it may be a track added a moment ago
        var (track, device, page) = _nota();
        // The hardware's pages start after the ones only the surfaces have (specs/163).
        if (page is { } p && Devices.At(device) is { } walked) page = p + walked.ExtraPages;
        Focus.Take(track, device, page);
    }

    public void SetFollow(bool on)
    {
        FollowNota();   // with Follow off this only notes where Nota is
        Focus.SetFollow(on);
        Settings.Current.ControllerFollow = on;
        Settings.Save();
        Changed?.Invoke();
    }

    /// <summary>The device may have gone or changed since the last tick.</summary>
    public void ReadDevice() => Device = Devices.At(Focus.Device);

    /// <summary>Read the project's tracks again. Cheap enough for a slow tick.</summary>
    public void Refresh()
    {
        if (_project != Devices.Project)
        {
            _project = Devices.Project;
            Expression.Forget();
        }
        Focus.Update([.. _order().Select(Devices.Track)]);
        ReadDevice();
        if (CanPlay() == Playable) return;
        ReleaseAll();
        SendTypedNotes();
        Changed?.Invoke();
    }

    public bool IsHeld(int pitch) => _holds.IsHeld(Focus.TrackId, pitch);

    /// <summary>End what the hands hold: every note and the pitch wheel. Sustain is a pedal that was
    /// put down on purpose, and stays until the controller leaves the track or is hidden.</summary>
    public void ReleaseAll()
    {
        ReleaseNotes();
        Expression.SetBend(0);
    }

    private void ReleaseNotes()
    {
        Surface.ReleaseAll();
        _holds.ReleaseAll();
    }

    // A track that cannot play takes the notes and stays silent: they must not reach another one.
    private void SendTypedNotes()
    {
        Playable = Shown && CanPlay();
        Expression.SetTrack(Playable ? Focus.TrackId : 0);
        Typed.TrackId = !Shown ? NoteHolds.ArmedTracks : Playable ? Focus.TrackId : NoteHolds.Nowhere;
    }

    private bool CanPlay() => Track is { } track && track.TryGetSnapshot(out var info)
                              && info.Kind == TrackKind.Instrument && track.Devices.HasInstrument;
}
