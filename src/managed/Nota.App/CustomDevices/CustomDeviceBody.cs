// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Devices — the Custom audio effect's card (specs/127 T099): the knobs its script
// declares, in slot order, eleven to a row; a status row when the device is not running (no
// script yet, a script this Nota has not allowed, or stopped by a fault) with what to do; Edit
// in the header opens the device's editor window. The card keeps the shared shell (name ·
// preset menu · "Custom" tag · power) and the 700 × 260 size.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Scripting.Devices;
using static Nota.App.DeviceCardKit;

namespace Nota.App.CustomDevices;

internal sealed class CustomDeviceBody : IDeviceBody
{
    /// <summary>The engine's kind for a Custom audio effect.</summary>
    public const int Kind = CustomDeviceService.AudioKind;

    private const double CellW = 58;

    public double Width => 700;
    public string? Subtitle => "Custom";

    private static CustomDeviceService? Service => App.Services?.GetService<CustomDeviceService>();

    private static Nota.Engine.CustomDevices? Custom => App.Services?.GetService<Nota.Engine.CustomDevices>();

    public Control? HeaderAccessory(DeviceCardContext ctx, int deviceIndex)
    {
        // With Scripting off (Settings › Experimental) the device plays, but is not edited here.
        if (!MainWindow.ScriptingOn) return null;
        var edit = new Button { Content = Loc.T("custom.card.edit"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
        ToolTip.SetTip(edit, Loc.T("custom.card.edit_tip"));
        edit.Click += (_, _) => Open(ctx, deviceIndex, edit);
        return edit;
    }

    private static void Open(DeviceCardContext ctx, int deviceIndex, Control anchor) =>
        Open(ctx.Tracks, Custom, ctx.TrackId, deviceIndex, anchor, ctx.RequestRebuild);

    /// <summary>Open a custom device's editor (the card's Edit, its menu, the palette).</summary>
    public static void Open(TrackCollection? tracks, Nota.Engine.CustomDevices? custom, int trackId, int deviceIndex, Control? anchor, Action applied)
    {
        if (Service is not { } svc || tracks is null || custom is null) return;
        DeviceEditorWindow.Show(svc, custom, tracks, trackId, deviceIndex, anchor is null ? null : TopLevel.GetTopLevel(anchor) as Window, applied);
    }

    public Control Build(DeviceCardContext ctx, int deviceIndex)
    {
        var editEffect = ctx.EditEffect(deviceIndex);
        int track = ctx.TrackId, di = deviceIndex;
        var svc = Service;
        var custom = Custom;
        // A device just added has never had a script: it starts with the starter (US10-1),
        // part of the add rather than an undo step of its own.
        if (svc is not null && custom is not null && IsZero(custom.GetFingerprint(track, di)))
            svc.Apply(track, di, CustomDeviceService.StarterScript, checkpoint: false);
        var defs = svc?.ParamsOf(track, di) ?? [];

        // ---- the status row ------------------------------------------------------------------
        var status = new TextBlock { FontSize = NotaType.RowLabel, Foreground = TextSecondary, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        var turnOn = new Button { Content = Loc.T("custom.card.turn_on"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
        var allow = new Button { Content = Loc.T("custom.card.allow"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
        var edit = new Button { Content = Loc.T("custom.card.edit"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
        Action? refresh = null;
        turnOn.Click += (_, _) => { custom?.ClearFault(track, di); refresh?.Invoke(); };
        allow.Click += (_, _) => { svc?.Allow(track, di); refresh?.Invoke(); };
        edit.Click += (_, _) => Open(ctx, di, edit);
        edit.IsVisible = MainWindow.ScriptingOn;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Children = { edit, allow, turnOn } };
        var statusGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { status, buttons } };
        Grid.SetColumn(buttons, 1);
        var statusRow = Section(new Border { Padding = new Thickness(8, 4), Child = statusGrid });
        statusRow.Margin = new Thickness(0, 0, 0, 6);

        // ---- the knobs -------------------------------------------------------------------------
        var readouts = new List<Action>();
        var knobs = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = CellW };
        foreach (var p in defs)
        {
            int slot = p.Slot;
            var def = p;
            string Text() => CustomDeviceService.Format(def, custom?.GetParamDisplay(track, di, slot) ?? 0);
            var value = new TextBlock { Text = Text(), Foreground = TextPrimary };
            var knob = new Knob(editEffect.Get(slot), 1.0)
            {
                Accent = true, Width = 34, Height = 34,
                Default = editEffect.Default(slot),
                Bipolar = def.Min < 0 && def.Max > 0,
            };
            knob.ValueChanged += v => { editEffect.Set(slot, (float)Math.Clamp(v, 0, 1)); value.Text = Text(); };
            knob.GestureBegin += () => editEffect.Begin(slot);
            knob.GestureEnd += () => editEffect.End(slot);
            MidiLearn.Bind(knob, MidiTarget.DeviceParam(track, di, slot), def.Name);
            if (def.Description.Length > 0) ToolTip.SetTip(knob, def.Description);
            readouts.Add(() =>
            {
                if (!knob.Dragging)
                {
                    double c = editEffect.Get(slot);
                    if (Math.Abs(c - knob.Value) > 1e-4) knob.Value = c;
                }
                value.Text = Text();
            });
            knobs.Children.Add(KnobCell(def.Name, knob, value, CellW));
        }
        Control centre = defs.Count > 0
            ? new ScrollViewer { Content = knobs, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled }
            : new TextBlock
            {
                Text = Loc.T("custom.card.no_params"), FontSize = NotaType.RowLabel, Foreground = TextTertiary,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };

        var root = new DockPanel();
        DockPanel.SetDock(statusRow, Dock.Top);
        root.Children.Add(statusRow);
        root.Children.Add(Section(new Border { Padding = new Thickness(4), Child = centre }));

        string lastFp = custom?.GetFingerprint(track, di) ?? "";
        int tick = 0;
        void Refresh()
        {
            var f = custom?.GetFault(track, di) ?? new CustomFault(CustomFaultState.NoProgram, 0, 0, -1);
            bool needsTrust = svc?.NeedsTrust(track, di) ?? false;
            bool noSource = svc?.SourceOf(track, di) is null;
            (string? text, bool showTurnOn, bool showAllow) = f.State switch
            {
                _ when needsTrust => (Loc.T("custom.card.untrusted"), false, true),
                CustomFaultState.NoProgram when noSource && !IsZero(lastFp) => (Loc.T("custom.card.missing"), false, false),
                CustomFaultState.NoProgram => (Loc.T("custom.card.no_program"), false, false),
                CustomFaultState.Dropout => (Loc.F("custom.card.dropout", BarBeat(f.AtBeat), f.OverrunMs.ToString("0.0", NotaNum.Culture)), true, false),
                CustomFaultState.NonFinite => (Loc.F("custom.card.non_finite", BarBeat(f.AtBeat)), true, false),
                CustomFaultState.Overrun => (Loc.F("custom.card.overrun", BarBeat(f.AtBeat)), true, false),
                CustomFaultState.Untrusted => (Loc.T("custom.card.untrusted"), false, true),
                _ when svc?.DraftOf(track, di) is not null => (Loc.T("custom.card.draft"), false, false),
                _ => (null, false, false),
            };
            statusRow.IsVisible = text is not null;
            status.Text = text ?? "";
            turnOn.IsVisible = showTurnOn;
            allow.IsVisible = showAllow;
            foreach (var r in readouts) r();
        }
        refresh = Refresh;
        ctx.AddDeviceRefresher(() =>
        {
            // Twice a second: the fault, trust and (after an undo elsewhere) the program it asks for.
            if (++tick % 30 != 0) { foreach (var r in readouts) r(); return; }
            if (custom is null) return;
            string fp = custom.GetFingerprint(track, di);
            if (fp != custom.GetFingerprint(track, di, running: true) && svc is not null && svc.Sync() > 0) { }
            if (fp != lastFp) { lastFp = fp; ctx.RequestRebuild(); return; }
            Refresh();
        });
        Refresh();
        return root;
    }

    private static bool IsZero(string fp) => fp.Length == 0 || fp.Trim('0').Length == 0;

    // A beat as bar:beat.tenth in 4/4, the way the transport reads a position.
    private static string BarBeat(double beat)
    {
        if (beat < 0) beat = 0;
        int bar = (int)(beat / 4) + 1;
        double inBar = beat - (bar - 1) * 4 + 1;
        return $"{bar}:{inBar.ToString("0.0", NotaNum.Culture)}";
    }
}
