// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The body the custom device cards share (specs/127): the knobs a device's script declares,
// in slot order; a status line when the device is not running (no script yet, a script this
// Nota has not allowed, or stopped by a fault) with what to do. An audio effect sets its parts
// in pressed-in sections and keeps Edit in its status line; a MIDI effect's card is plainer;
// an instrument's adds its sample rows under the knobs.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Patches;
using Nota.Engine;
using static Nota.App.DeviceCardKit;

namespace Nota.App.CustomDevices;

/// <summary>How a card reads and writes its device's parameters (normalized 0–1). Learn binds
/// a knob to MIDI Learn; Fader, when set, keeps a knob current instead of the card.</summary>
internal sealed record CustomParamAccess(
    Func<int, double> Get, Func<int, double> Default, Action<int, float> Set,
    Action<int> Begin, Action<int> End, Action<Knob, int, string> Learn,
    Action<int, Knob, TextBlock, Func<float, string>>? Fader = null);

/// <summary>What an instrument's card adds: rows under the knobs, kept current twice a second.</summary>
internal sealed record CustomCardExtra(Control Bottom, Action Refresh);

internal static class CustomDeviceCard
{
    private const double CellW = 58;

    /// <summary>The card's body for the device at <paramref name="di"/> on <paramref name="chain"/>.</summary>
    /// <summary>The card's width: a card with placed controls is full size whatever the device
    /// kind, or the controls past a narrow card would be cut off.</summary>
    public static double WidthFor(int track, int di, int chain, double narrow) =>
        FreeCard.IsFree(CustomDeviceUi.Editing?.CardJsonOf(track, di, chain)) ? FreeCard.CardWidth : narrow;

    public static Control Build(DeviceCardContext ctx, int di, int chain, CustomParamAccess access, bool sections, Action? edit,
        CustomCardExtra? extra = null)
    {
        var svc = CustomDeviceUi.Editing;
        var custom = CustomDeviceUi.Engine;
        int track = ctx.TrackId;
        // A device just added has never had a script: it starts with the starter, part of the add.
        if (svc is not null && custom is not null && IsZero(custom.GetFingerprint(track, di, chain: chain)))
            svc.Apply(track, di, svc.StarterScript(di, chain), checkpoint: false, chain);
        var defs = svc?.ParamsOf(track, di, chain) ?? [];
        bool instrument = CustomDeviceKinds.KindAt(di, chain) == 2;
        var state = new CardState(ctx, svc, custom, track, di, chain, instrument, extra?.Refresh);
        var statusRow = state.StatusRow(sections, edit);
        var readouts = new List<Action>();
        var cardJson = svc?.CardJsonOf(track, di, chain);
        Control centre = FreeCard.IsFree(cardJson) ? Free(cardJson, defs, access, custom, track, di, chain, readouts)
            : defs.Count > 0 ? Knobs(defs, svc?.CardOf(track, di, chain), access, custom, track, di, chain, readouts) : NoParams(instrument);
        var root = new DockPanel { Margin = new Thickness(instrument ? NotaSpace.DeviceInset : 0) };
        DockPanel.SetDock(statusRow, Dock.Top);
        root.Children.Add(statusRow);
        if (extra is not null)
        {
            DockPanel.SetDock(extra.Bottom, Dock.Bottom);
            root.Children.Add(extra.Bottom);
        }
        root.Children.Add(sections && !FreeCard.IsFree(cardJson) ? Section(new Border { Padding = new Thickness(4), Child = centre }) : centre);
        state.Start(readouts);
        return root;
    }

    private static Control NoParams(bool instrument) => new TextBlock
    {
        Text = instrument ? Loc.T("custom.card.no_params_instrument") : Loc.T("custom.card.no_params"), FontSize = NotaType.RowLabel, Foreground = TextTertiary, TextWrapping = TextWrapping.Wrap,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    private static Control Knobs(IReadOnlyList<CustomParamView> defs, IReadOnlyList<CustomCardSection>? layout, CustomParamAccess access,
        Nota.Engine.CustomDevices? custom, int track, int di, int chain, List<Action> readouts)
    {
        if (layout is null)
        {
            var knobs = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = CellW };
            foreach (var def in defs) knobs.Children.Add(KnobFor(def, access, custom, track, di, chain, readouts));
            return new ScrollViewer { Content = knobs, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        }
        // The card's own sections (T131), side by side; a parameter none names comes after them.
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = NotaSpace.DeviceInset * 2 };
        var placed = new HashSet<string>(StringComparer.Ordinal);
        void Group(string title, IEnumerable<CustomParamView> members)
        {
            var knobs = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = CellW, MaxWidth = CellW * 4 };
            foreach (var def in members) knobs.Children.Add(KnobFor(def, access, custom, track, di, chain, readouts));
            if (knobs.Children.Count == 0 && title.Length == 0) return;
            var label = new TextBlock { Text = title, FontSize = NotaType.RowLabel, Foreground = TextTertiary, Margin = new Thickness(4, 0, 0, 2), IsVisible = title.Length > 0 };
            row.Children.Add(new StackPanel { Children = { label, knobs } });
        }
        foreach (var section in layout)
            Group(section.Title, section.Params.Select(n => defs.FirstOrDefault(d => d.Name == n)).OfType<CustomParamView>().Where(d => placed.Add(d.Name)));
        Group("", defs.Where(d => !placed.Contains(d.Name)));
        return new ScrollViewer { Content = row, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
    }

    // A card drawn in the Card view: every control where it was placed (sections first, under the rest).
    private static Control Free(System.Text.Json.Nodes.JsonNode? card, IReadOnlyList<CustomParamView> defs, CustomParamAccess access,
        Nota.Engine.CustomDevices? custom, int track, int di, int chain, List<Action> readouts)
    {
        var controls = FreeCard.Read(card, defs.Select(d => (d.Name, d.Kind, d.Choices?.Count ?? 0)).ToList());
        var buffer = new float[256];
        var binding = new CardBinding(n => defs.FirstOrDefault(d => d.Name == n), access,
            slot => custom?.GetParamDisplay(track, di, slot, chain) ?? 0,
            tap =>
            {
                int n = custom?.ReadTap(track, di, tap, buffer, chain) ?? 0;
                return n > 0 ? buffer[..n] : null;
            }, readouts);
        var canvas = new Canvas { Width = FreeCard.Width, Height = FreeCard.Height, ClipToBounds = true };
        foreach (var c in controls.OrderBy(c => c.Type == CardControlTypes.Section ? 0 : 1))
        {
            var control = CardControls.Build(c, binding);
            Canvas.SetLeft(control, c.X);
            Canvas.SetTop(control, c.Y);
            canvas.Children.Add(control);
        }
        return canvas;
    }

    private static Control KnobFor(CustomParamView def, CustomParamAccess access, Nota.Engine.CustomDevices? custom,
        int track, int di, int chain, List<Action> readouts)
    {
        int slot = def.Slot;
        string Text() => def.Format(custom?.GetParamDisplay(track, di, slot, chain) ?? 0);
        var value = new TextBlock { Text = Text(), Foreground = TextPrimary };
        var knob = new Knob(access.Get(slot), 1.0)
        {
            Accent = true, Width = 34, Height = 34,
            Default = access.Default(slot),
            Bipolar = def.Min < 0 && def.Max > 0,
        };
        knob.ValueChanged += v => { access.Set(slot, (float)Math.Clamp(v, 0, 1)); value.Text = Text(); };
        // The touch makes a drag one undo step and lets automation record it (specs/016).
        knob.GestureBegin += () => access.Begin(slot);
        knob.GestureEnd += () => access.End(slot);
        access.Learn(knob, slot, def.Name);
        if (def.Description.Length > 0) ToolTip.SetTip(knob, def.Description);
        if (access.Fader is { } fader) fader(slot, knob, value, _ => Text());
        else readouts.Add(() =>
        {
            if (!knob.Dragging && Math.Abs(access.Get(slot) - knob.Value) > 1e-4) knob.Value = access.Get(slot);
            value.Text = Text();
        });
        return KnobCell(def.Name, knob, value, CellW);
    }

    internal static bool IsZero(string fp) => fp.Length == 0 || fp.Trim('0').Length == 0;

    // A beat as bar:beat.tenth in 4/4, the way the transport reads a position.
    internal static string BarBeat(double beat)
    {
        if (beat < 0) beat = 0;
        int bar = (int)(beat / 4) + 1;
        double inBar = beat - (bar - 1) * 4 + 1;
        return $"{bar}:{inBar.ToString("0.0", NotaNum.Culture)}";
    }

    // The status line and what keeps the card current: the fault, trust, and (after an undo
    // elsewhere) the program the device's state asks for.
    private sealed class CardState(DeviceCardContext ctx, ICustomDeviceEditing? svc, Nota.Engine.CustomDevices? custom,
        int track, int di, int chain, bool instrument, Action? slow)
    {
        private readonly TextBlock _status = new() { FontSize = NotaType.RowLabel, Foreground = TextSecondary, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _turnOn = Ghost(Loc.T("custom.card.turn_on"));
        private readonly Button _allow = Ghost(Loc.T("custom.card.allow"));
        private Control _row = null!;
        private string _lastFp = "";
        private List<Action> _readouts = [];

        private static Button Ghost(string text) =>
            new() { Content = text, Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };

        public Control StatusRow(bool sections, Action? edit)
        {
            _turnOn.Click += (_, _) => { custom?.ClearFault(track, di, chain); Refresh(); };
            _allow.Click += (_, _) => { svc?.Allow(track, di, chain); Refresh(); };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            if (edit is not null)
            {
                var e = Ghost(Loc.T("custom.card.edit"));
                e.Click += (_, _) => edit();
                buttons.Children.Add(e);
            }
            buttons.Children.Add(_allow);
            buttons.Children.Add(_turnOn);
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { _status, buttons } };
            Grid.SetColumn(buttons, 1);
            _row = sections ? Section(new Border { Padding = new Thickness(8, 4), Child = grid }) : grid;
            _row.Margin = new Thickness(0, 0, 0, 6);
            return _row;
        }

        public void Start(List<Action> readouts)
        {
            _readouts = readouts;
            _lastFp = custom?.GetFingerprint(track, di, chain: chain) ?? "";
            int tick = 0;
            ctx.AddDeviceRefresher(() =>
            {
                // Twice a second the status; the knobs every frame.
                if (++tick % 30 == 0) Poll();
                else foreach (var r in _readouts) r();
            });
            Refresh();
        }

        private void Poll()
        {
            if (custom is null) return;
            string fp = custom.GetFingerprint(track, di, chain: chain);
            if (fp != custom.GetFingerprint(track, di, running: true, chain: chain)) svc?.Sync();
            if (fp != _lastFp) { _lastFp = fp; ctx.RequestRebuild(); return; }
            Refresh();
            slow?.Invoke();
        }

        // An instrument's status says "instrument" where an effect's says "effect".
        private string Untrusted => instrument ? Loc.T("custom.card.untrusted_instrument") : Loc.T("custom.card.untrusted");
        private string Missing => instrument ? Loc.T("custom.card.missing_instrument") : Loc.T("custom.card.missing");
        private string NoProgram => instrument ? Loc.T("custom.card.no_program_instrument") : Loc.T("custom.card.no_program");

        private void Refresh()
        {
            var f = custom?.GetFault(track, di, chain) ?? new CustomFault(CustomFaultState.NoProgram, 0, 0, -1);
            (string? text, bool showTurnOn, bool showAllow) = Describe(f);
            _row.IsVisible = text is not null;
            _status.Text = text ?? "";
            _turnOn.IsVisible = showTurnOn;
            _allow.IsVisible = showAllow;
            foreach (var r in _readouts) r();
        }

        private (string? Text, bool TurnOn, bool Allow) Describe(CustomFault f)
        {
            if (svc?.NeedsTrust(track, di, chain) == true) return (Untrusted, false, true);
            bool missing = svc?.SourceOf(track, di, chain) is null && !IsZero(_lastFp);
            return f.State switch
            {
                CustomFaultState.NoProgram when missing => (Missing, false, false),
                CustomFaultState.NoProgram => (NoProgram, false, false),
                CustomFaultState.Dropout => (Loc.F("custom.card.dropout", BarBeat(f.AtBeat), f.OverrunMs.ToString("0.0", NotaNum.Culture)), true, false),
                CustomFaultState.NonFinite => (Loc.F("custom.card.non_finite", BarBeat(f.AtBeat)), true, false),
                CustomFaultState.Overrun => (Loc.F("custom.card.overrun", BarBeat(f.AtBeat)), true, false),
                CustomFaultState.Untrusted => (Untrusted, false, true),
                _ when svc?.DraftOf(track, di, chain) is not null => (Loc.T("custom.card.draft"), false, false),
                _ => (null, false, false),
            };
        }
    }
}
