// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal sealed partial class FusionDevicePanels
{
    private const double SideWidth = 198;

    private static string[] Algorithms() =>
    [
        Loc.T("device.fusion.spectral"), Loc.T("device.fusion.weave"), Loc.T("device.fusion.braid"),
        Loc.T("device.fusion.pulse"), Loc.T("device.fusion.shape_smooth"), Loc.T("device.fusion.shape_crisp"),
        Loc.T("device.fusion.harmonic"), Loc.T("device.fusion.resonate"), Loc.T("device.fusion.clear"),
        Loc.T("device.fusion.lattice"), Loc.T("device.fusion.fracture"), Loc.T("device.fusion.voice"),
        Loc.T("device.fusion.convolve"), Loc.T("device.fusion.mosaic"), Loc.T("device.fusion.transplant"),
    ];

    private Control AlgorithmMenu()
    {
        var labels = Algorithms();
        string[] descriptions =
        [
            Loc.T("device.fusion.spectral_tip"), Loc.T("device.fusion.weave_tip"), Loc.T("device.fusion.braid_tip"),
            Loc.T("device.fusion.pulse_tip"), Loc.T("device.fusion.shape_smooth_tip"), Loc.T("device.fusion.shape_crisp_tip"),
            Loc.T("device.fusion.harmonic_tip"), Loc.T("device.fusion.resonate_tip"), Loc.T("device.fusion.clear_tip"),
            Loc.T("device.fusion.lattice_tip"), Loc.T("device.fusion.fracture_tip"), Loc.T("device.fusion.voice_tip"),
            Loc.T("device.fusion.convolve_tip"), Loc.T("device.fusion.mosaic_tip"), Loc.T("device.fusion.transplant_tip"),
        ];
        var (menu, sync) = Dropdown(() => labels[Select(Algorithm, labels.Length)], fly =>
        {
            for (int i = 0; i < labels.Length; i++)
            {
                int choice = i;
                var item = Choice(labels[i], i == Select(Algorithm, labels.Length),
                    () => Commit(Algorithm, choice / (double)(labels.Length - 1)));
                ToolTip.SetTip(item, descriptions[i]);
                fly.Items.Add(item);
            }
        }, Loc.T("device.fusion.algorithm_tip"), minWidth: 105);
        _sync.Add(sync);
        edit.Learn(menu, Algorithm, edit.Name(Algorithm));
        return menu;
    }

    private Control LeftPanel()
    {
        var tap = Segments([Loc.T("device.fusion.pre"), Loc.T("device.fusion.post")],
            () => edit.SidechainTapPre ? 0 : 1,
            i => { edit.SetSidechainTapPre(i == 0); context.NotifyChanged(); },
            out var updateTap, padX: 4, fontSize: 8, dim: () => edit.SidechainSource < 0);
        _sync.Add(updateTap);

        var (auxPicker, updatePicker) = Dropdown(() => edit.SidechainName(Loc.T("device.fusion.pick_aux_short")),
            fly =>
            {
                foreach (var row in edit.SidechainMenuRows(context.NotifyChanged))
                    fly.Items.Add(SidechainSourcePicker.MenuItemFor(row));
            }, Loc.T("device.fusion.aux_tip"));
        auxPicker.HorizontalAlignment = HorizontalAlignment.Stretch;
        _sync.Add(updatePicker);

        var algo = AlgorithmMenu();
        algo.HorizontalAlignment = HorizontalAlignment.Stretch;
        var resolution = Options(Resolution,
            [Loc.T("device.fusion.fast"), Loc.T("device.fusion.balanced"), Loc.T("device.fusion.fine")],
            dim: () => Select(Algorithm, 15) is 6 or 7 or 13);

        var leftKnobs = new[]
        {
            KnobFor(Detail, width: 58),
            KnobFor(Gamma, width: 58),
            KnobFor(Bleed, width: 58),
            KnobFor(Ring, width: 58),
            KnobFor(Detail, Loc.T("device.fusion.pitch"), width: 58),
            KnobFor(Detail, Loc.T("device.fusion.smear"), width: 58),
            KnobFor(Detail, Loc.T("device.fusion.grain"), v => NotaNum.F($"{20 + 160 * v:0.0} ms"), width: 58),
            KnobFor(Detail, Loc.T("device.fusion.smooth"), width: 58),
        };
        var rightKnobs = new[]
        {
            KnobFor(Gamma, width: 58),
            KnobFor(Crest, width: 58),
            KnobFor(BleedRelease, Loc.T("device.fusion.release"), v => Time(v, 10, 1000), width: 58),
            KnobFor(Gamma, width: 58),
            KnobFor(Gamma, Loc.T("device.fusion.breath"), width: 58),
            KnobFor(Gamma, Loc.T("device.fusion.tilt"), width: 58),
            KnobFor(Gamma, Loc.T("device.fusion.inertia"), width: 58),
            KnobFor(Gamma, width: 58),
        };
        var slotLeft = new ContentControl { HorizontalAlignment = HorizontalAlignment.Center };
        var slotRight = new ContentControl { HorizontalAlignment = HorizontalAlignment.Center };
        var formantKnob = KnobFor(FormantShift, Loc.T("device.fusion.formant"), Semitones, width: 58, bipolar: true,
            dim: () => Get(FormantOn) < 0.5);
        _sync.Add(() =>
        {
            int group = Select(Algorithm, 15) switch
            {
                4 or 5 => 1, 6 => 2, 7 => 3, 11 => 4, 12 => 5, 13 => 6, 14 => 7, _ => 0,
            };
            slotLeft.Content = leftKnobs[group];
            slotRight.Content = rightKnobs[group];
        });

        var knobsRow = new UniformGrid
        {
            Rows = 1, Margin = new Thickness(-2, 1, -2, 0),
            Children = { slotLeft, formantKnob, slotRight },
        };

        var body = new StackPanel
        {
            Spacing = 4, Margin = new Thickness(7, 5, 7, 4),
            Children =
            {
                auxPicker,
                Bar(GainA, Loc.T("device.fusion.a"), Gain, bipolar: true, labelWidth: 26, valueWidth: 42),
                Bar(GainB, Loc.T("device.fusion.aux"), Gain, bipolar: true, labelWidth: 26, valueWidth: 42),
                CardLayout.Rule(),
                algo,
                resolution,
                CardLayout.Rule(),
                CardLayout.Ends(CardLayout.Title(Loc.T("device.fusion.processing")), Toggle(FormantOn, Loc.T("device.fusion.formant"))),
                knobsRow,
            },
        };

        var headBar = new Border
        {
            Height = 20, Padding = new Thickness(7, 0),
            BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1),
            Child = CardLayout.Head(CardLayout.Title(Loc.T("device.fusion.aux")), tap),
        };

        var frame = new DockPanel { LastChildFill = true, Children = { Docked(headBar, Dock.Top), body } };
        return new RuleSection { Width = SideWidth, Child = frame };
    }

    private Control RightPanel()
    {
        var limLed = new Ellipse
        {
            Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center,
            StrokeThickness = 1,
        };
        ToolTip.SetTip(limLed, Loc.T("device.fusion.limiting"));
        _sync.Add(() =>
        {
            double gr = Math.Abs(_scope[8]);
            bool active = Get(Limiter) >= 0.5 && gr > 0.05;
            limLed.Fill = active ? (gr >= 3.0 ? NotaPalette.MeterOver : NotaPalette.MeterHot) : NotaPalette.Well;
            limLed.Stroke = active ? null : NotaPalette.Rule;
        });

        var headBar = new Border
        {
            Height = 20, Padding = new Thickness(7, 0),
            BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1),
            Child = CardLayout.Head(CardLayout.Title(Loc.T("device.fusion.levels_title")),
                CardLayout.Line(5, limLed, Toggle(Limiter))),
        };

        var outputKnobs = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            Margin = new Thickness(0, 4, 0, 4),
        };
        var wet = KnobFor(Wet, size: 44, width: 76);
        var output = KnobFor(Output, format: Gain, size: 34, width: 76, bipolar: true);
        wet.HorizontalAlignment = output.HorizontalAlignment = HorizontalAlignment.Center;
        wet.VerticalAlignment = output.VerticalAlignment = VerticalAlignment.Bottom;
        Grid.SetColumn(output, 1);
        outputKnobs.Children.Add(wet);
        outputKnobs.Children.Add(output);
        var outputFooter = new Border
        {
            BorderBrush = NotaPalette.GraphBorder, BorderThickness = new Thickness(0, 1, 0, 0),
            Margin = new Thickness(7, 0), Child = outputKnobs,
        };

        var levels = new StackPanel
        {
            Spacing = 5, Margin = new Thickness(7, 6, 7, 4),
            Children =
            {
                LevelRow(0, Loc.T("device.fusion.morph")),
                LevelRow(1, Loc.T("device.fusion.input_a")),
                LevelRow(2, Loc.T("device.fusion.input_b")),
                CardLayout.Rule(),
                Meter(Loc.T("device.fusion.a"), 0),
                Meter(Loc.T("device.fusion.aux"), 2),
                Meter(Loc.T("device.fusion.out"), 4),
            },
        };

        var frame = new DockPanel
        {
            LastChildFill = true,
            Children = { Docked(headBar, Dock.Top), Docked(outputFooter, Dock.Bottom), levels },
        };
        return new RuleSection { Width = SideWidth, Child = frame };
    }

    private Control LevelRow(int channel, string name)
    {
        int p = Mix + channel * 5;
        var slider = Bar(p, name, MixerLevel, labelWidth: 36, valueWidth: 38);
        var mute = MixChip(p + 1, false);
        var solo = MixChip(p + 2, true);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 3, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(mute, 1);
        Grid.SetColumn(solo, 2);
        row.Children.Add(slider);
        row.Children.Add(mute);
        row.Children.Add(solo);
        return row;
    }

    private Control MixChip(int parameter, bool solo)
    {
        string shortText = solo ? Loc.T("device.fusion.solo_short") : Loc.T("device.fusion.mute_short");
        string fullName = solo ? Loc.T("device.fusion.solo") : Loc.T("device.fusion.mute");
        var text = new TextBlock
        {
            Text = shortText, FontSize = 8, FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var chip = new Border
        {
            Width = 16, Height = 16, CornerRadius = NotaRadius.Switch,
            Cursor = new Cursor(StandardCursorType.Hand), Child = text,
        };
        chip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(chip).Properties.IsLeftButtonPressed) return;
            Commit(parameter, Get(parameter) >= 0.5 ? 0 : 1);
            e.Handled = true;
        };
        ToolTip.SetTip(chip, fullName);
        _sync.Add(() =>
        {
            bool on = Get(parameter) >= 0.5;
            var fill = solo ? NotaPalette.Solo : NotaPalette.Mute;
            chip.Background = on ? fill : NotaPalette.Well;
            text.Foreground = on ? NotaPalette.InkOn(fill) : TextTertiary;
        });
        edit.Learn(chip, parameter, edit.Name(parameter));
        return chip;
    }

    private Control TransientsView()
    {
        var contour = new FusionContourControl();
        _sync.Add(() => contour.Update(edit, _scope[9]));

        var knobs = new UniformGrid
        {
            Rows = 1,
            Children =
            {
                KnobFor(TransientAmount, Loc.T("device.fusion.amount"), v => Percent(v * 2), width: 64),
                KnobFor(TransientLength, Loc.T("device.fusion.length"), v => Time(v, 2, 80), width: 64),
                KnobFor(TransientSens, Loc.T("device.fusion.sensitivity"), width: 64),
            },
        };
        var switches = CardLayout.Line(6,
            Toggle(TransientOn, Loc.T("device.fusion.keep")),
            Options(TransientMode, [Loc.T("device.fusion.punch"), Loc.T("device.fusion.fine")]),
            Toggle(FormantTransients, Loc.T("device.fusion.shift")));
        switches.HorizontalAlignment = HorizontalAlignment.Center;

        var dock = new DockPanel { LastChildFill = true, Margin = new Thickness(6, 6, 6, 5) };
        dock.Children.Add(Docked(new Border { Margin = new Thickness(0, 4, 0, 0), Child = knobs }, Dock.Bottom));
        dock.Children.Add(Docked(new Border { Margin = new Thickness(0, 5, 0, 2), Child = switches }, Dock.Bottom));
        dock.Children.Add(contour);
        return dock;
    }

    private Control FiltersView()
    {
        var strips = new UniformGrid { Rows = 1, Margin = new Thickness(6) };
        string[] names = [Loc.T("device.fusion.morph"), Loc.T("device.fusion.input_a"), Loc.T("device.fusion.input_b")];
        for (int i = 0; i < names.Length; i++) strips.Children.Add(FilterStrip(i, names[i]));
        return strips;
    }

    private Control FilterStrip(int channel, string name)
    {
        int p = Mix + channel * 5;
        var title = CardLayout.Title(name);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        var low = KnobFor(p + 3, Loc.T("device.fusion.low_cut"), v => Cut(v, 20, 2000, v <= 0.005), width: 68);
        var high = KnobFor(p + 4, Loc.T("device.fusion.high_cut"), v => Cut(v, 200, 20000, v >= 0.995), width: 68);
        low.HorizontalAlignment = high.HorizontalAlignment = HorizontalAlignment.Center;
        return new RuleSection
        {
            Margin = new Thickness(2),
            Child = new StackPanel
            {
                Spacing = 8, Margin = new Thickness(4, 8, 4, 6), VerticalAlignment = VerticalAlignment.Center,
                Children = { title, low, high },
            },
        };
    }

    private Control Meter(string name, int slot)
    {
        var meter = new MeterBar(horizontal: true) { Height = 6, MinWidth = 40 };
        _sync.Add(() => meter.Push(new Nota.Engine.StereoMeter(_scope[slot], _scope[slot + 1], 0, 0)));
        return CardLayout.LabelRow(name, meter, 36, true);
    }

    private static MenuItem Choice(string name, bool selected, Action pick)
    {
        var item = new MenuItem { Header = name, ToggleType = MenuItemToggleType.Radio, IsChecked = selected };
        item.Click += (_, _) => pick();
        return item;
    }

    private static string MixerLevel(double value)
    {
        if (value <= 0.001) return "−∞ dB";
        double db = value * 72 - 60;
        if (Math.Abs(db) < 0.05) db = 0;
        return NotaNum.F($"{db:0.0} dB");
    }
    private static string Cut(double v, double lo, double hi, bool off) => off ? Loc.T("device.fusion.off") : NotaNum.F($"{lo * Math.Pow(hi / lo, v):0} Hz");
}
