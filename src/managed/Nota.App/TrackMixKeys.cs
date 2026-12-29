// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The app's M, S and record keys (specs/156): what the engine says about a track, as the states of
// the shared TrackMixKey, with the size each view uses.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

/// <param name="Word">The key says "Mute" or "Solo" in full (the inspector) instead of its letter.</param>
internal readonly record struct TrackMixLook(double Width, double Height, double FontSize, CornerRadius Radius, bool Outlined, bool Word = false,
    double Disc = 7, IBrush? ArmGround = null)
{
    /// <summary>A track header's key.</summary>
    public static TrackMixLook Header => new(TrackHeaderParts.ChipD, TrackHeaderParts.ChipD, NotaType.KeyLetter, NotaRadius.Cell, false, Disc: 8);
    /// <summary>A Mixer strip's key.</summary>
    public static TrackMixLook Strip => new(20, 17, 8.5, NotaRadius.Field, true, ArmGround: NotaPalette.SurfaceCard);
    /// <summary>A key in the Session's mixer, as wide as its cell.</summary>
    public static TrackMixLook Session => new(double.NaN, 20, 9, NotaRadius.Cell, true);
    public static TrackMixLook Inspector => new(double.NaN, 22, 10, NotaRadius.Field, true, Word: true);
}

internal static class TrackMixKeys
{
    /// <param name="off">The track is deactivated: the key keeps its place and drops its colour.</param>
    public static TrackMixKey Create(bool solo, TrackMixLook look, TrackMixFlags flags, bool off, Action<KeyModifiers> press)
    {
        var key = new TrackMixKey
        {
            Kind = solo ? TrackMixKind.Solo : TrackMixKind.Mute, IsDim = off, Press = press,
            Width = look.Width, Height = look.Height, CornerRadius = look.Radius,
            Outlined = look.Outlined, Word = look.Word, LetterSize = look.FontSize,
        };
        key.Show(flags);
        return key;
    }

    /// <summary>The record-arm key. <paramref name="set"/> gets the new state and the modifiers of the press
    /// (⌘/Ctrl arms without disarming the others, #332; ⌥ bypasses a group Link, specs/076).</summary>
    public static TrackMixKey Arm(TrackMixLook look, bool armed, Action<bool, KeyModifiers> set)
    {
        TrackMixKey key = null!;
        key = new TrackMixKey
        {
            Kind = TrackMixKind.Arm, IsChecked = armed,
            Press = keys => { key.IsChecked = !key.IsChecked; set(key.IsChecked, keys); },
            Width = look.Width, Height = look.Height, CornerRadius = look.Radius,
            Outlined = look.Outlined, DiscSize = look.Disc, Ground = look.ArmGround,
        };
        ToolTip.SetTip(key, TrackArming.Tip);
        return key;
    }

    /// <summary>Shows what the engine says now.</summary>
    public static void Show(this TrackMixKey key, TrackMixFlags flags)
    {
        if (key.Tag is TrackMixFlags shown && shown == flags) return;
        key.Tag = flags;
        bool solo = key.Kind == TrackMixKind.Solo;
        bool safe = solo && flags.HasFlag(TrackMixFlags.SoloSafe);
        bool on = flags.HasFlag(solo ? TrackMixFlags.Soloed : TrackMixFlags.Muted);
        bool silenced = !solo && flags.HasFlag(TrackMixFlags.SoloSilenced);
        (key.IsChecked, key.IsSafe, key.IsTinted) = (on, safe, silenced);
        string tip = solo ? MenuKit.Keys(safe ? Loc.T("track_mix.safe_tip") : Loc.T("track_mix.solo_tip"))
            : on ? Loc.T("track_mix.unmute") : silenced ? Loc.T("track_mix.silenced_tip") : Loc.T("common.mute");
        ToolTip.SetTip(key, tip);
        AutomationProperties.SetName(key, tip);
    }
}
