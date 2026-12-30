// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The on/off switch (style guide, spec 038): a 20×12 track, corner 3, with an 8px knob,
// corner 2, inset 2. Off — the dark switch track with a slight inner shadow and an ink-3
// knob on the left. On inside a device (and for every power switch) — orange with a dark
// knob on the right; on in the shell — light grey (ink 2) with a deep knob. State reads from
// colour *and* position, never colour alone. It is paired with a word to its right
// (DeviceCardKit.Switch); never with an icon.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>The drawing of an on/off switch, for a row or button that handles the press itself.
/// <see cref="ToggleSwitch"/> is the switch that flips on its own.</summary>
public sealed class SwitchTrack : Control
{
    private static readonly IBrush TrackOn = NotaPalette.Accent;
    private static readonly IBrush TrackOnShell = NotaPalette.TextSecondary;
    private static readonly IBrush TrackDim = NotaPalette.TextDisabled;   // on, but its section is inactive
    private static readonly IBrush TrackOff = NotaPalette.WellTrack;
    private static readonly IBrush KnobOn = NotaPalette.TextOnAccent;
    private static readonly IBrush KnobOnShell = NotaPalette.SurfaceDeep;
    private static readonly IBrush KnobOff = NotaPalette.TextTertiary;

    internal const double W = 18, H = 10, KnobD = 7, Inset = 1.5;
    // The settings-window size: a 28×16 track with a 12px knob inset 2 — a standalone row
    // toggle at the shell scale, not a parameter inside a device card.
    internal const double LargeW = 28, LargeH = 16, LargeKnobD = 12, LargeInset = 2;

    /// <summary>Whether the switch is on.</summary>
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<SwitchTrack, bool>(nameof(IsOn), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>On, but inert.</summary>
    public static readonly StyledProperty<bool> IsDimProperty = AvaloniaProperty.Register<SwitchTrack, bool>(nameof(IsDim));

    /// <summary>The larger size, for a settings page.</summary>
    public static readonly StyledProperty<bool> IsLargeProperty = AvaloniaProperty.Register<SwitchTrack, bool>(nameof(IsLarge));

    /// <summary>A switch outside a device card: on is light grey, not orange.</summary>
    public static readonly StyledProperty<bool> IsShellProperty = AvaloniaProperty.Register<SwitchTrack, bool>(nameof(IsShell));

    static SwitchTrack() => AffectsRender<SwitchTrack>(IsOnProperty, IsDimProperty, IsLargeProperty, IsShellProperty);

    /// <summary>Whether the switch is on.</summary>
    public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }

    /// <summary>On, but inert — the section it gates is switched off. Loses orange, keeps position.</summary>
    public bool IsDim { get => GetValue(IsDimProperty); set => SetValue(IsDimProperty, value); }

    /// <summary>The larger size, for a settings page.</summary>
    public bool IsLarge { get => GetValue(IsLargeProperty); set => SetValue(IsLargeProperty, value); }

    /// <summary>A switch outside a device card: on is light grey, not orange.</summary>
    public bool IsShell { get => GetValue(IsShellProperty); set => SetValue(IsShellProperty, value); }

    /// <summary>A small switch for a device card, off.</summary>
    public SwitchTrack() : this(false) { }

    /// <param name="large">The larger size, for a settings page.</param>
    /// <param name="shell">A switch outside device cards: on is light grey, not orange.</param>
    internal SwitchTrack(bool large = false, bool shell = false)
    {
        // Only what differs from the default: a local value would hide the one a template sets.
        if (large) IsLarge = true;
        if (shell) IsShell = true;
        Resize();
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
    }

    private void Resize() => (Width, Height) = IsLarge ? (LargeW, LargeH) : (W, H);

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsLargeProperty) Resize();
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext ctx)
    {
        var (w, h, knob, inset) = IsLarge ? (LargeW, LargeH, LargeKnobD, LargeInset) : (W, H, KnobD, Inset);
        bool on = IsOn, dim = IsDim, shell = IsShell;
        var rect = new RoundedRect(new Rect(0, 0, w, h), NotaRadius.SwitchValue);
        if (on)
            ctx.DrawRectangle(dim || !IsEffectivelyEnabled ? TrackDim : shell ? TrackOnShell : TrackOn, null, rect);
        else
            ctx.DrawRectangle(TrackOff, null, rect, NotaDepth.Shadow(this, "Shadow.SwitchInset"));
        double x = on ? w - inset - knob : inset;
        ctx.DrawRectangle(on ? (shell ? KnobOnShell : KnobOn) : KnobOff, null,
            new RoundedRect(new Rect(x, (h - knob) / 2, knob, knob), NotaRadius.FineValue));
        ControlMark.Draw(ctx, this);
    }
}
