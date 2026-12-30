// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia.Controls;
using Avalonia.Data;

namespace Nota.UI.Showcase.Pages;

/// <summary>Level meters, the fader that is a meter, and gain reduction.</summary>
internal static class Meters
{
    public static IEnumerable<Control> Build()
    {
        static MeterBar Level(double left, double right) => new() { Left = left, Right = right, Height = 110 };
        static Control Following(string label, SliderTrack control, params (Control Target, Avalonia.AvaloniaProperty Property)[] follow)
        {
            foreach (var (target, property) in follow)
                target.Bind(property, new Binding(nameof(ValueControl.Value)) { Source = control });
            return Value.Option(label, control);
        }

        var mono = new MeterBar { Mono = true, Height = 110 };
        var stereo = Level(0, 0);
        var lying = new MeterBar { Horizontal = true, Width = 180 };
        SliderTrack Gain(double value) => new() { Maximum = 1.5, Value = value, Default = 1, Format = Value.Decibels };
        yield return new Example("Level", "MeterBar", """<nota:MeterBar Left="{Binding PeakLeft}" Right="{Binding PeakRight}" />""",
            [mono, stereo, lying],
            [("Silent", Level(0, 0).Still()), ("Normal", Level(0.25, 0.2).Still()), ("Hot", Level(0.75, 0.65).Still()), ("Clip", Level(1.4, 1.2).Still())],
            "A mark holds the highest peak. Click the meter to clear it.", open: true,
            options: [Following("Left", Gain(0.7), (mono, MeterBar.LeftProperty), (stereo, MeterBar.LeftProperty), (lying, MeterBar.LeftProperty)),
                      Following("Right", Gain(0.45), (stereo, MeterBar.RightProperty), (lying, MeterBar.RightProperty))]);

        static MeterFader Fader(double value) => new() { Left = 0.5, Right = 0.4, Value = value, Default = 1, Label = "Volume", Height = 140 };
        var fader = Fader(0.8);
        fader.Format = Value.Decibels;
        var volume = Kit.Text("");
        fader.Readout = volume;
        yield return new Example("Meter fader", "MeterFader", """
            <nota:MeterFader Label="Volume" Value="{Binding Volume}" Default="1"
                             Left="{Binding PeakLeft}" Right="{Binding PeakRight}" />
            """,
            [fader, volume], note: "For a narrow mixer strip: the meter is the fader. Drag to set the volume; click to clear the peaks.");

        var reduction = new GrMeter { Height = 110 };
        yield return new Example("Gain reduction", "GrMeter", """<nota:GrMeter Reduction="{Binding GainReduction}" Maximum="12" />""",
            [reduction],
            [("None", new GrMeter { Height = 60 }), ("Some", new GrMeter { Height = 60, Reduction = 4.2 }), ("Full", new GrMeter { Height = 60, Reduction = 12 })],
            "Falls from the top as the compressor works.",
            options: [Following("Reduction", new SliderTrack { Maximum = 12, Value = 4.2, Default = 0, StringFormat = "−0.0 dB;0.0 dB;0.0 dB" }, (reduction, GrMeter.ReductionProperty))]);
    }
}

/// <summary>The graph window: a filter's response and a waveform.</summary>
internal static class Graphs
{
    public static IEnumerable<Control> Build()
    {
        var response = new ResponseGraph { Height = 190, MinWidth = 280 };
        var cutoff = new SliderTrack { Value = 0.6, Default = 0.6, Format = Value.Hz };
        var resonance = new SliderTrack { Minimum = 0.5, Maximum = 8, Value = 2, Default = 0.7, StringFormat = "0.0" };
        cutoff.ValueChanged += _ => Show();
        resonance.ValueChanged += _ => Show();
        Show();
        void Show() => (response.Cutoff, response.Resonance) = (20 * Math.Pow(1000, cutoff.Value), resonance.Value);

        yield return new Example("Frequency response", "FilterGraphBase", Example.Source(nameof(ResponseGraph)), [Wide(response)],
            note: "Point at the curve to read it. FilterSpectrum puts the sound’s spectrum behind it.", open: true, inCSharp: true,
            options: [Value.Option("Cutoff", cutoff), Value.Option("Resonance", resonance)]);

        yield return new Example("Waveform", "NotaGraph", Example.Source(nameof(WaveformGraph)), [Wide(new WaveformGraph { Height = 130 })], inCSharp: true);
    }

    // As wide as the page lets it, up to the size it is drawn for.
    private static Control Wide(Control graph)
    {
        graph.Width = 480;
        return new Viewbox { Child = graph, StretchDirection = Avalonia.Media.StretchDirection.DownOnly };
    }
}
