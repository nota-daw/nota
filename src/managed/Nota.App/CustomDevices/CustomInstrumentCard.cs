// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Devices — the Custom instrument's card (specs/127 step 6, T122): the knobs its script
// declares, in slot order; a row per sample() the script declares, with its length and Load…
// (a file picker, or an audio file dropped on the row) and Clear; a status line when it is not
// running (no script yet, a script this Nota has not allowed, or stopped by a fault) with what
// to do. The header counts the sounding voices against the script's voices, and Edit opens the
// same editor window as the custom effects, on the track's instrument.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Scripting.Devices;
using static Nota.App.DeviceCardKit;

namespace Nota.App.CustomDevices;

internal sealed class CustomInstrumentCard : IInstrumentCard
{
    private const int Dev = CustomDeviceService.InstrumentDevice;
    private const double CellW = 58;

    public bool BodyOnly => true;
    public double CardWidth => 420;
    public string Subtitle => Loc.T("custom.card.instrument_tag");

    private static CustomDeviceService? Service => App.Services?.GetService<CustomDeviceService>();

    private static Nota.Engine.CustomDevices? Custom => App.Services?.GetService<Nota.Engine.CustomDevices>();

    private int _track;

    public string? VoiceLabel(InstrumentCardEditing edit, int active) =>
        Service?.ProgramOf(_track, Dev) is { Voices: > 0 } p ? $"{active}/{p.Voices}" : null;

    public Control? HeaderAccessory(DeviceCardContext ctx)
    {
        if (!MainWindow.ScriptingOn) return null;
        var edit = new Button { Content = Loc.T("custom.card.edit"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
        ToolTip.SetTip(edit, Loc.T("custom.card.edit_tip"));
        edit.Click += (_, _) =>
        {
            if (Service is not { } svc || Custom is not { } custom || ctx.Tracks is not { } tracks) return;
            DeviceEditorWindow.Show(svc, custom, tracks, ctx.TrackId, Dev, TopLevel.GetTopLevel(edit) as Window, ctx.RequestRebuild);
        };
        return edit;
    }

    public Control Build(DeviceCardContext ctx)
    {
        int track = _track = ctx.TrackId;
        var svc = Service;
        var custom = Custom;
        var edit = ctx.EditInstrument();
        // A new Custom instrument has never had a script: it starts with the starter, part of the add.
        if (svc is not null && custom is not null && IsZero(custom.GetFingerprint(track, Dev)))
            svc.Apply(track, Dev, CustomDeviceService.InstrumentStarterScript, checkpoint: false);
        var program = svc?.ProgramOf(track, Dev);
        var defs = program?.Params ?? [];

        // ---- the status line ---------------------------------------------------------------------
        var status = new TextBlock { FontSize = NotaType.RowLabel, Foreground = TextSecondary, TextWrapping = Avalonia.Media.TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        var turnOn = new Button { Content = Loc.T("custom.card.turn_on"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
        var allow = new Button { Content = Loc.T("custom.card.allow"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
        Action? refresh = null;
        turnOn.Click += (_, _) => { custom?.ClearFault(track, Dev); refresh?.Invoke(); };
        allow.Click += (_, _) => { svc?.Allow(track, Dev); refresh?.Invoke(); };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Children = { allow, turnOn } };
        var statusGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { status, buttons }, Margin = new Thickness(0, 0, 0, 6) };
        Grid.SetColumn(buttons, 1);

        // ---- the knobs -----------------------------------------------------------------------------
        var knobs = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = CellW };
        foreach (var p in defs)
        {
            int slot = p.Slot;
            var def = p;
            string Text() => CustomDeviceService.Format(def, custom?.GetParamDisplay(track, Dev, slot) ?? 0);
            var value = new TextBlock { Text = Text(), Foreground = TextPrimary };
            var knob = new Knob(edit.Get(slot), 1.0)
            {
                Accent = true, Width = 34, Height = 34, Default = edit.Default(slot),
                Bipolar = def.Min < 0 && def.Max > 0,
            };
            knob.ValueChanged += v => { edit.Set(slot, (float)Math.Clamp(v, 0, 1)); value.Text = Text(); };
            // The touch makes a drag one undo step and lets automation record it (specs/016).
            knob.GestureBegin += () => edit.Begin(edit.Id(slot));
            knob.GestureEnd += () => edit.End(edit.Id(slot));
            edit.BindLearn(knob, slot, def.Name);
            if (def.Description.Length > 0) ToolTip.SetTip(knob, def.Description);
            ctx.AddInstFader(slot, knob, value, _ => Text());
            knobs.Children.Add(KnobCell(def.Name, knob, value, CellW));
        }

        // ---- the samples ---------------------------------------------------------------------------
        var samples = new StackPanel { Spacing = 4 };
        var lengths = new List<Action>();
        var names = program?.SampleNames ?? [];
        for (int i = 0; i < names.Count; i++)
        {
            int slot = i;
            var label = new TextBlock { Text = names[i], FontSize = NotaType.RowLabel, Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center, Width = 80, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
            var info = new TextBlock { FontSize = NotaType.RowLabel, Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center };
            var load = new Button { Content = Loc.T("custom.card.sample_load"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
            var clear = new Button { Content = Loc.T("custom.card.sample_clear"), Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };
            ToolTip.SetTip(load, Loc.T("custom.card.sample_load_tip"));
            void Show()
            {
                double? s = svc?.SampleSeconds(track, slot);
                info.Text = s switch
                {
                    null => Loc.T("custom.card.sample_missing"),
                    <= 0 => Loc.T("custom.card.sample_empty"),
                    { } secs => secs.ToString("0.00", NotaNum.Culture) + " s",
                };
                clear.IsVisible = s is > 0;
            }
            void LoadFrom(string path)
            {
                if (svc?.LoadSample(track, slot, path) is { } error) ctx.Status(error);
                Show();
            }
            load.Click += async (_, _) =>
            {
                if (TopLevel.GetTopLevel(load) is not { } top) return;
                var files = await top.PickFilesAsync(new FilePickerOpenOptions
                {
                    Title = Loc.F("custom.card.sample_pick", names[slot]), AllowMultiple = false,
                    FileTypeFilter = [new FilePickerFileType(Loc.T("common.audio")) { Patterns = ["*.wav", "*.flac", "*.mp3", "*.aif", "*.aiff", "*.ogg"] }],
                });
                if (files.Count > 0 && files[0].TryGetLocalPath() is { } p) LoadFrom(p);
            };
            clear.Click += (_, _) => { svc?.ClearSample(track, slot); Show(); };
            var row = new DockPanel { Background = Avalonia.Media.Brushes.Transparent };
            DockPanel.SetDock(label, Dock.Left);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { load, clear } };
            DockPanel.SetDock(actions, Dock.Right);
            row.Children.Add(label);
            row.Children.Add(actions);
            row.Children.Add(info);
            // An audio file from the browser or the desktop dropped on the row loads into its slot.
            DragDrop.SetAllowDrop(row, true);
            DragDrop.AddDragOverHandler(row, (_, e) =>
            {
                if (!BrowserView.IsAcceptableDrag(e)) return;
                e.DragEffects = DragDropEffects.Copy;
                ctx.HideDropGlow();
                e.Handled = true;
            });
            DragDrop.AddDropHandler(row, (_, e) =>
            {
                foreach (var it in BrowserView.DroppedItems(e))
                    if (it.Kind == Nota.Presentation.BrowserItemKind.Sample && it.Path is { Length: > 0 } p) { LoadFrom(p); break; }
                e.Handled = true;
            });
            lengths.Add(Show);
            Show();
            samples.Children.Add(row);
        }

        Control centre = defs.Count > 0
            ? new ScrollViewer { Content = knobs, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled }
            : new TextBlock
            {
                Text = Loc.T("custom.card.no_params_instrument"), FontSize = NotaType.RowLabel, Foreground = TextTertiary, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };

        var root = new DockPanel { Margin = new Thickness(NotaSpace.DeviceInset) };
        DockPanel.SetDock(statusGrid, Dock.Top);
        root.Children.Add(statusGrid);
        if (names.Count > 0)
        {
            var samplesBox = new Border { Margin = new Thickness(0, 6, 0, 0), Child = samples };
            DockPanel.SetDock(samplesBox, Dock.Bottom);
            root.Children.Add(samplesBox);
        }
        root.Children.Add(centre);

        string lastFp = custom?.GetFingerprint(track, Dev) ?? "";
        int tick = 0;
        void Refresh()
        {
            var f = custom?.GetFault(track, Dev) ?? new CustomFault(CustomFaultState.NoProgram, 0, 0, -1);
            bool needsTrust = svc?.NeedsTrust(track, Dev) ?? false;
            bool noSource = svc?.SourceOf(track, Dev) is null;
            (string? text, bool showTurnOn, bool showAllow) = f.State switch
            {
                _ when needsTrust => (Loc.T("custom.card.untrusted_instrument"), false, true),
                CustomFaultState.NoProgram when noSource && !IsZero(lastFp) => (Loc.T("custom.card.missing_instrument"), false, false),
                CustomFaultState.NoProgram => (Loc.T("custom.card.no_program_instrument"), false, false),
                CustomFaultState.Dropout => (Loc.F("custom.card.dropout", CustomMidiBody.BarBeat(f.AtBeat), f.OverrunMs.ToString("0.0", NotaNum.Culture)), true, false),
                CustomFaultState.NonFinite => (Loc.F("custom.card.non_finite", CustomMidiBody.BarBeat(f.AtBeat)), true, false),
                CustomFaultState.Overrun => (Loc.F("custom.card.overrun", CustomMidiBody.BarBeat(f.AtBeat)), true, false),
                CustomFaultState.Untrusted => (Loc.T("custom.card.untrusted_instrument"), false, true),
                _ => (null, false, false),
            };
            statusGrid.IsVisible = text is not null;
            status.Text = text ?? "";
            turnOn.IsVisible = showTurnOn;
            allow.IsVisible = showAllow;
        }
        refresh = Refresh;
        ctx.AddDeviceRefresher(() =>
        {
            // Twice a second: the fault, trust, the samples and (after an undo elsewhere) the
            // program it asks for.
            if (++tick % 30 != 0 || custom is null) return;
            string fp = custom.GetFingerprint(track, Dev);
            if (fp != custom.GetFingerprint(track, Dev, running: true)) svc?.Sync();
            if (fp != lastFp) { lastFp = fp; ctx.RequestRebuild(); return; }
            Refresh();
            foreach (var l in lengths) l();
        });
        Refresh();
        return root;
    }

    private static bool IsZero(string fp) => fp.Length == 0 || fp.Trim('0').Length == 0;
}
