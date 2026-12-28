// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A track's Cue key (specs/089): headphones, solid accent while the track is in Cue — the
// one key every surface shows (mixer strips, Session mixer, track headers, the inspector),
// MIDI-learnable like Mute. Surfaces show it only while a Cue output is set on this device
// or some track is already in Cue, so a stereo laptop's views look as they always did.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal static class CueKey
{
    /// <summary>A track went in or out of Cue (a key, a MIDI controller): every key on screen
    /// re-reads its track, so the mixer, headers, Session mixer and inspector agree.</summary>
    public static event Action? Changed;
    public static void NotifyChanged() => Changed?.Invoke();

    /// <summary>A Cue output is set on this device, or a track is in Cue.</summary>
    public static bool Shown(AudioIo audio, TrackCollection tracks)
    {
        if (OutputSetupAccess.Current(audio).HasCue) return true;
        int count = tracks.Count;
        for (int i = 0; i < count; i++)
            if (tracks.At(i)?.IsCued == true) return true;
        return false;
    }

    /// <summary>The track's Cue key. <paramref name="sync"/> repaints it when Cue changes
    /// elsewhere. <paramref name="changed"/> runs after a click.</summary>
    public static Border Create(Track track, string name, double width, double height, CornerRadius radius,
        out Action<bool> sync, Action? changed = null, Avalonia.Media.IBrush? offFill = null)
        => Create(track.Id, name, width, height, radius,
            () => track.IsAvailable ? track.IsCued : null, track.SetCue, out sync, changed, offFill);

    private static Border Create(int trackId, string name, double width, double height, CornerRadius radius,
        Func<bool?> read, Action<bool> set, out Action<bool> sync, Action? changed, Avalonia.Media.IBrush? offFill)
    {
        bool on = read() == true;
        var glyph = new Glyph(GlyphKind.Headphones, 9) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var b = new Border
        {
            Height = height, CornerRadius = radius, BorderThickness = new Thickness(1), Child = glyph,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        if (width > 0) b.Width = width;
        ToolTip.SetTip(b, Loc.T("mixer.cue_tip"));
        Avalonia.Automation.AutomationProperties.SetName(b, Loc.T("mixer.cue"));
        void Paint()
        {
            b.Background = on ? NotaPalette.Accent : offFill ?? NotaPalette.SurfaceRaised;
            b.BorderBrush = on ? NotaPalette.Accent : offFill ?? NotaPalette.Seam;
            glyph.Foreground = on ? NotaPalette.TextOnAccent : NotaPalette.TextSecondary;
        }
        b.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed || read() is not bool current) return;
            e.Handled = true;
            on = !current;
            set(on);
            Paint();
            changed?.Invoke();
            NotifyChanged();
        };
        sync = v => { if (v == on) return; on = v; Paint(); };
        var follow = sync;
        void Reread() => follow(read() == true);
        b.AttachedToVisualTree += (_, _) => { Changed += Reread; Reread(); };
        b.DetachedFromVisualTree += (_, _) => Changed -= Reread;
        // The mapping's name carries the track, so the Map tab tells one Cue mapping from another.
        MidiLearn.Bind(b, MidiTarget.TrackCue(trackId), Loc.F("mixer.cue_track", name));
        Paint();
        return b;
    }
}
