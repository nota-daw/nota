// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The M and S keys of a track (specs/156). On: a solid fill, mute amber or solo blue. A track that a
// solo silences has the mute colour as a tint, and a solo-safe track a shield, tinted until it is
// soloed itself. Every view draws them here and gives only the size and the resting look.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

/// <param name="Word">The key says "Mute" or "Solo" in full (the inspector) instead of its letter.</param>
internal readonly record struct TrackMixLook(double Width, double Height, double FontSize, CornerRadius Radius, bool Outlined, bool Word = false)
{
    /// <summary>A track header's key.</summary>
    public static TrackMixLook Header => new(TrackHeaderParts.ChipD, TrackHeaderParts.ChipD, NotaType.KeyLetter, NotaRadius.Cell, false);
    /// <summary>A Mixer strip's key.</summary>
    public static TrackMixLook Strip => new(20, 17, 8.5, NotaRadius.Field, true);
    /// <summary>A key in the Session's mixer, as wide as its cell.</summary>
    public static TrackMixLook Session => new(double.NaN, 20, 9, NotaRadius.Cell, true);
    public static TrackMixLook Inspector => new(double.NaN, 22, 10, NotaRadius.Field, true, Word: true);
}

internal sealed class TrackMixKey : Border
{
    private const byte TintAlpha = 0x3D;
    private static readonly SolidColorBrush MuteTint = NotaPalette.Wash(NotaPalette.Mute, TintAlpha);
    private static readonly SolidColorBrush SoloTint = NotaPalette.Wash(NotaPalette.Solo, TintAlpha);
    private static readonly SolidColorBrush MuteInk = TintInk(NotaPalette.Mute);
    private static readonly SolidColorBrush SoloInk = TintInk(NotaPalette.Solo);

    // The colour itself, moved until it reads on its own tint over a plain and a selected header.
    private static SolidColorBrush TintInk(SolidColorBrush colour) => NotaPalette.Derived(() =>
    {
        var ink = NotaPalette.Legible(colour.Color, Over(colour.Color, NotaPalette.Panel.Color), 4.5);
        return NotaPalette.Legible(ink, Over(colour.Color, NotaPalette.SurfaceHover.Color), 4.5);
    });

    private static Color Over(Color top, Color ground)
    {
        double a = TintAlpha / 255.0;
        byte Mix(byte t, byte g) => (byte)Math.Round(g + (t - g) * a);
        return Color.FromRgb(Mix(top.R, ground.R), Mix(top.G, ground.G), Mix(top.B, ground.B));
    }

    private readonly bool _solo, _off;
    private readonly TrackMixLook _look;
    private readonly TextBlock _text;
    private readonly Glyph _shield;
    private TrackMixFlags? _shown;

    /// <param name="off">The track is deactivated: the key keeps its place and drops its colour.</param>
    public TrackMixKey(bool solo, TrackMixLook look, TrackMixFlags flags, bool off, Action<KeyModifiers> press)
    {
        (_solo, _look, _off) = (solo, look, off);
        (Width, Height, CornerRadius) = (look.Width, look.Height, look.Radius);
        BorderThickness = new Thickness(look.Outlined ? 1 : 0);
        Cursor = new Cursor(StandardCursorType.Hand);
        VerticalAlignment = VerticalAlignment.Center;
        _text = new TextBlock
        {
            Text = (solo, look.Word) switch { (true, true) => Loc.T("common.solo"), (false, true) => Loc.T("common.mute"), (true, _) => "S", _ => "M" },
            FontSize = look.FontSize, FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        _shield = new Glyph(GlyphKind.Shield, 11) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            press(e.KeyModifiers);
        };
        Show(flags);
    }

    public void Show(TrackMixFlags flags)
    {
        if (_shown == flags) return;
        _shown = flags;
        bool safe = _solo && flags.HasFlag(TrackMixFlags.SoloSafe);
        bool on = flags.HasFlag(_solo ? TrackMixFlags.Soloed : TrackMixFlags.Muted);
        bool tinted = !on && (safe || !_solo && flags.HasFlag(TrackMixFlags.SoloSilenced));
        var (fill, tint, tintInk) = _solo ? (NotaPalette.Solo, SoloTint, SoloInk) : (NotaPalette.Mute, MuteTint, MuteInk);
        if (_off) Paint(NotaPalette.Well, NotaPalette.Seam, NotaPalette.TextDisabled);
        else if (on) Paint(fill, fill, NotaPalette.InkOn(fill));
        else if (tinted) Paint(tint, NotaPalette.Seam, tintInk);
        else Paint(_look.Outlined ? NotaPalette.SurfaceRaised : NotaPalette.Well, NotaPalette.Seam, NotaPalette.TextSecondary);
        Child = safe && !_look.Word ? _shield : _text;
        string tip = Tip(flags, on, safe);
        ToolTip.SetTip(this, tip);
        AutomationProperties.SetName(this, tip);
    }

    private void Paint(IBrush fill, IBrush border, IBrush ink)
    {
        (Background, BorderBrush) = (fill, border);
        _text.Foreground = _shield.Foreground = ink;
    }

    private string Tip(TrackMixFlags flags, bool on, bool safe)
    {
        if (!_solo)
            return on ? Loc.T("track_mix.unmute") : flags.HasFlag(TrackMixFlags.SoloSilenced) ? Loc.T("track_mix.silenced_tip") : Loc.T("common.mute");
        return MenuKit.Keys(safe ? Loc.T("track_mix.safe_tip") : Loc.T("track_mix.solo_tip"));
    }
}
