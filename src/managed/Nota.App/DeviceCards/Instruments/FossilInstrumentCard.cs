// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Presentation.Devices;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal sealed class FossilInstrumentCard : IInstrumentCard
{
    public bool BodyOnly => true;
    public string Subtitle => Loc.T("fossil.type");
    public double WidthFor(bool mini) => mini ? 260 : 700;
    public Control HeaderAccessory(DeviceCardContext ctx) =>
        MidiCardHeader.SizeToggle(ctx, () => ctx.InstrumentIsMini, ctx.SetInstrumentMini);
    public string VoiceLabel(InstrumentCardEditing edit, int active) =>
        $"{active}/{(edit.Get(6) < .25f ? 1 + Math.Round(edit.Get(7) * 15) : 1)}";

    private static string Format(int index, float v) => index switch
    {
        7 => NotaNum.Str(1 + Math.Round(v * 15), "0"),
        8 => NotaNum.Unit((v - .5) * 48, "+0.0;−0.0;0", "st"),
        9 => NotaNum.Time(v * .5),
        10 => NotaNum.Hz(20 * Math.Pow(1000, v)),
        12 => NotaNum.Unit((v - 1) * 25, "0.0", "dB"),
        13 => NotaNum.Str((v - .5) * 200, "+0;−0;0"),
        14 => NotaNum.Time(.001 + v * .2),
        15 => NotaNum.Time(.002 + v),
        17 => NotaNum.Time(.01 + v * 4),
        18 => NotaNum.Unit(.05 + v * 5, "0.00", "Hz"),
        _ => NotaNum.Pct(v),
    };

    private static Grid Columns(string widths, params Control[] children)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(widths) };
        for (int i = 0; i < children.Length; i++)
        {
            Grid.SetColumn(children[i], i);
            grid.Children.Add(children[i]);
        }
        return grid;
    }

    private static Control Tabs(string[] labels, params Control[] pages) =>
        DeviceTabFrame.Build(new DeviceTabs(labels), new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        }, i => pages[i], null, null);

    public Control Build(DeviceCardContext ctx)
    {
        var edit = ctx.EditInstrument();
        var layers = new FossilLayers(ctx, edit);
        var sync = new List<Action> { layers.Refresh };
        void Refresh() { foreach (var action in sync) action(); }
        Control Dial(int index, bool inline = false)
        {
            string id = edit.Id(index), name = edit.Name(index);
            string F(float v) => Format(index, v);
            var text = new TextBlock { Text = F(edit.Get(index)), FontSize = NotaType.KnobValue,
                VerticalAlignment = VerticalAlignment.Center, Foreground = TextPrimary, FontFamily = NotaFonts.ValuesFamily };
            var knob = new Knob(edit.Get(index), 1) { Width = inline ? 24 : 34, Height = inline ? 24 : 34,
                Accent = true, Default = edit.Default(index), Format = v => F((float)v) };
            knob.ValueChanged += v => { edit.Set(index, (float)v); text.Text = F((float)v); };
            knob.GestureBegin += () => edit.Begin(id);
            knob.GestureEnd += () => edit.End(id);
            ctx.AddInstFader(index, knob, text, F);
            edit.BindLearn(knob, index, name);
            if (inline)
            {
                knob.HorizontalAlignment = HorizontalAlignment.Center;
                return Columns("36,*", knob, text);
            }
            return KnobCell(index == 11 ? Loc.T("fossil.reso") : name, knob, text, 50);
        }
        Grid Row(params int[] indices)
        {
            var cells = indices.Select(i => Dial(i)).ToArray();
            foreach (var cell in cells) cell.HorizontalAlignment = HorizontalAlignment.Center;
            var row = Columns(string.Join(",", indices.Select(_ => "*")), cells);
            row.VerticalAlignment = VerticalAlignment.Center;
            return row;
        }
        Control Page(Control main, params int[] indices)
        {
            var grid = new Grid { RowDefinitions = new RowDefinitions("*,64") };
            var row = Row(indices);
            Grid.SetRow(row, 1);
            grid.Children.Add(main);
            grid.Children.Add(row);
            return grid;
        }
        var plot = layers.Graph(ctx.InstrumentIsMini);
        ctx.SetInstLiveViz(Refresh);
        if (ctx.InstrumentIsMini)
        {
            Refresh();
            return new Border { Padding = new Thickness(4), Child = Section(Page(plot, 0, 1, 2, 12)) };
        }

        var pages = Tabs([Loc.T("fossil.layers"), Loc.T("fossil.sources"), Loc.T("fossil.envelope"), Loc.T("fossil.modulation")],
            Page(plot, 0, 1, 2, 3, 4, 5), Page(layers.Sources(i => Dial(i, true)), 0, 1, 2, 4),
            Page(layers.Graph(false), 14, 15, 16, 17), Page(layers.Graph(false), 18, 5, 19, 3));
        Control Rail(bool voice)
        {
            var mode = Segments([Loc.T("fossil.poly"), Loc.T("fossil.mono"), Loc.T("fossil.legato")], () => (int)Math.Round(edit.Get(6) * 2),
                i => edit.Set(6, i / 2f), out var update, fill: true);
            sync.Add(update);
            edit.BindLearn(mode, 6, edit.Name(6));
            var group = new StackPanel { Margin = new Thickness(6, 8), Spacing = 9 };
            group.Children.Add(mode);
            group.Children.Add(voice ? Row(14, 15, 17) : Row(7, 8, 9));
            group.Children.Add(new Border { BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 6, 0, 0), Child = Hint(voice ? Loc.T("fossil.stereo") : Loc.T("fossil.filter_output")) });
            group.Children.Add(voice ? Row(4, 13, 12) : Row(10, 11, 12));
            return group;
        }
        Control Wheel(int index, bool spring)
        {
            var wheel = new PerformWheel { Default = spring ? .5 : 0, Spring = spring,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Stretch };
            var text = new TextBlock { FontSize = NotaType.KnobValue, Foreground = TextSecondary };
            text.HorizontalAlignment = HorizontalAlignment.Center;
            var label = Hint(spring ? Loc.T("common.pitch") : Loc.T("fossil.mod"));
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var id = edit.Id(index);
            wheel.ValueChanged += v => edit.Set(index, (float)v);
            wheel.GestureBegin += () => edit.Begin(id);
            wheel.GestureEnd += () => edit.End(id);
            edit.BindLearn(wheel, index, edit.Name(index));
            sync.Add(() =>
            {
                var v = edit.Get(index);
                if (!wheel.Dragging) wheel.Norm = v;
                text.Text = spring ? v == .5f ? "±2 st" : NotaNum.Unit((v - .5) * 4, "0.0", "st") : NotaNum.Pct(v);
            });
            var grid = new Grid { RowDefinitions = new RowDefinitions("*,16,16") };
            Grid.SetRow(label, 1);
            Grid.SetRow(text, 2);
            grid.Children.Add(wheel);
            grid.Children.Add(label);
            grid.Children.Add(text);
            return grid;
        }
        var wheels = new Grid { RowDefinitions = new RowDefinitions("22,*"), Margin = new Thickness(3, 4, 3, 6) };
        var title = Hint(Loc.T("fossil.wheels"));
        title.HorizontalAlignment = HorizontalAlignment.Center;
        wheels.Children.Add(title);
        var pair = Columns("*,*", Wheel(72, true), Wheel(73, false));
        Grid.SetRow(pair, 1);
        wheels.Children.Add(pair);
        var body = Columns("76,*,180", Section(wheels), Section(pages), Section(Tabs([Loc.T("fossil.global"), Loc.T("fossil.voice")], Rail(false), Rail(true))));
        body.Margin = new Thickness(4);
        body.ColumnSpacing = NotaSpace.DeviceGap;
        Refresh();
        return body;
    }
}
