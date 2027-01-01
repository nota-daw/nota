// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a CV cable can drive, beyond a device's parameters (specs/170): a modulator's own values and another
// cable's depth. Here are their names and read-outs, the row or the diamond a dragged cable would land on,
// how a modulated row shows its reach, and the list of sources in a parameter's menu.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Presentation;

namespace Nota.App;

public sealed partial class ModularView
{
    private const int ModulatorTarget = 3, CableTarget = 4;

    // ---- names and read-outs ----------------------------------------------------

    /// <summary>"LFO 1", or the name of the parameter a cable comes from.</summary>
    private string SourceName(CvPortAddress source) => TrackOf(source.Track) is not { } owner ? ""
        : source.Kind == CvObjectKind.Modulator ? ModulatorName(owner.Modulation, source.Slot)
        : ModularGlobalGraph.ParamName(owner, new(source.Track, source.Rack, source.Chain, GlobalNodeKind.AudioEffect, source.Slot), source.Parameter);

    private static string ModulatorName(ModulatorCollection mods, int id) => $"{ModKindLabel((int)mods.GetKindById(id)).title} {id}";

    /// <summary>A modulator's value as its row names it.</summary>
    internal static string ModulatorFieldName(ModulatorCollection mods, int id, int field)
    {
        var kind = mods.GetKindById(id);
        if (field >= ModulatorField.WarpAmount)
        {
            var warps = mods.ReadShape(id)?.Warps;
            int at = field - ModulatorField.WarpAmount;
            return warps is null || at >= warps.Count ? "" : WarpName(warps, at);
        }
        return field switch
        {
            ModulatorField.RateHz or ModulatorField.RateBeats => Loc.T("modular.rate"),
            ModulatorField.Phase => Loc.T("modular.phase"),
            ModulatorField.Amount => kind is ModulatorKind.Lfo or ModulatorKind.Random or ModulatorKind.Steps ? Loc.T("modular.amount")
                : kind == ModulatorKind.Macro ? Loc.T("modular.macro") : kind == ModulatorKind.Math ? Loc.T("modular.gain") : Loc.T("modular.depth"),
            6 => kind == ModulatorKind.MidiToCv ? Loc.T("modular.smooth") : Loc.T("common.attack"),
            7 => Loc.T("common.release"),
            8 => Loc.T("common.decay"),
            9 => Loc.T("common.sustain"),
            12 => Loc.T("modular.offset"),
            ModulatorField.Min => Loc.T("common.min"),
            ModulatorField.Max => Loc.T("modular.max"),
            ModulatorField.SlideAfter => Loc.T("modular.slide_after"),
            ModulatorField.SlideBefore => Loc.T("modular.slide_before"),
            ModulatorField.GateLength => Loc.T("modular.gate_length"),
            ModulatorField.WavePosition => Loc.T("modular.position"),
            _ => "",
        };
    }

    /// <summary>A target's read-out at a share 0..1 of its range.</summary>
    private Func<double, string> ShareText(int track, TargetRef target)
    {
        if (TrackOf(track) is not { } owner) return _ => "";
        var d = owner.Devices;
        switch (target.Kind)
        {
            case ModulatorTarget: return share => ModulatorShareText(owner.Modulation, target.Device, target.Param, share);
            case CableTarget: return share => SignedPercent(share * 2 - 1);
            case 1: return share => share.ToString("0.00", NotaNum.Culture);
        }
        float min = target.Kind == 2 ? d.GetMidiEffectParameterMin(target.Device, target.Param) : d.GetAudioEffectParameterMin(target.Device, target.Param);
        float max = target.Kind == 2 ? d.GetMidiEffectParameterMax(target.Device, target.Param) : d.GetAudioEffectParameterMax(target.Device, target.Param);
        return share => Fmt((float)(min + share * (max - min)));
    }

    internal static string SignedPercent(double v) => NotaNum.Str(Math.Round(v * 100), "+0;\u22120;0") + "\u2009%";

    private static CvRoute TargetRoute(TargetRef t) => new(0, -1, -1, -1, -1, -1, t.Kind, -1, t.Device, -1, -1, t.Param);

    private CvTargetState? TargetState(int track, TargetRef target) =>
        TrackOf(track)?.Modulation.TryReadCvTarget(TargetRoute(target), out var state) == true ? state : null;

    // ---- a modulated row --------------------------------------------------------

    /// <summary>Keeps a bar showing how far its cables reach and where the value stands. <paramref name="place"/>
    /// turns a share of the target's range into a place on the bar.</summary>
    private void FollowCables(SliderTrack bar, int track, TargetRef target, Func<double, double>? place = null)
    {
        void Update()
        {
            if (TargetState(track, target) is not { } s) { bar.Reach = null; bar.Marker = double.NaN; return; }
            double At(double share) => place is null ? share : place(share);
            bar.Reach = (At(s.Low), At(s.High));
            bar.Marker = At(s.Live);
        }
        Update();
        _liveKnobs.Add(Update);
    }

    // ---- what a dragged cable would land on -------------------------------------

    private readonly Dictionary<Control, TargetRef> _rowTargets = new();   // a modulator's rows; a device's use their MIDI binding
    private GEdge? _hoverCable;
    private (Grid Row, IBrush? Ink)? _hotRow;
    private string? _statusAtRest;
    internal GEdge? HoverCable => _hoverCable;

    /// <summary>The same for a cable dragged in the Global view, which lands on a port or a diamond.</summary>
    private void TrackGlobalCable(Point p)
    {
        var on = _globalConnectKind == GlobalRouteKind.Cv && GlobalInputAt(p) is null ? CableAt(p) : null;
        if (on == _hoverCable) return;
        _hoverCable = on;
        if (on is null) { HideEdgeTip(); RestStatus(); return; }
        string what = Loc.F("modular.target_depth", on.Tip);
        ShowEdgeTip(what, p);
        _statusAtRest ??= _status.Text ?? "";
        _status.Text = Loc.F("modular.modulate_target_with", what, ConnectSourceName());
    }

    private (Control control, GNode node, TargetRef target, Rect localRect)? ModulatorRowAt(Visual hit, GNode node)
    {
        foreach (var anc in hit.GetSelfAndVisualAncestors())
        {
            if (anc == node.View) break;
            if (anc is Control c && _rowTargets.TryGetValue(c, out var target)) return (c, node, target, new Rect(c.Bounds.Size));
        }
        return null;
    }

    /// <summary>The CV cable whose diamond is at a viewport point.</summary>
    private GEdge? CableAt(Point p)
    {
        GEdge? best = null;
        double near = 11;
        foreach (var e in _edgeList)
        {
            if (e.LinkNumber < 0 || !GlobalEdgeVisible(e)) continue;
            var d = _edges.Middle(e) - p;
            double away = Math.Sqrt(d.X * d.X + d.Y * d.Y);
            if (away < near) (best, near) = (e, away);
        }
        return best;
    }

    /// <summary>While a cable is dragged: light up the row, control or diamond it would land on and say so.</summary>
    private void TrackParamUnderCable(Point p)
    {
        _hoverCable = CableAt(p);
        _hoverParam = _hoverCable is null ? ParamControlAt(p) : null;
        var row = _hoverParam is { } h ? h.control as Grid ?? h.control.Parent as Grid : null;
        if (row?.Tag is not SliderTrack) row = null;
        LightRow(row);
        if (_hoverParam is { } f && row is null) ModularRegionTargets.PlaceRing(_paramRing, _viewport, f.control, f.localRect, _scale);
        else _paramRing.IsVisible = false;

        string? what = _hoverCable is { } cable ? Loc.F("modular.target_depth", cable.Tip)
            : _hoverParam is { } on ? Loc.F("modular.target_of", ParamName(_trackId, on.target.Kind, on.target.Device, on.target.Param), on.node.Title) : null;
        if (what is null) { HideEdgeTip(); RestStatus(); return; }
        ShowEdgeTip(what, p);
        _statusAtRest ??= _status.Text ?? "";
        _status.Text = Loc.F("modular.modulate_target_with", what, ConnectSourceName());
    }

    private string ConnectSourceName() => _globalConnectFrom?.Title
        ?? (TrackOf(_connectMod.TrackId) is { } owner ? ModulatorName(owner.Modulation, _connectMod.Id) : "");

    private void LightRow(Grid? row)
    {
        if (_hotRow?.Row == row) return;
        if (_hotRow is { } old)
        {
            old.Row.Background = Brushes.Transparent;
            if (RowLabel(old.Row) is { } was) was.Foreground = old.Ink;
        }
        _hotRow = null;
        if (row is null) return;
        var label = RowLabel(row);
        _hotRow = (row, label?.Foreground);
        row.Background = NotaPalette.AccentSoft;
        if (label is not null) label.Foreground = NotaPalette.PickedInk;
    }

    private static TextBlock? RowLabel(Grid row) => row.Children[0] as TextBlock ?? (row.Children[0] as Panel)?.Children.OfType<TextBlock>().FirstOrDefault();

    private void RestStatus()
    {
        if (_statusAtRest is { } text) _status.Text = text;
        _statusAtRest = null;
    }

    private void ClearParamUnderCable()
    {
        _hoverParam = null; _hoverCable = null;
        _paramRing.IsVisible = false;
        LightRow(null);
        if (_statusAtRest is not null) { RestStatus(); HideEdgeTip(); }
    }

    private bool LinkToCable(ModulatorEndpoint source, GEdge cable) =>
        LinkModulator(source, cable.LinkOwner, new(CableTarget, cable.LinkNumber, 0, LocalCvEndpoint(cable.LinkOwner, CableTarget, cable.LinkNumber)));

    // ---- a modulator's parameters in the picker ---------------------------------

    // In the order of the node's rows, the warps under a heading of their own.
    private static readonly int[] PickerOrder =
    [
        ModulatorField.RateHz, 6, 8, 9, 7, ModulatorField.WavePosition, ModulatorField.GateLength, ModulatorField.Phase, ModulatorField.Min,
        ModulatorField.Max, ModulatorField.Amount, 12, ModulatorField.SlideAfter, ModulatorField.SlideBefore,
    ];

    /// <param name="heading">Names the modulator in a list of several; its warps then get no heading of their own.</param>
    private void AddModulatorEntries(List<ParamPickerEntry> into, int track, int id, string? heading = null, Func<int, object>? payload = null)
    {
        if (TrackOf(track) is not { } owner) return;
        var identity = LocalCvEndpoint(track, ModulatorTarget, id);
        var ports = _tracks.ReadCvParameterPorts(LocalCvPort(track, new(ModulatorTarget, id, -1, identity)));
        bool Open(int field) => field < ports.Length && (ports[field] & CvParameterPort.Input) != 0;
        void Add(int field, string? group)
        {
            var target = new TargetRef(ModulatorTarget, id, field, identity);
            into.Add(ParamPickerEntry.Item(ModulatorFieldName(owner.Modulation, id, field), payload?.Invoke(field) ?? target, group) with
            {
                Note = TargetState(track, target) is null ? null : Loc.T("modular.modulated"),
            });
        }
        foreach (int field in PickerOrder) if (Open(field)) Add(field, heading);
        string warps = Loc.T("modular.warp");
        bool headed = false;
        for (int field = ModulatorField.WarpAmount; field < ports.Length; field++)
        {
            if (!Open(field)) continue;
            if (!headed && heading is null) into.Add(ParamPickerEntry.Heading(warps));
            headed = true;
            Add(field, heading ?? warps);
        }
    }

    // ---- the sources of a parameter ---------------------------------------------

    private List<CvTopologyLink> SourcesOf(CvTopology cv, int track, TargetRef target) => cv.Links.Where(l => l.Target.Track == track
        && l.Target.Chain < 0 && CvTargetKind(l.Target.Kind) == target.Kind && l.Target.Slot == target.Device && l.Target.Parameter == target.Param).ToList();

    /// <summary>"Modulated by": each source with its depth, opening its cable's editor. Returns how many there are.</summary>
    private int AddSourceItems(ItemCollection items, Control anchor, int track, TargetRef target, CvTopology cv)
    {
        var sources = SourcesOf(cv, track, target);
        if (sources.Count == 0) return 0;
        items.Add(MenuHeading(Loc.T("modular.modulated_by")));
        foreach (var link in sources)
        {
            if (TrackOf(link.Source.Track)?.Modulation.ReadCvRoute(link.Identity) is not { } route) continue;
            string name = SourceName(link.Source) + (link.Source.Track != track ? " · " + TrackName(link.Source.Track) : "");
            var item = MenuKit.ValueItem(name, null, SignedPercent(route.Depth));
            item.Click += (_, _) => ShowLinkEditor(anchor, link.Source.Track, link.Identity);
            items.Add(item);
        }
        return sources.Count;
    }

    private void RemoveAllModulation(int track, TargetRef target)
    {
        if (TrackOf(track)?.Modulation.ClearCvTarget(TargetRoute(target)) is not > 0) return;
        _selectedEdge = null; Rebuild(); Changed?.Invoke();
    }

    /// <summary>A quiet line over a group of menu items.</summary>
    private static MenuItem MenuHeading(string text)
    {
        var item = new MenuItem
        {
            Header = new TextBlock { Text = text, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary },
            IsEnabled = false, IsHitTestVisible = false, Focusable = false,
        };
        item.Classes.Add("inline");
        return item;
    }
}
