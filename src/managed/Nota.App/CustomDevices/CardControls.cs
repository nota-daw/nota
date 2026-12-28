// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The controls a custom device's card is drawn with (specs/127 T131): the same ones Nota's own
// cards use — the capped knob, the value bar, the switch, segments, the dropdown, a number, a label,
// a pressed-in section — plus a meter and a scope that show what the device sends to a tap. The
// device card builds them live; the Card view builds them as a preview it places and moves.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Patches;
using static Nota.App.DeviceCardKit;

namespace Nota.App.CustomDevices;

/// <summary>What a card's controls read and write: a parameter by name, its value shown in its unit,
/// a tap's recent samples (null in a preview), and the list of readouts to run every frame.</summary>
internal sealed record CardBinding(
    Func<string, CustomParamView?> Param, CustomParamAccess Access, Func<int, double> Display,
    Func<int, float[]?>? Tap, List<Action> Readouts);

internal static class CardControls
{
    /// <summary>The control for <paramref name="c"/>, sized to its extent on the card.</summary>
    public static Control Build(CardControl c, CardBinding b)
    {
        var def = c.Param is { } name ? b.Param(name) : null;
        string label = c.Text.Length > 0 ? c.Text : def?.Name ?? "";
        Control body = c.Type switch
        {
            CardControlTypes.Section => SectionFrame(c),
            CardControlTypes.Label => new TextBlock
            {
                Text = c.Text, FontSize = NotaType.RowLabel, Foreground = NotaPalette.TextSecondary, TextWrapping = TextWrapping.Wrap,
            },
            CardControlTypes.Meter => Meter(c, b),
            CardControlTypes.Scope => Scope(c, b),
            _ when def is null => Missing(c),
            CardControlTypes.Knob => KnobControl(c, def, label, b),
            CardControlTypes.ValueBar => ValueBar(c, def, label, b),
            CardControlTypes.Switch => SwitchControl(def, label, b),
            CardControlTypes.Segments => SegmentsControl(c, def, label, b),
            CardControlTypes.Menu => MenuControl(c, def, label, b),
            CardControlTypes.Number => NumberControl(c, def, label, b),
            _ => Missing(c),
        };
        var (w, h) = c.Extent;
        if (w > 0) body.Width = w;
        if (h > 0) body.Height = h;
        return body;
    }

    // A control whose parameter the device no longer has: a quiet placeholder that says so.
    private static Control Missing(CardControl c) => new Border
    {
        Background = NotaPalette.Well, CornerRadius = NotaRadius.Cell,
        Child = new TextBlock
        {
            Text = c.Param ?? "?", FontSize = NotaType.RowLabel, Foreground = NotaPalette.TextDisabled,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        },
    };

    private static Control SectionFrame(CardControl c)
    {
        var title = new TextBlock
        {
            Text = c.Text, FontSize = NotaType.RowLabel, Foreground = NotaPalette.TextTertiary,
            Margin = new Thickness(8, 5, 8, 0), IsVisible = c.Text.Length > 0,
        };
        return Section(new Panel { Children = { title } });
    }

    private static int Index(double norm, int count) => count <= 1 ? 0 : Math.Clamp((int)Math.Round(norm * (count - 1)), 0, count - 1);
    private static double Norm(int index, int count) => count <= 1 ? 0 : index / (double)(count - 1);

    private static Control KnobControl(CardControl c, CustomParamView def, string label, CardBinding b)
    {
        int slot = def.Slot;
        var a = b.Access;
        string Text() => def.Format(b.Display(slot));
        var value = new TextBlock { Text = Text(), Foreground = NotaPalette.TextPrimary, IsVisible = c.ShowValue };
        bool inline = c.Size <= 24;
        var knob = new Knob(a.Get(slot), 1.0)
        {
            Accent = true, Inline = inline, Width = inline ? 24 : c.Size, Height = inline ? 24 : c.Size,
            Default = a.Default(slot), Bipolar = def.Min < 0 && def.Max > 0,
        };
        knob.ValueChanged += v => { a.Set(slot, (float)Math.Clamp(v, 0, 1)); value.Text = Text(); };
        knob.GestureBegin += () => a.Begin(slot);
        knob.GestureEnd += () => a.End(slot);
        a.Learn(knob, slot, def.Name);
        if (def.Description.Length > 0) ToolTip.SetTip(knob, def.Description);
        if (a.Fader is { } fader) fader(slot, knob, value, _ => Text());
        else b.Readouts.Add(() =>
        {
            if (!knob.Dragging && Math.Abs(a.Get(slot) - knob.Value) > 1e-4) knob.Value = a.Get(slot);
            value.Text = Text();
        });
        return KnobCell(label, knob, value, c.Extent.W);
    }

    private static Control ValueBar(CardControl c, CustomParamView def, string label, CardBinding b)
    {
        int slot = def.Slot;
        var a = b.Access;
        double w = c.W > 0 ? c.W : 160;
        var row = SliderRow(label, () => a.Get(slot), v => a.Set(slot, (float)Math.Clamp(v, 0, 1)), () => def.Format(b.Display(slot)), out var sync,
            begin: () => a.Begin(slot), end: () => a.End(slot), reset: () => a.Set(slot, (float)a.Default(slot)),
            bipolar: def.Min < 0 && def.Max > 0, labelWidth: Math.Min(56, w * 0.3), trackWidth: Math.Max(40, w - Math.Min(56, w * 0.3) - 46));
        b.Readouts.Add(sync);
        return row;
    }

    private static Control SwitchControl(CustomParamView def, string label, CardBinding b)
    {
        int slot = def.Slot;
        var a = b.Access;
        var sw = Switch(label, () => a.Get(slot) >= 0.5, () =>
        {
            a.Begin(slot);
            a.Set(slot, a.Get(slot) >= 0.5 ? 0 : 1);
            a.End(slot);
        }, out var sync);
        b.Readouts.Add(sync);
        return sw;
    }

    private static string[] Choices(CustomParamView def)
    {
        if (def.Choices is { Count: > 0 } list) return list.ToArray();
        int n = Math.Clamp((int)Math.Round(def.Max - def.Min) + 1, 2, 12);
        return Enumerable.Range(0, n).Select(i => def.Format(def.Min + i)).ToArray();
    }

    private static Control Labelled(string label, Control control) => new StackPanel
    {
        Spacing = 3,
        Children =
        {
            new TextBlock { Text = label, FontSize = NotaType.RowLabel, Foreground = NotaPalette.TextSecondary },
            control,
        },
    };

    private static Control SegmentsControl(CardControl c, CustomParamView def, string label, CardBinding b)
    {
        int slot = def.Slot;
        var a = b.Access;
        var names = Choices(def);
        var seg = Segments(names, () => Index(a.Get(slot), names.Length), i =>
        {
            a.Begin(slot);
            a.Set(slot, (float)Norm(i, names.Length));
            a.End(slot);
        }, out var sync, fill: c.W > 0);
        b.Readouts.Add(sync);
        return Labelled(label, seg);
    }

    private static Control MenuControl(CardControl c, CustomParamView def, string label, CardBinding b)
    {
        int slot = def.Slot;
        var a = b.Access;
        var names = Choices(def);
        var (button, sync) = Dropdown(names, () => Index(a.Get(slot), names.Length), i =>
        {
            a.Begin(slot);
            a.Set(slot, (float)Norm(i, names.Length));
            a.End(slot);
        }, def.Description, minWidth: Math.Max(0, c.Extent.W));
        b.Readouts.Add(sync);
        return Labelled(label, button);
    }

    private static Control NumberControl(CardControl c, CustomParamView def, string label, CardBinding b)
    {
        int slot = def.Slot;
        var a = b.Access;
        double span = def.Max - def.Min;
        double step = span <= 10 ? 0.01 : span <= 1000 ? 1 : 10;
        var num = new DragNumber(b.Display(slot), def.Min, def.Max, step, span <= 10 ? "0.00" : "0", NotaType.Body);
        num.GestureBegin += () => a.Begin(slot);
        num.GestureEnd += () => a.End(slot);
        num.ValueChanged += v => a.Set(slot, (float)def.ToNorm(v));   // a frequency's knob travels on its curve
        b.Readouts.Add(() => { if (Math.Abs(num.Value - b.Display(slot)) > 1e-6) num.Value = b.Display(slot); });
        return Labelled(label, new Border { Background = NotaPalette.Well, CornerRadius = NotaRadius.Field, Padding = new Thickness(6, 2), Child = num });
    }

    // ---- taps ------------------------------------------------------------------------------------

    private static Control Meter(CardControl c, CardBinding b)
    {
        var bar = new MeterBar();
        if (b.Tap is { } read)
            b.Readouts.Add(() =>
            {
                float peak = 0;
                if (read(c.Tap) is { } samples)
                    foreach (var s in samples) peak = Math.Max(peak, Math.Abs(s));
                bar.Push(peak, peak);
            });
        else bar.Push(0.5f, 0.5f);   // a preview: a level that shows what the meter is
        return bar;
    }

    private static Control Scope(CardControl c, CardBinding b)
    {
        var view = new ScopeView { Preview = b.Tap is null };
        if (b.Tap is { } read) b.Readouts.Add(() => view.Show(read(c.Tap)));
        return new Border { Background = NotaPalette.Groove, CornerRadius = NotaRadius.Field, ClipToBounds = true, Child = view };
    }

    /// <summary>A tap's recent samples as one line, centred, scaled to ±1.</summary>
    private sealed class ScopeView : Control
    {
        private float[]? _samples;

        /// <summary>A preview (the Card view) draws a sine; a live scope with nothing yet, a flat line.</summary>
        public bool Preview { get; init; }

        public void Show(float[]? samples)
        {
            _samples = samples;
            InvalidateVisual();
        }

        public override void Render(DrawingContext ctx)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w <= 2 || h <= 2) return;
            ctx.DrawLine(new Pen(NotaPalette.VizGrid, 1), new Point(0, h / 2), new Point(w, h / 2));
            var s = _samples;
            int n = s?.Length ?? 0;
            var g = new StreamGeometry();
            using (var gc = g.Open())
            {
                int points = (int)Math.Max(2, Math.Min(w, 400));
                for (int i = 0; i < points; i++)
                {
                    double t = i / (double)(points - 1);
                    double v = n > 1 ? s![(int)(t * (n - 1))] : Preview ? Math.Sin(t * Math.PI * 4) : 0;
                    var p = new Point(t * w, h / 2 - Math.Clamp(v, -1, 1) * (h / 2 - 3));
                    if (i == 0) gc.BeginFigure(p, false); else gc.LineTo(p);
                }
                gc.EndFigure(false);
            }
            ctx.DrawGeometry(null, new Pen(NotaPalette.VizInk, 1.4) { LineJoin = PenLineJoin.Round }, g);
        }
    }
}
