// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — the hosted plug-in card (VST3 / AU), for an instrument (deviceIndex -1)
// and an insert effect alike. The shell header names the plug-in; two sizes share it:
//   • S 260 × 260 — who it is (name, vendor, format, kind, params, latency) over the two
//     actions: open the native editor, save a preset.
//   • L 700 × 260 — the same column on the left, then every automatable parameter as a
//     knob grid (search + pages), and, for a plug-in with a sidechain bus, its source.
// The size is editor state kept by the chain view (a hosted plug-in has no "view" param).
// Once the plug-in's window has been open, the info column stands on a picture of it
// (PluginPreviewBackdrop, specs/046): the info section, on S and on L.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using static Nota.App.DeviceCardKit;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

/// <summary>What the catalog knows about a hosted plug-in.</summary>
internal readonly record struct PluginInfo(string Name, string Vendor, string Format, bool IsInstrument)
{
    /// <summary>Looks the device's plug-in up in the scanned catalog; falls back to the
    /// engine's name and the identifier's format prefix when it is not installed.</summary>
    public static PluginInfo Of(Track? track, int deviceIndex)
    {
        if (track is null || !track.IsAvailable)
            return new PluginInfo(deviceIndex < 0 ? "Plug-in instrument" : "Plug-in", "", "", deviceIndex < 0);
        var devices = track.Devices;
        string id = deviceIndex < 0 ? devices.InstrumentPluginId : devices.GetAudioEffectPluginId(deviceIndex);
        string name = devices.GetAudioEffectName(deviceIndex), vendor = "", format = "";
        if (App.Services?.GetService(typeof(IPluginCatalog)) is IPluginCatalog cat && id.Length > 0
            && cat.IndexOfId(id) is var ci and >= 0 && cat.Entry(ci) is { } entry)
        {
            if (entry.Name.Length > 0) name = entry.Name;
            format = entry.Format;
            vendor = entry.Vendor;
        }
        if (format.Length == 0 && id.StartsWith("CLAP:", StringComparison.Ordinal)) format = "CLAP";
        if (format.Length == 0 && id.StartsWith("LV2:", StringComparison.Ordinal)) format = "LV2";
        else if (format.Length == 0 && id.IndexOf('-') is var dash and > 0) format = id[..dash];
        if (format == "AudioUnit") format = "AU";
        if (string.IsNullOrWhiteSpace(name)) name = deviceIndex < 0 ? "Plug-in instrument" : "Plug-in";
        return new PluginInfo(name, vendor, format, deviceIndex < 0);
    }
}

internal static class PluginCard
{
    public const double MiniWidth = 260, FullWidth = 700;
    private const double InfoW = 196, ScW = 128, CellW = 58, CellH = 53;

    /// <summary>Per-card view state the chain view keeps across rebuilds.</summary>
    internal sealed class ViewState
    {
        public bool Mini = true; public int Page; public string Filter = "";
        public bool Ara;       // ARA2: the plug-in's editor is open in the card or the panel (specs/155)
        public bool AraTall;   // ... in the panel, as it didn't fit the card when it opened
        public bool AraOwnWindow;   // ... in its own window only, as it can't be shown in either
    }

    public static Control Build(DeviceCardContext ctx, int di, PluginInfo info, ViewState state)
    {
        // Still loading, not responding or couldn't load (#979, specs/113): say so in place of the
        // card's body, with what can be done about it.
        var devices = ctx.Devices;
        if (LoadState(devices, di) is var ls && ls != PluginLoadState.Loaded)
            return Section(LoadColumn(ctx, devices, di, info, ls));
        // Its track was switched off (specs/153): the card gives way to the note.
        ctx.AddDeviceRefresher(() => { if (LoadState(devices, di) == PluginLoadState.Unloaded) ctx.RequestRebuild(); });
        if (state.Mini) return new Panel { Children = { Backdrop(ctx, di), Section(InfoColumn(ctx, di, info, mini: true), filled: false) } };

        bool sidechain = di >= 0 && devices?.DoesAudioEffectAcceptSidechain(di) == true;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(sidechain ? $"{InfoW},*,{ScW}" : $"{InfoW},*"), ColumnSpacing = 5 };
        // The section draws only its edge here: the backdrop paints the section's surface,
        // then the window picture and the wash, so the fill doesn't cover the picture.
        grid.Children.Add(new Panel { Children = { Backdrop(ctx, di), Section(InfoColumn(ctx, di, info, mini: false), filled: false) } });
        var pars = Section(Params(ctx, di, state)); Grid.SetColumn(pars, 1); grid.Children.Add(pars);
        if (sidechain)
        {
            var sc = Section(DeviceParamControls.SidechainSelector(ctx, di), pad: 6);
            Grid.SetColumn(sc, 2); grid.Children.Add(sc);
        }
        return grid;
    }

    /// <summary>The picture of the plug-in's window to stand the card's text on, kept current
    /// by the card's device refresher (a new capture lands when the window is hidden).</summary>
    public static Control Backdrop(DeviceCardContext ctx, int di)
    {
        var b = new PluginPreviewBackdrop(ctx.Devices, di);
        ctx.AddDeviceRefresher(b.Sync);
        return b;
    }

    // ---- a plug-in that hasn't loaded (yet) --------------------------------------

    private static PluginLoadState LoadState(DeviceChain? devices, int di)
    {
        if (devices is null) return PluginLoadState.Loaded;
        try { return devices.GetPluginLoadStatus(di).State; }
        catch { return PluginLoadState.Loaded; }   // the device is gone (the card is about to rebuild)
    }

    // The engine says why by a code; the words are the app's, like every label (en.json).
    private static string ReasonText(PluginLoadReason code, string arg) => code switch
    {
        PluginLoadReason.WaitingFor => Loc.F("device.plugin.load.reason.waiting_for", arg),
        PluginLoadReason.NotResponding => Loc.F("device.plugin.load.reason.not_responding", arg),
        PluginLoadReason.GaveUp => Loc.T("device.plugin.load.reason.gave_up"),
        PluginLoadReason.RestartRequired => Loc.T("device.plugin.load.reason.restart_required"),
        PluginLoadReason.FrozeNota => Loc.T("device.plugin.load.reason.froze_nota"),
        PluginLoadReason.Failed when arg.Length > 0 => Loc.F("device.plugin.load.reason.failed_n", arg),
        PluginLoadReason.Failed => Loc.T("device.plugin.load.reason.failed"),
        PluginLoadReason.Removed => Loc.T("device.plugin.load.reason.removed"),
        PluginLoadReason.NotInstalled => Loc.T("device.plugin.load.reason.not_installed"),
        _ => "",
    };

    // Clips with edits of an ARA plug-in while no plug-in has the track's clips: this one's, as far as can be told.
    private static int EditedClips(DeviceCardContext ctx)
    {
        if (ctx.TargetTrack is not { IsAvailable: true, AraDeviceIndex: < 0 } track) return 0;
        int edited = 0;
        for (int c = 0; track.Clips.TryGetAudioClipInfo(c, out _); c++) if (track.GetClipAraVersion(c) > 0) edited++;
        return edited;
    }

    private static Control LoadColumn(DeviceCardContext ctx, DeviceChain? devices, int di, PluginInfo info, PluginLoadState shown)
    {
        var name = new TextBlock
        {
            Text = info.Name, FontSize = NotaType.Heading, FontWeight = FontWeight.SemiBold, Foreground = TextPrimary,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        ToolTip.SetTip(name, info.Name);
        bool trouble = shown is PluginLoadState.NotResponding or PluginLoadState.Failed;
        var title = new TextBlock
        {
            Text = shown switch
            {
                PluginLoadState.Waiting => Loc.T("device.plugin.load.waiting"),
                PluginLoadState.Loading => Loc.T("device.plugin.load.loading"),
                PluginLoadState.NotResponding => Loc.T("device.plugin.load.not_responding"),
                PluginLoadState.Unloaded => Loc.T("device.plugin.load.unloaded"),
                _ => Loc.T("device.plugin.load.failed"),
            },
            FontSize = NotaType.Body, FontWeight = FontWeight.Medium, Margin = new Thickness(0, 6, 0, 0),
            Foreground = trouble ? NotaPalette.Warning : TextSecondary,
        };
        string reason = "";
        bool installed = true;
        if (devices is not null)
        {
            try
            {
                var status = devices.GetPluginLoadStatus(di);
                reason = ReasonText((PluginLoadReason)status.ReasonCode, status.ReasonArgument ?? "");
                installed = (PluginLoadReason)status.ReasonCode != PluginLoadReason.NotInstalled;
            }
            catch { }
        }
        var detail = new TextBlock
        {
            Text = reason.Length > 0 ? reason : shown is PluginLoadState.Failed or PluginLoadState.Unloaded ? ""
                : info.IsInstrument ? Loc.T("device.plugin.load.silent") : Loc.T("device.plugin.load.passes_through"),
            FontSize = NotaType.Body, Foreground = TextTertiary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0),
        };
        var top = new StackPanel { Spacing = 1, Children = { name, title, detail } };
        if (!installed) title.Text = Loc.T("device.ara.not_installed");
        if (shown == PluginLoadState.Failed && di >= 0 && EditedClips(ctx) is > 0 and var edited)   // specs/155
            top.Children.Add(new TextBlock
            {
                Text = Loc.Plural("device.ara.edits_kept", edited), FontSize = NotaType.Body, Foreground = TextTertiary,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
            });

        var actions = new StackPanel { Spacing = 5 };
        void Act(PluginLoadAction a)
        {
            try { devices?.PerformPluginLoadAction(di, (int)a); ctx.ServicePluginLoads(); }
            catch (Exception ex) { ctx.Status(ex.Message); }
            ctx.RequestRebuild();
        }
        if (shown == PluginLoadState.NotResponding)
        {
            var wait = ActionButton(Loc.T("device.plugin.load.keep_waiting"), GlyphKind.History, primary: true);
            wait.Click += (_, _) => Act(PluginLoadAction.KeepWaiting);
            var giveUp = ActionButton(Loc.T("device.plugin.load.give_up"), GlyphKind.Close, primary: false);
            ToolTip.SetTip(giveUp, Loc.T("device.plugin.load.give_up_tip"));
            giveUp.Click += (_, _) => Act(PluginLoadAction.GiveUp);
            actions.Children.Add(wait); actions.Children.Add(giveUp);
        }
        else if (shown == PluginLoadState.Failed)
        {
            var retry = ActionButton(Loc.T("device.plugin.load.try_again"), GlyphKind.Cycle, primary: true);
            retry.Click += (_, _) => Act(PluginLoadAction.TryAgain);
            actions.Children.Add(retry);
        }

        // The load moves on without the card: rebuild once its state does (loaded → the real card).
        ctx.AddDeviceRefresher(() =>
        {
            if (LoadState(devices, di) != shown) ctx.RequestRebuild();
        });

        var col = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(actions, Dock.Bottom);
        col.Children.Add(actions);
        col.Children.Add(top);
        return col;
    }

    // ---- who it is + the two actions ------------------------------------------

    private static Control InfoColumn(DeviceCardContext ctx, int di, PluginInfo info, bool mini)
    {
        var devices = ctx.Devices;

        var name = new TextBlock
        {
            Text = info.Name, FontSize = NotaType.Heading, FontWeight = FontWeight.SemiBold, Foreground = TextPrimary,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        ToolTip.SetTip(name, info.Name);
        var vendor = new TextBlock
        {
            Text = info.Vendor.Length > 0 ? info.Vendor : "Unknown vendor", FontSize = NotaType.Body,
            Foreground = info.Vendor.Length > 0 ? TextSecondary : TextTertiary, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var tags = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 4, 0, 0) };
        if (info.Format.Length > 0) tags.Children.Add(Tag(info.Format));
        tags.Children.Add(Tag(info.IsInstrument ? "Instrument" : "Effect"));

        int pc = devices?.GetPluginParameterCount(di) ?? 0;
        double sampleRate = ctx.Audio?.SampleRate ?? 0;
        double ms = sampleRate > 0 && devices is not null ? devices.LatencySamples / sampleRate * 1000.0 : 0;
        var facts = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto"), RowSpacing = 3, Margin = new Thickness(0, 8, 0, 0) };
        Fact(facts, 0, "Params", pc.ToString(NotaNum.Culture));
        Fact(facts, 1, "Latency", $"{ms.ToString("0.0", NotaNum.Culture)}\u2009ms");

        // Open editor toggles the plug-in's own window. Its close button only hides the
        // window behind our back (and MCP can open or close it too), so the label re-reads
        // the state a few times a second on the UI tick instead of trusting the last click.
        var open = ActionButton(Loc.T("device.plugin.open_editor"), GlyphKind.PopOut, primary: true);
        var openLabel = (TextBlock)((StackPanel)open.Content!).Children[1];
        bool? shownLast = null;
        void SyncOpen()
        {
            bool shown = EditorOpen(devices, di);
            if (shown == shownLast) return;
            shownLast = shown;
            openLabel.Text = shown ? Loc.T("device.plugin.close_editor") : Loc.T("device.plugin.open_editor");
            ToolTip.SetTip(open, shown ? Loc.T("device.plugin.close_the_plug_ins_own") : Loc.T("device.plugin.open_the_plug_ins_own"));
        }
        SyncOpen();
        // By elapsed time, not tick count: the tick's rate depends on where the card is shown.
        long nextSync = 0;
        ctx.AddDeviceRefresher(() =>
        {
            long now = Environment.TickCount64;
            if (now < nextSync) return;
            nextSync = now + 250;   // 4 times a second
            SyncOpen();
        });
        open.Click += (_, _) =>
        {
            if (devices is null) return;
            try
            {
                if (EditorOpen(devices, di)) devices.ClosePluginEditor(di);
                else
                {
                    devices.OpenPluginEditor(di);
                    if (!EditorOpen(devices, di)) ctx.Status(Loc.F("device.plugin.couldnt_open_the_window", info.Name));
                }
            }
            catch (Exception ex) { ctx.Status(Loc.F("device.plugin.couldnt_open_the_window_n", info.Name, ex.Message)); }
            SyncOpen();
        };
        var save = ActionButton(Loc.T("common.save_preset"), GlyphKind.Save, primary: false);
        ToolTip.SetTip(save, Loc.T("device.plugin.save_the_plug_ins_state"));
        save.Click += (_, _) => ctx.RequestPresetSave(di);

        var top = new StackPanel { Spacing = 1, Children = { name, vendor, tags, facts } };
        AddAra(ctx, di, tags, facts, top);
        var actions = new StackPanel { Spacing = 5, Children = { open, save } };
        if (mini && di >= 0 && ctx.Tracks is { } tracks && devices?.DoesAudioEffectAcceptSidechain(di) == true)
            actions.Children.Insert(0, SidechainLine(ctx, tracks, devices, di));
        var col = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(actions, Dock.Bottom);
        col.Children.Add(actions);
        col.Children.Add(top);
        return col;
    }

    // A plug-in with the track's clips says how many; one that found another there says why it has none (specs/155).
    private static void AddAra(DeviceCardContext ctx, int di, StackPanel tags, Grid facts, StackPanel top)
    {
        if (di < 0 || ctx.Tracks?.FindById(ctx.TrackId) is not { } track) return;
        var ara = track.GetAraInfo(di);
        if (ara.HasClips)
        {
            tags.Children.Add(Tag("ARA2"));
            facts.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Fact(facts, 2, Loc.T("device.ara.clips"), ara.Clips.ToString(NotaNum.Culture));
        }
        else if (ara.Capable && track.AraDeviceIndex >= 0)
            top.Children.Add(new TextBlock
            {
                Text = Loc.T("device.ara.another_has_the_clips"), FontSize = NotaType.Caption, Foreground = TextTertiary,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
            });
    }

    // S picks the source (#551); the tap point, gain and mix stay on L.
    private static Control SidechainLine(DeviceCardContext ctx, TrackCollection tracks, DeviceChain devices, int di)
    {
        var picker = new SidechainSourcePicker(tracks, ctx.TrackId,
            () => devices.GetAudioEffectSidechainKey(di) is { SourceTrackId: > 0 } key ? key : SidechainKey.None,
            (source, part) => DeviceParamControls.SetSidechainSource(ctx, di, source, part), "None");
        picker.Combo.HorizontalAlignment = HorizontalAlignment.Stretch;
        picker.Combo.FontSize = NotaType.RowLabel;
        picker.Picked += _ => ctx.NotifyChanged();
        ctx.AddDeviceRefresher(picker.Sync);   // follows L, MCP, undo, and pads coming and going
        var label = new TextBlock
        {
            Text = NotaText.Label("Sidechain"), FontSize = NotaType.RowLabel, FontWeight = FontWeight.Medium,
            Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center,
        };
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,150"), Margin = new Thickness(0, 0, 0, 3), Children = { label, picker.Combo } };
        Grid.SetColumn(picker.Combo, 1);
        return line;
    }

    private static void Fact(Grid g, int row, string label, string value)
    {
        if (g.RowDefinitions.Count <= row) g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var l = new TextBlock
        {
            Text = NotaText.Label(label), FontSize = NotaType.RowLabel, FontWeight = FontWeight.Medium,
            Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0),
        };
        var v = new TextBlock
        {
            Text = value, FontFamily = NotaFonts.ValuesFamily, FontSize = NotaType.Value, Foreground = TextPrimary,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Grid.SetRow(l, row); Grid.SetRow(v, row); Grid.SetColumn(v, 1);
        g.Children.Add(l); g.Children.Add(v);
    }

    private static Border Tag(string text) => new()
    {
        BorderBrush = BorderStrong, BorderThickness = new Thickness(1), CornerRadius = NotaRadius.Cell,
        Padding = new Thickness(4, 1), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = NotaText.Label(text), FontFamily = NotaFonts.ValuesFamily, FontSize = NotaType.KnobLabel,
            FontWeight = FontWeight.Medium, Foreground = TextSecondary,
        },
    };

    private static bool EditorOpen(DeviceChain? devices, int di)
    {
        if (devices is null) return false;
        try { return devices.IsPluginEditorOpen(di); }
        catch { return false; }   // the device is gone (the card is about to rebuild)
    }

    private static Button ActionButton(string text, GlyphKind glyph, bool primary)
    {
        var b = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6,
                Children = { new Glyph(glyph, 10) { VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } },
            },
        };
        if (primary) b.Classes.Add("primary");
        return b;
    }

    // ---- parameters: search + pages of knobs ------------------------------------

    private static Control Params(DeviceCardContext ctx, int di, ViewState state)
    {
        var devices = ctx.Devices;
        int total = devices?.GetPluginParameterCount(di) ?? 0;
        var names = new string[total];
        for (int i = 0; i < total; i++) names[i] = devices!.GetPluginParameterName(di, i);

        var title = new TextBlock
        {
            Text = "Parameters", FontSize = NotaType.DeviceSection, FontWeight = FontWeight.SemiBold,
            Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center,
        };
        var count = new TextBlock { FontFamily = NotaFonts.ValuesFamily, FontSize = NotaType.KnobValue, Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };

        var search = new TextBox { Watermark = "Filter", Text = state.Filter, FontSize = 9, Classes = { "search" }, VerticalAlignment = VerticalAlignment.Center };
        var searchWrap = new Border
        {
            Width = 116, Height = 18, Background = Sunken, BorderBrush = BorderDef, BorderThickness = new Thickness(1),
            CornerRadius = NotaRadius.Field, Padding = new Thickness(6, 0), Child = search,
        };
        search.GotFocus += (_, _) => searchWrap.BorderBrush = NotaPalette.Accent;
        search.LostFocus += (_, _) => searchWrap.BorderBrush = BorderDef;

        var pageText = new TextBlock { FontFamily = NotaFonts.ValuesFamily, FontSize = NotaType.KnobValue, Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center, MinWidth = 30, TextAlignment = TextAlignment.Center };
        var host = new ContentControl();
        int perPage = 1, gen = 0;
        var matches = new List<int>();

        void Render()
        {
            gen++;   // stale knobs stop following once their page is gone
            matches.Clear();
            string f = state.Filter.Trim();
            for (int i = 0; i < total; i++)
                if (f.Length == 0 || names[i].Contains(f, StringComparison.OrdinalIgnoreCase)) matches.Add(i);
            int pages = Math.Max(1, (matches.Count + perPage - 1) / perPage);
            state.Page = Math.Clamp(state.Page, 0, pages - 1);
            pageText.Text = $"{state.Page + 1}/{pages}";
            count.Text = f.Length == 0 ? total.ToString(NotaNum.Culture) : $"{matches.Count}/{total}";

            if (matches.Count == 0)
            {
                host.Content = new TextBlock
                {
                    Text = total == 0 ? Loc.T("device.plugin.this_plug_in_exposes_no") : Loc.T("device.plugin.no_parameter_matches"),
                    FontSize = 9, Foreground = TextTertiary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                };
                return;
            }
            var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, ItemHeight = CellH + 6 };
            int myGen = gen;
            for (int k = state.Page * perPage; k < Math.Min(matches.Count, (state.Page + 1) * perPage); k++)
                wrap.Children.Add(ParamKnob(ctx, di, matches[k], names[matches[k]], () => myGen == gen));
            host.Content = wrap;
        }
        void Step(int dir)
        {
            int pages = Math.Max(1, (matches.Count + perPage - 1) / perPage);
            int next = Math.Clamp(state.Page + dir, 0, pages - 1);
            if (next != state.Page) { state.Page = next; Render(); }
        }

        search.TextChanged += (_, _) => { if (state.Filter == search.Text) return; state.Filter = search.Text ?? ""; state.Page = 0; Render(); };
        var prev = Glyph(GlyphKind.ChevronLeft, true, () => Step(-1));
        var next = Glyph(GlyphKind.ChevronRight, true, () => Step(+1));
        ToolTip.SetTip(prev, "Previous page"); ToolTip.SetTip(next, "Next page");

        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto,Auto"), Height = 22 };
        head.Children.Add(title);
        Grid.SetColumn(count, 1); head.Children.Add(count);
        Grid.SetColumn(searchWrap, 2); searchWrap.Margin = new Thickness(0, 0, 8, 0); head.Children.Add(searchWrap);
        Grid.SetColumn(prev, 3); head.Children.Add(prev);
        Grid.SetColumn(pageText, 4); head.Children.Add(pageText);
        Grid.SetColumn(next, 5); head.Children.Add(next);

        // The page holds as many knobs as the section fits; wheel over it turns the page.
        var body = new Border { Background = Brushes.Transparent, Padding = new Thickness(0, 4, 0, 0), Child = host };
        body.PointerWheelChanged += (wt, ev) => { if (WheelInput.Step(ev, wt) is not { } s) return; ev.Handled = true; if (s != 0) Step(-s); };
        body.SizeChanged += (_, ev) =>
        {
            int cols = Math.Max(1, (int)(ev.NewSize.Width / CellW));
            int rows = Math.Max(1, (int)((ev.NewSize.Height - 4) / (CellH + 6)));
            int fit = cols * rows;
            if (fit != perPage) { perPage = fit; state.Page = Math.Min(state.Page, Math.Max(0, (matches.Count - 1) / perPage)); Render(); }
        };

        var col = new DockPanel { LastChildFill = true };
        var headStrip = new Border { BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1), Child = head };
        DockPanel.SetDock(headStrip, Dock.Top);
        col.Children.Add(headStrip);
        col.Children.Add(body);
        Render();
        return col;
    }

    // One plug-in parameter as the shared gauge knob: the plug-in's own value text, its
    // default on double-click, typed values on ⌥-click (KnobCell — probed, since a plug-in only
    // tells its text at the current value), automation-write gestures, MIDI Learn and live follow.
    private static Control ParamKnob(DeviceCardContext ctx, int di, int p, string name, Func<bool> live)
    {
        var devices = ctx.Devices!;
        int t = ctx.TrackId;
        string pid = devices.GetPluginParameterId(di, p);
        string Text(float v) { string s = devices.GetPluginParameterText(di, p); return s.Length > 0 ? s : Pct(v); }

        float v0 = devices.GetPluginParameter(di, p);
        var value = new TextBlock { Text = Text(v0), Foreground = TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = CellW - 2 };
        var knob = new Knob(v0, 1.0) { Accent = true, Default = devices.GetPluginParameterDefault(di, p), Width = Knob.SizeSecondary, Height = Knob.SizeSecondary };
        knob.ValueChanged += v => { devices.SetPluginParameter(di, p, (float)v); value.Text = Text((float)v); ctx.NotifyChanged(); };
        knob.GestureBegin += () => ctx.TargetTrack?.Automation.BeginWrite(Nota.Engine.AutomationTarget.PluginParameter, di, -1, pid);
        knob.GestureEnd += () => ctx.TargetTrack?.Automation.EndWrite(Nota.Engine.AutomationTarget.PluginParameter, di, -1, pid);
        MidiLearn.Bind(knob, MidiTarget.PluginParam(t, di, p), name);
        ctx.AddDeviceRefresher(() =>
        {
            if (!live() || knob.Dragging) return;
            float v = devices.GetPluginParameter(di, p);
            if (Math.Abs(v - knob.Value) > 1e-4) { knob.Value = v; value.Text = Text(v); }
        });
        var cell = KnobCell(name, knob, value, CellW);
        ToolTip.SetTip(cell, name);
        return cell;
    }

    // A device section: card ground, hairline, radius 6.
    private static Decorator Section(Control child, double pad = 8, bool filled = true)
    {
        var d = filled ? DeviceCardKit.Section(child) : new RuleSection { Filled = false, Child = child };
        d.Padding = new Thickness(pad, 6, pad, pad);
        return d;
    }
}
