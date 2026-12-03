// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Shared EQ-8 / Dynamic EQ-8 bottom dock under the response graph:
//   Row 1 (26 px): 8 distinct band selector cards with mini filter glyph, frequency,
//                  full-word color-coded channel tag, on/off double-click, Shift/Ctrl
//                  multi-select, and dynamic GR bar;
//   Row 2 (25 px): color-coded Channel dropdown (Stereo/Mid/Side/Left/Right), compact
//                  inline Band Label box, and right-aligned headphones Listen toggle.

using System;
using System.Collections.Generic;
using System.Linq;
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
    private readonly TextBox? _labelBox;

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
        Func<int, int> paramChannel,
        int soloParam,
        Func<bool>? isDynamicDevice,
        Func<int, float>? dynGrFraction,
        Func<int, IBrush>? dynDirInk,
        bool textOk,
        Func<int, string> getLabelText,
        Action<int, string> setLabelText,
        Action onLabelExit,
        Action refreshAll)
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

        // ---- Row 1: 8 distinct band selector cards ----
        var bandGrid = new UniformGrid { Rows = 1, Height = 26, Margin = new Thickness(4, 2, 4, 2) };
        for (int b = 0; b < EqMath.Bands; b++)
        {
            int bb = b;
            var stripe = new Border { Height = 2, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Stretch };
            var num = Mono((b + 1).ToString(), 8, TextSecondary);
            num.FontWeight = FontWeight.Bold;
            var glyphPath = new Path
            {
                Width = 12, Height = 7, Stretch = Stretch.Uniform,
                StrokeThickness = 1.3, VerticalAlignment = VerticalAlignment.Center,
            };
            var hz = Mono("", 7, TextPrimary);
            hz.HorizontalAlignment = HorizontalAlignment.Right;

            var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"), ColumnSpacing = 3 };
            topRow.Children.Add(num);
            topRow.Children.Add(Col(glyphPath, 1));
            topRow.Children.Add(Col(hz, 2));

            var chTxt = new TextBlock
            {
                FontSize = 7, VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Left, TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var grBar = new Border { Height = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };

            var content = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto,*"), Margin = new Thickness(4, 3, 4, 2),
                Children = { topRow, chTxt },
            };
            Grid.SetRow(chTxt, 1);

            var cardGrid = new Grid { Children = { content, stripe } };
            if (isDynamicDevice is not null) cardGrid.Children.Add(grBar);

            var cell = new Border
            {
                Height = 25, Margin = new Thickness(1.5, 0), CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
                ClipToBounds = true, Cursor = new Cursor(StandardCursorType.Hand),
                Child = cardGrid,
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
                    SetP(paramOn(bb), P(paramOn(bb)) > 0.5f ? 0f : 1f);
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
                var chInk = EqMath.ChannelInk(ch, isSel);

                glyphPath.Data = Glyph.FilterShapes[ty];
                glyphPath.Stroke = !on ? TextDisabled : isSel ? AccentBright : TextSecondary;
                num.Foreground = !on ? TextDisabled : isSel ? AccentBright : isMulti ? NotaPalette.VizInk : TextSecondary;
                hz.Text = EqMath.HzShort(P(paramFreq(bb)));
                hz.Foreground = on ? (isSel ? NotaPalette.TextStrong : TextPrimary) : TextDisabled;

                chTxt.Text = EqMath.ChannelName(ch);
                IBrush? mutedCh = ch != EqMath.St && chInk is SolidColorBrush cb ? NotaPalette.Wash(cb, 0xA8) : null;
                chTxt.Foreground = on ? (chInk ?? (isSel ? TextSecondary : TextTertiary)) : (mutedCh ?? TextDisabled);
                stripe.Background = ch != EqMath.St && chInk is SolidColorBrush sb
                    ? (on ? sb : NotaPalette.Wash(sb, 0x80))
                    : Brushes.Transparent;

                cell.Background = isSel ? NotaPalette.AccentSoft
                    : isMulti ? NotaPalette.SurfaceHover
                    : on ? NotaPalette.SurfaceRaised
                    : Card2;
                cell.BorderBrush = isSel ? Brass : isMulti || on ? BorderStrong : BorderDef;

                if (isDynamicDevice is not null && dynGrFraction is not null && dynDirInk is not null)
                {
                    double frac = dynGrFraction(bb);
                    grBar.Width = frac * Math.Max(0, cell.Bounds.Width - 2);
                    grBar.Background = dynDirInk(bb);
                }
            });
            bandGrid.Children.Add(cell);
        }

        // ---- Row 2: Color-coded Channel dropdown + Inline Band Label (left), Listen solo toggle (right) ----
        var chanDot = new Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center };
        var chanTxt = new TextBlock { FontSize = 8.5, VerticalAlignment = VerticalAlignment.Center };
        var chanChev = new Glyph(GlyphKind.ChevronDown, 6) { Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center };
        var chanBtn = new Border
        {
            Height = 20, MinWidth = 74, Padding = new Thickness(6, 0), CornerRadius = NotaRadius.Cell,
            BorderThickness = new Thickness(1), Background = Sunken, BorderBrush = BorderDef,
            Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center,
            Child = new DockPanel
            {
                Children =
                {
                    EqBodyChrome.Docked(chanChev, Dock.Right),
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Margin = new Thickness(0, 0, 5, 0), Children = { chanDot, chanTxt } },
                },
            },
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
                var dot = new Ellipse
                {
                    Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center,
                    Fill = EqMath.ChannelInk(cCopy, bright: true) ?? TextSecondary,
                };
                var itemHdr = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6,
                    Children = { dot, new TextBlock { Text = EqMath.ChannelName(cCopy), VerticalAlignment = VerticalAlignment.Center } },
                };
                var mi = new MenuItem { Header = itemHdr, ToggleType = MenuItemToggleType.Radio, IsChecked = cCopy == curCh };
                mi.Click += (_, _) => { SetP(paramChannel(b), cCopy); refreshAll(); };
                fly.Items.Add(mi);
            }
            fly.ShowAt(chanBtn);
            e.Handled = true;
        };

        var labelBox = new TextBox
        {
            Width = 148, Height = 20, MinHeight = 20, MaxLength = 24, AcceptsReturn = true, FontSize = 8.5,
            Padding = new Thickness(5, 1), VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, IsVisible = textOk,
            PlaceholderText = Loc.T("device.eq.name_this_band"),
        };
        EqBodyChrome.FlattenLabel(labelBox);
        ToolTip.SetTip(labelBox, Loc.T("device.eq.label_a_short_name_shown"));
        if (textOk)
        {
            void CommitLabel()
            {
                int b = getSelected();
                string next = labelBox.Text ?? "";
                if (next != getLabelText(b)) setLabelText(b, next);
            }
            labelBox.LostFocus += (_, _) => CommitLabel();
            labelBox.AddHandler(InputElement.KeyDownEvent, (_, ke) =>
            {
                if (ke.Key == Key.Enter) { CommitLabel(); ke.Handled = true; onLabelExit(); }
                else if (ke.Key == Key.Escape) { labelBox.Text = getLabelText(getSelected()); ke.Handled = true; onLabelExit(); }
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        }
        _labelBox = labelBox;

        // Bottom-right Listen / Solo toggle
        var soloIcon = new Glyph(GlyphKind.Headphones, 10);
        var soloLbl = new TextBlock { Text = Loc.T("device.eq.listen"), FontSize = 8, VerticalAlignment = VerticalAlignment.Center };
        var soloBtn = new Border
        {
            Height = 20, Padding = new Thickness(7, 0), CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { soloIcon, soloLbl } },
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

        _syncs.Add(() =>
        {
            int b = getSelected();
            int ch = Math.Clamp((int)Math.Round(P(paramChannel(b))), 0, EqMath.NumChannels - 1);
            var chInk = EqMath.ChannelInk(ch, bright: true);
            chanDot.Fill = chInk ?? TextSecondary;
            chanTxt.Text = EqMath.ChannelName(ch);
            chanTxt.Foreground = ch == EqMath.St ? TextPrimary : chInk ?? TextPrimary;

            if (textOk && !labelBox.IsFocused)
            {
                string curLbl = getLabelText(b);
                if ((labelBox.Text ?? "") != curLbl) labelBox.Text = curLbl;
            }

            int curSolo = (int)Math.Round(P(soloParam));
            bool soloActive = curSolo == b + 1;
            soloBtn.Background = soloActive ? NotaPalette.AccentSoft : Sunken;
            soloBtn.BorderBrush = soloActive ? Brass : BorderDef;
            soloIcon.Foreground = soloActive ? AccentBright : (curSolo > 0 ? TextTertiary : TextSecondary);
            soloLbl.Foreground = soloActive ? AccentBright : (curSolo > 0 ? TextTertiary : TextSecondary);
        });

        var row2Left = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center,
            Children = { chanBtn, labelBox },
        };
        DockPanel.SetDock(soloBtn, Dock.Right);
        DockPanel.SetDock(row2Left, Dock.Left);
        var row2 = new DockPanel
        {
            Height = 24, Margin = new Thickness(5, 1, 5, 3), LastChildFill = false,
            Children = { soloBtn, row2Left },
        };

        var rootStack = new StackPanel { Spacing = 0, Children = { bandGrid, row2 } };
        var dockBorder = new Border
        {
            Height = 58, BorderBrush = BorderDef, BorderThickness = new Thickness(0, 1, 0, 0),
            Background = NotaPalette.BgSunken, Child = rootStack,
        };
        DockPanel.SetDock(dockBorder, Dock.Bottom);
        Control = dockBorder;
    }

    public void FocusLabel()
    {
        if (_labelBox is not { IsVisible: true } lb) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { lb.Focus(); lb.SelectAll(); }, Avalonia.Threading.DispatcherPriority.Input);
    }

    public void Sync()
    {
        for (int i = 0; i < _syncs.Count; i++) _syncs[i]();
    }
}

/// <summary>Shared dropdown builders and top-left graph overlay bar reused by EQ-8 and Dynamic EQ-8.</summary>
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

    public static (Grid Row, Action Sync) BuildTypeAndSlopeRow(
        Func<int> getType,
        Func<int> getSlope,
        Func<bool> getBandOn,
        Action<int> setType,
        Action<int> setSlope)
    {
        var typePath = new Path { Width = 14, Height = 8, Stretch = Stretch.Uniform, StrokeThickness = 1.3, VerticalAlignment = VerticalAlignment.Center };
        var typeTxt = new TextBlock { FontSize = 8.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var typeChev = new Glyph(GlyphKind.ChevronDown, 6) { Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center };
        var typeBtn = new Border
        {
            Height = 20, Padding = new Thickness(6, 0), CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
            Background = Sunken, BorderBrush = BorderDef, Cursor = new Cursor(StandardCursorType.Hand),
            Child = new DockPanel
            {
                Children =
                {
                    Docked(new Border { Margin = new Thickness(0, 0, 5, 0), Child = typePath }, Dock.Left),
                    Docked(new Border { Margin = new Thickness(4, 0, 0, 0), Child = typeChev }, Dock.Right),
                    typeTxt,
                },
            },
        };
        ToolTip.SetTip(typeBtn, Loc.T("device.eq.type_tip"));
        typeBtn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(typeBtn).Properties.IsLeftButtonPressed) return;
            int curTy = getType();
            var fly = new MenuFlyout();
            for (int t = 0; t < EqMath.NumTypes; t++)
            {
                int tt = t;
                var icon = new Path
                {
                    Data = Glyph.FilterShapes[tt], Width = 15, Height = 9, Stretch = Stretch.Uniform,
                    StrokeThickness = 1.4, Stroke = tt == curTy ? AccentBright : TextSecondary, VerticalAlignment = VerticalAlignment.Center,
                };
                var hdr = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 7,
                    Children = { icon, new TextBlock { Text = EqMath.TypeName(tt), VerticalAlignment = VerticalAlignment.Center } },
                };
                var mi = new MenuItem { Header = hdr, ToggleType = MenuItemToggleType.Radio, IsChecked = tt == curTy };
                mi.Click += (_, _) =>
                {
                    setType(tt);
                    int[] allowed = EqMath.SlopesForType(tt);
                    if (allowed.Length > 0 && !allowed.Contains(getSlope())) setSlope(0);
                };
                fly.Items.Add(mi);
            }
            fly.ShowAt(typeBtn);
            e.Handled = true;
        };

        var slopeTxt = new TextBlock { FontSize = 8.5, VerticalAlignment = VerticalAlignment.Center };
        var slopeChev = new Glyph(GlyphKind.ChevronDown, 6) { VerticalAlignment = VerticalAlignment.Center };
        var slopeBtn = new Border
        {
            Height = 20, MinWidth = 68, Padding = new Thickness(6, 0), CornerRadius = NotaRadius.Cell,
            BorderThickness = new Thickness(1), Background = Sunken, BorderBrush = BorderDef,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new DockPanel
            {
                Children =
                {
                    Docked(new Border { Margin = new Thickness(4, 0, 0, 0), Child = slopeChev }, Dock.Right),
                    slopeTxt,
                },
            },
        };
        ToolTip.SetTip(slopeBtn, Loc.T("device.eq.slope_all_octaves"));
        slopeBtn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(slopeBtn).Properties.IsLeftButtonPressed) return;
            int ty = getType();
            int[] allowed = EqMath.SlopesForType(ty);
            if (allowed.Length == 0) return;
            int curSl = getSlope();
            var fly = new MenuFlyout();
            foreach (int sl in allowed)
            {
                int sCopy = sl;
                var mi = new MenuItem { Header = EqMath.SlopeLabel(sCopy), ToggleType = MenuItemToggleType.Radio, IsChecked = sCopy == curSl };
                mi.Click += (_, _) => setSlope(sCopy);
                fly.Items.Add(mi);
            }
            fly.ShowAt(slopeBtn);
            e.Handled = true;
        };

        void Sync()
        {
            int ty = getType(), sl = getSlope();
            bool on = getBandOn(), hasSl = EqMath.HasSlope(ty);
            typePath.Data = Glyph.FilterShapes[ty];
            typePath.Stroke = on ? AccentBright : TextTertiary;
            typeTxt.Text = EqMath.TypeName(ty);
            typeTxt.Foreground = on ? TextPrimary : TextTertiary;

            slopeTxt.Text = hasSl ? EqMath.SlopeLabel(sl) : "—";
            slopeTxt.Foreground = hasSl ? TextPrimary : TextDisabled;
            slopeChev.Foreground = hasSl ? TextSecondary : TextDisabled;
            Inactive.Set(slopeBtn, !hasSl);
        }
        Sync();

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 4, Height = 20 };
        grid.Children.Add(typeBtn);
        Grid.SetColumn(slopeBtn, 1);
        grid.Children.Add(slopeBtn);
        return (grid, Sync);
    }

    public static (Border Button, Action Sync) BuildDropdown(
        string[] options,
        Func<int> getIndex,
        Action<int> setIndex,
        string tip,
        double height = 20)
    {
        var txt = new TextBlock { FontSize = 8.5, Foreground = TextPrimary, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var chev = new Glyph(GlyphKind.ChevronDown, 6) { Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center };
        var btn = new Border
        {
            Height = height, Padding = new Thickness(6, 0), CornerRadius = NotaRadius.Cell,
            BorderThickness = new Thickness(1), Background = Sunken, BorderBrush = BorderDef,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new DockPanel
            {
                Children =
                {
                    Docked(new Border { Margin = new Thickness(4, 0, 0, 0), Child = chev }, Dock.Right),
                    txt,
                },
            },
        };
        ToolTip.SetTip(btn, tip);
        btn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(btn).Properties.IsLeftButtonPressed) return;
            int cur = Math.Clamp(getIndex(), 0, options.Length - 1);
            var fly = new MenuFlyout();
            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                var mi = new MenuItem { Header = options[idx], ToggleType = MenuItemToggleType.Radio, IsChecked = idx == cur };
                mi.Click += (_, _) => setIndex(idx);
                fly.Items.Add(mi);
            }
            fly.ShowAt(btn);
            e.Handled = true;
        };
        void Sync() => txt.Text = options[Math.Clamp(getIndex(), 0, options.Length - 1)];
        Sync();
        return (btn, Sync);
    }

    internal static Control Docked(Control c, Dock d) { DockPanel.SetDock(c, d); return c; }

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
