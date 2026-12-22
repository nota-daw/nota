// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal sealed class FossilLayers(DeviceCardContext context, InstrumentCardEditing edit)
{
    private readonly string[] Names = [Loc.T("common.attack"), Loc.T("fossil.body"), Loc.T("fossil.harmonics"), Loc.T("fossil.tail")];
    private readonly string[] Factory = [Loc.T("fossil.rim_shot"), Loc.T("fossil.alto_hum"), Loc.T("fossil.nylon_guitar"), Loc.T("fossil.room_tone")];

    private sealed record SourceLabel(string Track, string Clip, string Position, IBrush Colour)
    {
        public string Detail { get; } = Track + " · " + Clip + " · " + Position;
    }

    private readonly Dictionary<float, SourceLabel?> _labels = [];
    private readonly List<Action> _updates = [];
    private int _picked = 1;

    public void Refresh()
    {
        foreach (var update in _updates) update();
    }

    private float Tag(int layer) => edit.Get(FossilModel.Layer(layer) + 12);

    private SourceLabel? Selected(int layer) => _labels.GetValueOrDefault(Tag(layer));

    private string Source(int layer) => Tag(layer) == 0 ? Factory[layer]
        : Selected(layer)?.Detail ?? Loc.T("fossil.capture");

    private void Remember(float tag, SourceLabel label)
    {
        // Old patches stored only the clip name. Never guess when several clips match.
        if (!_labels.TryAdd(tag, label)) _labels[tag] = null;
    }

    private void Apply(int layer, float[]? profile)
    {
        int first = FossilModel.Layer(layer) + 2;
        var changes = new (int, float)[FossilModel.ProfileSize];
        for (int i = 0; i < changes.Length; i++)
            changes[i] = (first + i, profile?[i] ?? edit.Default(first + i));
        edit.Instrument?.WriteParameters(changes);
        context.NotifyChanged();
        Refresh();
    }

    private void Capture(int layer, Track track, int index, AudioClipInfo expected, string key)
    {
        if (!track.IsAvailable || !track.Clips.TryGetAudioClipInfo(index, out var clip) || clip.SampleId != expected.SampleId ||
            clip.StartBeat != expected.StartBeat || clip.SourceOffsetFrames != expected.SourceOffsetFrames ||
            clip.LengthFrames != expected.LengthFrames)
        {
            context.Status(Loc.T("fossil.failed"));
            return;
        }
        int frames = track.Clips.ReadAudioMono(index, null, out _);
        var mono = new float[Math.Clamp(frames, 0, 480000)];
        int read = track.Clips.ReadAudioMono(index, mono, out var rate);
        var data = FossilModel.Capture(mono.AsSpan(0, Math.Clamp(read, 0, mono.Length)), rate, layer, key);
        if (data is null) { context.Status(Loc.T("fossil.failed")); return; }
        Apply(layer, data);
    }

    private void Clips(MenuFlyout? menu, int layer)
    {
        if (context.Tracks is not { } tracks) return;
        _labels.Clear();
        var occurrences = new Dictionary<(string Track, string? Clip, double Beat), int>();
        var choices = new List<(MenuItem Item, SourceLabel Label)>();
        for (int t = 0; t < tracks.Count; t++)
        {
            if (!tracks.TryGetSnapshot(t, out var info) || info.Kind != Nota.Engine.TrackKind.Audio ||
                tracks.At(t) is not { } track) continue;
            string stored = track.Name;
            string title = TrackNames.Of(tracks, info);
            var colour = ArrangementView.TrackBrush(ArrangementView.EffectiveColorIndex(tracks, info.Id));
            bool first = true;
            for (int i = 0; i < info.ClipCount; i++)
            {
                if (!track.Clips.TryGetAudioClipInfo(i, out var clip)) continue;
                int index = i;
                var name = track.Clips.GetName(i);
                if (string.IsNullOrWhiteSpace(name)) name = context.Samples?.GetName(clip.SampleId);
                bool unnamed = string.IsNullOrWhiteSpace(name);
                string display = unnamed ? Loc.T("common.clip") + " " + (i + 1) : name!;
                string legacy = unnamed ? stored + " · " + (i + 1) : display;
                string position = context.Transport is { } transport
                    ? RulerLabels.Time(transport.BeatToSeconds(clip.StartBeat), .01, NotaNum.Culture)
                    : NotaNum.Str(clip.StartBeat + 1, "0.##");
                var label = new SourceLabel(title, display, position, colour);
                var basis = (stored, name, clip.StartBeat);
                int occurrence = occurrences.GetValueOrDefault(basis);
                occurrences[basis] = occurrence + 1;
                string key = FossilModel.SourceKey(stored, name, clip.StartBeat, occurrence);
                Remember(FossilModel.SourceTag(key), label);
                Remember(FossilModel.SourceTag(legacy), label);
                if (menu is not null)
                {
                    if (first) menu.Items.Add(MenuKit.Header(title, colour, Loc.F("common.track_n", t + 1)));
                    first = false;
                    var item = MenuKit.Item(display, click: () => Capture(layer, track, index, clip, key));
                    item.ToggleType = MenuItemToggleType.Radio;
                    MenuKit.SetTrailing(item, position);
                    ToolTip.SetTip(item, label.Detail);
                    menu.Items.Add(item);
                    choices.Add((item, label));
                }
            }
        }
        if (menu is null) return;
        var current = Selected(layer);
        foreach (var (item, label) in choices) item.IsChecked = ReferenceEquals(label, current);
        if (choices.Count == 0) menu.Items.Add(MenuKit.Caption(Loc.T("fossil.empty")));
        else menu.Items.Add(new Separator());
        menu.Items.Add(MenuKit.Item(Loc.T("fossil.reset"), click: () => Apply(layer, null)));
    }

    private static Border SourceDot() => new()
    {
        Width = 8, Height = 8, CornerRadius = NotaRadius.Cell, VerticalAlignment = VerticalAlignment.Center,
    };

    public Control Sources(Func<int, Control> level)
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("*,*,*,*"), Margin = new Thickness(6, 0) };
        for (int i = 0; i < 4; i++)
        {
            int layer = i, parameter = FossilModel.Layer(i);
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("88,*,74"), ColumnSpacing = 6 };
            var toggle = Switch(Names[i], () => edit.Get(parameter) >= .5f,
                () => edit.Set(parameter, edit.Get(parameter) >= .5f ? 0 : 1), out var sync);
            _updates.Add(sync);
            edit.BindLearn(toggle, parameter, edit.Name(parameter));
            var dot = SourceDot();
            var selector = Dropdown(() => Source(layer),
                menu => Clips(menu, layer), Loc.T("fossil.choose"), dot);
            void SyncSource()
            {
                var selected = Selected(layer);
                dot.IsVisible = selected is not null;
                dot.Background = selected?.Colour;
                ToolTip.SetTip(selector.Button, selected?.Detail ?? Loc.T("fossil.choose"));
                selector.Sync();
            }
            SyncSource();
            _updates.Add(SyncSource);
            var knob = level(parameter + 1);
            Grid.SetColumn(selector.Button, 1);
            Grid.SetColumn(knob, 2);
            row.Children.Add(toggle);
            row.Children.Add(selector.Button);
            row.Children.Add(knob);
            Grid.SetRow(row, i);
            grid.Children.Add(row);
        }
        return grid;
    }

    public Control Graph(bool mini)
    {
        if (_labels.Count == 0) Clips(null, 0);
        var grid = new Grid { RowDefinitions = new RowDefinitions("*,*,*,*") };
        for (int i = 0; i < 4; i++)
        {
            int layer = i;
            var label = new TextBlock { Text = Names[i], FontSize = NotaType.RowLabel, Foreground = TextPrimary };
            var source = new TextBlock { FontSize = NotaType.KnobLabel, Foreground = TextTertiary,
                TextTrimming = TextTrimming.CharacterEllipsis, IsVisible = !mini };
            var stack = new StackPanel { Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center,
                Children = { label, source } };
            var dot = SourceDot();
            dot.HorizontalAlignment = HorizontalAlignment.Right;
            dot.Margin = new Thickness(0, 0, 3, 0);
            var trace = new FossilTrace(layer);
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions(mini ? "64,*" : "98,*") };
            Grid.SetColumn(trace, 1);
            row.Children.Add(stack);
            row.Children.Add(dot);
            row.Children.Add(trace);
            var cell = new Border { Child = row, BorderThickness = new Thickness(2, 0, 0, 0) };
            cell.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed) return;
                _picked = layer;
                Refresh();
                var menu = new MenuFlyout();
                Clips(menu, layer);
                menu.ShowAt(cell);
                e.Handled = true;
            };

            void Update()
            {
                cell.BorderBrush = _picked == layer ? NotaPalette.Accent : Brushes.Transparent;
                cell.Background = _picked == layer ? NotaPalette.SurfaceInset : Brushes.Transparent;
                var selected = Selected(layer);
                ToolTip.SetTip(cell, selected?.Detail ?? Loc.T("fossil.choose"));
                dot.Background = selected?.Colour;
                dot.IsVisible = selected is not null;
                stack.Margin = new Thickness(6, 0, selected is null ? 6 : 13, 0);
                if (!mini) source.Text = selected?.Track ?? Source(layer);
                trace.Sync(edit);
            }
            Update();
            cell.AttachedToVisualTree += (_, _) => Update();
            _updates.Add(() => { if (TopLevel.GetTopLevel(cell) is not null) Update(); });
            Grid.SetRow(cell, i);
            grid.Children.Add(cell);
        }
        return new Border { Child = grid, Background = NotaGraph.Ground, CornerRadius = NotaRadius.Field,
            ClipToBounds = true, Margin = new Thickness(6, 5, 6, 0) };
    }
}

internal sealed class FossilTrace(int layer) : Control
{
    private readonly float[] _values = new float[12];
    private float _blend;
    public void Sync(InstrumentCardEditing edit)
    {
        float blend = edit.Get(0);
        bool dirty = blend != _blend;
        _blend = blend;
        for (int i = 0; i < _values.Length; i++)
        {
            float value = edit.Get(FossilModel.Layer(layer) + i);
            dirty |= value != _values[i];
            _values[i] = value;
        }
        if (dirty) InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 2 || h < 2) return;
        for (int i = 0; i < 8; i++)
            context.DrawLine(NotaGraph.GridPen, new Point(w * i / 8, 0), new Point(w * i / 8, h));
        context.DrawLine(NotaGraph.GridPen, new Point(0, h), new Point(w, h));
        var ink = _values[0] < .5f ? NotaPalette.TextDisabled : layer switch
        {
            0 => NotaPalette.VizInk, 1 => NotaPalette.Teal, 2 => NotaPalette.Steel, _ => NotaPalette.Rose,
        };
        for (int line = 0; line < 5; line++)
        {
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                path.BeginFigure(new Point(0, h - 2), false);
                for (int x = 1; x <= w; x++)
                {
                    double t = x / w, position = t * 7;
                    int band = Math.Min(6, (int)position);
                    double energy = _values[2 + band] + (position - band) * (_values[3 + band] - _values[2 + band]);
                    double texture = .86 + (.06 + .08 * _values[10]) * Math.Sin(1.9 * x + line) + .06 * Math.Sin(.45 * x);
                    double height = Math.Min(1, energy + .1) * (.2 + .8 * _values[1]) * texture * (1 - line * .17);
                    path.LineTo(new Point(x, h - 2 - (h - 5) * height));
                }
                path.EndFigure(false);
            }
            context.DrawGeometry(null, new Pen(line == 0 ? ink : NotaPalette.Wash(ink, (byte)(180 - 26 * line)), .9), geometry);
        }
        context.DrawLine(new Pen(NotaPalette.Accent), new Point(w * _blend, 0), new Point(w * _blend, h));
    }
}
