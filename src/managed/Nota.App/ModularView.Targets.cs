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

    /// <summary>What a cable can land on: names, read-outs, the row or diamond under it, and the sources of a parameter.</summary>
    internal sealed class CableTargets(ModularView view)
    {

        // ---- names and read-outs ----------------------------------------------------

        /// <summary>"LFO 1", or the name of the parameter a cable comes from.</summary>
        internal string SourceName(CvPortAddress source) => view.TrackOf(source.Track) is not { } owner ? ""
            : source.Kind == CvObjectKind.Modulator ? ModulatorName(owner.Modulation, source.Slot)
            : ModularGlobalGraph.ParamName(owner, new(source.Track, source.Rack, source.Chain, GlobalNodeKind.AudioEffect, source.Slot), source.Parameter);

        internal static string ModulatorName(ModulatorCollection mods, int id) => $"{ModKindLabel((int)mods.GetKindById(id)).title} {id}";

        /// <summary>A modulator's value as its row names it.</summary>
        internal static string ModulatorFieldName(ModulatorCollection mods, int id, int field)
        {
            var kind = mods.GetKindById(id);
            if (field >= ModulatorFields.WarpAmount)
            {
                var warps = mods.ReadShape(id)?.Warps;
                int at = field - ModulatorFields.WarpAmount;
                return warps is null || at >= warps.Count ? "" : CycleNodes.WarpName(warps, at);
            }
            return field switch
            {
                ModulatorFields.RateHz or ModulatorFields.RateSyncBeats => Loc.T("modular.rate"),
                ModulatorFields.Phase => Loc.T("modular.phase"),
                ModulatorFields.Depth => AmountName(kind),
                6 => kind == ModulatorKind.MidiToCv ? Loc.T("modular.smooth") : Loc.T("common.attack"),
                7 => Loc.T("common.release"),
                8 => Loc.T("common.decay"),
                9 => Loc.T("common.sustain"),
                12 => Loc.T("modular.offset"),
                ModulatorFields.Min => Loc.T("common.min"),
                ModulatorFields.Max => Loc.T("modular.max"),
                ModulatorFields.SlideAfter => Loc.T("modular.slide_after"),
                ModulatorFields.SlideBefore => Loc.T("modular.slide_before"),
                ModulatorFields.GateLength => Loc.T("modular.gate_length"),
                ModulatorFields.WavePosition => Loc.T("modular.position"),
                _ => "",
            };
        }

        private static string AmountName(ModulatorKind kind) => kind switch
        {
            ModulatorKind.Lfo or ModulatorKind.Random or ModulatorKind.Steps => Loc.T("modular.amount"),
            ModulatorKind.Macro => Loc.T("modular.macro"),
            ModulatorKind.Math => Loc.T("modular.gain"),
            _ => Loc.T("modular.depth"),
        };

        /// <summary>A target's read-out at a share 0..1 of its range.</summary>
        internal Func<double, string> ShareText(int track, TargetRef target)
        {
            if (view.TrackOf(track) is not { } owner) return _ => "";
            var d = owner.Devices;
            switch (target.Kind)
            {
                case ModulatorTarget: return share => CycleNodes.ModulatorShareText(owner.Modulation, target.Device, target.Param, share);
                case CableTarget: return share => SignedPercent(share * 2 - 1);
                case 1: return share => share.ToString("0.00", NotaNum.Culture);
            }
            float min = target.Kind == 2 ? d.GetMidiEffectParameterMin(target.Device, target.Param) : d.GetAudioEffectParameterMin(target.Device, target.Param);
            float max = target.Kind == 2 ? d.GetMidiEffectParameterMax(target.Device, target.Param) : d.GetAudioEffectParameterMax(target.Device, target.Param);
            return share => Fmt((float)(min + share * (max - min)));
        }

        internal static string SignedPercent(double v) => NotaNum.Str(Math.Round(v * 100), "+0;\u22120;0") + "\u2009%";

        internal static CvRoute TargetRoute(TargetRef t) => new(0, -1, -1, -1, -1, -1, t.Kind, -1, t.Device, -1, -1, t.Param);

        internal CvTargetState? TargetState(int track, TargetRef target) =>
            view.TrackOf(track)?.Modulation.TryReadCvTarget(TargetRoute(target), out var state) == true ? state : null;

        // ---- a modulated row --------------------------------------------------------

        /// <summary>Keeps a bar showing how far its cables reach and where the value stands. <paramref name="place"/>
        /// turns a share of the target's range into a place on the bar.</summary>
        internal void FollowCables(SliderTrack bar, int track, TargetRef target, Func<double, double>? place = null)
        {
            void Update()
            {
                if (TargetState(track, target) is not { } s) { bar.Reach = null; bar.Marker = double.NaN; return; }
                double At(double share) => place is null ? share : place(share);
                bar.Reach = (At(s.Low), At(s.High));
                bar.Marker = At(s.Live);
            }
            Update();
            view._liveKnobs.Add(Update);
        }

        // ---- what a dragged cable would land on -------------------------------------

        internal readonly Dictionary<Control, TargetRef> _rowTargets = new();   // a modulator's rows; a device's use their MIDI binding
        internal GEdge? _hoverCable;
        internal (Grid Row, IBrush? Ink)? _hotRow;
        internal string? _statusAtRest;
        internal GEdge? HoverCable => _hoverCable;

        /// <summary>The same for a cable dragged in the Global view, which lands on a port or a diamond.</summary>
        internal void TrackGlobalCable(Point p)
        {
            var on = view._globalConnectKind == GlobalRouteKind.Cv && view.GlobalInputAt(p) is null ? CableAt(p) : null;
            if (on == _hoverCable) return;
            _hoverCable = on;
            if (on is null) { view.HideEdgeTip(); RestStatus(); return; }
            string what = Loc.F("modular.target_depth", on.Tip);
            view.ShowEdgeTip(what, p);
            _statusAtRest ??= view._status.Text ?? "";
            view._status.Text = Loc.F("modular.modulate_target_with", what, ConnectSourceName());
        }

        internal (Control control, GNode node, TargetRef target, Rect localRect)? ModulatorRowAt(Visual hit, GNode node)
        {
            foreach (var anc in hit.GetSelfAndVisualAncestors())
            {
                if (anc == node.View) break;
                if (anc is Control c && _rowTargets.TryGetValue(c, out var target)) return (c, node, target, new Rect(c.Bounds.Size));
            }
            return null;
        }

        /// <summary>The CV cable whose diamond is at a viewport point.</summary>
        internal GEdge? CableAt(Point p)
        {
            GEdge? best = null;
            double near = 11;
            foreach (var e in view._edgeList)
            {
                if (e.LinkNumber < 0 || !view.GlobalEdgeVisible(e)) continue;
                var d = view._edges.Middle(e) - p;
                double away = Math.Sqrt(d.X * d.X + d.Y * d.Y);
                if (away < near) (best, near) = (e, away);
            }
            return best;
        }

        /// <summary>While a cable is dragged: light up the row, control or diamond it would land on and say so.</summary>
        internal void TrackParamUnderCable(Point p)
        {
            _hoverCable = CableAt(p);
            view._hoverParam = _hoverCable is null ? view.ParamControlAt(p) : null;
            var row = view._hoverParam is { } h ? h.control as Grid ?? h.control.Parent as Grid : null;
            if (row?.Tag is not SliderTrack) row = null;
            LightRow(row);
            if (view._hoverParam is { } f && row is null) ModularRegionTargets.PlaceRing(view._paramRing, view._viewport, f.control, f.localRect, view._scale);
            else view._paramRing.IsVisible = false;

            string? what = _hoverCable is { } cable ? Loc.F("modular.target_depth", cable.Tip)
                : view._hoverParam is { } on ? Loc.F("modular.target_of", view.ParamName(view._trackId, on.target.Kind, on.target.Device, on.target.Param), on.node.Title) : null;
            if (what is null) { view.HideEdgeTip(); RestStatus(); return; }
            view.ShowEdgeTip(what, p);
            _statusAtRest ??= view._status.Text ?? "";
            view._status.Text = Loc.F("modular.modulate_target_with", what, ConnectSourceName());
        }

        internal string ConnectSourceName() => view._globalConnectFrom?.Title
            ?? (view.TrackOf(view._connectMod.TrackId) is { } owner ? ModulatorName(owner.Modulation, view._connectMod.Id) : "");

        internal void LightRow(Grid? row)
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

        internal static TextBlock? RowLabel(Grid row) => row.Children[0] as TextBlock ?? (row.Children[0] as Panel)?.Children.OfType<TextBlock>().FirstOrDefault();

        internal void RestStatus()
        {
            if (_statusAtRest is { } text) view._status.Text = text;
            _statusAtRest = null;
        }

        internal void ClearParamUnderCable()
        {
            view._hoverParam = null; _hoverCable = null;
            view._paramRing.IsVisible = false;
            LightRow(null);
            if (_statusAtRest is not null) { RestStatus(); view.HideEdgeTip(); }
        }

        internal bool LinkToCable(ModulatorEndpoint source, GEdge cable) =>
            view.LinkModulator(source, cable.LinkOwner, new(CableTarget, cable.LinkNumber, 0, view.LocalCvEndpoint(cable.LinkOwner, CableTarget, cable.LinkNumber)));

        // ---- a modulator's parameters in the picker ---------------------------------

        // In the order of the node's rows, the warps under a heading of their own.
        internal static readonly int[] PickerOrder =
        [
            ModulatorFields.RateHz, 6, 8, 9, 7, ModulatorFields.WavePosition, ModulatorFields.GateLength, ModulatorFields.Phase, ModulatorFields.Min,
            ModulatorFields.Max, ModulatorFields.Depth, 12, ModulatorFields.SlideAfter, ModulatorFields.SlideBefore,
        ];

        /// <param name="heading">Names the modulator in a list of several; its warps then get no heading of their own.</param>
        internal void AddModulatorEntries(List<ParamPickerEntry> into, int track, int id, string? heading = null, Func<int, object>? payload = null)
        {
            if (view.TrackOf(track) is not { } owner) return;
            var identity = view.LocalCvEndpoint(track, ModulatorTarget, id);
            var ports = view._tracks.ReadCvParameterPorts(LocalCvPort(track, new(ModulatorTarget, id, -1, identity)));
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
            for (int field = ModulatorFields.WarpAmount; field < ports.Length; field++)
            {
                if (!Open(field)) continue;
                if (!headed && heading is null) into.Add(ParamPickerEntry.Heading(warps));
                headed = true;
                Add(field, heading ?? warps);
            }
        }

        // ---- the sources of a parameter ---------------------------------------------

        internal List<CvTopologyLink> SourcesOf(CvTopology cv, int track, TargetRef target) => cv.Links.Where(l => l.Target.Track == track
            && l.Target.Chain < 0 && CvTargetKind(l.Target.Kind) == target.Kind && l.Target.Slot == target.Device && l.Target.Parameter == target.Param).ToList();

        /// <summary>"Modulated by": each source with its depth, opening its cable's editor. Returns how many there are.</summary>
        internal int AddSourceItems(ItemCollection items, Control anchor, int track, TargetRef target, CvTopology cv)
        {
            var sources = SourcesOf(cv, track, target);
            if (sources.Count == 0) return 0;
            items.Add(MenuHeading(Loc.T("modular.modulated_by")));
            foreach (var link in sources)
            {
                if (view.TrackOf(link.Source.Track)?.Modulation.ReadCvRoute(link.Identity) is not { } route) continue;
                string name = SourceName(link.Source) + (link.Source.Track != track ? " · " + view.TrackName(link.Source.Track) : "");
                var item = MenuKit.ValueItem(name, null, SignedPercent(route.Depth));
                item.Click += (_, _) => view._cables.ShowLinkEditor(anchor, link.Source.Track, link.Identity);
                items.Add(item);
            }
            return sources.Count;
        }

        internal void RemoveAllModulation(int track, TargetRef target)
        {
            if (view.TrackOf(track)?.Modulation.ClearCvTarget(TargetRoute(target)) is not > 0) return;
            view._selectedEdge = null; view.Rebuild(); view.Changed?.Invoke();
        }

        /// <summary>A quiet line over a group of menu items.</summary>
        internal static MenuItem MenuHeading(string text)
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
}
