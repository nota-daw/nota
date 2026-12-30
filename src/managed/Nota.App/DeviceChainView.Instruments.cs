// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — the instrument-card dispatcher (routes the track's instrument to a
// RackCardView or an InstrumentCardFactory strategy) and the shared live-follow tick
// (RefreshSynthLive) that drives every card's registered graphs + faders.

using Microsoft.Extensions.DependencyInjection;
using System;
using System.Linq;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using static Nota.App.DeviceCardKit;
using Nota.App.Presets;
using Nota.Application.Localization;
using Nota.Application.Presets;

namespace Nota.App;

public sealed partial class DeviceChainView
{
    private Control EmptyInstrumentCard()
    {
        var dash = new Rectangle
        {
            Stroke = BorderStrong, StrokeThickness = 1,
            StrokeDashArray = new AvaloniaList<double>(4, 3),
            RadiusX = NotaRadius.CardValue, RadiusY = NotaRadius.CardValue,
            IsHitTestVisible = false,
        };
        var icon = new Glyph(GlyphKind.Device, 16)
        {
            Foreground = TextTertiary,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var title = new TextBlock
        {
            Text = Loc.T("device_chain.drop_instrument_here"),
            FontSize = NotaType.DeviceName, FontWeight = FontWeight.SemiBold,
            Foreground = TextSecondary,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        var sub = new TextBlock
        {
            Text = Loc.T("device_chain.click_to_browse_instruments"),
            FontSize = NotaType.Caption,
            Foreground = TextTertiary,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        var content = new StackPanel
        {
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(16, 0),
            Children = { icon, title, sub },
        };
        var card = new Border
        {
            Width = 196, Height = CardH,
            Background = Brushes.Transparent,
            CornerRadius = NotaRadius.Card,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new Grid { Children = { dash, content } },
        };
        card.PointerEntered += (_, _) =>
        {
            card.BindResource(Border.BackgroundProperty, "Brush.SurfaceHover");
            icon.BindResource(Nota.UI.Glyph.ForegroundProperty, "Brush.TextSecondary");
        };
        card.PointerExited += (_, _) =>
        {
            card.Background = Brushes.Transparent;
            icon.Foreground = TextTertiary;
        };
        card.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left) return;
            AddInstrumentRequested?.Invoke();
            e.Handled = true;
        };
        ToolTip.SetTip(card, Loc.T("device_chain.drop_instrument_here"));
        return card;
    }

    private Control InstrumentCard()
    {
        if (CurrentDevices is not { } d) return new Border();
        int kind = d.InstrumentKind;
        if (kind == -2) return EmptyInstrumentCard();
        // Folded: just the strip, whatever the instrument (no body is built), with the
        // instrument's on/off switch on top like any other device's.
        if (d.IsDeviceFolded(-1)) return FoldedStrip(ChainKind.Instrument, -1, d.GetAudioEffectName(-1), bypassable: true, d.IsAudioEffectBypassed(-1));
        if (kind == 3) return InstrumentRackCard();
        if (kind == 4) return DrumRackCard();
        if (kind == -1) return PluginCardFor(ChainKind.Instrument, -1, 1);   // hosted VST3 / AU
        // Built-in Sampler + synths (Synth/Physical/Aurora/Volt) → their strategy; anything
        // else (or a synth reporting no params) → the generic Open-GUI card.
        bool hasParams = d.GetPluginParameterCount(-1) > 0;
        var strategy = _instrumentFactory.Resolve(kind, hasParams);
        var ctx = NewCardContext();
        if (kind == 5) UiProbe.BuildBegin();   // card build → first table paint (specs/053)
        var body = strategy.Build(ctx);
        if (!strategy.BodyOnly) return body;   // card owns its whole frame (not yet migrated)
        double width = strategy.WidthFor(ctx);
        var editor = ctx.EditInstrument();
        var spec = new ShellSpec(
            Name: d.GetAudioEffectName(-1), Subtitle: strategy.Subtitle, DeviceIndex: -1, Count: 1,
            Bypassed: d.IsAudioEffectBypassed(-1), Bypassable: true, CanMove: false, CanDelete: true,
            PresetKind: kind, IsInstrument: true, Width: width, Kind: ChainKind.Instrument,
            VoiceLabel: active => strategy.VoiceLabel(editor, active),
            Presets: kind == Nota.Application.RhythmModel.Kind ? KitPresets() : kind == Nota.Application.MosaicModel.Kind ? MosaicPresets() : null,
            HeaderExtra: strategy.HeaderAccessory(ctx), Compact: width < 300);
        return BuildCardShell(spec, body);
    }

    // The factory drum kits as a card's presets — shared by the Drum Rack (they replace its
    // pads) and Nota Rhythm (they replace its voices' samples and FX, keeping the steps).
    private CardPresets? KitPresets()
    {
        if (_kits is not { } k || _tracks.FindById(_trackId) is not { } track
            || App.Services?.GetService(typeof(Nota.Application.Samples.SampleProvenance)) is not Nota.Application.Samples.SampleProvenance samples) return null;
        return new CardPresets(KitEntries(k), () => track.IsAvailable ? k.Identify(track) : "", id =>
        {
            if (!track.IsAvailable) return "";
            k.LoadInto(track, App.Services.GetRequiredService<Nota.Engine.EditHistory>(), samples, id, out string warn);
            _rackSelChain = 0;
            return warn;
        });
    }

    internal static System.Collections.Generic.IReadOnlyList<PresetEntry> KitEntries(IDrumKits kits) =>
        [.. kits.All().Select(k => new PresetEntry(k.Id, k.Name, "", PresetOrigin.Factory, UserPresets.FactoryKey(k.Id)))];

    private CardPresets MosaicPresets()
    {
        var track = _tracks.FindById(_trackId)!;
        return MosaicPresetsFor(_factory, _mosaic, track.GetMosaicProgram,
            id => _factory.ApplyMosaicInPlace(track, id),
            file => _mosaic?.ApplyInPlace(track, file) ?? Loc.T("device_chain.instruments.presets_are_unavailable"),
            () => _factory.ResetMosaic(track));
    }

    // Nota Mosaic's presets: the factory multisamples, then every pack preset ("Pack / Name").
    // The one the instrument holds is named by its program (a pack preset keeps its name).
    internal static CardPresets MosaicPresetsFor(IFactoryPresets factory, IMosaicPacks? packs,
        Func<string> readProgram, Func<string, string> applyFactory, Func<string, string> applyFile, Func<string> init)
    {
        var items = new System.Collections.Generic.List<PresetEntry>();
        foreach (var p in factory.All())
            // The factory "Init" keeps the loaded program, so here it would read as the program's
            // name again: the card's own Init (every default, no program) takes its place (#165).
            if (p.IsInstrument && p.BuiltinKind == Nota.Application.MosaicModel.Kind && p.DisplayName != "Init") items.Add(new("factory:" + p.Id, p.DisplayName, p.Category, PresetOrigin.Factory, UserPresets.FactoryKey(p.Id)));
        if (packs is not null)
            foreach (var p in packs.Presets()) items.Add(new(p.Path, p.Name, p.Folder, PresetOrigin.Factory, UserPresets.FactoryKey(p.Path), $"{p.Folder} / {p.Name}"));
        // A program that is no preset (an SFZ, dropped files) still names itself in the picker.
        string held = Nota.Application.Mosaic.MosaicProgram.Parse(readProgram()).Name;
        if (held.Length > 0 && !items.Exists(i => i.Name == held))
            items.Insert(0, new("program:", held, "", PresetOrigin.Factory));
        string Current()
        {
            string name = Nota.Application.Mosaic.MosaicProgram.Parse(readProgram()).Name;
            if (name.Length == 0) return "";
            return items.Find(i => i.Name == name)?.Id ?? "";
        }
        return new CardPresets(items, Current, id =>
        {
            if (id == "program:") return "";
            if (id.StartsWith("factory:", StringComparison.Ordinal)) return applyFactory(id["factory:".Length..]);
            return applyFile(id);
        }, Init: init);   // every param to default, no program (#165)
    }

    // The Instrument Rack in the shared shell; the badge counts its chains.
    private Control InstrumentRackCard()
    {
        if (CurrentDevices is not { } d) return new Border();
        var view = _instrumentRackView = new RackCardView(NewCardContext());
        var body = view.BuildInstrumentRackBody(out int chains);
        var spec = new ShellSpec(
            Name: d.GetAudioEffectName(-1), Subtitle: Loc.Plural("device_chain.rack_chains", chains), DeviceIndex: -1, Count: 1,
            Bypassed: d.IsAudioEffectBypassed(-1), Bypassable: true, CanMove: false, CanDelete: true,
            PresetKind: 3, IsInstrument: true, Width: 700, Kind: ChainKind.Instrument);
        return BuildCardShell(spec, body);
    }

    // The Drum Rack in the shared shell: its presets are the factory kits, which replace the
    // rack's pads, and the badge counts the loaded pads.
    private Control DrumRackCard()
    {
        if (CurrentDevices is not { } d) return new Border();
        var body = new RackCardView(NewCardContext()).BuildDrumRackBody(out int pads);
        var kits = KitPresets();
        var spec = new ShellSpec(
            Name: d.GetAudioEffectName(-1), Subtitle: Loc.Plural("device_chain.instruments.drums_pads", pads), DeviceIndex: -1, Count: 1,
            Bypassed: d.IsAudioEffectBypassed(-1), Bypassable: true, CanMove: false, CanDelete: true,
            PresetKind: 4, IsInstrument: true, Width: 700, Kind: ChainKind.Instrument, Presets: kits);
        return BuildCardShell(spec, body);
    }

    /// <summary>Re-reads the built-in instrument params and updates faders + graphs
    /// (so automation moves show live). Drives both the Synth and Physical editors.
    /// The shown track can go from anywhere (Session, MCP, a remote): then nothing is read from it
    /// and <paramref name="trackGone"/> is called to clear the panel (#1410).</summary>
    public void RefreshSynthLive(Action? trackGone = null)
    {
        if (CurrentDevices is null) { if (_trackId > 0) trackGone?.Invoke(); return; }
        _refresh.Tick();
    }

}
