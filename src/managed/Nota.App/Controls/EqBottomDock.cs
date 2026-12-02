// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Shared Ableton EQ Eight-style 2-row bottom dock under the EQ response graph:
//   Row 1 (22 px): 8 band selector slots with mini filter glyph, frequency, channel tag,
//                  on/off double-click, Shift/Ctrl multi-select, and dynamic GR bar;
//   Row 2 (26 px): 10 vector filter-shape glyph buttons (Glyph.FilterShapes), Slope menu pill,
//                  Channel selector pill (St/M/S/L/R), Headphones Solo button, Note button,
//                  and selected band compact readout.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal sealed class EqBottomDock
{
    public Control Control { get; }
    private readonly List<Action> _syncs = new();

    public EqBottomDock(
        IAudioEngine engine,
        int track,
        int device,
        Func<int> getSelected,
        Func<int, bool> isMultiSelected,
        Action<int, bool> selectBand, // (band, toggleMulti)
        Func<int, int> paramOn,
        Func<int, int> paramType,
        Func<int, int> paramFreq,
        Func<int, int> paramGain,
        Func<int, int> paramQ,
        Func<int, int> paramSlope,
        Func<int, int> paramChannel,
        int soloParam,
        Func<bool>? isDynamicDevice,
        Func<int, float>? dynGrFraction,
        Func<int, IBrush>? dynDirInk,
        bool textOk,
        Func<int, string>? getNoteText,
        Action<int, Control>? openNotePopup,
        Action refreshAll,
        Action<int, int>? onTypeApplied = null)
    {
        float P(int p) => p >= 0 && p < engine.DeviceParamCount(track, device)
            ? engine.DeviceGetParam(track, device, p) : 0f;
        void Begin(int p) { if (p >= 0) engine.BeginAutomationWrite(track, AutomationTarget.DeviceParam, device, p, ""); }
        void End(int p) { if (p >= 0) engine.EndAutomationWrite(track, AutomationTarget.DeviceParam, device, p, ""); }
        void SetP(int p, float v)
        {
            if (p < 0 || p >= engine.DeviceParamCount(track, device)) return;
            float clamped = Math.Clamp(v, engine.DeviceParamMin(track, device, p), engine.DeviceParamMax(track, device, p));
            Begin(p);
            engine.DeviceSetParam(track, device, p, clamped);
            End(p);
        }
        void Learn(Control c, int p)
        {
            if (p >= 0 && p < engine.DeviceParamCount(track, device))
                MidiLearn.Bind(c, MidiTarget.DeviceParam(track, device, p), engine.DeviceParamName(track, device, p));
        }

        static TextBlock Mono(string t, double fs, IBrush c)
        {
            var tb = new TextBlock { Text = t, FontSize = fs, Foreground = c, VerticalAlignment = VerticalAlignment.Center };
            tb.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
            return tb;
        }
        static T Col<T>(T c, int col) where T : Control { Grid.SetColumn(c, col); return c; }

        // ---- Row 1: 8 Ableton-style band selector cards ----
        var bandGrid = new UniformGrid { Rows = 1, Height = 22, Margin = new Thickness(3, 1, 3, 1) };
        for (int b = 0; b < EqMath.Bands; b++)
        {
            int bb = b;
            var num = Mono((b + 1).ToString(), 8, TextSecondary);
            num.FontWeight = FontWeight.Bold;
            var glyphPath = new Path
            {
                Width = 14, Height = 8, Stretch = Stretch.Uniform,
                StrokeThickness = 1.3, VerticalAlignment = VerticalAlignment.Center,
            };
            var hz = Mono("", 7, TextPrimary);
            hz.HorizontalAlignment = HorizontalAlignment.Right;
            var chTag = Mono("", 7, TextTertiary);
            chTag.Margin = new Thickness(2, 0, 0, 0);
            var grBar = new Border { Height = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };

            var inner = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), ColumnSpacing = 3, Margin = new Thickness(4, 0) };
            inner.Children.Add(num);
            inner.Children.Add(Col(glyphPath, 1));
            inner.Children.Add(Col(hz, 2));
            inner.Children.Add(Col(chTag, 3));

            var cell = new Border
            {
                Height = 19, Margin = new Thickness(1, 0), CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
                ClipToBounds = true, Cursor = new Cursor(StandardCursorType.Hand),
                Child = isDynamicDevice is not null ? new Grid { Children = { inner, grBar } } : inner,
            };
            ToolTip.SetTip(cell, isDynamicDevice is not null
                ? Loc.F("device.dynamic_eq.band_click_to_edit_it", b + 1)
                : Loc.F("device.eq.band_click_to_edit_it", b + 1));
            Learn(cell, paramOn(bb));

            cell.PointerPressed += (_, e) =>
            {
                var props = e.GetCurrentPoint(cell).Properties;
                if (!props.IsLeftButtonPressed) return;
                bool multi = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0;
                if (e.ClickCount == 2)
                {
                    SetP(paramOn(bb), P(paramOn(bb)) > 0.5f ? 0f : 1f);
                }
                selectBand(bb, multi);
                refreshAll();
                e.Handled = true;
            };

            _syncs.Add(() =>
            {
                bool on = P(paramOn(bb)) > 0.5f;
                int sel = getSelected();
                bool isSel = bb == sel;
                bool isMulti = !isSel && isMultiSelected(bb);
                int ty = Math.Clamp((int)Math.Round(P(paramType(bb))), 0, EqMath.NumTypes - 1);
                int ch = Math.Clamp((int)Math.Round(P(paramChannel(bb))), 0, EqMath.NumChannels - 1);

                glyphPath.Data = Glyph.FilterShapes[ty];
                glyphPath.Stroke = !on ? TextDisabled : isSel ? AccentBright : TextSecondary;
                num.Foreground = !on ? TextDisabled : isSel ? AccentBright : isMulti ? NotaPalette.VizInk : TextSecondary;
                hz.Text = EqMath.HzShort(P(paramFreq(bb)));
                hz.Foreground = on ? (isSel ? NotaPalette.TextStrong : TextPrimary) : TextDisabled;
                chTag.Text = EqMath.ChannelBadge(ch);
                chTag.IsVisible = ch != EqMath.St;
                chTag.Foreground = on ? (EqMath.ChannelInk(ch, isSel) ?? TextSecondary) : TextDisabled;

                cell.Background = isSel ? Raised : isMulti ? Card2 : Sunken;
                cell.BorderBrush = isSel ? Brass : isMulti ? BorderStrong : Brushes.Transparent;

                if (isDynamicDevice is not null && dynGrFraction is not null && dynDirInk is not null)
                {
                    double frac = dynGrFraction(bb);
                    grBar.Width = frac * Math.Max(0, cell.Bounds.Width - 2);
                    grBar.Background = dynDirInk(bb);
                }
            });
            bandGrid.Children.Add(cell);
        }

        // ---- Row 2: 10 Vector Shape Glyphs + Slope + Channel + Solo + Note ----
        string[] shapeTips =
        {
            Loc.T("device.eq.shape.0"), Loc.T("device.eq.shape.1"), Loc.T("device.eq.shape.2"),
            Loc.T("device.eq.shape.3"), Loc.T("device.eq.shape.4"), Loc.T("device.eq.shape.5"),
            Loc.T("device.eq.shape.6"), Loc.T("device.eq.shape.7"), Loc.T("device.eq.shape.8"),
            Loc.T("device.eq.shape.9"),
        };
        var shapeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        for (int t = 0; t < EqMath.NumTypes; t++)
        {
            int tt = t;
            var icon = new Path
            {
                Data = Glyph.FilterShapes[tt], Width = 18, Height = 10, Stretch = Stretch.Uniform,
                StrokeThickness = 1.4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            var btn = new Border
            {
                Width = 21, Height = 20, CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
                Cursor = new Cursor(StandardCursorType.Hand), Child = icon,
            };
            ToolTip.SetTip(btn, shapeTips[tt]);
            btn.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(btn).Properties.IsLeftButtonPressed) return;
                int selBand = getSelected();
                if (onTypeApplied is not null) onTypeApplied(selBand, tt);
                else SetP(paramType(selBand), tt);
                refreshAll();
                e.Handled = true;
            };
            _syncs.Add(() =>
            {
                int sel = getSelected();
                int curTy = Math.Clamp((int)Math.Round(P(paramType(sel))), 0, EqMath.NumTypes - 1);
                bool active = curTy == tt;
                bool bandOn = P(paramOn(sel)) > 0.5f;
                btn.Background = active ? NotaPalette.AccentSubtle : Sunken;
                btn.BorderBrush = active ? Brass : BorderDef;
                icon.Stroke = active ? AccentBright : bandOn ? TextSecondary : TextDisabled;
            });
            shapeRow.Children.Add(btn);
        }

        // Slope pill + Flyout (6..96 dB/oct + Brickwall)
        var slopeTxt = Mono("", 8, TextPrimary);
        var slopeChev = new Glyph(GlyphKind.ChevronDown, 6);
        var slopeBtn = new Border
        {
            Height = 20, MinWidth = 48, Padding = new Thickness(6, 0), CornerRadius = NotaRadius.Cell,
            BorderThickness = new Thickness(1), Background = Sunken, BorderBrush = BorderDef,
            Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, Children = { slopeTxt, slopeChev } },
        };
        ToolTip.SetTip(slopeBtn, Loc.T("device.eq.slope_all_octaves"));
        slopeBtn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(slopeBtn).Properties.IsLeftButtonPressed) return;
            int b = getSelected();
            int curTy = Math.Clamp((int)Math.Round(P(paramType(b))), 0, EqMath.NumTypes - 1);
            if (!EqMath.HasSlope(curTy)) return;
            int curSl = (int)Math.Round(P(paramSlope(b)));
            var fly = new MenuFlyout();
            foreach (int sl in EqMath.SlopeOrder)
            {
                int sCopy = sl;
                var mi = new MenuItem { Header = EqMath.SlopeLabel(sCopy), ToggleType = MenuItemToggleType.Radio, IsChecked = sCopy == curSl };
                mi.Click += (_, _) => { SetP(paramSlope(b), sCopy); refreshAll(); };
                fly.Items.Add(mi);
            }
            fly.ShowAt(slopeBtn);
            e.Handled = true;
        };

        // Channel pill + Flyout (St / Mid / Side / Left / Right)
        var chanTxt = Mono("", 8, TextPrimary);
        var chanBtn = new Border
        {
            Height = 20, MinWidth = 28, Padding = new Thickness(6, 0), CornerRadius = NotaRadius.Cell,
            BorderThickness = new Thickness(1), Background = Sunken, BorderBrush = BorderDef,
            Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center,
            Child = chanTxt,
        };
        ToolTip.SetTip(chanBtn, Loc.T("device.eq.channel_st_both_channels_mid"));
        chanBtn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(chanBtn).Properties.IsLeftButtonPressed) return;
            int b = getSelected();
            int curCh = Math.Clamp((int)Math.Round(P(paramChannel(b))), 0, EqMath.NumChannels - 1);
            var fly = new MenuFlyout();
            for (int c = 0; c < EqMath.NumChannels; c++)
            {
                int cCopy = c;
                var mi = new MenuItem { Header = EqMath.ChannelName(cCopy), ToggleType = MenuItemToggleType.Radio, IsChecked = cCopy == curCh };
                mi.Click += (_, _) => { SetP(paramChannel(b), cCopy); refreshAll(); };
                fly.Items.Add(mi);
            }
            fly.ShowAt(chanBtn);
            e.Handled = true;
        };

        // Solo headphones toggle (Audition selected band)
        var soloIcon = new Glyph(GlyphKind.Headphones, 11);
        var soloBtn = new Border
        {
            Width = 22, Height = 20, CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
            Background = Sunken, BorderBrush = BorderDef, Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center, Child = soloIcon,
        };
        ToolTip.SetTip(soloBtn, isDynamicDevice is not null
            ? Loc.T("device.dynamic_eq.solo_hear_this_band_alone")
            : Loc.T("device.eq.solo_band_audition"));
        Learn(soloBtn, soloParam);
        soloBtn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(soloBtn).Properties.IsLeftButtonPressed) return;
            int sel = getSelected();
            int cur = (int)Math.Round(P(soloParam));
            SetP(soloParam, cur == sel + 1 ? 0f : sel + 1f);
            refreshAll();
            e.Handled = true;
        };

        // Note toggle button (opens UTF-8 band label & note popup)
        var noteIcon = new Glyph(GlyphKind.Note, 11);
        var noteBtn = new Border
        {
            Width = 22, Height = 20, CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
            Background = Sunken, BorderBrush = BorderDef, Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center, IsVisible = textOk, Child = noteIcon,
        };
        ToolTip.SetTip(noteBtn, Loc.T("device.eq.note_a_longer_note_on"));
        noteBtn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(noteBtn).Properties.IsLeftButtonPressed) return;
            openNotePopup?.Invoke(getSelected(), noteBtn);
            e.Handled = true;
        };

        // Right-aligned live readout of selected band
        var infoReadout = Mono("", 8, TextSecondary);
        infoReadout.HorizontalAlignment = HorizontalAlignment.Right;
        infoReadout.Margin = new Thickness(6, 0, 2, 0);

        _syncs.Add(() =>
        {
            int b = getSelected();
            int ty = Math.Clamp((int)Math.Round(P(paramType(b))), 0, EqMath.NumTypes - 1);
            int sl = Math.Clamp((int)Math.Round(P(paramSlope(b))), 0, 8);
            int ch = Math.Clamp((int)Math.Round(P(paramChannel(b))), 0, EqMath.NumChannels - 1);
            bool hasSl = EqMath.HasSlope(ty);

            slopeTxt.Text = hasSl ? EqMath.SlopeLabel(sl) : "—";
            slopeTxt.Foreground = hasSl ? TextPrimary : TextDisabled;
            slopeChev.Foreground = hasSl ? TextSecondary : TextDisabled;
            Inactive.Set(slopeBtn, !hasSl);

            chanTxt.Text = EqMath.ChannelSeg(ch);
            chanTxt.Foreground = ch == EqMath.St ? TextPrimary : (EqMath.ChannelInk(ch, bright: true) ?? TextPrimary);

            int curSolo = (int)Math.Round(P(soloParam));
            bool soloActive = curSolo == b + 1;
            soloBtn.Background = soloActive ? NotaPalette.AccentSubtle : Sunken;
            soloBtn.BorderBrush = soloActive ? Brass : BorderDef;
            soloIcon.Foreground = soloActive ? AccentBright : (curSolo > 0 ? TextTertiary : TextSecondary);

            if (textOk && getNoteText is not null)
            {
                bool hasNote = getNoteText(b).Length > 0;
                noteBtn.BorderBrush = hasNote ? Brass : BorderDef;
                noteIcon.Foreground = hasNote ? AccentBright : TextSecondary;
            }

            double f = P(paramFreq(b)), g = P(paramGain(b)), q = P(paramQ(b));
            infoReadout.Text = EqMath.HasGain(ty)
                ? NotaNum.F($"{EqMath.Hz(f)} · {EqMath.Db(g)}\u2009dB · Q\u2009{q:0.00}")
                : EqMath.HasQ(ty)
                    ? NotaNum.F($"{EqMath.Hz(f)} · Q\u2009{q:0.00}")
                    : EqMath.Hz(f);
        });

        var row2Right = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            Children = { slopeBtn, chanBtn, soloBtn, noteBtn },
        };
        DockPanel.SetDock(row2Right, Dock.Left);
        DockPanel.SetDock(shapeRow, Dock.Left);
        var row2 = new DockPanel
        {
            Height = 25, Margin = new Thickness(4, 1, 4, 2), LastChildFill = true,
            Children = { shapeRow, row2Right, infoReadout },
        };

        var rootStack = new StackPanel { Spacing = 0, Children = { bandGrid, row2 } };
        var dockBorder = new Border
        {
            Height = 50, BorderBrush = BorderDef, BorderThickness = new Thickness(0, 1, 0, 0),
            Background = NotaPalette.BgSunken, Child = rootStack,
        };
        DockPanel.SetDock(dockBorder, Dock.Bottom);
        Control = dockBorder;
    }

    public void Sync()
    {
        for (int i = 0; i < _syncs.Count; i++) _syncs[i]();
    }
}

/// <summary>Shared floating note flyout and top-left graph overlay bar reused by EQ-8 and Dynamic EQ-8.</summary>
internal static class EqBodyChrome
{
    public static void FlattenLabel(TextBox box) => box.TextChanged += (_, _) =>
    {
        var t = box.Text;
        if (t is null || t.IndexOfAny(['\r', '\n', '\t']) < 0) return;
        int caret = box.CaretIndex;
        var flat = t.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        box.Text = flat;
        box.CaretIndex = Math.Clamp(caret - (t.Length - flat.Length), 0, flat.Length);
    };

    public static void OpenNoteFlyout(
        IAudioEngine engine,
        int track,
        int device,
        int band,
        int typeOfBand,
        Control anchor,
        bool atPointer,
        Action onSaved)
    {
        string initLabel = engine.EqBandText(track, device, band, 0);
        string initNote = engine.EqBandText(track, device, band, 1);
        var labelBox = new TextBox
        {
            Text = initLabel, MaxLength = 24, AcceptsReturn = true, FontSize = 11,
            PlaceholderText = Loc.T("device.eq.label_watermark"),
        };
        FlattenLabel(labelBox);
        var noteBox = new TextBox
        {
            Text = initNote, MaxLength = 2000, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            FontSize = 11, Height = 96, PlaceholderText = Loc.T("device.eq.what_this_band_is_for"),
        };
        var head = new TextBlock
        {
            Text = Loc.F("device.eq.band_heading", band + 1) + NotaNum.F($" · {EqMath.TypeName(typeOfBand)}"),
            FontSize = NotaType.KnobLabel, FontWeight = FontWeight.Medium, Foreground = TextTertiary,
        };
        var hint = new TextBlock
        {
            Text = (OperatingSystem.IsMacOS() ? "⌘" : Loc.T("device.eq.ctrl_plus")) + Loc.T("device.eq.enter_or_esc_to_close"),
            FontSize = 9, Foreground = TextTertiary,
        };
        var fly = new Flyout
        {
            Content = new StackPanel { Width = 230, Spacing = 5, Children = { head, labelBox, noteBox, hint } },
            Placement = atPointer ? PlacementMode.RightEdgeAlignedTop : PlacementMode.BottomEdgeAlignedLeft,
        };
        void Key(object? _, KeyEventArgs ke)
        {
            bool cmd = (ke.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
            if (ke.Key == Avalonia.Input.Key.Escape || (ke.Key == Avalonia.Input.Key.Enter && (cmd || ke.Source == labelBox)))
            { fly.Hide(); ke.Handled = true; }
        }
        labelBox.AddHandler(InputElement.KeyDownEvent, Key, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        noteBox.AddHandler(InputElement.KeyDownEvent, Key, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        fly.Closed += (_, _) =>
        {
            engine.EqSetBandText(track, device, band, labelBox.Text ?? "", noteBox.Text ?? "");
            onSaved();
        };
        fly.ShowAt(anchor);
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var f = initLabel.Length == 0 ? labelBox : noteBox;
            f.Focus();
            f.CaretIndex = f.Text?.Length ?? 0;
        }, Avalonia.Threading.DispatcherPriority.Input);
    }

    public static (Control Bar, Action Sync) BuildTopOverlayBar(
        IAudioEngine engine,
        int track,
        int device,
        Control curve,
        Action<Rect> setReserved,
        int anaP,
        int anaRangeP,
        int anaPeakP,
        int anaTiltP,
        int anaSpeedP, // -1 if none
        int anaFreezeP,
        int collisionP,
        int graphRangeP,
        int pianoP,
        int labelsP,
        bool textOk,
        Action refreshAll,
        Action? onSidechainChanged = null)
    {
        float P(int p) => p >= 0 && p < engine.DeviceParamCount(track, device)
            ? engine.DeviceGetParam(track, device, p) : 0f;
        void SetP(int p, float v)
        {
            if (p < 0 || p >= engine.DeviceParamCount(track, device)) return;
            float c = Math.Clamp(v, engine.DeviceParamMin(track, device, p), engine.DeviceParamMax(track, device, p));
            engine.BeginAutomationWrite(track, AutomationTarget.DeviceParam, device, p, "");
            engine.DeviceSetParam(track, device, p, c);
            engine.EndAutomationWrite(track, AutomationTarget.DeviceParam, device, p, "");
            refreshAll();
        }
        void Learn(Control c, int p)
        {
            if (p >= 0 && p < engine.DeviceParamCount(track, device))
                MidiLearn.Bind(c, MidiTarget.DeviceParam(track, device, p), engine.DeviceParamName(track, device, p));
        }
        static TextBlock Mono(string t, double fs, IBrush ink)
        {
            var tb = new TextBlock { Text = t, FontSize = fs, Foreground = ink, VerticalAlignment = VerticalAlignment.Center };
            tb.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
            return tb;
        }

        var syncs = new List<Action>();

        var anaSeg = Segments(EqMath.AnalyzerSegments(), () => Math.Clamp((int)Math.Round(P(anaP)), 0, 2),
            i => SetP(anaP, i), out var anaSync, padX: 4);
        Learn(anaSeg, anaP);
        ToolTip.SetTip(anaSeg, Loc.T("device.eq.analyzer_pre_the_input_spectrum"));
        syncs.Add(anaSync);

        // Freeze spectrum button
        var freezeIcon = new Glyph(GlyphKind.Freeze, 10);
        var freezeBtn = new Border
        {
            Width = 18, Height = 16, CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand), Child = freezeIcon,
        };
        Learn(freezeBtn, anaFreezeP);
        ToolTip.SetTip(freezeBtn, Loc.T("device.eq.freeze_tip"));
        freezeBtn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(freezeBtn).Properties.IsLeftButtonPressed) return;
            SetP(anaFreezeP, P(anaFreezeP) >= 0.5f ? 0 : 1);
            e.Handled = true;
        };
        syncs.Add(() =>
        {
            bool on = P(anaFreezeP) >= 0.5f;
            freezeBtn.Background = on ? NotaPalette.AccentSubtle : Sunken;
            freezeBtn.BorderBrush = on ? Brass : BorderDef;
            freezeIcon.Foreground = on ? AccentBright : TextSecondary;
        });

        // Graph scale zoom pill (±3 .. ±30 dB)
        var zoomTxt = Mono("", 8, TextPrimary);
        var zoomBtn = new Border
        {
            Height = 16, Padding = new Thickness(5, 0), CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
            Background = Sunken, BorderBrush = BorderDef, Cursor = new Cursor(StandardCursorType.Hand), Child = zoomTxt,
        };
        ToolTip.SetTip(zoomBtn, Loc.T("device.eq.graph_range_tip"));
        zoomBtn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(zoomBtn).Properties.IsLeftButtonPressed) return;
            int cur = Math.Clamp((int)Math.Round(P(graphRangeP)), 0, EqMath.GraphRanges.Length - 1);
            var fly = new MenuFlyout();
            for (int i = 0; i < EqMath.GraphRanges.Length; i++)
            {
                int idx = i;
                var mi = new MenuItem { Header = EqMath.GraphRangeLabel(idx), ToggleType = MenuItemToggleType.Radio, IsChecked = idx == cur };
                mi.Click += (_, _) => SetP(graphRangeP, idx);
                fly.Items.Add(mi);
            }
            fly.ShowAt(zoomBtn);
            e.Handled = true;
        };
        syncs.Add(() => zoomTxt.Text = EqMath.GraphRangeLabel((int)Math.Round(P(graphRangeP))));

        // Piano ruler toggle
        var pianoIcon = new Glyph(GlyphKind.Keyboard, 10);
        var pianoBtn = new Border
        {
            Width = 18, Height = 16, CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand), Child = pianoIcon,
        };
        Learn(pianoBtn, pianoP);
        ToolTip.SetTip(pianoBtn, Loc.T("device.eq.piano_ruler_tip"));
        pianoBtn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(pianoBtn).Properties.IsLeftButtonPressed) return;
            SetP(pianoP, P(pianoP) >= 0.5f ? 0 : 1);
            e.Handled = true;
        };
        syncs.Add(() =>
        {
            bool on = P(pianoP) >= 0.5f;
            pianoBtn.Background = on ? NotaPalette.AccentSubtle : Sunken;
            pianoBtn.BorderBrush = on ? Brass : BorderDef;
            pianoIcon.Foreground = on ? AccentBright : TextSecondary;
        });

        // Analyzer & Overlay Options menu (Range 60/90/120, Peak Hold, Tilt, Speed, Collision, Labels, Reset Peak)
        var moreBtn = new Border
        {
            Width = 18, Height = 16, CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
            Background = Sunken, BorderBrush = BorderDef, Cursor = new Cursor(StandardCursorType.Hand),
            Child = new Glyph(GlyphKind.ChevronDown, 8) { Foreground = TextSecondary },
        };
        ToolTip.SetTip(moreBtn, Loc.T("device.eq.analyzer_options_tip"));
        moreBtn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(moreBtn).Properties.IsLeftButtonPressed) return;
            var fly = new MenuFlyout();

            var pk = new MenuItem { Header = Loc.T("device.eq.menu.peak_hold"), ToggleType = MenuItemToggleType.CheckBox, IsChecked = P(anaPeakP) >= 0.5f };
            pk.Click += (_, _) => SetP(anaPeakP, P(anaPeakP) >= 0.5f ? 0 : 1);
            fly.Items.Add(pk);

            var col = new MenuItem { Header = Loc.T("device.eq.menu.collision"), ToggleType = MenuItemToggleType.CheckBox, IsChecked = P(collisionP) >= 0.5f };
            col.Click += (_, _) => SetP(collisionP, P(collisionP) >= 0.5f ? 0 : 1);
            fly.Items.Add(col);

            if (textOk)
            {
                var lb = new MenuItem { Header = Loc.T("device.eq.menu.labels"), ToggleType = MenuItemToggleType.CheckBox, IsChecked = P(labelsP) >= 0.5f };
                lb.Click += (_, _) => SetP(labelsP, P(labelsP) >= 0.5f ? 0 : 1);
                fly.Items.Add(lb);
            }

            var tiltSub = new MenuItem { Header = Loc.T("device.eq.menu.tilt") };
            int curTilt = (int)Math.Round(P(anaTiltP));
            for (int i = 0; i < EqMath.TiltDbPerOct.Length; i++)
            {
                int t = i;
                var mi = new MenuItem { Header = NotaNum.F($"{EqMath.TiltDbPerOct[t]:0.0}\u2009dB/oct"), ToggleType = MenuItemToggleType.Radio, IsChecked = t == curTilt };
                mi.Click += (_, _) => SetP(anaTiltP, t);
                tiltSub.Items.Add(mi);
            }
            fly.Items.Add(tiltSub);

            var floorSub = new MenuItem { Header = Loc.T("device.eq.menu.floor") };
            int curFloor = (int)Math.Round(P(anaRangeP));
            for (int i = 0; i < EqMath.RangeSeg.Length; i++)
            {
                int fl = i;
                var mi = new MenuItem { Header = NotaNum.F($"\u2212{EqMath.RangeSeg[fl]}\u2009dB"), ToggleType = MenuItemToggleType.Radio, IsChecked = fl == curFloor };
                mi.Click += (_, _) => SetP(anaRangeP, fl);
                floorSub.Items.Add(mi);
            }
            fly.Items.Add(floorSub);

            if (anaSpeedP >= 0)
            {
                var spdSub = new MenuItem { Header = Loc.T("device.eq.menu.speed") };
                string[] spdNames = { Loc.T("device.eq.speed.slow"), Loc.T("device.eq.speed.medium"), Loc.T("device.eq.speed.fast") };
                int curSpd = (int)Math.Round(P(anaSpeedP));
                for (int i = 0; i < 3; i++)
                {
                    int sp = i;
                    var mi = new MenuItem { Header = spdNames[sp], ToggleType = MenuItemToggleType.Radio, IsChecked = sp == curSpd };
                    mi.Click += (_, _) => SetP(anaSpeedP, sp);
                    spdSub.Items.Add(mi);
                }
                fly.Items.Add(spdSub);
            }

            fly.Items.Add(new Separator());
            var rst = new MenuItem { Header = Loc.T("device.eq.menu.reset_peaks") };
            rst.Click += (_, _) => { engine.DeviceAction(track, device, 0, 0, 0f); refreshAll(); };
            fly.Items.Add(rst);

            fly.ShowAt(moreBtn);
            e.Handled = true;
        };

        // Sidechain source button (external track/part routing for Collision, Dynamic Key, and Match)
        var scTxt = Mono("", 8, TextSecondary);
        var scBtn = new Border
        {
            Height = 16, Padding = new Thickness(5, 0), CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand), IsVisible = onSidechainChanged is not null, Child = scTxt,
        };
        ToolTip.SetTip(scBtn, Loc.T("device.eq.sidechain_tip"));
        if (onSidechainChanged is not null)
        {
            scBtn.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(scBtn).Properties.IsLeftButtonPressed) return;
                EqActions.ShowSidechainMenu(scBtn, engine, track, device, () => { onSidechainChanged(); refreshAll(); });
                e.Handled = true;
            };
            syncs.Add(() =>
            {
                bool active = engine.DeviceSidechainSource(track, device) >= 0;
                scTxt.Text = EqActions.SidechainShortLabel(engine, track, device);
                scBtn.Background = active ? NotaPalette.AccentSubtle : Sunken;
                scBtn.BorderBrush = active ? Brass : BorderDef;
                scTxt.Foreground = active ? AccentBright : TextSecondary;
            });
        }

        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(5, 3),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Children = { anaSeg, freezeBtn, zoomBtn, pianoBtn, moreBtn, scBtn },
        };
        bar.RenderTransform = new ScaleTransform(0.85, 0.85);
        bar.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative);
        bar.LayoutUpdated += (_, _) =>
        {
            var r = new Rect(0, 0, bar.Margin.Left + bar.Bounds.Width * 0.85 + 2, bar.Margin.Top + bar.Bounds.Height * 0.85 + 2);
            setReserved(r);
        };

        return (bar, () => { for (int i = 0; i < syncs.Count; i++) syncs[i](); });
    }
}
