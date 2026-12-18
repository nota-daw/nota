// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Choosing what a CV cable drives (specs/101, #656). A cable dropped on a parameter control —
// a knob on a node's card or a row of an XS node — links that parameter straight away; dropped
// anywhere else on a node, or on another track's header, it opens the searchable picker
// (ParamPickerPanel) in place of the menus that grew past the screen on big plug-ins. The two
// "Modulate from…" items of a parameter's right-click menu open the same picker for sources.
// A control's parameter comes from the MIDI-learn binding every card already sets (#605).

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Presentation;

namespace Nota.App;

public sealed partial class ModularView
{
    private readonly record struct TargetRef(int Kind, int Device, int Param, CvEndpointIdentity Identity);

    private static CvObjectKind CvDeviceKind(int kind) => kind == 1 ? CvObjectKind.Instrument
        : kind == 2 ? CvObjectKind.MidiEffect : CvObjectKind.AudioEffect;

    private static CvPortAddress LocalCvPort(int track, TargetRef target) =>
        new(track, -1, -1, CvDeviceKind(target.Kind), target.Device, target.Param, target.Identity);

    private CvEndpointIdentity LocalCvEndpoint(int track, int kind, int device) =>
        TrackOf(track) is { } t ? new(t.GetRoutingObjectId(-1, -1, 4, -1),
            t.GetRoutingObjectId(-1, -1, (int)CvDeviceKind(kind), device)) : default;

    private string ParamName(int track, int kind, int device, int param)
        => TrackOf(track)?.Devices is not { } d ? ""
         : kind == 2 ? d.GetMidiEffectParameterName(device, param)
         : kind == 1 ? d.GetPluginParameterName(-1, param)
                     : d.GetAudioEffectParameterName(device, param);

    // One device's parameters as picker entries (optionally under a heading named after it).
    private void AddDeviceEntries(List<ParamPickerEntry> into, int track, int kind, int device, string? group,
        CvEndpointIdentity? captured = null)
    {
        var identity = captured ?? LocalCvEndpoint(track, kind, device);
        var ports = _tracks.ReadCvParameterPorts(LocalCvPort(track, new(kind, device, -1, identity)));
        var seen = ParamPickerModel.NewSeen();
        bool headed = false;
        for (int p = 0; p < ports.Length; p++)
        {
            if ((ports[p] & CvParameterPort.Input) == 0) continue;
            if (group is not null && !headed) { into.Add(ParamPickerEntry.Heading(group)); headed = true; }
            string label = ParamPickerModel.Label(ParamName(track, kind, device, p), p, seen, n => Loc.F("modular.picker_param_fallback", n));
            into.Add(ParamPickerEntry.Item(label, new TargetRef(kind, device, p, identity), group));
        }
    }

    private static (int kind, int device) TargetOf(GNode node)
        => node.Slot == Slot.MidiFx ? (2, node.SlotIndex) : node.Slot == Slot.Instrument ? (1, -1) : (0, node.SlotIndex);

    private bool LinkModulator(ModulatorEndpoint source, int track, TargetRef target) =>
        CommitCv(source.TrackId, new CvRoute(0, source.Id, -1, -1, -1, -1,
            target.Kind, track, target.Device, -1, -1, target.Param),
            new(source.TrackIdentity, source.Identity), target.Identity);

    // ---- cable dropped on a node (FR-001) ---------------------------------------

    /// <summary>The picker for a cable dropped on a device node: that device's parameters.</summary>
    private void ShowTargetPicker(GNode node, ModulatorEndpoint source)
    {
        int t = _trackId;
        var (kind, di) = TargetOf(node);
        var entries = new List<ParamPickerEntry>();
        AddDeviceEntries(entries, t, kind, di, null, node.CvIdentity);
        var model = new ParamPickerModel(entries);
        ParamPickerPanel.Show(node.View, node.Title, model, payload =>
        {
            if (payload is TargetRef target && _trackId == t) LinkModulator(source, t, target);
        });
    }

    // ---- cable dropped on another track's header (FR-002) ------------------------

    private void ShowCrossTrackPicker(Control anchor, int targetTrackId, ModulatorEndpoint source)
    {
        if (TrackOf(targetTrackId) is not { } targetTrack) return;
        var d = targetTrack.Devices;
        var entries = new List<ParamPickerEntry>();
        bool inst = targetTrack.TryGetSnapshot(out var ti) && ti.Kind == Nota.Engine.TrackKind.Instrument;
        if (inst)
        {
            int mc = d.MidiEffectCount;
            for (int m = 0; m < mc; m++) AddDeviceEntries(entries, targetTrackId, 2, m, d.GetMidiEffectName(m));
            AddDeviceEntries(entries, targetTrackId, 1, -1, d.GetAudioEffectName(-1));
        }
        int dc = d.AudioEffectCount;
        for (int i = 0; i < dc; i++) AddDeviceEntries(entries, targetTrackId, 0, i, d.GetAudioEffectName(i));

        var model = new ParamPickerModel(entries, grouped: true) { NoParamsText = Loc.T("modular.no_modulatable_parameters_on_that") };
        ParamPickerPanel.Show(anchor, TrackName(targetTrackId), model, payload =>
        {
            if (payload is TargetRef target) LinkModulator(source, targetTrackId, target);
        });
    }

    // ---- right-click "Modulate from…" (FR-002a) ----------------------------------

    /// <summary>Sources for "Modulate from a parameter": the parameters exposed as CV outputs on
    /// this track, grouped by device. Empty when nothing is exposed.</summary>
    private List<ParamPickerEntry> ParamSourceEntries(int targetKind, int device, int param)
    {
        int t = _trackId;
        var entries = new List<ParamPickerEntry>();
        if (TrackOf(t)?.Devices is not { } d) return entries;
        foreach (var grp in _exposedParams
                     .Where(x => x.track == t && !(targetKind == 0 && x.dev == device && x.param == param))
                     .GroupBy(x => x.dev).OrderBy(g => g.Key))
        {
            string dn = d.GetAudioEffectName(grp.Key);
            var identity = LocalCvEndpoint(t, 0, grp.Key);
            var ports = _tracks.ReadCvParameterPorts(LocalCvPort(t, new(0, grp.Key, -1, identity)));
            bool headed = false;
            var seen = ParamPickerModel.NewSeen();
            foreach (var (_, sd, sp) in grp.OrderBy(x => x.param))
            {
                if (sp < 0 || sp >= ports.Length || (ports[sp] & CvParameterPort.Output) == 0) continue;
                if (!headed) { entries.Add(ParamPickerEntry.Heading(dn)); headed = true; }
                entries.Add(ParamPickerEntry.Item(
                    ParamPickerModel.Label(d.GetAudioEffectParameterName(sd, sp), sp, seen, n => Loc.F("modular.picker_param_fallback", n)),
                    new TargetRef(0, sd, sp, identity), dn));
            }
        }
        return entries;
    }

    /// <summary>Sources for "Modulate from another track": every other track's modulators, grouped by track.</summary>
    private List<ParamPickerEntry> CrossSourceEntries()
    {
        var entries = new List<ParamPickerEntry>();
        foreach (var group in _tracks.ReadCvTopology().Modulators.Where(m => m.Endpoint.TrackId != _trackId)
                     .GroupBy(m => m.Endpoint.TrackId))
        {
            string tname = TrackName(group.Key);
            entries.Add(ParamPickerEntry.Heading(tname));
            foreach (var mod in group)
                entries.Add(ParamPickerEntry.Item($"{ModKindLabel((int)mod.Kind).title} {mod.Endpoint.Id}", mod.Endpoint, tname));
        }
        return entries;
    }

    private void ShowParamSourcePicker(Control anchor, int targetKind, int device, int param, string paramName,
        CvEndpointIdentity targetIdentity)
    {
        int t = _trackId;
        var model = new ParamPickerModel(ParamSourceEntries(targetKind, device, param), grouped: true);
        ParamPickerPanel.Show(anchor, Loc.F("modular.picker_title_modulate", paramName), model, payload =>
        {
            if (payload is TargetRef source && _trackId == t)
                CommitCv(t, new CvRoute(1, 0, source.Device, -1, -1, source.Param,
                    targetKind, -1, device, -1, -1, param), source.Identity, targetIdentity);
        });
    }

    private void ShowCrossSourcePicker(Control anchor, int targetKind, int device, int param, string paramName,
        CvEndpointIdentity targetIdentity)
    {
        int t = _trackId;
        var model = new ParamPickerModel(CrossSourceEntries(), grouped: true);
        ParamPickerPanel.Show(anchor, Loc.F("modular.picker_title_modulate", paramName), model, payload =>
        {
            if (payload is ModulatorEndpoint source && _trackId == t)
                LinkModulator(source, t, new(targetKind, device, param, targetIdentity));
        });
    }

    // ---- cable dropped right on a parameter control (FR-001a) --------------------

    // The control under the cable that would be linked directly, its node and what it drives.
    private (Control control, GNode node, TargetRef target)? _hoverParam;
    private readonly Rectangle _paramRing = new()
    {
        Stroke = NotaPalette.AccentBright, StrokeThickness = 1.5, RadiusX = 3, RadiusY = 3,
        IsHitTestVisible = false, IsVisible = false,
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
    };

    /// <summary>What a parameter control on a node drives, from its MIDI-learn binding: an
    /// effect param (kind 0), the instrument's (kind 1) or a MIDI effect's (kind 2) on this track.
    /// Null for anything else (rack-inner params, buttons, tabs, graphs).</summary>
    private TargetRef? TargetOfControl(Control c, GNode node)
    {
        if (MidiLearn.GetBinding(c) is not { } b) return null;
        var tg = b.Target;
        if (tg.TrackId != _trackId) return null;
        var (kind, di) = TargetOf(node);
        TargetRef? r = tg.Kind switch
        {
            MidiTargetKind.DeviceParam when kind == 0 && tg.DeviceIndex == di && tg.DeviceIndex >= 0 => new TargetRef(0, di, tg.ParamIndex, node.CvIdentity),
            MidiTargetKind.PluginParam when kind == 1 && tg.DeviceIndex == -1 => new TargetRef(1, -1, tg.ParamIndex, node.CvIdentity),
            // A hosted plug-in effect's card binds its knobs as plug-in params of device di —
            // the same parameters the engine exposes as that device's params.
            MidiTargetKind.PluginParam when kind == 0 && tg.DeviceIndex == di && di >= 0 => new TargetRef(0, di, tg.ParamIndex, node.CvIdentity),
            MidiTargetKind.MidiDeviceParam when kind == 2 && tg.DeviceIndex == di => new TargetRef(2, di, tg.ParamIndex, node.CvIdentity),
            _ => null,
        };
        return r is { } bound && (_tracks.ReadCvParameterPort(LocalCvPort(_trackId, bound)) & CvParameterPort.Input) != 0
            ? bound : null;
    }

    /// <summary>What a control drives, or — for a part of an XS parameter row (its name or value,
    /// siblings of the row's slider) — what the row's slider drives.</summary>
    private (Control control, TargetRef target)? BoundTarget(Control c, GNode node)
    {
        if (TargetOfControl(c, node) is { } r) return (c, r);
        if (c is Grid { Tag: SliderTrack slider } && TargetOfControl(slider, node) is { } rr) return (slider, rr);
        return null;
    }

    /// <summary>The bound parameter control under a viewport point, walking up from the hit
    /// element to its node.</summary>
    private (Control control, GNode node, TargetRef target)? ParamControlAt(Point viewportPoint)
    {
        if (_viewport.InputHitTest(viewportPoint) is not Visual hit) return null;
        GNode? node = null;
        foreach (var anc in hit.GetSelfAndVisualAncestors())
        {
            if (anc == _viewport) break;
            node ??= _nodes.FirstOrDefault(n => n.View == anc);
        }
        if (node is null || !IsConnectTarget(node) || node.IsMathNode || node.IsScopeNode) return null;
        foreach (var anc in hit.GetSelfAndVisualAncestors())
        {
            if (anc == node.View) break;
            if (anc is Control c && BoundTarget(c, node) is { } b) return (b.control, node, b.target);
        }
        return null;
    }

    /// <summary>While a cable is dragged: outline the parameter control it would link.</summary>
    private void TrackParamUnderCable(Point viewportPoint)
    {
        var found = ParamControlAt(viewportPoint);
        _hoverParam = found;
        if (found is not { } f || f.control.TranslatePoint(new Point(0, 0), _viewport) is not { } tl)
        {
            _paramRing.IsVisible = false;
            return;
        }
        if (!_viewport.Children.Contains(_paramRing)) _viewport.Children.Add(_paramRing);
        double pad = 2;
        _paramRing.Width = f.control.Bounds.Width * _scale + pad * 2;
        _paramRing.Height = f.control.Bounds.Height * _scale + pad * 2;
        _paramRing.Margin = new Thickness(tl.X - pad, tl.Y - pad, 0, 0);   // the viewport is a plain Panel
        _paramRing.IsVisible = true;
    }

    private void ClearParamUnderCable() { _hoverParam = null; _paramRing.IsVisible = false; }

    /// <summary>Links the dragged modulator to a bound control directly. Tests call it with the
    /// control a drop would hit; false when the control drives nothing on its node.</summary>
    internal bool TryLinkAtControl(Control control, int modId)
    {
        var node = _nodes.FirstOrDefault(n => control.GetSelfAndVisualAncestors().Contains(n.View));
        if (node is null) return false;
        foreach (var anc in control.GetSelfAndVisualAncestors())
        {
            if (anc == node.View) break;
            if (anc is Control c && BoundTarget(c, node) is { } b && CurrentTrack is { } track)
                return LinkModulator(track.Modulation.GetEndpoint(modId), track.Id, b.target);
        }
        return false;
    }
}
