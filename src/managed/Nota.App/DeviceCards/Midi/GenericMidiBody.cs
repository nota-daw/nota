// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — fallback body for a MIDI effect without a bespoke editor:
// generic faders + readouts (up to 10 params).

using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Nota.Application;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal sealed class GenericMidiBody : IMidiDeviceBody
{
    public double Width => 190;

    public Control Build(DeviceCardContext ctx, int index)
    {
        if (ctx.TargetTrack is not { IsAvailable: true } targetTrack) return new StackPanel();
        var devices = targetTrack.Devices;
        var automation = targetTrack.Automation;
        int track = ctx.TrackId;
        var panel = new StackPanel { Spacing = 7 };
        int pc = Math.Min(10, devices.GetMidiEffectParameterCount(index));
        for (int i = 0; i < pc; i++)
        {
            int pi = i;
            float min = devices.GetMidiEffectParameterMin(index, i), max = devices.GetMidiEffectParameterMax(index, i);
            float v = devices.GetMidiEffectParameter(index, i);
            bool integral = max - min >= 2 && (max <= 24.5f);   // small integer ranges show as whole numbers
            var value = new TextBlock { Text = FmtParam(v, integral), FontSize = 9, Foreground = TextPrimary, HorizontalAlignment = HorizontalAlignment.Right };
            value.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
            var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            string pName = devices.GetMidiEffectParameterName(index, i);
            top.Children.Add(new TextBlock { Text = NotaText.Label(pName), FontSize = 9, Foreground = TextTertiary });
            Grid.SetColumn(value, 1); top.Children.Add(value);
            var bar = new Knob((v - min) / Math.Max(1e-6f, max - min), 1.0) { Accent = true, HorizontalAlignment = HorizontalAlignment.Center,
                Default = (devices.GetMidiEffectParameterDefault(index, pi) - min) / Math.Max(1e-6f, max - min) };
            bar.ValueChanged += nv => { float nvv = (float)(min + nv * (max - min)); devices.SetMidiEffectParameter(index, pi, nvv); value.Text = FmtParam(nvv, integral); };
            // The touch makes a drag one undo step and lets automation record it (specs/016).
            bar.GestureBegin += () => automation.BeginWrite(Nota.Engine.AutomationTarget.MidiEffectParameter, index, pi, "");
            bar.GestureEnd += () => automation.EndWrite(Nota.Engine.AutomationTarget.MidiEffectParameter, index, pi, "");
            MidiLearn.Bind(bar, MidiTarget.MidiDeviceParam(track, index, pi), pName);
            bar.Format = nv => FmtParam((float)(min + nv * (max - min)), integral);
            ValueEntry.Attach(bar, pName, value);
            panel.Children.Add(new StackPanel { Spacing = 2, Children = { top, bar } });
        }
        return panel;
    }

    private static string FmtParam(float v, bool integral) => integral ? Math.Round(v).ToString("0", NotaNum.Culture) : v.ToString("0.00", NotaNum.Culture);
}
