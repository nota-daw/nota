// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Generation;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Presentation;
using Nota.Presentation.Generation;
using static Nota.App.Generation.GenerateUi;

namespace Nota.App.Generation;

/// <summary>The variations of the last run: play, place instead of the placed one, or drag.</summary>
internal sealed class GenerateResults(GenerateAudioViewModel model)
{
    private readonly Dictionary<string, float[]> _peaks = [];

    public Control Build()
    {
        var list = Stack(6);
        for (int i = 0; i < model.Results.Count; i++) list.Children.Add(Card(i, model.Results[i]));
        list.Children.Add(Note(Loc.F("generate.results.made_with", model.Results[0].ModelName)));
        return list;
    }

    private Border Card(int index, GeneratedAudio audio)
    {
        bool placed = index == model.PlacedIndex, playing = index == model.PlayingIndex;
        var play = new Button
        {
            Width = 24, Height = 24, MinWidth = 0, Padding = new Thickness(0), Classes = { "chip" },
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Content = new Glyph(playing ? GlyphKind.Stop : GlyphKind.Play, playing ? 9 : 11),
        };
        if (playing) play.Classes.Add("lit");
        AutomationProperties.SetName(play, Loc.F("generate.results.play", index + 1));
        play.Click += (_, _) => _ = model.TogglePlayAsync(index);

        double bars = audio.LengthBeats / audio.BeatsPerBar;
        var wave = new GeneratedWave { Bars = bars, Height = 34, Live = playing, Margin = new Thickness(8, 0, 0, 0) };
        _ = LoadPeaksAsync(audio.Path, wave);
        var top = new DockPanel();
        top.AddDock(play, Dock.Left);
        top.Children.Add(wave);

        var meta = new DockPanel { Margin = new Thickness(32, 4, 0, 0), MinHeight = 20 };
        if (placed) meta.AddDock(Text(Loc.T("generate.results.placed"), NotaPalette.TextPrimary, NotaType.Caption), Dock.Right);
        else
        {
            var replace = Small(Loc.T("generate.results.replace"), () => model.Replace(index));
            replace.Height = 20;
            meta.AddDock(replace, Dock.Right);
        }
        var length = Text(GenerateAudioViewModel.BarsText(bars), NotaPalette.TextSecondary, NotaType.Caption);
        length.Margin = new Thickness(0, 0, 8, 0);
        meta.AddDock(length, Dock.Left);
        meta.Children.Add(Text(GenerateAudioViewModel.HeardText(audio), NotaPalette.TextTertiary, NotaType.Caption));

        var card = new Border
        {
            Background = NotaPalette.SurfaceDeep, CornerRadius = NotaRadius.Field, Padding = new Thickness(7, 6),
            BorderThickness = new Thickness(1), BorderBrush = placed ? NotaPalette.TextPrimary : Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand), Child = Stack(0, top, meta),
        };
        AttachDrag(card, audio);
        return card;
    }

    private static void AttachDrag(Border card, GeneratedAudio audio)
    {
        PointerPressedEventArgs? press = null;
        card.PointerPressed += (_, e) => press = e.GetCurrentPoint(card).Properties.IsLeftButtonPressed ? e : null;
        card.PointerReleased += (_, _) => press = null;
        card.PointerMoved += (_, e) =>
        {
            if (press is not { } from) return;
            var moved = e.GetPosition(card) - from.GetPosition(card);
            if (Math.Abs(moved.X) < 4 && Math.Abs(moved.Y) < 4) return;
            press = null;
            _ = BrowserView.DragItemAsync(from, new BrowserItem { Kind = BrowserItemKind.Sample, Path = audio.Path, Name = audio.Name });
        };
    }

    private async Task LoadPeaksAsync(string path, GeneratedWave wave)
    {
        if (!_peaks.TryGetValue(path, out var peaks))
        {
            peaks = await Task.Run(() =>
            {
                using var file = AudioImport.Open(path);
                if (file is null) return [];
                while (file.Step(1 << 17) > 0) { }
                var p = new float[GeneratedWave.Points * 2];
                int n = file.ReadPeaks(p, GeneratedWave.Points);
                return p[..(n * 2)];
            });
            _peaks[path] = peaks;
        }
        wave.Peaks = peaks;
        wave.InvalidateVisual();
    }
}

/// <summary>A result's waveform over its bar lines; orange while it plays.</summary>
internal sealed class GeneratedWave : Control
{
    public const int Points = 135;
    public double Bars { get; init; }
    public bool Live { get; init; }
    public float[] Peaks { get; set; } = [];

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        for (int b = 0; b <= Bars; b++)
            ctx.FillRectangle(NotaPalette.GridBar, new Rect(Math.Min(w - 1, b / Bars * w), 0, 1, h));
        int n = Peaks.Length / 2;
        var ink = Live ? NotaPalette.Accent : NotaPalette.VizInk;
        for (int i = 0; i < n; i++)
        {
            double top = h / 2 - Math.Clamp(Peaks[i * 2 + 1], 0, 1) * (h / 2 - 2), bottom = h / 2 - Math.Clamp(Peaks[i * 2], -1, 0) * (h / 2 - 2);
            ctx.FillRectangle(ink, new Rect(i * w / n, top, Math.Max(1, w / n), Math.Max(1, bottom - top)));
        }
    }
}
