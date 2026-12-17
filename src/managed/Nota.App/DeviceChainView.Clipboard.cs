// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Devices — selection + clipboard + drag-reorder for the device chain.
// A device card can be selected (accent border), copied/cut/pasted (Ctrl+C/X/V or the
// header context menu) and deleted (Delete). The clipboard survives track switches so a
// device can be pasted onto another track. Reorder is also possible by dragging a card's
// ⠿ handle; an accent bar marks the drop gap within the same domain (MIDI FX / audio FX).

using Nota.Engine;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Nota.App.Input;
using Avalonia.Media;
using Nota.Application;
using Nota.Infrastructure;
using Nota.Presentation;
using static Nota.App.DeviceCardKit;
using Nota.Application.Localization;

using Nota.Application.Controllers;

namespace Nota.App;

public sealed partial class DeviceChainView
{
    // ---- selection --------------------------------------------------------
    // Several devices across the MIDI effects, the instrument and the audio effects (specs/044):
    // click selects one, Shift-click a range in chain order, ⌘/Ctrl-click toggles one. The rules
    // (ranges, what ⌘G can make of it) live in DeviceSelection.
    private readonly DeviceSelection _sel = new();

    private static DeviceSection SectionOf(ChainKind k)
        => k switch { ChainKind.Midi => DeviceSection.Midi, ChainKind.Instrument => DeviceSection.Instrument, _ => DeviceSection.Audio };
    private static ChainKind KindOf(DeviceSection s)
        => s switch { DeviceSection.Midi => ChainKind.Midi, DeviceSection.Instrument => ChainKind.Instrument, _ => ChainKind.Effect };
    private static ChainSlot SlotOf(ChainKind k, int di) => new(SectionOf(k), k == ChainKind.Instrument ? -1 : di);

    // Audio effects, MIDI effects and the instrument take copy/cut/paste/delete (sends/add
    // aren't devices). The instrument's Delete and Cut take its track (specs/043).
    private static bool SelectableKind(ChainKind k) => k is ChainKind.Effect or ChainKind.Midi or ChainKind.Instrument;
    private bool HasDeviceSelection => !_sel.IsEmpty;
    // Any effect (MIDI or audio) selected: what ⌘D needs.
    private bool HasEffectSelection => _sel.Members.Any(m => m.Section != DeviceSection.Instrument);
    // Exactly one device: the single-device commands (Save preset, the instrument's own menu).
    private ChainSlot? SingleSelection => _sel.Count == 1 ? _sel.Members[0] : null;

    private int MidiCount => CurrentDevices?.MidiEffectCount ?? 0;
    private int FxCount => CurrentDevices?.AudioEffectCount ?? 0;

    private void SelectDevice(ChainKind kind, int index, KeyModifiers mods = KeyModifiers.None)
    {
        if (!SelectableKind(kind)) return;
        Focus();   // route Ctrl+C/X/V + Delete here
        bool hadRack = _rackSel != null;
        _rackSel = null; _rackCmds = null;   // one selection on the panel (specs/042)
        var slot = SlotOf(kind, index);
        if ((mods & KeyModifiers.Shift) != 0) _sel.ExtendTo(slot, MidiCount, IsInstrumentTrack(_trackId), FxCount);
        else if ((mods & (KeyModifiers.Meta | KeyModifiers.Control)) != 0) _sel.Toggle(slot);
        else if (!hadRack && _sel.Count == 1 && _sel.Contains(slot)) return;
        else if (!hadRack && _sel.Count > 1 && _sel.Contains(slot)) { _pendingClick = slot; return; }   // may be a drag
        else _sel.Click(slot);
        Rebuild();
    }

    // A plain press on a device inside a multi-selection: the press may start a drag of the whole
    // selection, so it narrows to this device only when the button comes up without a drag.
    private ChainSlot? _pendingClick;
    private void ApplyPendingClick()
    {
        if (_pendingClick is not { } s) return;
        _pendingClick = null;
        _sel.Click(s);
        Rebuild();
    }

    // Select exactly these devices (after a paste, a group, an ungroup).
    private void SelectDevices(IEnumerable<(ChainKind Kind, int Index)> devices)
        => _sel.Set(devices.Select(d => SlotOf(d.Kind, d.Index)));

    private void ClearDeviceSelection() => _sel.Clear();

    /// <summary>Select one top-level device of the track shown — the controller's Next / Previous
    /// device and its "Show device" (specs/107). The rebuild hands the focus on as a click does.
    /// False when the panel shows another track or the device isn't there.</summary>
    public bool SelectAddress(DeviceAddress a)
    {
        if (a.TrackId != _trackId || _trackId <= 0) return false;
        var kind = a.Section switch { FocusSection.Midi => ChainKind.Midi, FocusSection.Instrument => ChainKind.Instrument, _ => ChainKind.Effect };
        int count = kind switch { ChainKind.Midi => MidiCount, ChainKind.Effect => FxCount, _ => 1 };
        if (kind != ChainKind.Instrument && (a.Index < 0 || a.Index >= count)) return false;
        _rackSel = null; _rackCmds = null;
        SelectDevices(new[] { (kind, kind == ChainKind.Instrument ? -1 : a.Index) });
        Rebuild();
        // A long chain scrolls sideways: bring the device the knobs went to into view.
        var top = new DeviceAddress(a.TrackId, a.Section, kind == ChainKind.Instrument ? -1 : a.Index);
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            foreach (var c in _row.Children)
                if (Controllers.ControllerFocusOverlay.GetCardAddress(c) == top) { c.BringIntoView(); break; }
        }, Avalonia.Threading.DispatcherPriority.Background);
        return true;
    }

    // A device in a rack chain (specs/042): the rack card selects it and hands over what the
    // keys do to it; the track chain's selection clears.
    private RackDeviceSel? _rackSel;
    private RackDeviceCommands? _rackCmds;

    private void SelectRackDevice(RackDeviceSel? sel, RackDeviceCommands? cmds)
    {
        if (sel != null) Focus();
        _rackSel = sel;
        _rackCmds = sel != null ? cmds : null;
        if (sel != null && HasDeviceSelection)
        {
            ClearDeviceSelection();
            foreach (var r in _selRings) r.IsVisible = false; // no rebuild: the rack card may be mid-drag
        }
        RaiseControllerFocus();
    }

    /// <summary>The track shown and its selected device, after every rebuild and rack selection:
    /// a hardware controller's knobs follow it (specs/051, FR-016).</summary>
    public event Action<int, DeviceAddress?>? ControllerFocusChanged;

    private void RaiseControllerFocus()
    {
        DeviceAddress? a = null;
        if (_trackId > 0 && _rackSel is { } r)
        {
            var path = new RackPath(r.Chain, r.Index, r.Midi && r.Rack > MidiEffectRack.AddressBase);
            a = r.Rack <= MidiEffectRack.AddressBase ? new DeviceAddress(_trackId, FocusSection.Midi, MidiEffectRack.IndexFromAddress(r.Rack), path)
              : r.Rack < 0 ? new DeviceAddress(_trackId, FocusSection.Instrument, -1, path)
              : new DeviceAddress(_trackId, FocusSection.Audio, r.Rack, path);
        }
        else if (_trackId > 0 && _sel.Anchor is { } an && _sel.Contains(an))
            a = new DeviceAddress(_trackId, (FocusSection)(int)an.Section, an.Index);
        ControllerFocusChanged?.Invoke(_trackId, a);
    }

    // The track cards' selection rings, refilled on every rebuild.
    private readonly System.Collections.Generic.List<Border> _selRings = new();

    private bool IsSelected(ChainKind kind, int index) => SelectableKind(kind) && _sel.Contains(SlotOf(kind, index));

    // ---- clipboard --------------------------------------------------------
    // The device itself is copied by the engine (#238): a full clone with every parameter,
    // its state blob, bypass and sidechain key (a rack or plug-in copies itself), so a paste
    // has the source's settings even after the source was cut or changed. Only what the UI
    // owns rides here: the domain and the card's preset label.
    private sealed class DeviceClip
    {
        public ChainKind Kind;
        public string Preset = "", PresetId = "";   // the source card's preset label follows the paste
    }
    private DeviceClip? _clip;
    // The engine's clipboard is shared with the rack chains (specs/042): a rack copy replaces it,
    // so the preset label in _clip rides along only while the clipboard still holds the track's copy.
    private bool _clipFromTrack;
    internal void RackCopied() => _clipFromTrack = false;
    private int ClipboardKind => (CurrentDevices ?? _tracks.Master.Devices).DeviceClipboardKind;
    private ChainKind ClipKind => ClipboardKind switch { 1 => ChainKind.Effect, 2 => ChainKind.Midi, _ => ChainKind.Instrument };
    private bool CanPaste => _trackId > 0 && ClipboardKind != 0;

    private void CopySelectedDevice() => TryCopySelectedDevice();

    // False when nothing was copied (a plug-in that won't open a second instance): Cut stops then.
    // One device keeps its card's preset label on the clipboard; several go as the engine's run.
    private bool TryCopySelectedDevice()
    {
        if (!HasDeviceSelection) return false;
        if (CurrentDevices is not { } d) return false;
        if (SingleSelection is { } one)
        {
            var k = KindOf(one.Section); int di = one.Index;
            bool ok = k switch
            {
                ChainKind.Instrument => d.CopyInstrument(),
                ChainKind.Effect => d.CopyAudioEffect(di),
                _ => d.CopyMidiEffect(di),
            };
            if (!ok) return false;
            _clipFromTrack = true;
            var ex = Extra(k, di);
            _clip = new DeviceClip { Kind = k, Preset = ex.Preset, PresetId = ex.PresetId };
            return true;
        }
        if (d.CopyDevices(_sel.Indices(DeviceSection.Midi).ToArray(), _sel.HasInstrument,
                _sel.Indices(DeviceSection.Audio).ToArray()) < 0)
            return false;
        _clipFromTrack = false; _clip = null;
        return true;
    }

    private void DeleteSelectedDevice()
    {
        if (!HasDeviceSelection) return;
        // The instrument takes its track (specs/043); with more selected the host always asks.
        if (_sel.HasInstrument) { TrackDeleteRequested?.Invoke(_trackId, false, _sel.Count); return; }
        if (SingleSelection is { } one) { RemoveDeviceAt(KindOf(one.Section), one.Index); return; }
        int n = _sel.Count;
        if (CurrentDevices is not { } d) return;
        _history?.BeginGroup();
        try
        {
            // Highest index first, so the ones still to go keep theirs.
            foreach (int i in _sel.Indices(DeviceSection.Audio).OrderByDescending(i => i))
            { d.RemoveAudioEffect(i); ExtrasRemoved(ChainKind.Effect, i); }
            foreach (int i in _sel.Indices(DeviceSection.Midi).OrderByDescending(i => i))
            { d.RemoveMidiEffect(i); ExtrasRemoved(ChainKind.Midi, i); }
        }
        finally { _history?.EndGroup(); }
        ClearDeviceSelection();
        StatusMessage?.Invoke(Loc.F("device_chain.clipboard.deleted_devices", n));
        Rebuild(); Changed?.Invoke();
    }

    // Delete, the menu's Delete and the header's Remove control (#110). An instrument track never
    // stands without its instrument: removing it takes the track (specs/043), which the host asks about.
    private void RemoveDeviceAt(ChainKind k, int di)
    {
        if (k == ChainKind.Instrument) { TrackDeleteRequested?.Invoke(_trackId, false, 1); return; }
        if (CurrentDevices is not { } d) return;
        if (k == ChainKind.Effect) d.RemoveAudioEffect(di);
        else if (k == ChainKind.Midi) d.RemoveMidiEffect(di);
        else return;
        ExtrasRemoved(k, di);
        RemapSelection(k, i => i == di ? -1 : i > di ? i - 1 : i);   // the selection stays on its own devices
        Rebuild(); Changed?.Invoke();
    }

    // Keep the selection on its devices when indices in one section move.
    private void RemapSelection(ChainKind k, Func<int, int> map)
    {
        var sec = SectionOf(k);
        _sel.Set(_sel.Members.Select(m => m.Section == sec ? new ChainSlot(sec, map(m.Index)) : m)
                             .Where(m => m.Section == DeviceSection.Instrument || m.Index >= 0).ToList());
    }

    private void CutSelectedDevice()
    {
        // Nothing removed unless the copy landed: a cut device must stay pasteable.
        if (!TryCopySelectedDevice())
        {
            if (HasDeviceSelection) StatusMessage?.Invoke(_sel.Count > 1 ? Loc.T("device_chain.clipboard.these_devices_cant_be_copied") : Loc.T("device_chain.clipboard.this_device_cant_be_copied"));
            return;
        }
        if (_sel.HasInstrument) TrackDeleteRequested?.Invoke(_trackId, true, _sel.Count);
        else DeleteSelectedDevice();
    }

    // ⌘D: each run of selected effects copied right after itself, the clipboard untouched
    // (specs/042, specs/044); the copies become the selection. One undo step.
    private void DuplicateSelectedDevice()
    {
        if (!HasEffectSelection) return;
        var copies = new List<(ChainKind Kind, int Index)>();
        bool failed = false;
        if (CurrentDevices is not { } d) return;
        _history?.BeginGroup();
        try
        {
            foreach (var k in new[] { ChainKind.Effect, ChainKind.Midi })
            {
                var runs = Runs(_sel.Indices(SectionOf(k)).OrderBy(i => i).ToList());
                for (int r = runs.Count - 1; r >= 0; r--)   // the last run first: earlier indices hold
                {
                    var (a, b) = runs[r];
                    for (int i = 0; i <= b - a; i++)
                    {
                        int end = k == ChainKind.Midi ? MidiCount : FxCount;
                        int src = a + i;
                        int newIdx = k == ChainKind.Midi ? d.DuplicateMidiEffect(src) : d.DuplicateAudioEffect(src);
                        if (newIdx < 0) { failed = true; continue; }
                        if (newIdx < end) ExtrasMoved(k, end, newIdx);
                        TrackExtras().Remove(ExtraKey(k, newIdx));
                        var from = Extra(k, src);
                        int to = b + 1 + i;   // after the run and the copies before it
                        if (newIdx != to)
                        {
                            if (k == ChainKind.Midi) d.MoveMidiEffect(newIdx, to); else d.MoveAudioEffect(newIdx, to);
                            ExtrasMoved(k, newIdx, to);
                        }
                        var copy = Extra(k, to); copy.Preset = from.Preset; copy.PresetId = from.PresetId;
                        copies.Add((k, to));
                    }
                    // The copies of later runs moved up by this run's length.
                    int len = b - a + 1;
                    for (int c = 0; c < copies.Count - (b - a + 1); c++)
                        if (copies[c].Kind == k && copies[c].Index > b) copies[c] = (k, copies[c].Index + len);
                }
            }
        }
        finally { _history?.EndGroup(); }
        if (failed) StatusMessage?.Invoke(Loc.T("device_chain.clipboard.some_devices_cant_be_duplicated"));
        if (copies.Count > 0) SelectDevices(copies);
        Rebuild(); Changed?.Invoke();
    }

    // Consecutive runs (first, last) of sorted indices.
    private static List<(int First, int Last)> Runs(List<int> sorted)
    {
        var runs = new List<(int, int)>();
        for (int i = 0; i < sorted.Count; i++)
        {
            int a = sorted[i];
            while (i + 1 < sorted.Count && sorted[i + 1] == sorted[i] + 1) i++;
            runs.Add((a, sorted[i]));
        }
        return runs;
    }

    // Where a paste of `section` goes: after the last selected device there, else the end (-1).
    private int PasteAt(DeviceSection section)
    {
        var idx = _sel.Indices(section).ToList();
        return idx.Count > 0 ? idx.Max() + 1 : -1;
    }

    private void PasteDevice()
    {
        if (!CanPaste || CurrentDevices is not { } d) return;
        if (ClipboardKind == 4) { PasteDevices(); return; }
        var c = _clipFromTrack && _clip is { } own && own.Kind == ClipKind ? own : new DeviceClip { Kind = ClipKind };
        if (c.Kind == ChainKind.Instrument) { PasteInstrument(c); return; }
        if (c.Kind != ChainKind.Effect && c.Kind != ChainKind.Midi) return;
        // Drop it right after the last selected device of the same domain, else at the end.
        int at = PasteAt(SectionOf(c.Kind));
        int end = c.Kind == ChainKind.Midi ? MidiCount : FxCount;
        if (at > end) at = -1;
        int newIdx = c.Kind == ChainKind.Midi ? d.PasteMidiEffect(at) : d.PasteAudioEffect(at);
        if (newIdx < 0) return;
        // A fresh slot: drop any stale entry, and let the extras after it shift up with their devices.
        if (newIdx < end) ExtrasMoved(c.Kind, end, newIdx);
        TrackExtras().Remove(ExtraKey(c.Kind, newIdx));
        var pasted = Extra(c.Kind, newIdx); pasted.Preset = c.Preset; pasted.PresetId = c.PresetId;
        SelectDevices(new[] { (c.Kind, newIdx) });
        Rebuild(); Changed?.Invoke();
    }

    // Several devices on the clipboard (specs/044): each lands in its section after the last
    // selected device there (else at the end), an instrument replaces this track's; one undo step.
    private void PasteDevices()
    {
        if (CurrentDevices is not { } d) return;
        int mEnd = MidiCount, fEnd = FxCount;
        int midiAt = PasteAt(DeviceSection.Midi), fxAt = PasteAt(DeviceSection.Audio);
        int n = d.PasteDevices(midiAt, fxAt, out int skipped);
        if (n < 0) { StatusMessage?.Invoke(n == -3 ? Loc.T("device_chain.clipboard.couldnt_paste_a_device_failed") : Loc.T("device_chain.clipboard.nothing_to_paste")); return; }
        if (n == 0) { StatusMessage?.Invoke(Loc.T("device_chain.clipboard.this_track_cant_take_the")); return; }
        int km = MidiCount - mEnd, kf = FxCount - fEnd;
        int ma = midiAt < 0 ? mEnd : midiAt, fa = fxAt < 0 ? fEnd : fxAt;
        if (km > 0) RemapExtras(ChainKind.Midi, i => i >= ma ? i + km : i);
        if (kf > 0) RemapExtras(ChainKind.Effect, i => i >= fa ? i + kf : i);
        bool instrument = n - km - kf > 0;
        if (instrument) ForgetInstrumentState(_trackId);
        var pasted = new List<(ChainKind, int)>();
        for (int i = 0; i < km; i++) pasted.Add((ChainKind.Midi, ma + i));
        if (instrument) pasted.Add((ChainKind.Instrument, -1));
        for (int i = 0; i < kf; i++) pasted.Add((ChainKind.Effect, fa + i));
        SelectDevices(pasted);
        StatusMessage?.Invoke(skipped > 0 ? Loc.F("device_chain.clipboard.pasted_devices_skipped_this_track", n, skipped) : Loc.F("device_chain.clipboard.pasted_devices", n));
        Rebuild(); Changed?.Invoke();
    }

    // An instrument on the clipboard replaces this track's instrument (specs/043): with the
    // instrument card or nothing selected; with only effects selected it would read as "paste here".
    private void PasteInstrument(DeviceClip c)
    {
        if (HasDeviceSelection && !_sel.HasInstrument) { StatusMessage?.Invoke(Loc.T("device_chain.clipboard.paste_an_instrument_on_an")); return; }
        if (CurrentDevices is not { } d) return;
        int r = d.PasteInstrument();
        if (r == -2) { StatusMessage?.Invoke(Loc.T("device_chain.clipboard.only_an_instrument_track_takes_2")); return; }
        if (r < 0) { StatusMessage?.Invoke(Loc.T("device_chain.clipboard.couldnt_paste_the_instrument")); return; }
        ForgetInstrumentState(_trackId);
        var ex = Extra(ChainKind.Instrument, -1); ex.Preset = c.Preset; ex.PresetId = c.PresetId;
        SelectDevices(new[] { (ChainKind.Instrument, -1) });
        StatusMessage?.Invoke(Loc.F("device_chain.clipboard.pasted", d.GetAudioEffectName(-1)));
        Rebuild(); Changed?.Invoke();
    }

    // ---- ⌘G / ⌘⇧G: group the selection into a rack / ungroup a rack (#257, #328) ----
    // With the Devices panel focused these act on devices, never on the tracks: grouping
    // tracks stays ⌘G in the arrangement and the track headers. The rack type follows from
    // what is selected (DeviceSelection.Shape); links on the devices follow them (specs/044).

    // A one-chain rack card the selection can ungroup: its chain count (0 when not a rack).
    private int RackChains(ChainSlot s) => CurrentTrack is not { } track ? 0 : s.Section switch
    {
        DeviceSection.Audio => track.Devices.GetAudioEffectBuiltinKind(s.Index) == 5 ? track.Devices.EffectRackAt(s.Index).ChainCount : 0,
        DeviceSection.Midi => track.Devices.GetMidiEffectKind(s.Index) == 6 ? track.Devices.MidiRackAt(s.Index).ChainCount : 0,
        _ => track.Devices.InstrumentKind == 3 ? track.Rack.ChainCount : 0,
    };
    private bool SelectedIsRack => SingleSelection is { } s && RackChains(s) > 0;
    private GroupShape SelectionShape => _sel.Shape(MidiCount, FxCount, CurrentDevices?.InstrumentKind ?? -1);

    private static string GroupRefusalText(int r) => (GroupRefusal)r switch
    {
        GroupRefusal.NotContiguous => Loc.T("device_chain.clipboard.select_devices_next_to_each"),
        GroupRefusal.RackInRun => Loc.T("device_chain.clipboard.a_rack_cant_go_inside"),
        GroupRefusal.CantHost => Loc.T("device_chain.clipboard.a_plug_in_cant_go"),
        GroupRefusal.InstrumentCantNest => Loc.T("device_chain.clipboard.an_instrument_rack_cant_go"),
        GroupRefusal.NotInstrumentTrack => Loc.T("device_chain.clipboard.only_an_instrument_track_takes"),
        _ => Loc.T("device_chain.clipboard.these_devices_cant_be_grouped"),
    };

    private void GroupSelectedDevice()
    {
        if (!HasDeviceSelection) { StatusMessage?.Invoke(Loc.T("device_chain.clipboard.select_devices_to_put_them")); return; }
        var shape = SelectionShape;
        if (!shape.CanGroup) { StatusMessage?.Invoke(shape.Reason ?? Loc.T("device_chain.clipboard.these_devices_cant_be_grouped")); return; }
        // The grouped devices' card state (A/B, preset label) rides on the rack's card until
        // ungroup brings it back.
        var wrapped = new List<CardExtra>();
        foreach (var m in _sel.Members)
            if (TrackExtras().TryGetValue(ExtraKey(KindOf(m.Section), m.Index), out var ex)) wrapped.Add(ex);
        int n = _sel.Count;
        string first = n == 1 && SingleSelection is { } one ? CardName(KindOf(one.Section), one.Index) : "";
        int r = CurrentDevices?.GroupDevices(shape.MidiFirst, shape.MidiCount, shape.WithInstrument, shape.FxFirst, shape.FxCount) ?? -1;
        bool ok = shape.WithInstrument ? r == -1 : r >= 0 || r <= -1000;
        if (!ok) { StatusMessage?.Invoke(GroupRefusalText(r)); return; }
        ChainKind rackKind; int rackIdx; string rackName;
        switch (shape.Kind)
        {
            case GroupShapeKind.AudioRack:
            {
                int a = shape.FxFirst, c = shape.FxCount;
                RemapExtras(ChainKind.Effect, i => i < a ? i : i < a + c ? -1 : i - c + 1);
                rackKind = ChainKind.Effect; rackIdx = a; rackName = Loc.T("device_chain.clipboard.an_audio_effect_rack");
                break;
            }
            case GroupShapeKind.MidiRack:
            {
                int a = shape.MidiFirst, c = shape.MidiCount;
                RemapExtras(ChainKind.Midi, i => i < a ? i : i < a + c ? -1 : i - c + 1);
                rackKind = ChainKind.Midi; rackIdx = a; rackName = Loc.T("device_chain.clipboard.a_midi_effect_rack");
                break;
            }
            default:
            {
                int mf = shape.MidiFirst, fc = shape.FxCount;
                if (shape.MidiCount > 0) RemapExtras(ChainKind.Midi, i => i >= mf ? -1 : i);
                if (fc > 0) RemapExtras(ChainKind.Effect, i => i < fc ? -1 : i - fc);
                ForgetInstrumentState(_trackId);
                rackKind = ChainKind.Instrument; rackIdx = -1; rackName = Loc.T("device_chain.clipboard.an_instrument_rack");
                break;
            }
        }
        var rex = Extra(rackKind, rackIdx);
        if (wrapped.Count == 1) rex.Wrapped = wrapped[0];   // ⌘Z / ⌘⇧Z swap the two (ExtraFor)
        else if (wrapped.Count > 1) rex.WrappedMany = wrapped;
        SelectDevices(new[] { (rackKind, rackIdx) });
        StatusMessage?.Invoke(n == 1 && first.Length > 0 ? Loc.F("device_chain.clipboard.put_in", first, rackName) : Loc.F("device_chain.clipboard.put_devices_in", n, rackName));
        Rebuild(); Changed?.Invoke();
    }

    private string CardName(ChainKind k, int di)
        => CurrentDevices is not { } d ? "" : k == ChainKind.Midi ? d.GetMidiEffectName(di) : d.GetAudioEffectName(k == ChainKind.Instrument ? -1 : di);

    private void UngroupSelectedDevice()
    {
        if (SingleSelection is not { } s || RackChains(s) == 0) { StatusMessage?.Invoke(Loc.T("device_chain.clipboard.select_a_rack_to_take")); return; }
        if (RackChains(s) != 1) { StatusMessage?.Invoke(Loc.T("device_chain.clipboard.only_a_rack_with_one")); return; }
        var k = KindOf(s.Section);
        TrackExtras().TryGetValue(ExtraKey(k, s.Index), out var rex);
        int mBefore = MidiCount, fBefore = FxCount;
        int dropped = 0;
        int n = CurrentDevices?.UngroupRack((int)FamilyOf(k), k == ChainKind.Instrument ? 0 : s.Index, out dropped) ?? -1;
        if (n < 0)
        {
            StatusMessage?.Invoke((UngroupRefusal)n switch
            {
                UngroupRefusal.SeveralChains => Loc.T("device_chain.clipboard.only_a_rack_with_one"),
                UngroupRefusal.DrumRack => Loc.T("device_chain.clipboard.a_drum_rack_cant_be"),
                UngroupRefusal.NoInstrument => Loc.T("device_chain.clipboard.the_racks_chain_has_no"),
                _ => Loc.T("device_chain.clipboard.this_rack_cant_be_ungrouped"),
            });
            return;
        }
        // The cards after the rack shift; the restored devices are selected and get their own
        // card state back where it matches (the same kind and name).
        var restored = new List<(ChainKind Kind, int Index)>();
        if (k == ChainKind.Instrument)
        {
            int km = MidiCount - mBefore, kf = FxCount - fBefore;
            ForgetInstrumentState(_trackId);
            if (kf > 0) RemapExtras(ChainKind.Effect, i => i + kf);
            for (int i = 0; i < km; i++) restored.Add((ChainKind.Midi, mBefore + i));
            restored.Add((ChainKind.Instrument, -1));
            for (int i = 0; i < kf; i++) restored.Add((ChainKind.Effect, i));
        }
        else
        {
            int a = s.Index;
            TrackExtras().Remove(ExtraKey(k, a));
            RemapExtras(k, i => i > a ? i + n - 1 : i);
            for (int i = 0; i < n; i++) restored.Add((k, a + i));
        }
        var saved = rex?.WrappedMany ?? (rex?.Wrapped is { } w ? new List<CardExtra> { w } : new List<CardExtra>());
        foreach (var (rk, ri) in restored)
        {
            string sig = CardSig(_trackId, rk, ri);
            var hit = saved.FirstOrDefault(x => x.Sig == sig);
            if (hit is null) continue;
            saved.Remove(hit);
            TrackExtras()[ExtraKey(rk, ri)] = hit;
        }
        SelectDevices(restored);
        string msg = n == 1 ? Loc.T("device_chain.clipboard.took_the_device_out_of") : Loc.F("device_chain.clipboard.took_devices_out_of_the", n);
        if ((UngroupDropped)dropped != UngroupDropped.None) msg += Loc.T("device_chain.clipboard.its_macros_and_chain_settings");
        StatusMessage?.Invoke(msg);
        Rebuild(); Changed?.Invoke();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Keys.Capturing) return;
        // Bindings (specs/096): group / ungroup into a rack, and the shared editing actions,
        // which act on the selected devices while the chain has focus.
        if (Keys.OwnedBy(e, "devices.group", "devices.ungroup") is { } group)
        {
            if (group == "devices.ungroup") UngroupSelectedDevice(); else GroupSelectedDevice();
            e.Handled = true; return;
        }
        var edit = Keys.OwnedBy(e, "edit.copy", "edit.cut", "edit.paste", "edit.duplicate", "edit.delete");
        // A selected rack chain device takes the clipboard keys (specs/042).
        if (edit is not null && _rackSel != null && _rackCmds is { } rc)
        {
            Action? run = edit switch
            {
                "edit.copy" => rc.Copy, "edit.cut" => rc.Cut, "edit.paste" => rc.Paste, "edit.duplicate" => rc.Duplicate, _ => rc.Delete,
            };
            if (run != null) { run(); e.Handled = true; return; }
        }
        if (edit == "edit.copy" && HasDeviceSelection) { CopySelectedDevice(); e.Handled = true; return; }
        if (edit == "edit.cut" && HasDeviceSelection) { CutSelectedDevice(); e.Handled = true; return; }
        if (edit == "edit.paste" && CanPaste) { PasteDevice(); e.Handled = true; return; }
        if (edit == "edit.duplicate" && HasEffectSelection) { DuplicateSelectedDevice(); e.Handled = true; return; }
        if (edit == "edit.delete" && HasDeviceSelection) { DeleteSelectedDevice(); e.Handled = true; return; }
        // Cancel with the XL device selected (a click on the panel's header or its placeholder
        // selects it and focuses the chain) closes the panel, as Esc inside the panel does.
        bool cancel = Keys.Owns(e, "edit.cancel");
        if (cancel && _xlIndex >= 0 && SingleSelection is { Section: DeviceSection.Audio } xs && xs.Index == _xlIndex)
        { CloseXl(_xlIndex); e.Handled = true; return; }
        if (cancel && HasDeviceSelection) { ClearDeviceSelection(); Rebuild(); e.Handled = true; return; }
        base.OnKeyDown(e);
    }

    // ---- context menu (header right-click) --------------------------------
    // The device named at the top (spec 034), then what the card's header hands in (preset,
    // compare, move, docs, fold), Save preset, the clipboard group, and Delete last.
    private void ShowDeviceContextMenu(Control anchor, ChainKind kind, int di, Action<MenuFlyout>? header = null)
    {
        // A right-click inside the selection acts on all of it; outside, it selects that card alone.
        if (!_sel.Contains(SlotOf(kind, di))) SelectDevice(kind, di);
        if (_sel.Count > 1) { ShowSelectionMenu(anchor); return; }
        var flyout = new MenuFlyout();
        string name = kind switch
        {
            ChainKind.Instrument => CurrentDevices?.GetAudioEffectName(-1) ?? "",
            ChainKind.Midi => CurrentDevices?.GetMidiEffectName(di) ?? "",
            _ => CurrentDevices?.GetAudioEffectName(di) ?? "",
        };
        string badge = kind switch
        {
            ChainKind.Instrument => Loc.T("common.instrument"),
            ChainKind.Midi => Loc.F("device_chain.clipboard.midi_effect", di + 1),
            _ => Loc.F("device_chain.clipboard.audio_effect", di + 1),
        };
        flyout.Items.Add(MenuKit.Header(name.Length > 0 ? name : Loc.T("device_chain.clipboard.device"), null, badge));
        flyout.Items.Add(new Separator());
        header?.Invoke(flyout); CustomDevices.CustomDeviceSaveMenu.Add(flyout, CurrentDevices, _trackId, kind == ChainKind.Instrument ? -1 : di, kind == ChainKind.Midi ? 1 : 0, this, s => StatusMessage?.Invoke(s));   // each ends with its own separator
        if (kind == ChainKind.Instrument)
        {
            // The instrument (specs/043): swap it, copy it to another instrument track, or take
            // its track away — an instrument track never stands without one.
            MenuKit.AddGroups(flyout.Items,
                new Control[] { ReplaceInstrumentMenu() },
                new Control[]
                {
                    MenuKit.Item(Loc.T("common.save_preset"), GlyphKind.Save, () => RequestTrackPresetSave(-1)),
                    PagesItem(DeviceAddress.Instrument(_trackId)),
                },
                new Control[]
                {
                    MenuKit.Item(Loc.T("common.copy"), GlyphKind.Copy, CopySelectedDevice, MenuKit.CopyKey),
                    MenuKit.Item(Loc.T("common.cut"), GlyphKind.Cut, CutSelectedDevice, MenuKit.CutKey),
                    MenuKit.Item(Loc.T("common.paste"), GlyphKind.Paste, PasteDevice, MenuKit.PasteKey, ClipboardKind == 3),
                },
                MoveToTrackGroup(kind, di),
                new Control[] { GroupItem() },
                new Control[] { MenuKit.Danger(Loc.T("device_chain.clipboard.delete_track"), GlyphKind.Trash, DeleteSelectedDevice, MenuKit.DeleteKey) });
            flyout.ShowAt(anchor, showAtPointer: true);
            return;
        }
        bool selectable = SelectableKind(kind);
        MenuKit.AddGroups(flyout.Items,
            new Control[]
            {
                MenuKit.Item(Loc.T("common.save_preset"), GlyphKind.Save, () =>
                    PresetSaveRequested?.Invoke(kind == ChainKind.Midi ? PresetSurfaceKind.MidiEffect : PresetSurfaceKind.Effect, di)),
                PagesItem(new DeviceAddress(_trackId, kind == ChainKind.Midi ? FocusSection.Midi : FocusSection.Audio, di)),
            },
            new Control[]
            {
                MenuKit.Item(Loc.T("common.copy"), GlyphKind.Copy, CopySelectedDevice, MenuKit.CopyKey, selectable),
                MenuKit.Item(Loc.T("common.cut"), GlyphKind.Cut, CutSelectedDevice, MenuKit.CutKey, selectable),
                MenuKit.Item(Loc.T("common.paste"), GlyphKind.Paste, PasteDevice, MenuKit.PasteKey, CanPaste),
                MenuKit.Item(Loc.T("common.duplicate"), GlyphKind.Duplicate, DuplicateSelectedDevice, MenuKit.DuplicateKey, selectable),
            },
            MoveToTrackGroup(kind, di),
            new Control[] { GroupItem() },
            new Control[] { MenuKit.Danger(Loc.T("common.delete"), GlyphKind.Trash, DeleteSelectedDevice, MenuKit.DeleteKey, selectable) });
        flyout.ShowAt(anchor, showAtPointer: true);
    }

    /// <summary>"Edit controller pages…" on a device (specs/051 FR-018): the main window opens the editor.</summary>
    public event Action<DeviceAddress>? ControllerPagesRequested;

    private MenuItem PagesItem(DeviceAddress device)
        => MenuKit.Item(Loc.T("device_chain.clipboard.edit_controller_pages"), GlyphKind.Sliders, () => ControllerPagesRequested?.Invoke(device));

    // Group into rack, or Ungroup rack on a rack card (any of the three; one chain to be enabled).
    private Control GroupItem()
    {
        if (SingleSelection is { } s && RackChains(s) > 0)
            return MenuKit.Item(Loc.T("device_chain.clipboard.ungroup_rack"), GlyphKind.Ungroup, UngroupSelectedDevice, MenuKit.UngroupKey, RackChains(s) == 1);
        return MenuKit.Item(Loc.T("device_chain.clipboard.group_into_rack"), GlyphKind.Folder, GroupSelectedDevice, MenuKit.GroupKey, SelectionShape.CanGroup);
    }

    // The menu of several selected devices (specs/044): what it does, it does to all of them.
    private void ShowSelectionMenu(Control anchor)
    {
        var flyout = new MenuFlyout();
        int n = _sel.Count;
        flyout.Items.Add(MenuKit.Header(Loc.Plural("device_chain.clipboard.devices", n), null, _sel.HasInstrument ? Loc.T("device_chain.clipboard.with_the_instrument") : Loc.T("device_chain.clipboard.selected")));
        flyout.Items.Add(new Separator());
        MenuKit.AddGroups(flyout.Items,
            new Control[]
            {
                MenuKit.Item(Loc.T("common.copy"), GlyphKind.Copy, CopySelectedDevice, MenuKit.CopyKey),
                MenuKit.Item(Loc.T("common.cut"), GlyphKind.Cut, CutSelectedDevice, MenuKit.CutKey),
                MenuKit.Item(Loc.T("common.paste"), GlyphKind.Paste, PasteDevice, MenuKit.PasteKey, CanPaste),
                MenuKit.Item(Loc.T("common.duplicate"), GlyphKind.Duplicate, DuplicateSelectedDevice, MenuKit.DuplicateKey, HasEffectSelection),
            },
            MoveSelectionToTrackGroup(),
            new Control[] { GroupItem() },
            new Control[]
            {
                _sel.HasInstrument
                    ? MenuKit.Danger(Loc.T("device_chain.clipboard.delete_track"), GlyphKind.Trash, DeleteSelectedDevice, MenuKit.DeleteKey)
                    : MenuKit.Danger(Loc.T("common.delete"), GlyphKind.Trash, DeleteSelectedDevice, MenuKit.DeleteKey),
            });
        flyout.ShowAt(anchor, showAtPointer: true);
    }

    // ---- drag-reorder (grab a card by its header) ---------------------------
    // Tag stamped on each device card so a drag can find its same-domain siblings in _row.
    private sealed record DevTag(ChainKind Kind, int Index);

    private ChainKind _devDragKind;
    private int _devDragFrom = -1;
    private bool _devDragging;
    private Point _devDragStart;
    private Control? _devDragCard;
    private readonly Border _devDropBar = new()
    {
        Width = 3, Background = AccentBright, CornerRadius = NotaRadius.Field,
        Margin = new Thickness(-4, 6, 1, 6), IsHitTestVisible = false,
    };

    /// <summary>The card of the first built-in device of this group and engine kind on the shown
    /// track, or null (Show me, specs/098).</summary>
    internal Control? CardOf(Nota.Presentation.Assistant.DeviceGroup group, int engineKind)
    {
        if (_trackId < 0) return null;
        switch (group)
        {
            case Nota.Presentation.Assistant.DeviceGroup.Instrument:
                return CurrentDevices?.InstrumentKind == engineKind ? _instrumentCard : null;
            case Nota.Presentation.Assistant.DeviceGroup.MidiEffect:
                return DomainCards(ChainKind.Midi).FirstOrDefault(c => c.Tag is DevTag t && CurrentDevices?.GetMidiEffectKind(t.Index) == engineKind);
            default:
                return DomainCards(ChainKind.Effect).FirstOrDefault(c => c.Tag is DevTag t && CurrentDevices?.GetAudioEffectBuiltinKind(t.Index) == engineKind);
        }
    }

    // The device cards in _row that belong to the given domain, in visual order.
    private System.Collections.Generic.List<Control> DomainCards(ChainKind kind)
        => _row.Children.OfType<Control>().Where(c => c.Tag is DevTag t && t.Kind == kind).ToList();

    // The instrument card drags too, but only out of the panel (onto a track header): it has no
    // slot to reorder into. Its index is -1 while dragging (_devDragFrom holds -2 for "the instrument").
    private void HookDeviceDrag(Control handle, Control card, ChainKind kind, int di)
    {
        bool inst = kind == ChainKind.Instrument;
        if (!inst) card.Tag = new DevTag(kind, di);
        handle.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed || e.ClickCount > 1) return;
            _devDragKind = kind; _devDragFrom = inst ? -2 : di; _devDragging = false; _devDragCard = card;
            _devDragStart = e.GetPosition(_row);
            _devDragPress = e;   // a drag out of the panel needs the press (DoDragDropAsync)
            e.Pointer.Capture(handle);
            if (!inst) e.Handled = true;   // the instrument's header still selects on this press
        };
        handle.PointerMoved += (_, e) =>
        {
            if (_devDragFrom == -1) return;
            // A release that never arrived (the card was rebuilt under the click) leaves no drag.
            if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed) { EndDeviceDrag(e.Pointer); return; }
            var p = e.GetPosition(_row);
            if (!_devDragging && Math.Abs(p.X - _devDragStart.X) < 5 && Math.Abs(p.Y - _devDragStart.Y) < 5) return;
            // Out of the panel: hand over to a system drag the track headers take (specs/043).
            var q = e.GetPosition(this);
            if ((q.X < 0 || q.Y < 0 || q.X > Bounds.Width || q.Y > Bounds.Height) && _devDragPress is { } press)
            {
                var k = _devDragKind; int from = _devDragFrom == -2 ? -1 : _devDragFrom;
                EndDeviceDrag(e.Pointer);
                _ = DeviceDrag.DragAsync(press, _trackId, k, from);
                return;
            }
            if (inst) return;
            _devDragging = true;
            if (_devDragCard != null) _devDragCard.Opacity = 0.55;
            PositionDropBar(GapAt(p.X));
        };
        handle.PointerReleased += (_, e) =>
        {
            if (inst) { bool moved = _devDragging; EndDeviceDrag(e.Pointer); if (!moved) ApplyPendingClick(); else _pendingClick = null; return; }
            if (_devDragFrom < 0) { ApplyPendingClick(); return; }
            var kindL = _devDragKind; int from = _devDragFrom; bool dragged = _devDragging;
            if (dragged) _pendingClick = null; else ApplyPendingClick();
            int gap = _devDragging ? GapAt(e.GetPosition(_row).X) : -1;
            if (_devDragCard != null) _devDragCard.Opacity = 1.0;
            _devDragFrom = -1; _devDragging = false; _devDragCard = null;
            _row.Children.Remove(_devDropBar);
            e.Pointer.Capture(null);
            if (!dragged || gap < 0) return;
            int m = DomainCards(kindL).Count;
            // A selected card drags its whole section of the selection along (specs/044).
            if (_sel.Contains(SlotOf(kindL, from)))
            {
                var group = _sel.Indices(SectionOf(kindL)).OrderBy(i => i).ToList();
                if (group.Count > 1) { MoveBlock(kindL, group, gap, m); return; }
            }
            int to = gap > from ? gap - 1 : gap;
            to = Math.Clamp(to, 0, m - 1);
            if (to == from) return;
            if (CurrentDevices is not { } d) return;
            if (kindL == ChainKind.Midi) d.MoveMidiEffect(from, to);
            else d.MoveAudioEffect(from, to);
            ExtrasMoved(kindL, from, to);
            SelectDevices(new[] { (kindL, to) });
            Rebuild(); Changed?.Invoke();
        };
    }

    private PointerPressedEventArgs? _devDragPress;

    // Several selected devices of one section dropped on a gap (0..m): they land there together,
    // in order, one undo step; they stay selected.
    private void MoveBlock(ChainKind k, List<int> group, int gap, int m)
    {
        var others = Enumerable.Range(0, m).Where(i => !group.Contains(i)).ToList();
        int at = gap - group.Count(i => i < gap);
        var final = others.Take(at).Concat(group).Concat(others.Skip(at)).ToList();
        var cur = Enumerable.Range(0, m).ToList();
        if (cur.SequenceEqual(final)) return;
        if (CurrentDevices is not { } d) return;
        _history?.BeginGroup();
        try
        {
            for (int p = 0; p < m; p++)
            {
                if (cur[p] == final[p]) continue;
                int from = cur.IndexOf(final[p]);
                if (k == ChainKind.Midi) d.MoveMidiEffect(from, p); else d.MoveAudioEffect(from, p);
                ExtrasMoved(k, from, p);
                int id = cur[from]; cur.RemoveAt(from); cur.Insert(p, id);
            }
        }
        finally { _history?.EndGroup(); }
        SelectDevices(Enumerable.Range(at, group.Count).Select(i => (k, i)));
        Rebuild(); Changed?.Invoke();
    }

    // Ends an in-panel header drag without dropping: the card, the drop bar and the capture go back.
    private void EndDeviceDrag(IPointer pointer)
    {
        if (_devDragCard != null) _devDragCard.Opacity = 1.0;
        _devDragFrom = -1; _devDragging = false; _devDragCard = null; _devDragPress = null;
        _row.Children.Remove(_devDropBar);
        pointer.Capture(null);
    }

    // Insertion gap (0..m) among the dragged domain's cards for a pointer X in _row space.
    private int GapAt(double x)
    {
        var cards = DomainCards(_devDragKind);
        int gap = 0;
        foreach (var c in cards) { if (x > c.Bounds.X + c.Bounds.Width * 0.5) gap++; else break; }
        return Math.Clamp(gap, 0, cards.Count);
    }

    private void PositionDropBar(int gap)
    {
        _row.Children.Remove(_devDropBar);
        var cards = DomainCards(_devDragKind);
        if (cards.Count == 0) return;
        int childIndex = gap < cards.Count
            ? _row.Children.IndexOf(cards[gap])
            : _row.Children.IndexOf(cards[cards.Count - 1]) + 1;
        childIndex = Math.Clamp(childIndex, 0, _row.Children.Count);
        _row.Children.Insert(childIndex, _devDropBar);
    }
}
