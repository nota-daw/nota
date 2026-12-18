// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Nota.Application.Localization;
using Nota.Presentation;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal sealed partial class FusionDevicePanels
{
    private static string[] Algorithms() =>
    [
        Loc.T("device.fusion.spectral"), Loc.T("device.fusion.weave"), Loc.T("device.fusion.braid"),
        Loc.T("device.fusion.pulse"), Loc.T("device.fusion.shape_smooth"), Loc.T("device.fusion.shape_crisp"),
        Loc.T("device.fusion.harmonic"), Loc.T("device.fusion.resonate"), Loc.T("device.fusion.clear"),
    ];

    private Control AlgorithmMenu()
    {
        var labels = Algorithms();
        string[] descriptions =
        [
            Loc.T("device.fusion.spectral_tip"), Loc.T("device.fusion.weave_tip"), Loc.T("device.fusion.braid_tip"),
            Loc.T("device.fusion.pulse_tip"), Loc.T("device.fusion.shape_smooth_tip"), Loc.T("device.fusion.shape_crisp_tip"),
            Loc.T("device.fusion.harmonic_tip"), Loc.T("device.fusion.resonate_tip"), Loc.T("device.fusion.clear_tip"),
        ];
        var (menu, sync) = Dropdown(() => labels[Select(Algorithm, labels.Length)], fly =>
        {
            for (int i = 0; i < labels.Length; i++)
            {
                int choice = i;
                var item = Choice(labels[i], i == Select(Algorithm, labels.Length), () => Commit(Algorithm, choice / 8.0));
                ToolTip.SetTip(item, descriptions[i]);
                fly.Items.Add(item);
            }
        }, Loc.T("device.fusion.algorithm_tip"), minWidth: 105);
        _sync.Add(sync);
        edit.Learn(menu, Algorithm, edit.Name(Algorithm));
        return menu;
    }

    private Control MorphView(FusionPadControl pad)
    {
        var columns = new[]
        {
            CardLayout.KnobColumn(KnobFor(Detail), KnobFor(Gamma)),
            CardLayout.KnobColumn(KnobFor(Gamma), KnobFor(Crest)),
            CardLayout.KnobColumn(KnobFor(Bleed), KnobFor(BleedRelease, format: v => Time(v, 10, 1000))),
            CardLayout.KnobColumn(KnobFor(Ring), KnobFor(Gamma)),
        };
        var knobs = new ContentControl { Width = 52 };
        var resolution = Options(Resolution, [Loc.T("device.fusion.fast"), Loc.T("device.fusion.balanced"), Loc.T("device.fusion.fine")]);
        _sync.Add(() =>
        {
            int algorithm = Select(Algorithm, 9);
            knobs.Content = columns[algorithm switch { 4 or 5 => 1, 6 => 2, 7 => 3, _ => 0 }];
            resolution.IsVisible = algorithm is < 4 or 8;
        });
        return CardLayout.View(pad, knobs, CardLayout.Line(6, AlgorithmMenu(), resolution));
    }

    private (Control, Control) InputsPanel()
    {
        var (picker, updatePicker) = Dropdown(() => edit.SidechainName(Loc.T("device.fusion.none")),
            fly =>
            {
                foreach (var row in edit.SidechainMenuRows(context.NotifyChanged))
                    fly.Items.Add(SidechainSourcePicker.MenuItemFor(row));
            }, Loc.T("device.fusion.sidechain_tip"),
            disabled: () => Select(Source, 3) != 1);
        var tap = Segments([Loc.T("device.fusion.pre"), Loc.T("device.fusion.post")],
            () => edit.SidechainTapPre ? 0 : 1, i => { edit.SetSidechainTapPre(i == 0); context.NotifyChanged(); },
            out var updateTap, padX: 3, fontSize: 8, dim: () => Select(Source, 3) != 1 || edit.SidechainSource < 0);
        _sync.Add(updatePicker);
        _sync.Add(updateTap);

        var gains = CardLayout.Pair(
            Bar(GainA, Loc.T("device.fusion.a"), Gain, bipolar: true, labelWidth: 14, valueWidth: 37),
            Bar(GainB, Loc.T("device.fusion.b"), Gain, bipolar: true, labelWidth: 14, valueWidth: 37));
        return (CardLayout.Title(Loc.T("device.fusion.inputs")),
            CardLayout.Rows(Options(Source, [Loc.T("device.fusion.none"), Loc.T("device.fusion.sidechain"), Loc.T("device.fusion.file")]),
                CardLayout.Ends(picker, tap), Bar(Morph), Bar(Direction), gains));
    }

    private static string? InputStatus(int source, float[] scope) => source switch
    {
        0 => Loc.T("device.fusion.pass_through"),
        1 when scope[7] == 2 => Loc.T("device.fusion.pick_sidechain"),
        2 when scope[12] == 3 => Loc.T("device.fusion.missing"),
        2 when scope[12] == 4 => Loc.T("device.fusion.file_too_long"),
        2 when scope[12] == 0 => Loc.T("device.fusion.no_file"),
        2 when scope[7] == 5 => Loc.T("device.fusion.no_slice"),
        _ => null,
    };

    private Control TransientView()
    {
        var contour = new FusionContourControl();
        _sync.Add(() => contour.Update(edit, _scope[9]));
        return CardLayout.View(contour, CardLayout.KnobColumn(
            KnobFor(Amount, Loc.T("device.fusion.amount"), v => Percent(v * 2)),
            KnobFor(Shift, Loc.T("device.fusion.formant"), Semitones)));
    }

    private (Control, Control) TransientPanel() =>
        (CardLayout.Head(Toggle(Transient), Options(TransientMode, [Loc.T("device.fusion.punch"), Loc.T("device.fusion.fine")])),
            CardLayout.Rows(Bar(Length, Loc.T("device.fusion.length"), v => Time(v, 2, 80)),
                Bar(Sensitivity, Loc.T("device.fusion.sensitivity")), CardLayout.Rule(),
                Toggle(Formant, Loc.T("device.fusion.formant")), Toggle(ShiftTransients)));

    private static MenuItem Choice(string name, bool selected, Action pick)
    {
        var item = new MenuItem { Header = name, ToggleType = MenuItemToggleType.Radio, IsChecked = selected };
        item.Click += (_, _) => pick();
        return item;
    }

    private Control MenuFor(int parameter, string[] labels)
    {
        var (menu, sync) = Dropdown(labels, () => Select(parameter, labels.Length),
            i => Commit(parameter, i / (labels.Length - 1.0)), edit.Name(parameter));
        _sync.Add(sync);
        edit.Learn(menu, parameter, edit.Name(parameter));
        return menu;
    }

    private Control FileView()
    {
        var wave = new FusionWaveControl();
        var file = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        file.Children.Add(FileBankMenu());
        var locate = new Button { Content = Loc.T("device.fusion.load"), Padding = new Thickness(5, 1) };
        locate.Click += async (_, _) => await PickFile(locate);
        file.Children.Add(locate);
        file.Children.Add(Toggle(SkipSilence));
        file.Children.Add(Options(Range, [Loc.T("device.fusion.wide"), Loc.T("device.fusion.speech"), Loc.T("device.fusion.full")]));
        var bounds = CardLayout.Pair(Bar(MinSlice), Bar(MaxSlice));
        var zones = ZoneEditor();
        var bottom = new StackPanel { Spacing = 5, Children = { bounds, zones, file } };
        wave.GestureBegin += i => edit.Begin(MinSlice + i);
        wave.GestureEnd += i => edit.End(MinSlice + i);
        wave.TrimChanged += (i, v) => Set(MinSlice + i, v);
        ValueEntry.AttachHandles(wave, [edit.Field(MinSlice, edit.Name(MinSlice), Percent)], [edit.Field(MaxSlice, edit.Name(MaxSlice), Percent)]);
        edit.Learn(wave, MinSlice, edit.Name(MinSlice));
        _sync.Add(() =>
        {
            bool zoned = Select(Mode, 5) == 4;
            zones.IsVisible = zoned;
            bool missing = Select(Bank, 9) == 0 && _scope[12] == 3;
            locate.Content = missing ? Loc.T("device.fusion.locate") : Loc.T("device.fusion.load");
            wave.Update(edit, Get(MinSlice), Get(MaxSlice), _scope[10], (int)_scope[11], zoned ? ZoneBands() : []);
        });
        return CardLayout.View(wave, bottom: bottom);
    }

    private (Control, Control) FilePanel()
    {
        var modes = new[] { Loc.T("device.fusion.loop"), Loc.T("device.fusion.level"), Loc.T("device.fusion.peak"), Loc.T("device.fusion.brightness"), Loc.T("device.fusion.zones") };
        var slice = MenuFor(SliceSize, [Loc.T("device.fusion.min"), Loc.T("device.fusion.short"), Loc.T("device.fusion.medium"), Loc.T("device.fusion.long"), Loc.T("device.fusion.max"), "1/16"]);
        var tempo = Bar(Tempo, format: v => v < 0.005 ? Loc.T("device.fusion.auto") : NotaNum.F($"{40 + v * 200:0}"));
        _sync.Add(() => tempo.IsVisible = Select(SliceSize, 6) == 5);
        var rows = CardLayout.Rows(CardLayout.LabelRow(edit.Name(SliceSize), slice, 65, true),
            Bar(Inertia), Bar(Fade), Bar(Threshold, Loc.T("device.fusion.threshold"), format: v => NotaNum.F($"{-72 + v * 66:0} dB")), tempo);
        return (CardLayout.Head(CardLayout.Title(Loc.T("device.fusion.file")), MenuFor(Mode, modes)),
            new ScrollViewer { Content = rows, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
    }

    private Control FileBankMenu()
    {
        return MenuFor(Bank,
        [
            Loc.T("device.fusion.user_file"), Loc.T("device.fusion.glass_shards"), Loc.T("device.fusion.metal_impacts"),
            Loc.T("device.fusion.breath_whisper"), Loc.T("device.fusion.bowed_strings"), Loc.T("device.fusion.rain_texture"),
            Loc.T("device.fusion.synth_pulses"), Loc.T("device.fusion.creature_growl"), Loc.T("device.fusion.drum_hits"),
        ]);
    }

    private Control ZoneEditor()
    {
        var features = new[] { Loc.T("device.fusion.level"), Loc.T("device.fusion.peak"), Loc.T("device.fusion.brightness") };
        var fileSort = MenuFor(ZoneSort, [.. features, Loc.T("device.fusion.time")]);
        var content = new StackPanel { Spacing = 5 };
        content.Children.Add(CardLayout.Line(6, CardLayout.LabelRow(Loc.T("device.fusion.input_feature"), MenuFor(ZoneInput, features), 69),
            CardLayout.LabelRow(Loc.T("device.fusion.file_sort"), fileSort, 45)));
        for (int i = 0; i < 3; i++) content.Children.Add(ZoneRow(i));
        var (menu, _) = FlyoutDropdown(CardLayout.Title(Loc.T("device.fusion.zones")), () => Loc.T("device.fusion.zone_priority"),
            () => new Flyout { Content = content }, Loc.T("device.fusion.zone_tip"), minWidth: 154);
        return menu;
    }

    private Control ZoneRow(int zone)
    {
        int p = Zones + zone * 6;
        return CardLayout.Line(5, Toggle(p, Loc.F("device.fusion.zone_number", zone + 1)), Toggle(p + 1, Loc.T("device.fusion.mute")),
            KnobFor(p + 2, Loc.T("device.fusion.position")), KnobFor(p + 3, Loc.T("device.fusion.width")),
            KnobFor(p + 4, Loc.T("device.fusion.first")), KnobFor(p + 5, Loc.T("device.fusion.last")));
    }

    private FusionZoneBand[] ZoneBands() => [ZoneBand(0), ZoneBand(1), ZoneBand(2)];

    private FusionZoneBand ZoneBand(int i)
    {
        int p = Zones + i * 6;
        return new(Get(p) >= 0.5, Get(p + 1) >= 0.5, Get(p + 4), Get(p + 5));
    }

    private async System.Threading.Tasks.Task PickFile(Control anchor)
    {
        if (TopLevel.GetTopLevel(anchor) is not { } top) return;
        var files = await top.PickFilesAsync(new FilePickerOpenOptions
        {
            Title = Loc.T("device.fusion.load_audio"), AllowMultiple = false, FileTypeFilter = [FilePickerFileTypes.All],
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) LoadFile(path);
    }

    private void LoadFile(string path)
    {
        if (!edit.IsAvailable) return;
        bool loaded = edit.TryLoadFile(path);
        if (loaded) Commit(Source, 1);
        else context.Status(Loc.T("device.fusion.could_not_load"));
        context.NotifyChanged();
        Refresh();
    }

    private void AttachDrop(Control root)
    {
        DragDrop.SetAllowDrop(root, true);
        DragDrop.AddDragOverHandler(root, (_, e) =>
        {
            if (!BrowserView.IsAcceptableDrag(e)) return;
            e.DragEffects = DragDropEffects.Copy;
            context.HideDropGlow();
            e.Handled = true;
        });
        DragDrop.AddDropHandler(root, (_, e) =>
        {
            if (FirstAudioFile(e) is not { } path) return;
            LoadFile(path);
            context.HideDropGlow();
            e.Handled = true;
        });
    }

    private static string? FirstAudioFile(DragEventArgs e)
    {
        foreach (var item in BrowserView.DroppedItems(e))
            if (item.Kind == BrowserItemKind.Sample) return item.Path;
        return null;
    }

    private Control MixerView()
    {
        var strips = new UniformGrid { Rows = 1, Margin = new Thickness(8), };
        string[] names = [Loc.T("device.fusion.morph"), Loc.T("device.fusion.input_a"), Loc.T("device.fusion.input_b"), Loc.T("device.fusion.file_source")];
        for (int i = 0; i < names.Length; i++) strips.Children.Add(MixerStrip(i, names[i]));
        return strips;
    }

    private Control MixerStrip(int channel, string name)
    {
        int p = Mix + channel * 5;
        return new RuleSection
        {
            Margin = new Thickness(2),
            Child = CardLayout.Rows(CardLayout.Title(name), Bar(p, Loc.T("device.fusion.level"), MixerLevel, labelWidth: 31),
                CardLayout.Pair(MixButton(p + 1, false), MixButton(p + 2, true)),
                CardLayout.Line(3,
                    KnobFor(p + 3, Loc.T("device.fusion.low_cut"), v => Cut(v, 20, 2000, v <= 0.005)),
                    KnobFor(p + 4, Loc.T("device.fusion.high_cut"), v => Cut(v, 200, 20000, v >= 0.995)))),
        };
    }

    private Control MixButton(int parameter, bool solo)
    {
        string label = solo ? Loc.T("device.fusion.solo") : Loc.T("device.fusion.mute");
        var button = new Button { Content = label, Padding = new Thickness(3, 0), HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Click += (_, _) => Commit(parameter, Get(parameter) >= 0.5 ? 0 : 1);
        _sync.Add(() =>
        {
            bool on = Get(parameter) >= 0.5;
            var fill = solo ? NotaPalette.Solo : NotaPalette.Mute;
            button.Background = on ? fill : NotaPalette.Well;
            button.Foreground = on ? NotaPalette.InkOn(fill) : TextSecondary;
        });
        edit.Learn(button, parameter, label);
        return button;
    }

    private (Control, Control) MixerPanel() =>
        (CardLayout.Title(Loc.T("device.fusion.reverb")), CardLayout.Rows(
            Bar(Size), Bar(Damping), CardLayout.Rule(),
            Meter(Loc.T("device.fusion.input_a"), 0), Meter(Loc.T("device.fusion.input_b"), 2), Meter(Loc.T("device.fusion.out"), 4)));

    private Control Meter(string name, int slot)
    {
        var meter = new MeterBar(horizontal: true) { Height = 8, MinWidth = 40 };
        _sync.Add(() => meter.Push(new Nota.Engine.StereoMeter(_scope[slot], _scope[slot + 1], 0, 0)));
        return CardLayout.LabelRow(name, meter, 46, true);
    }

    private Control OutputStrip()
    {
        var limiting = CardLayout.Title(Loc.T("device.fusion.limiting"));
        _sync.Add(() => limiting.IsVisible = Math.Abs(_scope[8]) > 0.05);
        return CardLayout.Output(KnobFor(Reverb), KnobFor(Wet, size: 44), KnobFor(Output, format: Gain),
            CardLayout.Ends(Toggle(Limiter), limiting));
    }

    private static string MixerLevel(double value) => value <= 0.001 ? "−∞ dB" : NotaNum.F($"{value * 72 - 60:0.0} dB");
    private static string Cut(double v, double lo, double hi, bool off) => off ? Loc.T("device.fusion.off") : NotaNum.F($"{lo * Math.Pow(hi / lo, v):0} Hz");
}
