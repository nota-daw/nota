// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// One kind of section across the Mixer's strips (I/O, sends, devices): its footer toggle, whether
// it shows, and which sections give way when the Mixer gets short (specs/054, specs/142).

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;

namespace Nota.App;

/// <summary>A section every strip has, shown and hidden on all of them at once.</summary>
internal sealed class StripSection(Func<double> height)
{
    private readonly List<Control> _parts = new();
    private Action? _paint;

    public bool On { get; set; } = true;       // the footer toggle
    public bool Auto { get; private set; }     // hidden for lack of height
    public bool Pinned { get; set; }           // shown anyway by the user

    public bool Shown => On && (!Auto || Pinned);
    /// <summary>Shown although it doesn't fit: the strip row has to scroll.</summary>
    public bool Overflows => Pinned && Auto;
    /// <summary>The section's body on each strip, or a blank of its height.</summary>
    public IReadOnlyList<Control> Parts => _parts;

    private double Wanted => On ? height() : 0;
    private double Held => Pinned ? Wanted : 0;

    /// <summary>Adds one strip's body, hidden or shown like the rest.</summary>
    public Control Add(Control part)
    {
        part.IsVisible = Shown;
        _parts.Add(part);
        return part;
    }

    public void Clear() => _parts.Clear();

    /// <summary>Hides sections in the given order until the fader keeps its comfortable height;
    /// a pinned one stays and takes its height from the others. Returns the height in use.</summary>
    public static double Fit(double available, double faderComfort, params StripSection[] hideOrder)
    {
        double wanted = 0, held = 0, used = 0;
        foreach (var s in hideOrder) wanted += s.Wanted;
        foreach (var s in hideOrder)
        {
            s.Auto = s.On && available - held < faderComfort + wanted;
            wanted -= s.Wanted;
            held += s.Held;
        }
        foreach (var s in hideOrder)
        {
            foreach (var part in s._parts) part.IsVisible = s.Shown;
            s._paint?.Invoke();
            if (s.Shown) used += s.Wanted;
        }
        return used;
    }

    /// <summary>The footer toggle. On = "show when it fits"; when the section is hidden for lack of
    /// height it shows muted, and a click pins it on anyway (the strips then scroll); a click on
    /// a shown or pinned section turns it off.</summary>
    public Border Toggle(string label, Action fit)
    {
        var t = new TextBlock { Text = label, FontSize = NotaType.Body, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var b = new Border { Height = NotaSize.Chip, Padding = new Thickness(10, 0), CornerRadius = NotaRadius.Group, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, Cursor = new Cursor(StandardCursorType.Hand), Child = t };
        // A chip (style guide): shown is picked, so the soft tint and orange text; hidden sits on
        // the well; auto-hidden for lack of height sits on the well with an orange outline.
        void Paint()
        {
            bool hiddenByHeight = On && !Shown;
            b.Background = Shown ? NotaPalette.AccentSoft : NotaPalette.Well;
            b.BorderBrush = hiddenByHeight ? NotaPalette.Accent : Brushes.Transparent;
            t.Foreground = Shown ? NotaPalette.AccentBright : hiddenByHeight ? NotaPalette.TextTertiary : NotaPalette.TextSecondary;
            ToolTip.SetTip(b, hiddenByHeight ? Loc.T("mixer.hidden_not_enough_height_click") : null);
        }
        b.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            Pinned = On && !Shown;
            On = Pinned || !On;
            fit();
            Paint();
        };
        _paint = Paint;
        Paint();
        return b;
    }
}
