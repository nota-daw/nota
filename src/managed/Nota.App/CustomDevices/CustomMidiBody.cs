// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Devices — the Custom MIDI effect's card (specs/127 step 5): the knobs its script
// declares, in slot order, five to a row; a status line when the device is not running (no
// script yet, a script this Nota has not allowed, or stopped by a fault) with what to do; Edit
// in the header opens the same editor window as the Custom audio effect, on the MIDI chain.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Scripting.Devices;
using static Nota.App.DeviceCardKit;

namespace Nota.App.CustomDevices;

internal sealed class CustomMidiBody : IMidiDeviceBody
{
    /// <summary>The engine's kind for a Custom MIDI effect.</summary>
    public const int Kind = CustomDeviceService.MidiKind;

    private const int Chain = CustomDeviceService.MidiChain;
    private const double CellW = 58;

    public double Width => 300;

    private static CustomDeviceService? Service => App.Services?.GetService<CustomDeviceService>();

    private static Nota.Engine.CustomDevices? Custom => App.Services?.GetService<Nota.Engine.CustomDevices>();

    public Control? HeaderAccessory(DeviceCardContext ctx, int index)
    {
        if (!MainWindow.ScriptingOn) return null;
        var edit = new Button { Content = Loc.T("custom.card.edit"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
        ToolTip.SetTip(edit, Loc.T("custom.card.edit_tip"));
        edit.Click += (_, _) => Open(ctx, index, edit);
        return edit;
    }

    private static void Open(DeviceCardContext ctx, int index, Control anchor)
    {
        if (Service is not { } svc || Custom is not { } custom || ctx.Tracks is not { } tracks) return;
        DeviceEditorWindow.Show(svc, custom, tracks, ctx.TrackId, index, TopLevel.GetTopLevel(anchor) as Window, ctx.RequestRebuild, Chain);
    }

    public Control Build(DeviceCardContext ctx, int index)
    {
        if (ctx.TargetTrack is not { IsAvailable: true } target) return new StackPanel();
        var devices = target.Devices;
        var automation = target.Automation;
        int track = ctx.TrackId, di = index;
        var svc = Service;
        var custom = Custom;
        // A device just added has never had a script: it starts with the starter, part of the add.
        if (svc is not null && custom is not null && IsZero(custom.GetFingerprint(track, di, chain: Chain)))
            svc.Apply(track, di, CustomDeviceService.MidiStarterScript, checkpoint: false, chain: Chain);
        var defs = svc?.ParamsOf(track, di, Chain) ?? [];

        // ---- the status line ---------------------------------------------------------------------
        var status = new TextBlock { FontSize = NotaType.RowLabel, Foreground = TextSecondary, TextWrapping = Avalonia.Media.TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        var turnOn = new Button { Content = Loc.T("custom.card.turn_on"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
        var allow = new Button { Content = Loc.T("custom.card.allow"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
        Action? refresh = null;
        turnOn.Click += (_, _) => { custom?.ClearFault(track, di, Chain); refresh?.Invoke(); };
        allow.Click += (_, _) => { svc?.Allow(track, di, Chain); refresh?.Invoke(); };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Children = { allow, turnOn } };
        var statusGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { status, buttons }, Margin = new Thickness(0, 0, 0, 6) };
        Grid.SetColumn(buttons, 1);

        // ---- the knobs -----------------------------------------------------------------------------
        var readouts = new List<Action>();
        var knobs = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = CellW };
        foreach (var p in defs)
        {
            int slot = p.Slot;
            var def = p;
            string Text() => CustomDeviceService.Format(def, custom?.GetParamDisplay(track, di, slot, Chain) ?? 0);
            var value = new TextBlock { Text = Text(), Foreground = TextPrimary };
            var knob = new Knob(devices.GetMidiEffectParameter(di, slot), 1.0)
            {
                Accent = true, Width = 34, Height = 34,
                Default = devices.GetMidiEffectParameterDefault(di, slot),
                Bipolar = def.Min < 0 && def.Max > 0,
            };
            knob.ValueChanged += v => { devices.SetMidiEffectParameter(di, slot, (float)Math.Clamp(v, 0, 1)); value.Text = Text(); };
            // The touch makes a drag one undo step and lets automation record it (specs/016).
            knob.GestureBegin += () => automation.BeginWrite(AutomationTarget.MidiEffectParameter, di, slot, "");
            knob.GestureEnd += () => automation.EndWrite(AutomationTarget.MidiEffectParameter, di, slot, "");
            MidiLearn.Bind(knob, MidiTarget.MidiDeviceParam(track, di, slot), def.Name);
            if (def.Description.Length > 0) ToolTip.SetTip(knob, def.Description);
            readouts.Add(() =>
            {
                if (!knob.Dragging)
                {
                    double c = devices.GetMidiEffectParameter(di, slot);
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
                Text = Loc.T("custom.card.no_params"), FontSize = NotaType.RowLabel, Foreground = TextTertiary, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };

        var root = new DockPanel();
        DockPanel.SetDock(statusGrid, Dock.Top);
        root.Children.Add(statusGrid);
        root.Children.Add(centre);

        string lastFp = custom?.GetFingerprint(track, di, chain: Chain) ?? "";
        int tick = 0;
        void Refresh()
        {
            var f = custom?.GetFault(track, di, Chain) ?? new CustomFault(CustomFaultState.NoProgram, 0, 0, -1);
            bool needsTrust = svc?.NeedsTrust(track, di, Chain) ?? false;
            bool noSource = svc?.SourceOf(track, di, Chain) is null;
            (string? text, bool showTurnOn, bool showAllow) = f.State switch
            {
                _ when needsTrust => (Loc.T("custom.card.untrusted"), false, true),
                CustomFaultState.NoProgram when noSource && !IsZero(lastFp) => (Loc.T("custom.card.missing"), false, false),
                CustomFaultState.NoProgram => (Loc.T("custom.card.no_program"), false, false),
                CustomFaultState.Dropout => (Loc.F("custom.card.dropout", BarBeat(f.AtBeat), f.OverrunMs.ToString("0.0", NotaNum.Culture)), true, false),
                CustomFaultState.NonFinite => (Loc.F("custom.card.non_finite", BarBeat(f.AtBeat)), true, false),
                CustomFaultState.Overrun => (Loc.F("custom.card.overrun", BarBeat(f.AtBeat)), true, false),
                CustomFaultState.Untrusted => (Loc.T("custom.card.untrusted"), false, true),
                _ => (null, false, false),
            };
            statusGrid.IsVisible = text is not null;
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
            string fp = custom.GetFingerprint(track, di, chain: Chain);
            if (fp != custom.GetFingerprint(track, di, running: true, chain: Chain)) svc?.Sync();
            if (fp != lastFp) { lastFp = fp; ctx.RequestRebuild(); return; }
            Refresh();
        });
        Refresh();
        return root;
    }

    private static bool IsZero(string fp) => fp.Length == 0 || fp.Trim('0').Length == 0;

    // A beat as bar:beat.tenth in 4/4, the way the transport reads a position.
    internal static string BarBeat(double beat)
    {
        if (beat < 0) beat = 0;
        int bar = (int)(beat / 4) + 1;
        double inBar = beat - (bar - 1) * 4 + 1;
        return $"{bar}:{inBar.ToString("0.0", NotaNum.Culture)}";
    }
}
