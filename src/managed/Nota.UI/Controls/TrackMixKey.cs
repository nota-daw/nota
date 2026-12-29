// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The M, S and record keys of a track (specs/156). On: a solid fill, mute amber, solo blue or record
// red. A tint of the colour says that another track is the cause, and a shield that solos elsewhere
// leave the track alone. Every view draws its keys here and gives only the size and the resting look.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>What a <see cref="TrackMixKey"/> switches.</summary>
public enum TrackMixKind
{
    /// <summary>Mute, amber.</summary>
    Mute,
    /// <summary>Solo, blue.</summary>
    Solo,
    /// <summary>Record arm, red.</summary>
    Arm,
}

/// <summary>The mute, solo or record-arm key of a track.</summary>
public sealed class TrackMixKey : Border
{
    /// <summary>What the key switches.</summary>
    public static readonly StyledProperty<TrackMixKind> KindProperty = AvaloniaProperty.Register<TrackMixKey, TrackMixKind>(nameof(Kind));

    /// <summary>Whether it is on.</summary>
    public static readonly StyledProperty<bool> IsCheckedProperty =
        AvaloniaProperty.Register<TrackMixKey, bool>(nameof(IsChecked), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Off, but another track has the same effect here.</summary>
    public static readonly StyledProperty<bool> IsTintedProperty = AvaloniaProperty.Register<TrackMixKey, bool>(nameof(IsTinted));

    /// <summary>The track is safe from the solo of another one.</summary>
    public static readonly StyledProperty<bool> IsSafeProperty = AvaloniaProperty.Register<TrackMixKey, bool>(nameof(IsSafe));

    /// <summary>Drawn without its colour.</summary>
    public static readonly StyledProperty<bool> IsDimProperty = AvaloniaProperty.Register<TrackMixKey, bool>(nameof(IsDim));

    private const byte TintAlpha = 0x3D;
    private static readonly SolidColorBrush MuteTint = NotaPalette.Wash(NotaPalette.Mute, TintAlpha);
    private static readonly SolidColorBrush SoloTint = NotaPalette.Wash(NotaPalette.Solo, TintAlpha);
    private static readonly SolidColorBrush ArmTint = NotaPalette.Wash(NotaPalette.Record, TintAlpha);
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

    private readonly TextBlock _text = new()
    {
        FontSize = NotaType.KeyLetter, FontWeight = FontWeight.SemiBold,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Glyph _shield = new(GlyphKind.Shield, 11) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private Glyph? _disc;

    /// <summary>A mute key, off, in the size of a track header.</summary>
    public TrackMixKey()
    {
        (Width, Height, CornerRadius) = (18, 18, NotaRadius.Cell);
        Cursor = new Cursor(StandardCursorType.Hand);
        VerticalAlignment = VerticalAlignment.Center;
        Named();
        Paint();
    }

    /// <summary>What the key switches.</summary>
    public TrackMixKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }

    /// <summary>Whether it is on. A press turns it over.</summary>
    public bool IsChecked { get => GetValue(IsCheckedProperty); set => SetValue(IsCheckedProperty, value); }

    /// <summary>Off, but another track has the same effect here, such as a solo that silences this one.</summary>
    public bool IsTinted { get => GetValue(IsTintedProperty); set => SetValue(IsTintedProperty, value); }

    /// <summary>The track is safe from the solo of another one: the key shows a shield.</summary>
    public bool IsSafe { get => GetValue(IsSafeProperty); set => SetValue(IsSafeProperty, value); }

    /// <summary>Drawn without its colour, for a track that is switched off.</summary>
    public bool IsDim { get => GetValue(IsDimProperty); set => SetValue(IsDimProperty, value); }

    /// <summary>The user turned it over; the argument is the new state.</summary>
    public event Action<bool>? Changed;

    /// <summary>The user is about to turn it over.</summary>
    public event EventHandler? ChangeStarted;

    /// <summary>The user has turned it over.</summary>
    public event EventHandler? ChangeCompleted;

    /// <summary>Takes the press in place of the key, which then changes only when it is told to.</summary>
    internal Action<KeyModifiers>? Press { get; init; }

    /// <summary>A thin edge, on a raised ground.</summary>
    internal bool Outlined { get => BorderThickness != default; init { BorderThickness = new Thickness(value ? 1 : 0); Paint(); } }

    /// <summary>"Mute" or "Solo" in full instead of the letter.</summary>
    internal bool Word { get => _word; init { _word = value; Paint(); } }
    private readonly bool _word;

    internal double LetterSize { init => _text.FontSize = value; }

    /// <summary>The size of the record disc.</summary>
    internal double DiscSize { get => _discSize; init { _discSize = value; _disc = null; Paint(); } }
    private readonly double _discSize = 8;

    /// <summary>The ground at rest, where it is not the usual one.</summary>
    internal IBrush? Ground { get => _ground; init { _ground = value; Paint(); } }
    private readonly IBrush? _ground;

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (_text is null) return;   // a default set by the base constructor
        if (change.Property == KindProperty) Named();
        if (change.Property == KindProperty || change.Property == IsCheckedProperty || change.Property == IsTintedProperty
            || change.Property == IsSafeProperty || change.Property == IsDimProperty) Paint();
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if (Press is { } press) { press(e.KeyModifiers); return; }
        ChangeStarted?.Invoke(this, EventArgs.Empty);
        SetCurrentValue(IsCheckedProperty, !IsChecked);
        Changed?.Invoke(IsChecked);
        ChangeCompleted?.Invoke(this, EventArgs.Empty);
    }

    private void Named() => AutomationProperties.SetName(this, Kind switch
    {
        TrackMixKind.Solo => UiText.Get("common.solo"),
        TrackMixKind.Arm => UiText.Get("track_inspector.arm"),
        _ => UiText.Get("common.mute"),
    });

    private void Paint()
    {
        var (fill, tint, tintInk) = Kind switch
        {
            TrackMixKind.Solo => (NotaPalette.Solo, SoloTint, SoloInk),
            TrackMixKind.Arm => (NotaPalette.Record, ArmTint, NotaPalette.Record),
            _ => (NotaPalette.Mute, MuteTint, MuteInk),
        };
        bool arm = Kind == TrackMixKind.Arm;
        if (IsDim) Paint(NotaPalette.Well, NotaPalette.Seam, NotaPalette.TextDisabled);
        else if (IsChecked) Paint(fill, fill, arm ? NotaPalette.RecordInk : NotaPalette.InkOn(fill));
        else if (IsTinted || IsSafe) Paint(tint, NotaPalette.Seam, tintInk);
        else Paint(_ground ?? (Outlined ? NotaPalette.SurfaceRaised : NotaPalette.Well), NotaPalette.Seam, arm ? NotaPalette.Record : NotaPalette.TextSecondary);
        _text.Text = (Kind, _word) switch
        {
            (TrackMixKind.Solo, true) => UiText.Get("common.solo"),
            (_, true) => UiText.Get("common.mute"),
            (TrackMixKind.Solo, _) => "S",
            _ => "M",
        };
        Child = arm ? _disc : IsSafe && !_word ? _shield : _text;
    }

    private void Paint(IBrush fill, IBrush border, IBrush ink)
    {
        (Background, BorderBrush) = (fill, border);
        _text.Foreground = _shield.Foreground = ink;
        if (Kind == TrackMixKind.Arm) (_disc ??= new Glyph(GlyphKind.Record, _discSize)).Foreground = ink;
    }
}
