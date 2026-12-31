// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — the rack cards. The Instrument Rack (track instrument, kind 3), the
// Audio Effect Rack (a device, builtin kind 5) and the MIDI Effect Rack (a MIDI effect,
// kind 6) share one card, built in the RackCard.*.cs partials (specs/040); this file holds
// their entry points and what the card and the Drum Rack (kind 4, RackCardView.Drum.cs)
// share: the device windows for a chain's instrument and effects, the add menus, Browser
// drops and macro menus. The racks' addressing differs only via IRackAccess. Built
// per-rebuild with a DeviceCardContext; the selected chain, refreshers, drop glow and
// rebuild live in the view behind the context.

using Nota.Engine;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using static Nota.App.DeviceCardKit;
using Nota.App.Presets;
using Nota.Application.Localization;
using Nota.Application.Presets;
using Nota.Application.Samples;

using Nota.Presentation;

namespace Nota.App;

internal sealed partial class RackCardView(DeviceCardContext ctx)
{
    private static readonly string[] RackDeviceNames = { "Nota EQ-3", "Nota EQ-8", "Nota Dynamic EQ-8", "Nota Compressor", "Nota Prism", "Nota Reverb", "Nota Chamber", "Nota Delay", "Nota Utility", "Nota Level", "Nota Lens", "Nota Ceiling", "Nota Shutter", "Nota Valve", "Nota Auto Filter", "Nota Vintage", "Nota Forge", "Nota Crush", "Nota Chorus", "Nota Flanger", "Nota Phaser", "Nota Orbit", "Nota Auto Shift", "Nota Beat Repeat", "Nota Strata", "Nota Vocoder", "Nota Color", "Nota Fusion", "Nota Shifter", "Nota Transient" };
    private static readonly int[] RackDeviceKinds = { 16, 0, 13, 1, 21, 2, 20, 3, 4, 18, 22, 14, 19, 6, 7, 8, 17, 12, 25, 23, 24, 9, 10, 11, 15, 26, 27, 29, 30, 31 };
    private static readonly IBrush RowSel = NotaPalette.Wash(NotaPalette.Accent, 0x22); // selected chain wash

    private readonly DeviceCardContext _ctx = ctx;
    private void BeginUndoGroup() => _ctx.History?.BeginGroup();
    private void EndUndoGroup() => _ctx.History?.EndGroup();
    private bool IsBuiltinSoundParam(int kind, int p) => _ctx.Devices is { } d ? DeviceView.IsBuiltinSoundParam(d, kind, p) : true;
    private static PluginAvailability? RackPlugins => App.Services?.GetService<PluginAvailability>();
    // Nested Drum Racks have their own pad controls and no top-level timing controls.
    private bool Nested => _ctx.NestedDrumRack is not null;
    private int T => _ctx.TrackId;
    // The chosen chain: each shared rack card keeps its own (several racks can sit on one
    // track); the Drum Rack uses the device view's.
    private bool _ownSel;
    private int Sel
    {
        get => _ownSel ? _rs.SelectedChain : _ctx.SelectedChain;
        set { if (_ownSel) _rs.SelectedChain = value; else _ctx.SelectedChain = value; }
    }

    // ---- Instrument Rack (mockup 2p) shared bits ----
    private static readonly IBrush IrHdr = NotaPalette.SurfaceCard;
    private static readonly IBrush IrRail = NotaPalette.SurfaceInset;
    private static readonly IBrush IrInset = NotaPalette.BgSunken;
    private static readonly IBrush IrBorder = NotaPalette.BorderDefault;
    private static readonly IBrush IrField = NotaPalette.GraphBorder;
    private static readonly IBrush IrCard = NotaPalette.SurfaceRaised;
    private static readonly IBrush IrAmber = NotaPalette.Accent;
    private static readonly IBrush IrAmberLit = NotaPalette.AccentBright;   // selection only
    private static readonly IBrush IrTeal = DeviceCardKit.ModInk;
    private static readonly IBrush IrTxt = NotaPalette.TextPrimary;
    private static readonly IBrush IrMuted = NotaPalette.TextTertiary;
    private static readonly IBrush IrRed = NotaPalette.AccentHover;   // a state, not an alert: red is kept for recording and overload
    private readonly System.Collections.Generic.List<Action> _irTick = new();

    // Rebuild on the NEXT dispatcher cycle, never synchronously inside a pointer handler:
    // tearing down the clicked element mid-dispatch corrupts pointer state (a click would
    // "work once" then stop routing). Structural edits from clicks go through this.
    private void DeferRebuild() => Avalonia.Threading.Dispatcher.UIThread.Post(_ctx.RequestRebuild);

    // The palette slot itself, not a copy of its colour: these brushes are handed to
    // Borders that outlive a theme change, and a snapshot would freeze the chain hues.
    private static IBrush ChainHue(int c) => NotaPalette.TrackBrushes[((c % 8) + 8) % 8];
    private static TextBlock IrCap(string t, IBrush? c = null) => new() { Text = NotaText.Label(t), FontSize = 8, FontWeight = FontWeight.Medium, Foreground = c ?? IrMuted, VerticalAlignment = VerticalAlignment.Center };

    // ---- entry points -----------------------------------------------------

    // The rack bodies (700 × 238 under the shared device shell's header, which draws the
    // name, presets and "Rack · N chains").
    public Control BuildInstrumentRackBody(out int chains)
    {
        var a = NewInstrumentRackAccess();
        chains = a.ChainCount();
        return RcBody(BuildRackCard(a, -1));
    }

    private IRackAccess NewInstrumentRackAccess() => _ctx.NestedDrumRack is { ParentChain: int parent } nested
        ? new EffectRackAccess(nested, Nota.Engine.InstrumentRack.NestedRackAddress(parent))
        : new InstrumentRackAccess(_ctx.TargetTrack!.Rack);

    private static bool CurrentInstrument(IRackAccess rack, DeviceEditTarget? target) =>
        rack.BindInstrument is null || target is { IsAvailable: true };

    private static bool CurrentEffect(IRackAccess rack, DeviceEditTarget? target) =>
        rack.BindEffect is null || target is { IsAvailable: true };

    // The shared card fills the shell slot under the header (700 × 238).
    private static Control RcBody(Control card) => new Border { Height = DeviceCardKit.CardH - DeviceCardKit.HeaderH, ClipToBounds = true, Child = card };

    // A minimal device "slot" — name + type + two open buttons (full GUI / param knobs)
    // + macro/bypass footer.
    private Border IrSlot(IBrush dot, string name, string kind, bool dim, Action openGui, Action openParams, Control footerLeft, Action? onDelete = null)
    {
        var head = new DockPanel { LastChildFill = true, Height = 18, Children = {
            new Border { Width = 6, Height = 6, CornerRadius = NotaRadius.Cell, Background = dot, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), [DockPanel.DockProperty] = Dock.Left },
            WithRight(new TextBlock { Text = kind, FontSize = 7, FontWeight = FontWeight.Medium, Foreground = IrMuted, VerticalAlignment = VerticalAlignment.Center }),
            new TextBlock { Text = name, FontSize = 9, FontWeight = FontWeight.SemiBold, Foreground = IrTxt, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } } };
        if (onDelete != null) head.Children.Insert(1, WithRight(SlotDelBtn(onDelete)));
        var headWrap = new Border { BorderBrush = IrBorder, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(6, 0), Child = head };
        Border MiniBtn(string label, Action act)
        {
            var b = new Border { BorderThickness = new Thickness(1), BorderBrush = IrBorder, Background = IrInset, CornerRadius = NotaRadius.Cell, Padding = new Thickness(6, 2), Cursor = new Cursor(StandardCursorType.Hand),
                Child = new TextBlock { Text = label, FontSize = 8, Foreground = NotaPalette.TextSecondary, HorizontalAlignment = HorizontalAlignment.Center } };
            b.PointerPressed += (_, e) => { e.Handled = true; act(); };
            return b;
        }
        var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 4, Children = { MiniBtn("GUI", openGui), MiniBtn("Params", openParams) } };
        var footer = new Border { Height = 14, BorderBrush = IrBorder, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(6, 0), Child =
            new DockPanel { LastChildFill = true, Children = { WithRight(new Glyph(GlyphKind.Grip, 8) { Foreground = IrMuted }), footerLeft } } };
        DockPanel.SetDock(headWrap, Dock.Top); DockPanel.SetDock(footer, Dock.Bottom);
        var slotCard = new Border { Width = 96, Background = IrCard, BorderBrush = IrBorder, BorderThickness = new Thickness(1), CornerRadius = NotaRadius.Group, ClipToBounds = true,
            Child = new DockPanel { LastChildFill = true, Children = { headWrap, footer, center } } };
        if (dim) slotCard.AttachedToVisualTree += (_, _) => Inactive.Set(slotCard, true, interactive: true);   // no opacity for state
        return slotCard;
    }

    // The Remove control in a device slot header (#110): the same one as the track chain's cards.
    private static Border SlotDelBtn(Action onDelete) => DeviceCardKit.RemoveButton(Loc.T("device.rack.remove_device"), onDelete);

    private int MacrosOnTarget(IRackAccess a, int sc, int dev)
    {
        int n = 0;
        for (int m = 0; m < a.MappingCount(); m++) if (a.TryGetMapping(m, out var mm) && mm.Chain == sc && mm.Device == dev) n++;
        return n;
    }

    private Control IrInstrumentSlot(IRackAccess a, int sc)
    {
        int mc = MacrosOnTarget(a, sc, -1);
        var footer = mc > 0 ? new TextBlock { Text = Loc.Plural("device.rack.macros", mc), FontSize = 7, FontWeight = FontWeight.Medium, Foreground = IrTeal, VerticalAlignment = VerticalAlignment.Center }
                            : (Control)new TextBlock { Text = "Instr", FontSize = 7, FontWeight = FontWeight.Medium, Foreground = IrMuted, VerticalAlignment = VerticalAlignment.Center };
        var target = a.BindInstrument?.Invoke(sc);
        Border slot = null!;
        slot = IrSlot(ChainHue(sc), string.IsNullOrEmpty(a.ChainInstrumentName(sc)) ? "Instrument" : a.ChainInstrumentName(sc),
            a.ChainInstrumentKind(sc) < 0 ? "Plug" : "Inst", false,
            () => OpenChainInstrumentGui(a, sc, slot, target), () => OpenChainInstrumentParams(a, sc, slot, target), footer);
        return slot;
    }

    private Control IrDeviceSlot(IRackAccess a, int sc, int d)
    {
        var target = a.BindEffect?.Invoke(sc, d);
        bool byp = a.ChainDeviceBypassed(sc, d);
        int mc = MacrosOnTarget(a, sc, d);
        var footer = mc > 0 ? (Control)new TextBlock { Text = Loc.Plural("device.rack.macros", mc), FontSize = 7, FontWeight = FontWeight.Medium, Foreground = IrTeal, VerticalAlignment = VerticalAlignment.Center }
                            : IrMsBtn("Byp", byp, NotaPalette.TextTertiary, () => SetChainBypass(a, sc, d, target, !byp));
        Border slot = null!;
        slot = IrSlot(byp ? IrMuted : Success, a.ChainDeviceName(sc, d), a.ChainDeviceBuiltinKind(sc, d) < 0 ? "Plug" : "FX", byp,
            () => OpenChainDeviceGui(a, sc, d, slot, target), () => OpenChainDeviceParams(a, sc, d, slot, target), footer,
            () => { if (CurrentEffect(a, target)) { a.RemoveChainDevice(sc, d); DeferRebuild(); } });
        return slot;
    }

    private static readonly IBrush DashIdle = NotaPalette.BorderStrong;

    private Control IrAddDeviceSlot(IRackAccess a, int sc)
    {
        var plus = new Glyph(GlyphKind.Plus, 10) { Foreground = IrMuted };
        var lbl = new TextBlock { Text = "Device", FontSize = 8, Foreground = IrMuted, HorizontalAlignment = HorizontalAlignment.Center };
        var dash = new Avalonia.Controls.Shapes.Rectangle { Stroke = DashIdle, StrokeThickness = 1, StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 3, 2.5 }, RadiusX = NotaRadius.FieldValue, RadiusY = NotaRadius.FieldValue, IsVisible = false };
        var box = new Panel { Width = 52, Cursor = new Cursor(StandardCursorType.Hand), Background = Brushes.Transparent,
            Children = { dash, new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 2, Children = { plus, lbl } } } };

        // The dashed outline shows only while an effect is dragged over the slot (spec 012).
        void Idle() { dash.IsVisible = false; dash.Stroke = DashIdle; dash.Fill = null; plus.Foreground = IrMuted; lbl.Foreground = IrMuted; }
        void Hover() { dash.Stroke = NotaPalette.TextTertiary; plus.Foreground = IrTxt; lbl.Foreground = NotaPalette.TextSecondary; }
        void Drop() { dash.IsVisible = true; dash.Stroke = IrTeal; dash.Fill = NotaPalette.Wash(DeviceCardKit.ModInk, 0x22); plus.Foreground = IrTeal; lbl.Foreground = IrTeal; }

        ToolTip.SetTip(box, Loc.T("device.rack.add_device_click_for_the"));
        box.PointerEntered += (_, _) => Hover();
        box.PointerExited += (_, _) => Idle();
        box.PointerPressed += (_, _) => ShowAddDeviceMenu(a, sc, box);
        DragDrop.SetAllowDrop(box, true);
        DragDrop.AddDragOverHandler(box, (_, e) => { if (!BrowserView.IsBrowserDrag || !IsEffect(BrowserView.CurrentDrag)) { e.DragEffects = DragDropEffects.None; return; } e.DragEffects = DragDropEffects.Copy; e.Handled = true; _ctx.HideDropGlow(); Drop(); });
        DragDrop.AddDragLeaveHandler(box, (_, _) => Idle());
        DragDrop.AddDropHandler(box, (_, e) => { Idle(); if (BrowserView.CurrentDrag is { } it && IsEffect(it)) { DropEffectOnChain(a, sc, it); e.Handled = true; } });
        return box;
    }

    // Add-device menu: built-in effects + a "Plug-ins" submenu of installed effect plug-ins.
    private void ShowAddDeviceMenu(IRackAccess a, int sc, Control anchor, bool withPaste = false)
    {
        var f = new MenuFlyout();
        if (withPaste && ClipboardKind is 1 or 4) { f.Items.Add(RcPasteItem(sc)); f.Items.Add(new Separator()); }
        for (int k = 0; k < RackDeviceNames.Length; k++)
        {
            int kk = RackDeviceKinds[k];
            var mi = new MenuItem { Header = RackDeviceNames[k] };
            mi.Click += (_, _) => { a.AddChainDevice(sc, kk); _ctx.RequestRebuild(); };
            f.Items.Add(mi);
        }
        if (a.HostsPlugins && RackPlugins is { } plugins)
        {
            var sub = new MenuItem { Header = Loc.T("device_chain.move.plug_ins") };
            foreach (var entry in plugins.Entries().Where(p => !p.IsInstrument))
            {
                var mi = new MenuItem { Header = $"{entry.Name} ({entry.Format})" };
                mi.Click += (_, _) =>
                {
                    int index = plugins.EnabledIndex(entry.Id);
                    if (index >= 0 && a.AddPluginChainDevice(sc, index) >= 0) _ctx.RequestRebuild();
                };
                sub.Items.Add(mi);
            }
            if (sub.Items.Count > 0) { f.Items.Add(new Separator()); f.Items.Add(sub); }
        }
        f.ShowAt(anchor, showAtPointer: true);
    }

    private static readonly InstrumentCardFactory _irFactory = new();
    private static readonly DeviceCardFactory _irDeviceFactory = new();

    // Full GUI: hosted plug-in → its native window; built-in Sampler → the tabbed editor
    // (drop-to-load); other built-ins use their editor in the device window, with presets
    // and the S / L switch where the instrument supports it.
    private void OpenChainInstrumentGui(IRackAccess a, int sc, Control anchor, DeviceEditTarget? target)
    {
        if (target is not { IsAvailable: true, Instrument: { } initial }) return;
        if (target.BuiltinKind is not int ik)
        {
            target.TryOpenPluginEditor();
            return;
        }
        if (ik == 1) { OpenChainSamplerWindow(a, anchor, sc, initial); return; }
        if (ik == 4 && a is InstrumentRackAccess && !Nested) { OpenNestedDrumRackWindow(a, sc, anchor); return; }
        string nm = string.IsNullOrEmpty(a.ChainInstrumentName(sc)) ? "Instrument" : a.ChainInstrumentName(sc);
        var strategy = _irFactory.Resolve(ik, true);
        var instrument = initial;
        var editor = new InstrumentCardEditing(_ctx, instrument);
        void Rebind(Nota.Engine.ChainInstrument replacement)
        {
            instrument = replacement;
            editor.Rebind(replacement);
        }
        DeviceWindow win = null!;
        var presets = InstrumentPresets(a, sc, ik, () => instrument, Rebind);
        presets?.Refill = () => win.Refill();
        win = new DeviceWindow(nm, _ctx.TargetTrack?.Name ?? "", strategy.Subtitle, tickReg =>
        {
            bool two = editor.ViewIndex >= 0;
            bool mini = editor.IsMini;
            double w = strategy.BodyOnly ? strategy.WidthFor(mini) : 700;
            if (!editor.IsAvailable) return new DeviceWindowPage(new Border(), w, CardBodyH);
            return new DeviceWindowPage(BuildChainInstrumentBespoke(a, ik, sc, () => instrument, Rebind, tickReg, w, () => win.Refill()), w, CardBodyH, presets,
                two ? new DeviceWindowSize(mini, editor.SetMini) : null);
        }, status: () => InstrumentStatus(a, sc, editor, strategy)) { ContextTrackId = T };
        win.ShowFrom(anchor);
    }

    private const double CardBodyH = DeviceCardKit.CardH - DeviceCardKit.HeaderH;

    // A nested Drum Rack window follows its instrument identity when its chain moves.
    private void OpenNestedDrumRackWindow(IRackAccess a, int sc, Control anchor)
    {
        if (_ctx.TargetTrack is not { } track || track.Rack.GetChainInstrumentTarget(sc) is not { BuiltinKind: 4 } initial) return;
        int chain = sc;
        int Resolve()
        {
            if (!track.IsAvailable) return -1;
            if (track.Rack.GetChainInstrumentTarget(chain)?.Identity == initial.Identity) return chain;
            for (int c = 0; c < a.ChainCount(); c++)
                if (track.Rack.GetChainInstrumentTarget(c)?.Identity == initial.Identity) return chain = c;
            return chain = -1;
        }
        int sel = 0;
        var kits = App.Services?.GetService<IDrumKits>();
        var samples = App.Services?.GetService<SampleProvenance>();
        DeviceWindow win = null!;
        win = new DeviceWindow("Nota Drum Rack", track.Name, "Drums", tickReg =>
        {
            int at = Resolve();
            if (at < 0 || track.Rack.GetNestedDrumRack(at) is not { } rack)
                return new DeviceWindowPage(new TextBlock { Text = Loc.T("device.rack.this_drum_rack_is_no"), Foreground = TextTertiary, Margin = new Thickness(12) }, 700, CardBodyH);
            tickReg(() => { if (Resolve() != at) win.Refill(); });
            var refreshers = new List<Action>();
            var ctx = new DeviceCardContext(T, tickReg, _ctx.NotifyChanged, (_, _, _, _) => { }, _ => { }, _ => { }, () => sel, v => sel = v,
                refreshers.Add, () => { foreach (var r in refreshers) r(); }, () => Avalonia.Threading.Dispatcher.UIThread.Post(() => { win.Refill(); _ctx.RequestRebuild(); }),
                _ => { }, () => { }, _ctx.Factory, _ctx.Status, targetTrack: track, nestedDrumRack: rack, tracks: _ctx.Tracks,
                midi: _ctx.Midi, transport: _ctx.Transport, audio: _ctx.Audio, samples: _ctx.Samples,
                mixer: _ctx.Mixer, history: _ctx.History, servicePluginLoads: _ctx.ServicePluginLoads, userPresets: _ctx.UserPresets);
            tickReg(() => { if (rack.IsAvailable) foreach (var r in refreshers) r(); });
            var body = new RackCardView(ctx).BuildDrumRackBody(out _);
            IPresetSource? presets = kits is null || samples is null ? null : new ChainPresets(
                $"{T}:nested:{initial.Identity}", DeviceChainView.KitEntries(kits), () => rack.IsAvailable,
                id =>
                {
                    BeginUndoGroup();
                    try { kits.LoadRack(rack, samples, id, out string warn); return warn; }
                    finally { EndUndoGroup(); }
                },
                _ctx.Status, applied: () => { sel = 0; win.Refill(); _ctx.RequestRebuild(); }, _ctx.UserPresets)
                { Held = () => rack.IsAvailable ? kits.IdentifyRack(rack) : "" };
            return new DeviceWindowPage(new Border { Width = 700, Height = CardBodyH, ClipToBounds = true, Child = body }, 700, CardBodyH, presets);
        }, status: () => Resolve() is var at && at >= 0 && track.Rack.GetNestedDrumRack(at) is { } rack
            ? Loc.F("device.rack.pads", ChainLocation(a, at), rack.ChainCount) : "Removed") { ContextTrackId = T };
        win.ShowFrom(anchor);
    }

    // ---- device window: where the device lives + a live line for its status bar ----

    // "Drum Rack · pad C1 Kick", "Instrument Rack · chain 2 Lead", "Audio Effect Rack ·
    // chain 1", "Nota Rhythm · voice 3".
    private string ChainLocation(IRackAccess a, int sc)
    {
        switch (a)
        {
            case IRackAccess { HasInstrumentChains: true }:
                string n = a.ChainName(sc);
                if (Nested || _ctx.Devices?.InstrumentKind == 4)
                    return Loc.F("device.rack.drum_rack_pad", NoteName(a.ChainTriggerNote(sc)), n.Length > 0 ? " " + n : "");
                return Loc.F("device.rack.instrument_rack_chain", sc + 1, n.Length > 0 ? " " + n : "");
            case EffectRackAccess:
                return Loc.F("device.rack.audio_effect_rack_chain", sc + 1);
            case RhythmVoiceAccess:
                return Loc.F("device.rack.nota_rhythm_voice", sc + 1);
            default:
                return Loc.F("device.rack.chain_n", sc + 1);
        }
    }

    private string InstrumentStatus(IRackAccess a, int sc, InstrumentCardEditing editor, IInstrumentCard strategy)
    {
        if (!editor.IsAvailable) return "";
        string where = ChainLocation(a, sc);
        int v = editor.VoiceCount;
        if (v < 0) return where;
        string voices = strategy.VoiceLabel(editor, v) ?? $"{v}/16";
        return Loc.F("device.rack.voices", where, voices);
    }

    private string DeviceStatus(IRackAccess a, int sc, int d)
    {
        int n = a.ChainDeviceCount(sc);
        return d < n ? Loc.F("device.rack.effect_of", ChainLocation(a, sc), d + 1, n) : ChainLocation(a, sc);
    }

    // A chain effect's bypass for its window; a flip there rebuilds the rack card so the
    // slot follows (the window reads the state live, so a flip on the card follows too).
    private DeviceWindowBypass ChainDeviceBypass(IRackAccess a, int sc, int d, DeviceEditTarget? target) => new(
        () => target?.IsBypassed ?? (a.BindEffect is null && d < a.ChainDeviceCount(sc) && a.ChainDeviceBypassed(sc, d)),
        b => SetChainBypass(a, sc, d, target, b));

    private void SetChainBypass(IRackAccess a, int sc, int d, DeviceEditTarget? target, bool bypassed)
    {
        if (target is not null)
        {
            if (!target.TrySetBypassed(bypassed)) return;
        }
        else
        {
            if (a.BindEffect is not null || d >= a.ChainDeviceCount(sc)) return;
            a.SetChainDeviceBypassed(sc, d, bypassed);
        }
        DeferRebuild();
    }

    // ---- full-UI popup header: the device's name + its preset picker ----

    // A chain slot's presets, shown by the window's picker. The key names the slot (rack addressing +
    // chain + device + kind) so the header remembers the last preset applied. Applying one re-fills the
    // window (so every control shows the new values) and nudges the rack's inline faders.
    private ChainPresets SlotPresets(string key, IReadOnlyList<PresetEntry> items, Func<DeviceEditTarget?> target, PresetTarget made,
        Func<string, string> apply, Func<string, string> applyFile, Func<string>? held = null, Func<int, bool>? isSound = null, Action<(int Index, float Value)[]>? write = null)
        => new(key, items, () => target() is { IsAvailable: true }, apply, _ctx.Status,
            applied: _ctx.InvokeRackParamRefreshers, _ctx.UserPresets, made, applyFile)
        {
            Held = held,
            Sound = isSound is null || write is null ? null : () => target() is { IsAvailable: true } now
                ? new ParameterSnapshot(now, ChainPresets.LoadedIn(key), isSound, write) : null,
        };

    // Instruments whose presets carry more than parameters: a sample, a program, a pattern.
    private static bool IsParameterOnly(int instrumentKind) =>
        instrumentKind is not (SamplerModel.Kind or 4 or 10 or MosaicModel.Kind or Nota.Application.Twin.TwinMatrix.Kind or (int)Nota.Engine.InstrumentKind.Custom);

    private ChainPresets? InstrumentPresets(IRackAccess a, int sc, int ik,
        Func<Nota.Engine.ChainInstrument?>? current = null, Action<Nota.Engine.ChainInstrument>? onReplaced = null)
    {
        string key = $"{a.GetType().Name}:{T}:{a.AutomationDeviceIndex}:{sc}:i{ik}";
        if (current?.Invoke() is null || _ctx.Factory is not { } factory
            || (_ctx.History ?? App.Services?.GetService<Nota.Engine.EditHistory>()) is not { } history
            || (_ctx.Samples ?? App.Services?.GetService<SampleProvenance>()) is not { } samples)
            return null;

        Nota.Engine.ChainInstrument Now() => current()!;
        string ApplyFactory(string id) => factory.ApplyRackInstrumentInPlace(Now(), history, samples, id, onReplaced);
        string ApplyFile(string path) => (_ctx.UserPresets?.Store ?? App.Services?.GetService<IPresetStore>())
            ?.ApplyRackInstrumentFileInPlace(Now(), path, onReplaced) ?? Loc.T("device_chain.instruments.presets_are_unavailable");
        var made = new PresetTarget(PresetSurfaceKind.Instrument, ik);
        if (ik != MosaicModel.Kind)
        {
            var items = PresetEntry.Factory(factory, PresetSurfaceKind.Instrument, ik).ToList();
            return items.Count == 0 ? null : SlotPresets(key, items, () => Now().Target, made, ApplyFactory, ApplyFile,
                isSound: IsParameterOnly(ik) ? i => !InstrumentView.IsViewParam(Now().GetParameterId(i)) : null,
                write: values => Now().Edit().WriteParameters(values));
        }

        string Init()
        {
            string warning = ApplyFactory(factory.All().First(p => p.IsInstrument && p.BuiltinKind == ik && p.DisplayName == "Init").Id);
            if (warning.Length == 0 && Now() is { Target.IsAvailable: true } inst
                && inst.ReplaceMosaicProgram("") is { } replacement)
                onReplaced?.Invoke(replacement);
            return warning;
        }
        var presets = DeviceChainView.MosaicPresetsFor(factory, App.Services?.GetService<IMosaicPacks>(), () => Now().GetMosaicProgram(),
            ApplyFactory, ApplyFile, Init);
        return SlotPresets(key, [new PresetEntry("init:", "Init", "", PresetOrigin.Init), .. presets.Items], () => Now().Target, made,
            id => id == "init:" ? Init() : presets.Apply(id), ApplyFile, held: presets.Current);
    }
    private const int FusionKind = 29;   // its patch is more than parameters

    private ChainPresets? DevicePresets(IRackAccess a, int sc, int d, int kind, DeviceEditTarget target)
    {
        if (_ctx.Factory is not { } factory || target.AudioEffect is not { } effect) return null;
        var items = PresetEntry.Factory(factory, PresetSurfaceKind.Effect, kind).ToList();
        const DeviceParamFlags notSound = DeviceParamFlags.EditorView | DeviceParamFlags.NoPreset;
        return items.Count == 0 ? null : SlotPresets($"{a.GetType().Name}:{T}:{a.AutomationDeviceIndex}:{sc}:{d}:d{kind}", items, () => target,
            new PresetTarget(PresetSurfaceKind.Effect, kind), id => factory.ApplyRackEffectInPlace(target, id),
            path => _ctx.UserPresets?.Store.ApplyRackEffectFileInPlace(target, path) ?? "",
            isSound: kind == FusionKind ? null : i => ((DeviceParamFlags)effect.GetParameterFlags(i) & notSound) == 0,
            // No undo step: the engine keeps no history of an effect inside a chain, its knobs included.
            write: values => { foreach (var (index, value) in values) target.TrySetParameter(index, value); });
    }

    // The local tick drives the editor's graphs and parameter controls. RequestRebuild
    // refills the window after changes such as switching Twin's layout.
    private Control BuildChainInstrumentBespoke(IRackAccess rack, int ik, int sc,
        Func<Nota.Engine.ChainInstrument> currentInstrument, Action<Nota.Engine.ChainInstrument> onReplaced,
        Action<Action> tickReg, double width = 700, Action? rebuild = null)
    {
        var faders = new System.Collections.Generic.List<(int i, Knob k, TextBlock v, Func<float, string>? fmt)>();
        Action? viz = null;
        Action requestRebuild = rebuild is null ? () => { } : () => Avalonia.Threading.Dispatcher.UIThread.Post(rebuild);
        var ctx = new DeviceCardContext(T, tickReg, () => { }, (i, k, v, f) => faders.Add((i, k, v, f)), v => viz = v,
            _ => { }, () => 0, _ => { }, tickReg, () => { }, requestRebuild, _ => { }, () => { }, _ctx.Factory,
            targetTrack: _ctx.TargetTrack, tracks: _ctx.Tracks, chainInstrument: currentInstrument(),
            rackInstrumentLearnTarget: p => ChainInstrumentLearnTarget(rack, sc, p),
            midi: _ctx.Midi, transport: _ctx.Transport, audio: _ctx.Audio, samples: _ctx.Samples,
            mixer: _ctx.Mixer, history: _ctx.History, servicePluginLoads: _ctx.ServicePluginLoads,
            onChainInstrumentReplaced: onReplaced);
        var body = _irFactory.Resolve(ik, true).Build(ctx);
        tickReg(() =>
        {
            var instrument = currentInstrument();
            if (!instrument.Target.IsAvailable) return;
            viz?.Invoke();
            foreach (var (index, knob, value, format) in faders)
            {
                if (knob.Dragging || !instrument.Target.TryGetParameter(index, out float parameter)
                    || Math.Abs(parameter - knob.Value) <= 1e-3) continue;
                knob.Value = parameter;
                value.Text = (format ?? Pct)(parameter);
            }
        });
        return new Border { Width = width, Height = CardBodyH, Background = NotaPalette.BgApp, ClipToBounds = true, Child = body };
    }

    // Sampler pop-out that also accepts a dropped sample file (browser or Finder) → load it
    // into the chain's Sampler and rebuild the editor.
    private void OpenChainSamplerWindow(IRackAccess a, Control anchor, int sc, Nota.Engine.ChainInstrument instrument)
    {
        if (_ctx.Audio is not { } audio) return;
        var acc = new ChainSamplerAccess(instrument, p => ChainInstrumentLearnTarget(a, sc, p), _ctx.Samples);
        var strategy = _irFactory.Resolve(1, true);
        DeviceWindow win = null!;
        win = new DeviceWindow("Nota Sampler", _ctx.TargetTrack?.Name ?? "", strategy.Subtitle, tickReg =>
        {
            if (!acc.Instrument.Target.IsAvailable) return new DeviceWindowPage(new Border(), 700, CardBodyH);
            var presets = InstrumentPresets(a, sc, 1, () => acc.Instrument, acc.Rebind);
            presets?.Refill = () => win.Refill();
            var wrap = new Border { Width = 700, Height = CardBodyH, Background = NotaPalette.BgApp, ClipToBounds = true, Child = SamplerInstrumentCard.BuildEditor(audio, _ctx.Samples, acc, tickReg) };
            DragDrop.SetAllowDrop(wrap, true);
            DragDrop.AddDragOverHandler(wrap, (_, e) => { if (!BrowserView.IsAcceptableDrag(e)) { e.DragEffects = DragDropEffects.None; return; } e.DragEffects = DragDropEffects.Copy; e.Handled = true; });
            DragDrop.AddDropHandler(wrap, (_, e) => { foreach (var it in BrowserView.DroppedItems(e)) if (it.Kind == Nota.Presentation.BrowserItemKind.Sample) { acc.LoadSample(it.Path); win.Refill(); break; } e.Handled = true; });
            return new DeviceWindowPage(wrap, 700, CardBodyH, presets);
        }, status: () => InstrumentStatus(a, sc, new InstrumentCardEditing(_ctx, acc.Instrument), strategy)) { ContextTrackId = T };
        win.ShowFrom(anchor);
    }
    private void OpenChainInstrumentParams(IRackAccess a, int sc, Control anchor, DeviceEditTarget? target)
    {
        if (target is not { IsAvailable: true, Instrument: { } instrument }) return;
        string nm = string.IsNullOrEmpty(a.ChainInstrumentName(sc)) ? "Instrument" : a.ChainInstrumentName(sc);
        var editor = new InstrumentCardEditing(_ctx, instrument);
        var strategy = _irFactory.Resolve(target.BuiltinKind ?? -1, true);
        OpenParamWindow(anchor, nm, target.ParameterCount, (p, live) => RackInstParamRow(a, sc, p, target, live),
            () => InstrumentStatus(a, sc, editor, strategy));
    }

    private MidiTarget? ChainInstrumentLearnTarget(IRackAccess rack, int chain, int parameter)
    {
        if (_ctx.NestedDrumRack?.ParentChain is int parent)
            return MidiTarget.NestedRackInstrumentParam(T, parent, chain, parameter);
        return rack.RackAddress is int address ? MidiTarget.RackChainInstrumentParam(T, address, chain, parameter) : null;
    }
    private void OpenChainDeviceGui(IRackAccess a, int sc, int d, Control anchor, DeviceEditTarget? target)
    {
        if (target is not { IsAvailable: true }) return;
        if (target.BuiltinKind is not int kind)
        {
            target.TryOpenPluginEditor();
            return;
        }
        string nm = a.ChainDeviceName(sc, d);
        var strategy = _irDeviceFactory.Resolve(kind);
        DeviceWindow win = null!;
        var presets = DevicePresets(a, sc, d, kind, target);
        presets?.Refill = () => win.Refill();
        win = new DeviceWindow(nm, _ctx.TargetTrack?.Name ?? "", strategy.Subtitle ?? "", tickReg =>   // built-in → its real device card
        {
            double w = strategy.AutoWidth ? double.NaN : strategy.Width;
            return new DeviceWindowPage(BuildChainDeviceBespoke(a, sc, d, strategy, target, tickReg), w, CardBodyH, presets);
        }, ChainDeviceBypass(a, sc, d, target), () => CurrentEffect(a, target) ? DeviceStatus(a, sc, d) : "") { ContextTrackId = T };
        win.ShowFrom(anchor);
    }

    private Control BuildChainDeviceBespoke(IRackAccess a, int sc, int d, IDeviceBody strategy,
        DeviceEditTarget target, Action<Action> tickReg)
    {
        MidiTarget? LearnTarget(int parameter)
        {
            if (!target.IsAvailable) return null;
            if (_ctx.NestedDrumRack?.ParentChain is int parent)
                return MidiTarget.NestedRackDeviceParam(T, parent, sc, d, parameter);
            if (a is RhythmVoiceAccess) return MidiTarget.RhythmVoiceDeviceParam(T, sc, d, parameter);
            return a.RackAddress is int rack ? MidiTarget.RackChainDeviceParam(T, rack, sc, d, parameter) : null;
        }
        var ctx = new DeviceCardContext(T, tickReg, () => { }, (_, _, _, _) => { }, _ => { }, _ => { },
            () => sc, _ => { }, tickReg, () => { }, () => { }, _ => { }, () => { }, _ctx.Factory,
            status: _ctx.Status, targetTrack: _ctx.TargetTrack, rackEffect: target, rackEffectLearnTarget: LearnTarget, chainEffect: true, tracks: _ctx.Tracks,
            midi: _ctx.Midi, transport: _ctx.Transport, audio: _ctx.Audio, samples: _ctx.Samples,
            mixer: _ctx.Mixer, history: _ctx.History, servicePluginLoads: _ctx.ServicePluginLoads);
        var body = strategy.Build(ctx, a.AutomationDeviceIndex);
        // As in the device chain: the almanac body inset (6) unless the body pads itself.
        return strategy.FullBleed ? body : new Border { Padding = new Thickness(NotaSpace.DeviceInset), Child = body };
    }
    private void OpenChainDeviceParams(IRackAccess a, int sc, int d, Control anchor, DeviceEditTarget? target)
    {
        if (!CurrentEffect(a, target)) return;
        string dnm = a.ChainDeviceName(sc, d);
        int kind = a.ChainDeviceBuiltinKind(sc, d);
        int[] parameters = Enumerable.Range(0, target?.ParameterCount ?? a.ChainDeviceParamCount(sc, d))
            .Where(p => kind < 0 || IsBuiltinSoundParam(kind, p)).ToArray();
        OpenParamWindow(anchor, dnm, parameters.Length, (p, live) => RackDeviceParamRow(a, sc, d, parameters[p], target, live),
            () => CurrentEffect(a, target) ? DeviceStatus(a, sc, d) : "", ChainDeviceBypass(a, sc, d, target));
    }

    private void ShowAddChainMenu(IRackAccess a, Control anchor)
    {
        var f = new MenuFlyout();
        void Add(string h, int k) { var mi = new MenuItem { Header = h }; mi.Click += (_, _) => { int c = a.AddChain(k); if (c >= 0) Sel = c; _ctx.RequestRebuild(); }; f.Items.Add(mi); }
        Add("Nota Volt", 6); Add("Nota Sampler", 1); Add("Nota Physical", 2); Add("Nota Aurora", 5);
        Add("Nota Pendulum", 8); Add("Nota Operator", 9); Add("Nota Grain", 10); Add("Nota Flux", 11); Add("Nota Monolith", 13); Add("Nota Pentad", 14); Add("Nota Consort", 15); Add("Nota Keys", 16); Add("Nota Twin", 18);
        Add("Nota Mosaic", 17);
        f.Items.Add(new Separator()); Add("Nota Drum Rack", 4);   // racks nest one level (specs/041)
        f.ShowAt(anchor, showAtPointer: true);
    }

    private static Control WithRight(Control c) { DockPanel.SetDock(c, Dock.Right); return c; }
    private static Control WithCol(Control c, int col) { Grid.SetColumn(c, col); return c; }

    private Border IrMsBtn(string t, bool on, SolidColorBrush fill, Action onClick)
    {
        var b = new Border { MinWidth = 13, Height = 12, CornerRadius = NotaRadius.Field, BorderThickness = new Thickness(1), BorderBrush = on ? fill : NotaPalette.BorderStrong, Background = on ? fill : IrCard, Cursor = new Cursor(StandardCursorType.Hand),
            Child = new TextBlock { Text = t, FontSize = 7, FontWeight = FontWeight.Medium, Foreground = on ? NotaPalette.InkOn(fill) : NotaPalette.TextSecondary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(3, 0) } };
        b.PointerPressed += (_, e) => { e.Handled = true; onClick(); };
        return b;
    }

    // ---- second view: Macro map (mockup 2p card 2) ----
    // Audio Effect Rack body (a device, kind 5): wrapped by the view's DeviceShell.
    // Audio Effect Rack (mockup 2r): the shared device shell provides the header; this
    // body is the macro strip + (chains | devices | rack rail), with a MODE switch
    // (Parallel / Series / Select). Series swaps the body for stacked chain columns.
    public Control BuildEffectRackBody(int di) => RcBody(BuildRackCard(
        new EffectRackAccess(_ctx.TargetTrack!.Devices.EffectRackAt(di), di), di));

    public Control BuildMidiRackBody(int mi) => RcBody(BuildRackCard(
        new MidiRackAccess(_ctx.TargetTrack!.Devices.MidiRackAt(mi), mi), mi));

    // A roomy, non-bespoke "full UI": every param as a knob in a 3-column grid (the name
    // is on the device window's title bar).
    private static Control ParamGridContent(int count, Func<int, Control> row)
    {
        var wrap = new WrapPanel { MaxWidth = 456 };
        for (int p = 0; p < count; p++) wrap.Children.Add(new Border { Width = 148, Margin = new Thickness(2, 3), Child = row(p) });
        var scroll = new ScrollViewer { Content = wrap, MaxHeight = 360, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        return new Border { Padding = new Thickness(10), Child = scroll };
    }

    // Every param as knobs, in the device window (no presets or sizes: it is not the card). The
    // rows refresh with the window, which outlives the card it was opened from.
    private void OpenParamWindow(Control anchor, string name, int count, Func<int, Action<Action>, Control> row, Func<string> status, DeviceWindowBypass? bypass = null)
    {
        var win = new DeviceWindow(name, _ctx.TargetTrack?.Name ?? "", "Params",
            live => new DeviceWindowPage(ParamGridContent(count, p => row(p, live)), 476, double.NaN), bypass,
            () => Loc.F("common.pattern_n", status(), Loc.Plural("device.rack.parameters", count))) { ContextTrackId = T };
        win.ShowFrom(anchor);
    }

    // A compact device-area card: 24px header (title + optional controls) over a
    // scrollable body.
    private Border DeviceCardShell(string title, Control? headerRight, Control body, double width)
    {
        var titleTb = new TextBlock { Text = title, FontSize = 9, FontWeight = FontWeight.SemiBold, Foreground = TextPrimary, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var headerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        headerGrid.Children.Add(titleTb);
        if (headerRight != null) { Grid.SetColumn(headerRight, 1); headerGrid.Children.Add(headerRight); }
        var headerBar = new Border { Height = 24, BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(7, 0), Child = headerGrid };
        var bodyHost = new Border
        {
            Padding = new Thickness(8),
            Child = new ScrollViewer
            {
                Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 10, 0),   // reserve room so the thin scrollbar never floats over the M map chips
            },
        };
        var stack = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        stack.Children.Add(headerBar);
        Grid.SetRow(bodyHost, 1); stack.Children.Add(bodyHost);
        return new Border
        {
            Width = width, Background = Card2, BorderBrush = BorderDef, BorderThickness = new Thickness(1),
            CornerRadius = NotaRadius.Group, ClipToBounds = true, Child = stack,
        };
    }

    // ---- macros -----------------------------------------------------------
    // A macro rides the rack's plugin-param surface (index == macro), so setting
    // it applies mappings AND it automates/records like any param.
    private Control MacroCell(IRackAccess a, int m)
    {
        int di = a.AutomationDeviceIndex;
        float v = _ctx.Devices?.GetPluginParameter(di, m) ?? 0f;
        var val = new TextBlock { Text = Pct(v), FontSize = 9, Foreground = TextPrimary, HorizontalAlignment = HorizontalAlignment.Right };
        val.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        top.Children.Add(new TextBlock { Text = "M" + (m + 1), FontSize = 9, FontWeight = FontWeight.SemiBold, Foreground = TextTertiary });
        Grid.SetColumn(val, 1); top.Children.Add(val);

        var bar = new Knob(v, 1.0) { Accent = true, HorizontalAlignment = HorizontalAlignment.Center };
        string pid = "macro" + (m + 1);
        bar.ValueChanged += x =>
        {
            _ctx.Devices?.SetPluginParameter(di, m, (float)x); val.Text = Pct((float)x);
            _ctx.InvokeRackParamRefreshers();   // mapped param faders follow the macro live
        };
        bar.GestureBegin += () => _ctx.TargetTrack?.Automation.BeginWrite(Nota.Engine.AutomationTarget.PluginParameter, di, -1, pid);
        bar.GestureEnd += () => _ctx.TargetTrack?.Automation.EndWrite(Nota.Engine.AutomationTarget.PluginParameter, di, -1, pid);
        // A macro rides the rack's plugin-param surface, so it's MIDI-learnable like any
        // plugin param — this is the in-model path for driving nested chain params over MIDI
        // (map a param to a macro, then learn the macro).
        if (!Nested) MidiLearn.Bind(bar, MidiTarget.PluginParam(T, di, m), "Macro " + (m + 1));
        bar.Format = x => Pct((float)x);
        ValueEntry.Attach(bar, "Macro " + (m + 1), val);
        if (di < 0) _ctx.AddInstFader(m, bar, val);   // live-refresh follows the instrument-rack macros

        var host = new StackPanel { Width = 92, Spacing = 2, Children = { top, bar, MappingLabel(a, m) } };
        host.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(host).Properties.IsRightButtonPressed) { e.Handled = true; ShowMacroMenu(a, host, m); }
        };
        ToolTip.SetTip(host, Loc.T("device.rack.drag_to_set_right_click"));
        return host;
    }

    private Control MappingLabel(IRackAccess a, int m)
    {
        string text = "";
        int count = 0, lastChain = -1, lastDev = -2, lastParam = -1;
        int n = a.MappingCount();
        for (int i = 0; i < n; i++)
            if (a.TryGetMapping(i, out var mm) && mm.Macro == m)
            { count++; lastChain = mm.Chain; lastDev = mm.Device; lastParam = mm.Parameter; }
        if (count == 1)
        {
            string pn = lastDev == RackMapping.PadControls && lastParam is >= 0 and < 4
                ? DrumPadParameters.Names[lastParam]
                : lastDev < 0
                ? a.ChainInstrumentParamName(lastChain, lastParam)
                : a.ChainDeviceParamName(lastChain, lastDev, lastParam);
            text = $"→ C{lastChain + 1} {pn}";
        }
        else if (count > 1) text = Loc.Plural("device.rack.params", count);
        return new TextBlock { Text = text, FontSize = 8, Foreground = DeviceCardKit.ModInkBright, TextTrimming = TextTrimming.CharacterEllipsis };
    }

    private void ShowMacroMenu(IRackAccess a, Control anchor, int m)
    {
        var f = new MenuFlyout();
        f.Items.Add(MenuKit.Header(a.MacroName(m), null, $"Macro · {m + 1}"));
        f.Items.Add(new Separator());
        var map = new MenuItem { Header = Loc.T("device.rack.map_to_parameter") };
        int chains = a.ChainCount();
        for (int c = 0; c < chains; c++)
        {
            var chainItem = new MenuItem { Header = Loc.F("device.rack.chain", c + 1) };
            if (a.HasInstrumentChains)
            {
                var instItem = new MenuItem { Header = a.ChainInstrumentName(c) };
                int ipc = a.ChainInstrumentParamCount(c);
                for (int p = 0; p < ipc; p++)
                {
                    int cc = c, pp = p;
                    var pit = new MenuItem { Header = a.ChainInstrumentParamName(c, p) };
                    pit.Click += (_, _) => { RcAddMapping(m, cc, -1, pp, 0f, 1f); _ctx.RequestRebuild(); };
                    instItem.Items.Add(pit);
                }
                if (ipc > 0) chainItem.Items.Add(instItem);
            }
            int dc = a.ChainDeviceCount(c);
            for (int d = 0; d < dc; d++)
            {
                var dItem = new MenuItem { Header = a.ChainDeviceName(c, d) };
                int dpc = a.ChainDeviceParamCount(c, d);
                int kind = a.ChainDeviceBuiltinKind(c, d);
                for (int p = 0; p < dpc; p++)
                {
                    if (!IsBuiltinSoundParam(kind, p)) continue;
                    string name = a.ChainDeviceParamName(c, d, p);
                    int cc = c, dd = d, pp = p;
                    float lo = a.ChainDeviceParamMin(c, d, p), hi = a.ChainDeviceParamMax(c, d, p);
                    var pit = new MenuItem { Header = name };
                    pit.Click += (_, _) => { RcAddMapping(m, cc, dd, pp, lo, hi); _ctx.RequestRebuild(); };
                    dItem.Items.Add(pit);
                }
                if (dpc > 0) chainItem.Items.Add(dItem);
            }
            map.Items.Add(chainItem);
        }
        f.Items.Add(map);
        if (a.Kind != RackKind.Instrument)
        {
            var sel = new MenuItem { Header = Loc.T("device.rack.map_to_the_selector") };
            sel.Click += (_, _) => { RcAddMapping(m, 0, RackMapping.RackControl, 0, 0f, 1f); _ctx.RequestRebuild(); };
            f.Items.Add(sel);
        }

        int mapped = 0, n = a.MappingCount();
        for (int i = 0; i < n; i++) if (a.TryGetMapping(i, out var mm) && mm.Macro == m) mapped++;
        if (mapped > 0)
        {
            f.Items.Add(new Separator());
            f.Items.Add(MenuKit.Danger(Loc.Plural("device.rack.clear_mappings", mapped), GlyphKind.Trash,
                () => { ClearMacroMappings(a, m); _ctx.RequestRebuild(); }));
        }
        f.ShowAt(anchor, showAtPointer: true);
    }

    private static void ClearMacroMappings(IRackAccess a, int m)
    {
        for (int i = a.MappingCount() - 1; i >= 0; i--)
            if (a.TryGetMapping(i, out var mm) && mm.Macro == m) a.RemoveMapping(i);
    }

    private static bool IsEffect(Nota.Presentation.BrowserItem? item) =>
        item is { IsSaved: false, Kind: Nota.Presentation.BrowserItemKind.BuiltinEffect or Nota.Presentation.BrowserItemKind.PluginEffect };   // a Patch row can't load into a chain yet

    /// <summary>One chain's insert effects as a row of device slots, then the add slot — the
    /// Drum Rack pad's chain strip without its instrument. Nota Rhythm shows a voice's FX with
    /// it, through <see cref="RhythmVoiceAccess"/>.</summary>
    public Control BuildEffectStrip(IRackAccess a, int chain)
    {
        var slots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        for (int d = 0; d < a.ChainDeviceCount(chain); d++) slots.Children.Add(IrDeviceSlot(a, chain, d));
        slots.Children.Add(IrAddDeviceSlot(a, chain));
        return new ScrollViewer { Content = slots, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }

    private void DropEffectOnChain(IRackAccess a, int chain, Nota.Presentation.BrowserItem item)
    {
        if (item.Kind == Nota.Presentation.BrowserItemKind.PluginEffect && !a.HostsPlugins) return;
        if (item.Kind == Nota.Presentation.BrowserItemKind.BuiltinEffect) a.AddChainDevice(chain, item.BuiltinKind);
        else if (item.Kind == Nota.Presentation.BrowserItemKind.PluginEffect)
        {
            int index = item.ResolvePluginIndex(RackPlugins);
            if (index >= 0) a.AddPluginChainDevice(chain, index);
        }
        _ctx.RequestRebuild();
    }

    private Control RackDeviceParamRow(IRackAccess a, int c, int d, int p, DeviceEditTarget? target, Action<Action> live)
    {
        string name = target?.GetParameterName(p) ?? a.ChainDeviceParamName(c, d, p);
        var (min, max) = target?.GetParameterRange(p) ?? (a.ChainDeviceParamMin(c, d, p), a.ChainDeviceParamMax(c, d, p));
        float Read() => target is null ? a.ChainDeviceParamGet(c, d, p)
            : target.TryGetParameter(p, out float value) ? value : 0f;
        float val = Read();
        double span = Math.Max(1e-6, max - min);
        var value = new TextBlock { Text = DeviceParamControls.Fmt(val), FontSize = 9, Foreground = TextPrimary, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 4, 0) };
        value.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        top.Children.Add(new TextBlock { Text = NotaText.Label(name), FontSize = 9, Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(value, 1); top.Children.Add(value);
        if (target is null || target.BuiltinKind.HasValue)
        {
            var map = MapButton(a, c, d, p, min, max, target);
            Grid.SetColumn(map, 2);
            top.Children.Add(map);
        }
        var bar = new Knob((val - min) / span, 1.0) { Accent = true, HorizontalAlignment = HorizontalAlignment.Center };
        bool following = false;
        bar.ValueChanged += frac =>
        {
            if (following) return;
            float v = (float)(min + frac * span);
            if (target is null) a.ChainDeviceParamSet(c, d, p, v);
            else if (!target.TrySetParameter(p, v)) return;
            value.Text = DeviceParamControls.Fmt(v);
        };
        bar.Format = frac => DeviceParamControls.Fmt((float)(min + frac * span));
        ValueEntry.Attach(bar, name, value);
        live(() =>
        {
            if (bar.Dragging || !CurrentEffect(a, target)) return;
            float nv = Read();
            float frac = (float)((nv - min) / span);
            if (Math.Abs(frac - bar.Value) <= 1e-4) return;
            following = true;
            try { bar.Value = frac; }
            finally { following = false; }
            value.Text = DeviceParamControls.Fmt(nv);
        });
        return new StackPanel { Spacing = 3, Children = { top, bar } };
    }

    private Control RackInstParamRow(IRackAccess a, int c, int p, DeviceEditTarget? target, Action<Action> live)
    {
        string name = target?.GetParameterName(p) ?? a.ChainInstrumentParamName(c, p);
        float Read() => target is null ? a.ChainInstrumentParamGet(c, p) : target.TryGetParameter(p, out float value) ? value : 0f;
        float val = Read();
        var value = new TextBlock { Text = Pct(val), FontSize = 9, Foreground = TextPrimary, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 4, 0) };
        value.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        top.Children.Add(new TextBlock { Text = NotaText.Label(name), FontSize = 9, Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(value, 1); top.Children.Add(value);
        var map = MapButton(a, c, -1, p, 0f, 1f, target); Grid.SetColumn(map, 2); top.Children.Add(map);
        var bar = new Knob(val, 1.0) { Accent = true, HorizontalAlignment = HorizontalAlignment.Center };
        bar.ValueChanged += v =>
        {
            if (target is null) a.ChainInstrumentParamSet(c, p, (float)v);
            else if (!target.TrySetParameter(p, (float)v)) return;
            value.Text = Pct((float)v);
        };
        bar.Format = v => Pct((float)v);
        ValueEntry.Attach(bar, name, value);
        live(() =>
        {
            if (bar.Dragging || !CurrentInstrument(a, target)) return;
            float nv = Read();
            if (Math.Abs(nv - bar.Value) > 1e-4) { bar.Value = nv; value.Text = Pct(nv); }
        });
        return new StackPanel { Spacing = 3, Children = { top, bar } };
    }

    // A small chip next to each parameter that maps it to a macro (or shows/clears
    // the current mapping). deviceIndex -1 = the chain's instrument.
    private Control MapButton(IRackAccess a, int chain, int dev, int param, float lo, float hi, DeviceEditTarget? target = null)
    {
        int mapped = MappedMacro(a, chain, dev, param);
        var tb = new TextBlock { Text = mapped >= 0 ? $"M{mapped + 1}" : "M", FontSize = 8, FontWeight = FontWeight.SemiBold, Foreground = mapped >= 0 ? OnAccent : TextTertiary, VerticalAlignment = VerticalAlignment.Center };
        var chip = new Border
        {
            Background = mapped >= 0 ? Brass : Card2, BorderBrush = BorderStrong, BorderThickness = new Thickness(1),
            CornerRadius = NotaRadius.Cell, Padding = new Thickness(4, 0), Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center, Child = tb,
        };
        ToolTip.SetTip(chip, mapped >= 0 ? Loc.F("device.rack.mapped_to_macro_click_to", mapped + 1) : Loc.T("device.rack.map_to_a_macro"));
        chip.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            if (target is { IsAvailable: false }) return;
            var f = new MenuFlyout();
            for (int mm = 0; mm < 8; mm++)
            {
                int m = mm;
                var mi = new MenuItem { Header = $"Macro {m + 1}" };
                mi.Click += (_, _) =>
                {
                    if (target is { IsAvailable: false }) return;
                    RemoveParamMapping(a, chain, dev, param);
                    a.AddMacroMapping(m, chain, dev, param, lo, hi);
                    _ctx.RequestRebuild();
                };
                f.Items.Add(mi);
            }
            if (mapped >= 0)
            {
                var un = new MenuItem { Header = Loc.T("device.rack.unmap") };
                un.Click += (_, _) =>
                {
                    if (target is { IsAvailable: false }) return;
                    RemoveParamMapping(a, chain, dev, param);
                    _ctx.RequestRebuild();
                };
                f.Items.Add(un);
            }
            f.ShowAt(chip, showAtPointer: true);
        };
        return chip;
    }

    private static int MappedMacro(IRackAccess a, int chain, int dev, int param)
    {
        for (int i = 0; i < a.MappingCount(); i++)
            if (a.TryGetMapping(i, out var m) && new MacroTarget(chain, dev, param).Matches(m)) return m.Macro;
        return -1;
    }

    private static void RemoveParamMapping(IRackAccess a, int chain, int dev, int param)
    {
        for (int i = a.MappingCount() - 1; i >= 0; i--)
            if (a.TryGetMapping(i, out var m) && new MacroTarget(chain, dev, param).Matches(m)) a.RemoveMapping(i);
    }

    // ---- small shared bits ------------------------------------------------
    private static Control SectionLabel(string text) => new TextBlock
    { Text = NotaText.Label(text), FontSize = 9, FontWeight = FontWeight.SemiBold, Foreground = NotaPalette.TextTertiary };

    private static Border Toggle(string text, bool active, SolidColorBrush activeBrush, Action onClick)
    {
        var b = new Border
        {
            Background = active ? activeBrush : Card2, BorderBrush = BorderStrong, BorderThickness = new Thickness(1),
            CornerRadius = NotaRadius.Field, Padding = new Thickness(6, 2), Cursor = new Cursor(StandardCursorType.Hand),
            Child = new TextBlock { Text = text, FontSize = 9, FontWeight = FontWeight.SemiBold, Foreground = active ? NotaPalette.InkOn(activeBrush) : TextSecondary },
        };
        b.PointerPressed += (_, e) => { e.Handled = true; onClick(); };
        return b;
    }
}
