// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — reusable parameter-fader fragments shared by the device-body
// strategies: the generic param-bar grid, a single automatable param knob, and the
// sidechain source/tap/gain/mix panel. All are state-free builders that take a
// DeviceCardContext; the param knob registers its live-follow into the context.

using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using static Nota.App.DeviceCardKit;
using SidechainKey = Nota.Engine.SidechainKey;

namespace Nota.App;

internal static class DeviceParamControls
{
    internal static string Fmt(float v) => Math.Abs(v) >= 100 ? v.ToString("0", NotaNum.Culture) : v.ToString("0.0", NotaNum.Culture);

    internal static Control ParamBars(DeviceCardContext ctx, int index)
    {
        var edit = ctx.EditEffect(index);
        int pc = edit.ParameterCount;
        const DeviceParamFlags excluded = DeviceParamFlags.EditorView | DeviceParamFlags.Config;
        var body = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        for (int p = 0; p < pc; p++)
            if ((edit.Flags(p) & excluded) == 0)
                body.Children.Add(ParamRow(ctx, edit, p));
        return body;
    }

    private static Control ParamRow(DeviceCardContext ctx, EffectCardEditing edit, int param)
    {
        string name = edit.Name(param);
        float min = edit.Minimum(param), max = edit.Maximum(param);
        float val = edit.Get(param);
        double span = Math.Max(1e-6, max - min);

        var value = new TextBlock { Text = Fmt(val), FontSize = 8, Foreground = TextPrimary };
        value.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        var knob = new Knob((val - min) / span, 1.0) { Accent = true, Default = (edit.Default(param) - min) / span };
        knob.Format = frac => Fmt((float)(min + frac * span));
        knob.ValueChanged += frac =>
        {
            double v = min + frac * span;
            edit.Set(param, (float)v);
            value.Text = Fmt((float)v);
        };
        // M9-C: record built-in device-param moves while playing.
        knob.GestureBegin += () => edit.Begin(param);
        knob.GestureEnd   += () => edit.End(param);
        edit.Learn(knob, param, name);
        // Follow automation / external changes live on the UI tick (skip during a drag).
        ctx.AddDeviceRefresher(() =>
        {
            if (knob.Dragging) return;
            float cur = edit.Get(param);
            double frac = (cur - min) / span;
            if (Math.Abs(frac - knob.Value) > 1e-3) { knob.Value = frac; value.Text = Fmt(cur); }
        });
        return KnobCell(name, knob, value);
    }

    /// <summary>Keys a plug-in from a track or one of its parts as one undo step, keeping its tap point, gain and
    /// mix (#551). Returns 0, or -2 when no route is free.</summary>
    internal static int SetSidechainSource(DeviceCardContext ctx, int index, int source, int part)
        => ctx.TargetTrack is { } track && track.TryGetRoutingSidechain(-1, -1, 1, index, out var settings)
            ? track.SetRoutingSidechain(-1, -1, 1, index, settings with { Source = source, Part = part })
            : ctx.Devices?.SetAudioEffectSidechainKey(index, source, part) ?? -1;

    /// <summary>Sidechain controls: source track picker + tap point (pre/post FX), detector
    /// gain and dry/wet mix (Phase B–D). "None" = the device's own input.</summary>
    internal static Control SidechainSelector(DeviceCardContext ctx, int index)
    {
        if (ctx.Tracks is not { } tracks || ctx.Devices is not { } devices) return new Border();
        int track = ctx.TrackId;
        int di = index;
        var label = new TextBlock { Text = "Sidechain", FontSize = 9, FontWeight = FontWeight.Medium, Foreground = TextTertiary };

        // Source: "None" first, then every track except this one, each with its pads / chains /
        // voices (specs/050).
        var picker = new SidechainSourcePicker(tracks, track,
            () => devices.GetAudioEffectSidechainKey(di) ?? SidechainKey.None,
            (src, part) => SetSidechainSource(ctx, di, src, part), "None");
        var combo = picker.Combo;
        combo.HorizontalAlignment = HorizontalAlignment.Stretch;
        combo.FontSize = 9;
        picker.Picked += _ => ctx.NotifyChanged();
        ctx.AddDeviceRefresher(picker.Sync);   // follow MCP / project edits, and pads coming and going

        // Tap point: a small two-state toggle (Post FX ⇄ Pre FX).
        var tapText = new TextBlock { FontSize = 9, Foreground = TextSecondary, HorizontalAlignment = HorizontalAlignment.Center };
        void SyncTap() => tapText.Text = devices.GetAudioEffectSidechainTapPre(di) ? "Pre FX" : "Post FX";
        SyncTap();
        var tap = new Border
        {
            Background = Card2, BorderBrush = BorderStrong, BorderThickness = new Thickness(1),
            CornerRadius = NotaRadius.Group, Padding = new Thickness(6, 3), Cursor = new Cursor(StandardCursorType.Hand),
            HorizontalAlignment = HorizontalAlignment.Stretch, Child = tapText,
        };
        tap.PointerPressed += (_, _) =>
        {
            devices.SetAudioEffectSidechainTapPre(di, !devices.GetAudioEffectSidechainTapPre(di));
            SyncTap();
        };

        // Gain (−24..+24 dB) and Mix (0..100%) sliders.
        var gain = ScFaderRow("Gain", (devices.GetAudioEffectSidechainGain(di) + 24f) / 48f,
            g => $"{g * 48f - 24f:+0.0;−0.0;0.0}\u2009dB",
            g => devices.SetAudioEffectSidechainGain(di, (float)(g * 48.0 - 24.0)));
        var mix = ScFaderRow("Mix", devices.GetAudioEffectSidechainMix(di),
            m => $"{m * 100f:0}\u2009%",
            m => devices.SetAudioEffectSidechainMix(di, (float)m));

        return new StackPanel { Spacing = 5, Children = { label, combo, tap, gain, mix } };
    }

    // A labeled rotary knob for a raw 0..1 sidechain control.
    private static Control ScFaderRow(string name, double norm, Func<double, string> fmt, Action<double> apply)
    {
        var value = new TextBlock { Text = fmt(norm), FontSize = 8, Foreground = TextPrimary };
        value.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        var knob = new Knob(Math.Clamp(norm, 0, 1), 1.0) { Accent = true };
        knob.Format = fmt;
        knob.ValueChanged += frac => { apply(frac); value.Text = fmt(frac); };
        return KnobCell(name, knob, value);
    }
}
