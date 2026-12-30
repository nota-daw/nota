// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Nota.UI.Showcase.Pages;

/// <summary>How the examples write their values, and a control with its name and value around it.</summary>
internal static class Value
{
    public const string Percent = "0 %";

    public static string Hz(double v) => 20 * Math.Pow(1000, v) is var hz && hz < 1000 ? $"{hz:0} Hz" : $"{hz / 1000:0.0} k";

    public static string Decibels(double gain) => gain <= 0 ? "−∞ dB" : (20 * Math.Log10(gain)).ToString("0.0 dB;−0.0 dB");

    /// <summary>The value under the control and the name under the value.</summary>
    public static Control Cell(string label, ValueControl control)
    {
        var (name, value) = (Kit.Text(label, "TextTertiary", 9.5), Kit.Text("", size: 10));
        control.HorizontalAlignment = name.HorizontalAlignment = value.HorizontalAlignment = HorizontalAlignment.Center;
        (control.Label, control.Readout) = (label, value);
        var cell = Kit.Column(3, control, value, name);
        cell.MinWidth = 56;
        return cell;
    }

    /// <summary>The name, the control and the value in a row.</summary>
    public static Control Line(string label, ValueControl control)
    {
        var (name, value) = (Kit.Text(label, "TextTertiary", 9.5), Kit.Text("", size: 10));
        (name.Width, value.Width, control.Width) = (50, 40, 140);
        value.TextAlignment = Avalonia.Media.TextAlignment.Right;
        (control.Label, control.Readout) = (label, value);
        return Kit.Row(8, name, control, value);
    }

    /// <summary>A setting of an example: its name and a slider with the value inside.</summary>
    public static Control Option(string label, SliderTrack control)
    {
        (control.Shell, control.Width) = (true, 140);
        return Kit.Row(8, Kit.Text(label, "TextSecondary", 10), control.Named(label));
    }

    public static T Named<T>(this T control, string label) where T : ValueControl
    {
        control.Label = label;
        return control;
    }
}

/// <summary>The knob of a device card, the flat knob and the pan knob.</summary>
internal static class Knobs
{
    private static Knob Device(double value, double size = 36) => new() { Accent = true, Value = value, Default = 0.5, Width = size, Height = size, StringFormat = Value.Percent };

    public static IEnumerable<Control> Build()
    {
        yield return Playground();

        var tune = new Knob { Accent = true, Bipolar = true, Minimum = -24, Maximum = 24, Default = 0, Value = 7, StringFormat = "+0 st;−0 st;0 st" };
        var env = Device(0.45);
        env.Modulation = true;
        var reso = Device(0.3);
        reso.IsDim = true;
        yield return new Example("States", "Knob", """
            <nota:Knob Accent="True" Label="Tune" Minimum="-24" Maximum="24" Default="0" Value="7" Bipolar="True" />
            <nota:Knob Accent="True" Label="Env" Value="0.45" Modulation="True" />
            <nota:Knob Accent="True" Label="Reso" Value="0.3" IsDim="True" />
            """,
            [Kit.Device(Kit.Wrap(12, Value.Cell("Cutoff", new Knob { Accent = true, Value = 0.62, Default = 1, Format = Value.Hz }), Value.Cell("Tune", tune), Value.Cell("Env", env), Value.Cell("Reso", reso)))],
            note: "A value that can go both ways fills from the top. A dashed arc is a modulation depth. An inactive knob keeps its value.");

        yield return new Example("Sizes", "Knob", """
            <nota:Knob Accent="True" Label="Main" Value="0.62" Width="44" Height="44" />
            <nota:Knob Accent="True" Label="Inline" Value="0.62" Inline="True" />
            """,
            [Kit.Device(Kit.Wrap(12, Value.Cell("Main", Device(0.62, 44)), Value.Cell("Regular", Device(0.62)), Value.Cell("Secondary", Device(0.62, 34)),
                Value.Cell("Inline", new Knob { Accent = true, Value = 0.62, Default = 0.5, StringFormat = Value.Percent, Inline = true })))],
            note: "Any other size becomes the nearest of these.");

        static Knob Flat(double value) => new() { Flat = true, Value = value, Default = 0, StringFormat = Value.Percent };
        var dim = Flat(0.4);
        dim.IsDim = true;
        yield return new Example("Flat knob", "Knob, PanKnob", """
            <nota:Knob Flat="True" Label="Send A" Value="0.4" />
            <nota:PanKnob Label="Pan" Value="-0.48" />
            """,
            [Value.Cell("Send A", Flat(0.4)), Value.Cell("Pan", new PanKnob { Value = -0.48, Format = Common.Pan })],
            [("Rest", Flat(0.4).Still()), ("Inactive", dim.Still())],
            "Outside a device a knob is grey and turns orange only while you set it.");
    }

    private static Example Playground()
    {
        var knob = new Knob { Accent = true, Value = 0.62, Default = 0.5, StringFormat = Value.Percent };
        var stage = Kit.Device(Value.Cell("Cutoff", knob));
        stage.MinHeight = 96;
        var (device, bipolar, modulation, inactive) = (Option("In a device", true), Option("Bipolar"), Option("Modulation"), Option("Inactive"));
        int[] sizes = [24, 34, 36, 44];
        int size = 2;
        Example example = null!;
        Border sizeStrip = null!;
        sizeStrip = Common.Segments(sizes.Select(s => s.ToString()).ToArray(), size, picked: i => { size = i; Show(); });
        foreach (var option in new[] { device, bipolar, modulation, inactive }) option.Switch.Changed += _ => Show();

        example = new Example("Knob", "Knob", Code(), [stage], open: true,
            options: [Kit.Row(6, Kit.Text("Size", "TextSecondary", 10), sizeStrip), device.Row, bipolar.Row, modulation.Row, inactive.Row]);
        Show();
        return example;

        void Show()
        {
            bool inDevice = device.Switch.IsOn;
            (knob.Accent, knob.Flat, knob.Inline) = (inDevice, !inDevice, inDevice && sizes[size] == 24);
            (knob.Bipolar, knob.Modulation, knob.IsDim) = (bipolar.Switch.IsOn, modulation.Switch.IsOn, inactive.Switch.IsOn);
            knob.Width = knob.Height = sizes[size];
            stage.Res(Border.BackgroundProperty, inDevice ? "Brush.DeviceSection" : "Brush.Panel");
            if (inDevice) stage.Res(Border.BoxShadowProperty, "Shadow.Section"); else stage.BoxShadow = default;
            sizeStrip.IsEnabled = inDevice;
            example.Code = Code();
        }

        string Code() => "<nota:Knob " + (device.Switch.IsOn ? sizes[size] == 24 ? "Accent=\"True\" Inline=\"True\"" : $"Accent=\"True\" Width=\"{sizes[size]}\" Height=\"{sizes[size]}\"" : "Flat=\"True\"")
            + (bipolar.Switch.IsOn ? " Bipolar=\"True\"" : "") + (modulation.Switch.IsOn ? " Modulation=\"True\"" : "") + (inactive.Switch.IsOn ? " IsDim=\"True\"" : "")
            + "\n           Label=\"Cutoff\" Value=\"0.62\" Default=\"0.5\" StringFormat=\"0 %\" Readout=\"CutoffValue\" />\n<TextBlock Name=\"CutoffValue\" />";
    }

    private static (ToggleSwitch Switch, Control Row) Option(string label, bool on = false)
    {
        var s = new ToggleSwitch { IsOn = on, IsShell = true };
        Avalonia.Automation.AutomationProperties.SetName(s, label);
        s.TakeKeyboard();
        return (s, Kit.Row(6, s, Kit.Text(label, "TextSecondary", 10)));
    }
}

/// <summary>Sliders, value bars, ranges, faders and wheels.</summary>
internal static class Sliders
{
    public static IEnumerable<Control> Build()
    {
        static SliderTrack Shell(double value, double width) => new() { Shell = true, Value = value, Default = 0.5, StringFormat = Value.Percent, Width = width };
        var dim = Shell(0.6, 110);
        dim.IsDim = true;
        yield return new Example("Slider", "SliderTrack", """
            <nota:SliderTrack Shell="True" Label="Strength" Minimum="0" Maximum="1" Value="0.75"
                              Default="0.5" StringFormat="0 %" Width="220" />
            """,
            [Shell(0.75, 220).Named("Strength"), Shell(0.3, 160).Named("Swing")],
            [("Rest", Shell(0.6, 110).Still()), ("Inactive", dim.Still())],
            "The value sits inside the bar.", open: true);

        static SliderTrack Bar(double value) => new() { Value = value, Default = 0.5, StringFormat = Value.Percent };
        var (balance, depth, release) = (new SliderTrack { Minimum = -1, Bipolar = true, Default = 0, Value = 0.64, Format = Common.Pan }, Bar(0.5), Bar(0.4));
        (depth.Modulation, release.IsDim) = (true, true);
        yield return new Example("Value bar", "SliderTrack", """
            <nota:SliderTrack Label="Attack" Value="0.25" StringFormat="0 %" Readout="AttackValue" Width="140" />
            <TextBlock Name="AttackValue" />
            """,
            [Kit.Device(Kit.Column(8, Value.Line("Attack", Bar(0.25)), Value.Line("Balance", balance), Value.Line("Depth", depth), Value.Line("Release", release)))],
            note: "The slider for device cards.");

        static ValueBar Box(double value) => new() { Value = value, Default = 0.5, StringFormat = Value.Percent, Width = 80 };
        var (hatched, off) = (Box(0.6), Box(0.6));
        (hatched.Modulation, off.IsDim) = (true, true);
        yield return new Example("Value box", "ValueBar", """<nota:ValueBar Label="Mix" Value="0.4" StringFormat="0 %" Width="80" />""",
            [Box(0.4).Named("Mix")], [("Rest", Box(0.6).Still()), ("Modulation", hatched.Still()), ("Inactive", off.Still())], "Drag it up or down.");

        yield return new Example("Pan", "PanBar", """<nota:PanBar Label="Pan" Value="-0.28" />""",
            [new PanBar { Value = -0.28 }.Named("Pan")], [("Centre", new PanBar().Still()), ("Inactive", new PanBar { Value = 0.4, IsDim = true }.Still())]);

        static RangeSliderTrack Range(bool shell, double width) => new() { Shell = shell, Maximum = 127, Low = 32, High = 89, DefaultLow = 0, DefaultHigh = 127, StringFormat = "0", Label = "Velocity", Width = width };
        yield return new Example("Range", "RangeSliderTrack", """
            <nota:RangeSliderTrack Shell="True" Label="Velocity" Minimum="0" Maximum="127" Low="32" High="89" Width="180" />
            """,
            [Range(true, 180), Kit.Device(Range(false, 140))], note: "Two ends on one bar.");

        static MiniFader Volume(double value) => new() { Volume = true, Maximum = 1.5, Value = value, Default = 1, Format = Value.Decibels, Width = 96 };
        yield return new Example("Compact fader", "MiniFader", """<nota:MiniFader Volume="True" Maximum="1.5" Label="Track volume" Value="1" Default="1" Width="96" />""",
            [Volume(0.8).Named("Track volume")], [("Rest", Volume(0.8).Still()), ("Silent", Volume(0).Still())], "For a track header, where a row is all there is.");

        var pitch = new PerformWheel { Springs = true, Minimum = -2, Maximum = 2, Default = 0, Height = 96, StringFormat = "+0.0 st;−0.0 st;0 st" };
        yield return new Example("Faders and wheels", "VFader, PerformWheel", """
            <nota:VFader Volume="True" Maximum="1.5" Label="Volume" Value="1" Default="1" Height="120" />
            <nota:PerformWheel Springs="True" Label="Pitch" Minimum="-2" Maximum="2" Default="0" Height="96" />
            """,
            [Value.Cell("Volume", new VFader { Volume = true, Maximum = 1.5, Value = 0.8, Default = 1, Height = 120, Format = Value.Decibels }),
             Kit.Device(Kit.Row(12, Value.Cell("Pitch", pitch), Value.Cell("Mod", new PerformWheel { Value = 0.2, Height = 96, StringFormat = Value.Percent })))],
            note: "The pitch wheel springs back to the centre.");
    }
}
