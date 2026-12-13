// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Devices — the ONE shared card shell (mockup 2f header) used by every
// built-in instrument and effect editor, so the chain reads as one family. The card is
// raised (a thin outline and a light top edge, corner 9); a 32px header sits over a body
// host that keeps 8 from the card edge (style guide, spec 038). The header has fixed slots, left to right:
// name · preset picker · badges (type, live voice count, the card's own accessories) ·
// power (bypass). The power slot is reserved on every card, so right edges line up down a
// chain. A/B compare, move and delete live in the header's context menu. Card bodies (IInstrumentCard / IDeviceBody)
// return content only; this wraps them.

using Nota.Engine;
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
using static Nota.App.DeviceCardKit;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class DeviceChainView
{
    private static readonly IBrush ShellBg = NotaPalette.SurfaceRaised;  // the card: raised off the panel
    private static readonly IBrush ShellHdr = NotaPalette.DeviceHeader;  // the header strip

    // The three device chains the one shell serves — each has its own param / bypass /
    // reorder / preset API, branched on below.
    internal enum ChainKind { Instrument, Effect, Midi }

    // A/B snapshots + last-applied preset per card, kept per track so switching tracks and
    // back restores them, and keyed so a MIDI effect and an audio effect at the same index
    // don't collide. Sig ties an entry to the device it was made for: when that slot now
    // holds a different device (swapped, removed behind our back, undo), the card starts fresh.
    private sealed class CardExtra { public string Sig = ""; public float[]? A, B; public int Active; public string Preset = "", PresetId = ""; public PluginCard.ViewState Plugin = new();
        public bool XlOwner;          // this device held the track's XL panel last (specs/085)
        public CardExtra? Wrapped;   // a rack's: the extra of the device ⌘G put in it, back when it comes out
        public List<CardExtra>? WrappedMany; } // a rack's: those of several devices grouped into it (specs/044)
    private readonly System.Collections.Generic.Dictionary<int, System.Collections.Generic.Dictionary<int, CardExtra>> _cardExtra = new();   // trackId → key → extra
    private static int ExtraKey(ChainKind k, int di) => k switch { ChainKind.Instrument => -1, ChainKind.Midi => -1000 - di, _ => di };
    private static ChainKind KeyKind(int key) => key >= 0 ? ChainKind.Effect : key == -1 ? ChainKind.Instrument : ChainKind.Midi;
    private static int KeyIndex(int key) => key >= 0 ? key : key == -1 ? -1 : -1000 - key;
    private string CardSig(int t, ChainKind k, int di) => k switch
    {
        // The instrument's id too: undo can bring back another instrument of the same kind and
        // name (one moved away, one replaced), and its card must not take this one's A/B.
        ChainKind.Instrument => _tracks.FindById(t)?.Devices is { } d ? $"{d.InstrumentKind}|{d.GetAudioEffectName(-1)}|{d.InstrumentId}" : "",
        ChainKind.Midi => _tracks.FindById(t)?.Devices is { } d ? $"{d.GetMidiEffectKind(di)}|{d.GetMidiEffectName(di)}" : "",
        _ => _tracks.FindById(t)?.Devices is { } d ? $"{d.GetAudioEffectBuiltinKind(di)}|{d.GetAudioEffectName(di)}" : "",
    };
    private System.Collections.Generic.Dictionary<int, CardExtra> TrackExtras(int t)
    {
        if (!_cardExtra.TryGetValue(t, out var d)) { d = new(); _cardExtra[t] = d; }
        return d;
    }
    private System.Collections.Generic.Dictionary<int, CardExtra> TrackExtras() => TrackExtras(_trackId);
    private CardExtra ExtraFor(int t, ChainKind k, int di)
    {
        var d = TrackExtras(t); int key = ExtraKey(k, di); string sig = CardSig(t, k, di);
        if (!d.TryGetValue(key, out var e) || e.Sig != sig)
        {
            // Undo / redo of ⌘G swap the device and its rack in one slot: each keeps the other's
            // extra, so the A/B snapshots and preset label survive any number of swaps.
            var prev = e;
            e = prev?.Wrapped is { } w && w.Sig == sig ? w : null;
            // Undo of a group of several devices (specs/044): the rack's card held all their
            // states; hand each back to its device, which may sit in another slot.
            if (e is null && prev?.WrappedMany is { } many) e = RestoreWrapped(t, d, many, key, sig);
            e ??= new CardExtra { Sig = sig };
            if (prev != null) { prev.Wrapped = null; e.Wrapped = prev; }
            d[key] = e;
        }
        return e;
    }
    private CardExtra Extra(ChainKind k, int di) => ExtraFor(_trackId, k, di);

    // Gives each saved card state to a device on track t whose signature matches and that has no
    // state of its own yet; returns the one for `ownKey`, or null.
    private CardExtra? RestoreWrapped(int t, Dictionary<int, CardExtra> d, List<CardExtra> many, int ownKey, string ownSig)
    {
        CardExtra? own = null;
        var slots = new List<(ChainKind K, int I)>();
        if (_tracks.FindById(t)?.Devices is { } dev)
        {
            for (int i = 0; i < dev.MidiEffectCount; i++) slots.Add((ChainKind.Midi, i));
            if (IsInstrumentTrack(t)) slots.Add((ChainKind.Instrument, -1));
            for (int i = 0; i < dev.AudioEffectCount; i++) slots.Add((ChainKind.Effect, i));
        }
        foreach (var x in many)
        {
            foreach (var (k, i) in slots)
            {
                int key = ExtraKey(k, i);
                string sig = key == ownKey ? ownSig : CardSig(t, k, i);
                if (sig != x.Sig) continue;
                if (key == ownKey) { if (own != null) continue; own = x; break; }
                // A card built a moment earlier in this rebuild holds a blank state: take its place.
                if (d.TryGetValue(key, out var cur) && cur.Sig == sig && (cur.A != null || cur.B != null || cur.Preset.Length > 0)) continue;
                d[key] = x;
                break;
            }
        }
        return own;
    }

    // Keep each card's extra glued to its device when this view reorders / removes devices.
    // map: old index → new index, or -1 when the device is gone.
    private void RemapExtras(ChainKind k, Func<int, int> map) => RemapExtras(_trackId, k, map);
    private void RemapExtras(int t, ChainKind k, Func<int, int> map)
    {
        if (k != ChainKind.Instrument) DevicesRemapped?.Invoke(t, k == ChainKind.Midi, map);
        if (k == ChainKind.Effect) RemapWindows(t, map);
        if (k == ChainKind.Instrument || !_cardExtra.TryGetValue(t, out var d)) return;
        var domain = d.Where(kv => KeyKind(kv.Key) == k).ToList();
        foreach (var kv in domain) d.Remove(kv.Key);
        foreach (var kv in domain) { int ni = map(KeyIndex(kv.Key)); if (ni >= 0) d[ExtraKey(k, ni)] = kv.Value; }
    }
    private void ExtrasMoved(ChainKind k, int from, int to) => RemapExtras(k, i =>
        i == from ? to : from < to && i > from && i <= to ? i - 1 : to < from && i >= to && i < from ? i + 1 : i);
    private void ExtrasRemoved(ChainKind k, int di) => RemapExtras(k, i => i == di ? -1 : i > di ? i - 1 : i);

    private int ParamCount(ChainKind k, int di) => CurrentDevices is not { } d ? 0 : k switch
    { ChainKind.Instrument => d.GetPluginParameterCount(-1), ChainKind.Midi => d.GetMidiEffectParameterCount(di), _ => d.GetAudioEffectParameterCount(di) };
    private float GetP(ChainKind k, int di, int i) => CurrentDevices is not { } d ? 0f : k switch
    { ChainKind.Instrument => d.GetPluginParameter(-1, i), ChainKind.Midi => d.GetMidiEffectParameter(di, i), _ => d.GetAudioEffectParameter(di, i) };
    private void SetPr(ChainKind k, int di, int i, float v)
    { if (CurrentDevices is not { } d) return; if (k == ChainKind.Instrument) d.SetPluginParameter(-1, i, v); else if (k == ChainKind.Midi) d.SetMidiEffectParameter(di, i, v); else d.SetAudioEffectParameter(di, i, v); }
    private float[] CaptureParams(ChainKind k, int di)
    { int n = ParamCount(k, di); var a = new float[n]; for (int i = 0; i < n; i++) a[i] = GetP(k, di, i); return a; }
    private void ApplyParams(ChainKind k, int di, float[] p)
    {
        if (CurrentDevices is not { } d) return;
        int n = Math.Min(p.Length, ParamCount(k, di));
        int view = k == ChainKind.Instrument ? Nota.Application.InstrumentView.Index(d)
            : k == ChainKind.Effect ? Nota.Application.DeviceView.Index(d, di) : -1;   // A/B keeps the card size
        bool ApplyIndex(int i) => i != view && (k != ChainKind.Effect ||
            !DeviceView.IsSnapshotExcludedParam(d, di, i));
        // One undo step for the whole switch (specs/016).
        var targets = new List<Nota.Engine.MixGestureTarget>(n);
        for (int i = 0; i < n; i++)
            if (ApplyIndex(i))
                targets.Add(k == ChainKind.Instrument ? Nota.Engine.MixGestureTarget.PluginParameter(_trackId, -1, i)
                    : k == ChainKind.Midi ? Nota.Engine.MixGestureTarget.MidiDeviceParameter(_trackId, di, i) : Nota.Engine.MixGestureTarget.DeviceParameter(_trackId, di, i));
        void ApplyAll() { for (int i = 0; i < n; i++) if (ApplyIndex(i)) SetPr(k, di, i, p[i]); }
        if (_mixer is { } mixer && _history is { } history)
            Nota.Application.Editing.MixEdit.Step(mixer, history, ApplyAll, targets.ToArray());
        else
            ApplyAll();
    }

    private static PresetSurfaceKind SurfaceOf(ChainKind k)
        => k == ChainKind.Instrument ? PresetSurfaceKind.Instrument : k == ChainKind.Midi ? PresetSurfaceKind.MidiEffect : PresetSurfaceKind.Effect;

    /// <summary>Applies a preset (or Init, <paramref name="id"/> "") as one undo step that also
    /// tags the device with it (specs/048), so undo brings back the old sound and its name.
    /// A preset that didn't apply (a warning back) leaves the tag as it was.</summary>
    private string PresetStep(ChainKind k, int di, Func<string> apply, string id, string name)
        => _tracks.FindById(_trackId) is { } track && _mixer is not null && _history is not null
            ? Nota.Application.Editing.PresetEdit.Apply(track, _mixer, _history, SurfaceOf(k), di, id, name, apply)
            : apply();

    // The modified check walks every parameter: a few times a second is plenty for a label.
    private static Func<bool> Throttled(Func<bool> check)
    {
        int tick = 0; bool last = false;
        return () => { if (tick++ % 6 == 0) last = check(); return last; };
    }

    internal readonly record struct ShellSpec(
        string Name, string Subtitle, int DeviceIndex, int Count, bool Bypassed, bool Bypassable,
        bool CanMove, bool CanDelete, int PresetKind, bool IsInstrument, double Width, ChainKind Kind,
        Func<int, string?>? VoiceLabel = null,
        CardPresets? Presets = null, Control? HeaderExtra = null, bool Compact = false,   // Compact: a mini card — no type badge, the preset picker as a small key
        bool Utility = false,    // Utility: not a device (Sends) — the same header, without the device menu, selection or presets
        double Height = DeviceCardKit.CardH,
        bool Xl = false,         // Xl: the XL panel above the chain (specs/085) — stretches, no drag or fold
        bool Placeholder = false);   // the card of a device in XL: its presets are on the panel, so no picker here

    /// <summary>A card's own preset list, in place of the factory presets for its kind — the
    /// Drum Rack's kits, which load pads rather than set parameters. <paramref name="Current"/>
    /// names the one the device holds now ("" when none fits); <paramref name="Apply"/> loads
    /// one by id and returns a warning, or "". <paramref name="Init"/>, when given, puts the
    /// device back as freshly added and returns a warning, or "": the list gets an Init entry.</summary>
    internal sealed record CardPresets(
        IReadOnlyList<(string Id, string Name)> Items, Func<string> Current, Func<string, string> Apply,
        Func<string>? Init = null);

    // Small tertiary caption / mono readout helpers.
    private static TextBlock Caps(string t, double fs = 9) => new() { Text = NotaText.Label(t), FontSize = fs, FontWeight = FontWeight.Medium, Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center };
    private static TextBlock Mono(string t, double w) { var tb = new TextBlock { Text = t, FontSize = 9, Foreground = TextSecondary, Width = w, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; tb.BindResource(TextBlock.FontFamilyProperty, "Font.Measure"); return tb; }

    private Border BuildCardShell(ShellSpec s, Control body)
    {
        int di = s.DeviceIndex;
        var extra = s.Utility ? new CardExtra() : Extra(s.Kind, di);

        // ---- header (24), in fixed slots: name · preset · badges · power. The preset picker
        // follows the name (trimmed if it is long); the badges sit right-aligned before the
        // power slot on the right; the power slot is reserved (empty) on a card that can't be bypassed. A/B, move and delete live in
        // the header's context menu (with the presets again); the whole header drags the card
        // to a new slot; Delete removes the selected card.
        var name = new TextBlock
        {
            // A compact card drops the family prefix ("Nota Arp" → "Arp") to leave room for the presets.
            Text = s.Compact && s.Name.StartsWith("Nota ", StringComparison.Ordinal) ? s.Name[5..] : s.Name, FontSize = NotaType.DeviceName, FontWeight = FontWeight.SemiBold, Foreground = TextPrimary,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        };

        var badges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = s.Compact ? 6 : 8, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

        // Type tag (label size, ink 3, sentence case). An instrument that reports its voices
        // shows them here, live, as the tag's value — e.g. "Synth · 3/16".
        string type = NotaText.Label(s.Subtitle ?? "");
        var badge = new TextBlock
        {
            Text = type, FontFamily = NotaFonts.ValuesFamily, FontSize = NotaType.Caption,
            Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center,
        };
        if (s.IsInstrument && (CurrentTrack?.ActiveVoiceCount ?? -1) >= 0)
        {
            _deviceLiveRefreshers.Add(() =>
            {
                int v = CurrentTrack?.ActiveVoiceCount ?? 0;
                string voices = s.VoiceLabel?.Invoke(v)
                    ?? ((CurrentDevices?.GetPluginParameter(-1, IndexOfId("mono")) ?? 0f) > 0.5f ? Loc.T("device_chain.shell.mono") : $"{Math.Max(0, v)}/16");
                badge.Text = type.Length > 0 ? $"{type} · {voices}" : voices;
            });
        }
        if ((badge.Text.Length > 0 || s.IsInstrument) && !s.Compact) badges.Children.Add(badge);
        if (s.HeaderExtra is { } headerExtra) badges.Children.Add(headerExtra);

        // The power slot: the bypass switch, or the same width left empty.
        var power = new Border { Width = SwitchTrack.W, VerticalAlignment = VerticalAlignment.Center };

        if (s.Bypassable)
        {
            var bypass = new SwitchTrack { IsOn = !s.Bypassed, Cursor = new Cursor(StandardCursorType.Hand) };
            ToolTip.SetTip(bypass, s.IsInstrument
                ? (s.Bypassed ? Loc.T("device_chain.shell.off_click_to_turn_the") : Loc.T("device_chain.shell.on_click_to_turn_the"))
                : (s.Bypassed ? Loc.T("device_chain.bypassed_click_to_enable") : Loc.T("device_chain.active_click_to_bypass")));
            bypass.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(bypass).Properties.IsLeftButtonPressed) return;
                e.Handled = true;   // not a drag, not a selection click
                if (CurrentDevices is not { } d) return;
                if (s.Kind == ChainKind.Midi) d.SetMidiEffectBypassed(di, !s.Bypassed);
                else d.SetAudioEffectBypassed(s.IsInstrument ? -1 : di, !s.Bypassed);   // -1: the instrument (#148)
                Rebuild(); Changed?.Invoke();
            };
            power.Child = bypass;
        }

        var right = new Grid { ColumnSpacing = 8 };
        right.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        right.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        right.Children.Add(badges);
        Grid.SetColumn(power, 1); right.Children.Add(power);
        // The Remove control (#110) after the power slot; on the instrument it takes the track.
        if (!s.Utility && s.CanDelete)
        {
            right.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            var remove = RemoveButton(s.IsInstrument ? Loc.T("device_chain.remove_track") : Loc.T("device_chain.remove_device"), () => RemoveDeviceAt(s.Kind, di));
            remove.Margin = new Thickness(-4, 0, -6, 0);   // tucked against the card's right inset
            Grid.SetColumn(remove, 2); right.Children.Add(remove);
        }
        var headerGrid = new Grid { ColumnSpacing = s.Compact ? 8 : 16 };   // a mini card spends its gaps on the name
        // A compact card can't fit a long name, the preset picker and the right-hand controls at
        // their full widths: there the right side (S / L, power, Remove) takes what it needs and
        // the name trims instead of the switches clipping.
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(s.Compact ? GridLength.Star : GridLength.Auto));
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(s.Compact ? GridLength.Auto : GridLength.Star));
        name.MaxWidth = 220;   // a mini card's preset is a small key (#540): the name takes the room left
        headerGrid.Children.Add(name);
        Grid.SetColumn(right, 2); headerGrid.Children.Add(right);
        var headerBar = new Border
        {
            Height = DeviceCardKit.HeaderH, Background = ShellHdr,
            Padding = new Thickness(DeviceCardKit.CardPad + 4, 0, DeviceCardKit.CardPad + 4, 0), Child = headerGrid,
            Cursor = s.CanMove && SelectableKind(s.Kind) ? new Cursor(StandardCursorType.SizeAll) : null,
        };
        if (!s.Utility) ToolTip.SetTip(headerBar, s.CanMove ? Loc.T("device_chain.shell.drag_to_reorder_double_click")
            : s.IsInstrument ? Loc.T("device_chain.shell.click_to_select_double_click") : Loc.T("device_chain.shell.double_click_to_fold_right"));

        // Factory presets for this device (or the card's own list), and applying one in place.
        List<(string Id, string Name)> presets;
        Func<string, string> applyById;   // each returns a warning, "" when it applied
        Func<string>? resetToInit = null;   // Init isn't a preset, it's every default (#57); an own list opts in (#165)
        if (s.Presets is { } own)
        {
            presets = own.Items.ToList();
            // What the device holds now wins over what this card last applied: a kit loaded
            // from the browser, or a project reopened, still names its kit.
            string now = own.Current();
            if (now.Length > 0 && presets.FindIndex(p => p.Id == now) is var ni and >= 0) { extra.PresetId = now; extra.Preset = presets[ni].Name; }
            // An own list (a kit, a program) isn't a parameter change the mix undo can hold, so
            // its pick retags the device directly: the name and the mark follow the pick.
            var ownSurface = SurfaceOf(s.Kind);
            applyById = id =>
            {
                string warn = own.Apply(id);
                if (warn.Length > 0) StatusMessage?.Invoke(warn);
                else CurrentDevices?.SetPresetTag((Nota.Engine.PresetSurfaceKind)ownSurface, di, "own:" + id, presets.FirstOrDefault(p => p.Id == id).Name ?? "");
                Changed?.Invoke();
                return warn;
            };
            if (own.Init is { } init)
                resetToInit = () =>
                {
                    string warn = init();
                    if (warn.Length > 0) StatusMessage?.Invoke(warn);
                    else CurrentDevices?.SetPresetTag((Nota.Engine.PresetSurfaceKind)ownSurface, di, "", "");
                    Changed?.Invoke();
                    return warn;
                };
        }
        else
        {
            presets = !s.Utility && (s.PresetKind >= 0 || s.IsInstrument || s.Kind == ChainKind.Midi)
                ? _factory.All().Where(p => p.BuiltinKind == s.PresetKind
                    && (s.Kind == ChainKind.Midi ? p.IsMidiEffect : (p.IsInstrument == s.IsInstrument && !p.IsMidiEffect)))
                    .Select(p => (p.Id, p.DisplayName)).ToList()
                : new List<(string Id, string Name)>();
            applyById = id =>
            {
                if (_tracks.FindById(_trackId) is not { } track || _history is null || _samples is null) return "";
                string warn = _factory.ApplyInPlace(track, _history, _samples, id, di);
                if (warn.Length > 0) StatusMessage?.Invoke(warn);
                return warn;
            };
            // A device whose factory list already starts from its own "Init" preset needs no second one.
            if (presets.Count > 0 && !presets.Any(p => p.Name == "Init"))
                resetToInit = () =>
                {
                    if (_tracks.FindById(_trackId) is not { } track || _history is null || _samples is null) return "";
                    string warn = _factory.ResetInPlace(track, _history, _samples, di, s.Kind == ChainKind.Midi);
                    if (warn.Length > 0) StatusMessage?.Invoke(warn);
                    return warn;
                };
        }
        // A factory list reads the device's own preset tag (specs/048): it follows undo, copies
        // and saved projects, so the card only caches it.
        bool tagged = s.Presets is null && presets.Count > 0;
        var surface = SurfaceOf(s.Kind);
        var taggedTrack = s.Utility ? null : _tracks.FindById(_trackId);
        int tagIx = taggedTrack is not null ? taggedTrack.Devices.GetPresetTag((Nota.Engine.PresetSurfaceKind)surface, di) : -1;
        if (tagged && taggedTrack is not null && tagIx >= 0)
        {
            var tag = taggedTrack.Devices.GetPresetTagInfo(tagIx);
            extra.PresetId = tag?.Id ?? ""; extra.Preset = tag?.Name ?? "";
        }
        // A card with its own list, or a plug-in with none, still names a preset the browser
        // or Save preset… tagged it with (a user preset, a plug-in's preset file).
        bool ownTagged = !tagged && taggedTrack is not null && tagIx > 0;
        if (ownTagged && taggedTrack!.Devices.GetPresetTagInfo(tagIx) is { } ot)
        {
            int oi = ot.Id.StartsWith("own:", StringComparison.Ordinal) ? presets.FindIndex(p => "own:" + p.Id == ot.Id) : -1;
            bool known = presets.FindIndex(p => p.Id == extra.PresetId) >= 0;   // the device's own word wins
            if (oi >= 0) { if (!known) { extra.PresetId = presets[oi].Id; extra.Preset = presets[oi].Name; } }
            // A preset from outside the list (the browser, Save preset…) is newer than the list's
            // pick: any later pick from the list retags the device as "own:".
            else if (!ot.Id.StartsWith("own:", StringComparison.Ordinal)) { extra.PresetId = ot.Id; extra.Preset = ot.Name; }
        }
        int curPreset = presets.FindIndex(p => p.Id == extra.PresetId);
        // A factory list's own "Init" entry stands for no tag.
        if (tagged && curPreset < 0 && extra.PresetId.Length == 0) curPreset = presets.FindIndex(p => p.Name == "Init");
        bool atInit = curPreset < 0 && string.IsNullOrEmpty(extra.Preset);
        void ApplyPreset(int i)
        {
            var p = presets[i];
            // The list's own "Init" entry is Init: no tag, no mark.
            bool isInit = p.Name == "Init";
            string warn = tagged ? PresetStep(s.Kind, di, () => applyById(p.Id), isInit ? "" : p.Id, isInit ? "" : p.Name) : applyById(p.Id);
            if (warn.Length == 0) { extra.PresetId = p.Id; extra.Preset = p.Name; }
            Rebuild();
        }
        void ApplyInit()
        {
            string warn = tagged ? PresetStep(s.Kind, di, resetToInit!, "", "") : resetToInit!();
            if (warn.Length == 0) { extra.PresetId = ""; extra.Preset = ""; }
            Rebuild();
        }
        void StepPreset(int dir)
        {
            int n = presets.Count; if (n == 0) return;
            if (curPreset < 0) { ApplyPreset(dir > 0 ? 0 : n - 1); return; }   // from Init (or a preset not in the list)
            int next = curPreset + dir;
            // ‹ › walk Init → the presets → back to Init when there is an Init entry, else wrap.
            if (resetToInit != null && (next < 0 || next >= n)) ApplyInit();
            else ApplyPreset((next % n + n) % n);
        }
        // A compact (mini) card keeps the same list and current preset behind a small key (#540):
        // the preset belongs to the device, not to the card size.
        // The picker has its own slot after the name: the badges' live voice count changes width
        // (Consort's "Duo 1/2" → "Poly 12/16") without moving it.
        Control? picker = null;
        if ((presets.Count > 0 || ownTagged) && !s.Placeholder && s.Compact)
        {
            // A mini card has no room for the field beside its name: a small key opens the list (#540).
            picker = PresetKey(presets.Select(p => p.Name).ToList(), curPreset, extra.Preset, ApplyPreset, StepPreset,
                init: resetToInit != null ? ApplyInit : null,
                modified: tagged || ownTagged ? Throttled(() => CurrentDevices?.IsPresetModified((Nota.Engine.PresetSurfaceKind)surface, di) == 1) : null,
                addLive: _deviceLiveRefreshers.Add);
            badges.Children.Insert(0, picker);
        }
        else if ((presets.Count > 0 || ownTagged) && !s.Placeholder)
        {
            picker = PresetPicker(presets.Select(p => p.Name).ToList(), curPreset, extra.Preset, ApplyPreset, StepPreset,
                // A step smaller than the window's picker, so it sits inside the header with an inset (#531).
                nameWidth: s.Compact ? 70 : 120, height: 18, fontSize: NotaType.Caption, init: resetToInit != null ? ApplyInit : null,
                modified: tagged || ownTagged ? Throttled(() => CurrentDevices?.IsPresetModified((Nota.Engine.PresetSurfaceKind)surface, di) == 1) : null,
                addLive: _deviceLiveRefreshers.Add);
            Grid.SetColumn(picker, 1); headerGrid.Children.Add(picker);
        }

        void Move(int to) { if (CurrentDevices is not { } d) return; if (s.Kind == ChainKind.Midi) d.MoveMidiEffect(di, to); else d.MoveAudioEffect(di, to); ExtrasMoved(s.Kind, di, to); Rebuild(); Changed?.Invoke(); }

        // What the header used to carry, now in its context menu.
        void HeaderMenu(MenuFlyout flyout)
        {
            if (presets.Count > 0)
            {
                var menu = new MenuItem { Header = Loc.F("device_chain.shell.preset", string.IsNullOrEmpty(extra.Preset) ? Loc.T("device_chain.shell.init") : extra.Preset), Icon = MenuKit.Icon(GlyphKind.List) };
                var prev = new MenuItem { Header = Loc.T("device_chain.shell.previous_preset"), Icon = MenuKit.Icon(GlyphKind.ChevronLeft) }; prev.Click += (_, _) => StepPreset(-1);
                var next = new MenuItem { Header = Loc.T("device_chain.shell.next_preset"), Icon = MenuKit.Icon(GlyphKind.ChevronRight) }; next.Click += (_, _) => StepPreset(+1);
                menu.Items.Add(prev); menu.Items.Add(next); menu.Items.Add(new Separator());
                if (resetToInit != null)
                {
                    var init = new MenuItem { Header = Loc.T("device_chain.shell.init"), ToggleType = MenuItemToggleType.Radio, IsChecked = atInit };
                    init.Click += (_, _) => ApplyInit();
                    menu.Items.Add(init); menu.Items.Add(new Separator());
                }
                for (int i = 0; i < presets.Count; i++)
                {
                    int iv = i;
                    var mi = new MenuItem { Header = presets[i].Name, ToggleType = MenuItemToggleType.Radio, IsChecked = i == curPreset };
                    mi.Click += (_, _) => ApplyPreset(iv);
                    menu.Items.Add(mi);
                }
                flyout.Items.Add(menu);
            }
            // A / B compare of two full-parameter snapshots.
            float[] Capture() => CaptureParams(s.Kind, di);
            if (extra.A == null) { extra.A = Capture(); extra.B = (float[])extra.A.Clone(); extra.Active = 0; }
            var ab = new MenuItem { Header = Loc.F("device_chain.shell.compare", extra.Active == 0 ? "A" : "B"), Icon = MenuKit.Icon(GlyphKind.Compare) };
            void Switch(int slot)
            {
                if (slot == extra.Active) return;
                if (extra.Active == 0) extra.A = Capture(); else extra.B = Capture();
                extra.Active = slot;
                ApplyParams(s.Kind, di, slot == 0 ? extra.A! : extra.B!);
                Rebuild();
            }
            var toA = new MenuItem { Header = "A", ToggleType = MenuItemToggleType.Radio, IsChecked = extra.Active == 0 }; toA.Click += (_, _) => Switch(0);
            var toB = new MenuItem { Header = "B", ToggleType = MenuItemToggleType.Radio, IsChecked = extra.Active == 1 }; toB.Click += (_, _) => Switch(1);
            var copy = new MenuItem { Header = extra.Active == 0 ? Loc.T("device_chain.shell.copy_a_to_b") : Loc.T("device_chain.shell.copy_b_to_a"), Icon = MenuKit.Icon(GlyphKind.Copy) };
            copy.Click += (_, _) => { var c = Capture(); if (extra.Active == 0) extra.B = (float[])c.Clone(); else extra.A = (float[])c.Clone(); };
            ab.Items.Add(toA); ab.Items.Add(toB); ab.Items.Add(new Separator()); ab.Items.Add(copy);
            flyout.Items.Add(ab);
            if (s.CanMove)
            {
                var left = new MenuItem { Header = Loc.T("device_chain.shell.move_left"), IsEnabled = di > 0, Icon = MenuKit.Icon(GlyphKind.StepLeft) }; left.Click += (_, _) => Move(di - 1);
                var rightMi = new MenuItem { Header = Loc.T("device_chain.shell.move_right"), IsEnabled = di < s.Count - 1, Icon = MenuKit.Icon(GlyphKind.StepRight) }; rightMi.Click += (_, _) => Move(di + 1);
                flyout.Items.Add(left); flyout.Items.Add(rightMi);
            }
            if (MainWindow.ScriptingOn && s.Kind == ChainKind.Effect && _tracks.FindById(_trackId)?.Devices.GetAudioEffectBuiltinKind(di) == CustomDevices.CustomDeviceBody.Kind)
            {
                var script = new MenuItem { Header = Loc.T("custom.card.edit_script"), Icon = MenuKit.Icon(GlyphKind.Edit) };
                script.Click += (_, _) => CustomDevices.CustomDeviceBody.Open(_tracks, App.Services?.GetService(typeof(Nota.Engine.CustomDevices)) as Nota.Engine.CustomDevices, _trackId, di, headerBar, () => { Rebuild(); Changed?.Invoke(); });
                flyout.Items.Add(script);
            }
            // This device's page in the user manual (a plug-in gets the plug-ins page).
            var docs = new MenuItem { Header = Loc.T("common.documentation") };
            docs.Click += (_, _) =>
            {
                int kind = s.Kind switch
                {
                    ChainKind.Instrument => CurrentDevices?.InstrumentKind ?? 0,
                    ChainKind.Midi => CurrentDevices?.GetMidiEffectKind(di) ?? 0,
                    _ => CurrentDevices?.GetAudioEffectBuiltinKind(di) ?? 0,
                };
                NotaDocs.Open(headerBar, NotaDocs.DevicePage(s.Kind, kind));
            };
            flyout.Items.Add(docs);
            var fold = new MenuItem { Header = Loc.T("device_chain.shell.fold") };   // the header's double-click, findable
            fold.Click += (_, _) => SetFolded(s.Kind, di, true);
            flyout.Items.Add(fold);
            flyout.Items.Add(new Separator());
        }

        // Click selects the device (accent ring + keyboard target); right-click opens the menu.
        if (!s.Utility) headerBar.PointerPressed += (_, e) =>
        {
            var pt = e.GetCurrentPoint(headerBar).Properties;
            if (pt.IsRightButtonPressed) { ShowDeviceContextMenu(headerBar, s.Kind, di, HeaderMenu); return; }
            if (!pt.IsLeftButtonPressed) return;
            // A double-click on the header itself (not its picker, switch or accessories) folds
            // the card into a strip (specs/022). ClickCount, not DoubleTapped: the first click
            // selects and rebuilds the row, so the second lands on a new header.
            if (e.ClickCount == 2 && !s.Xl && !Within(e.Source, picker) && !Within(e.Source, power) && !Within(e.Source, s.HeaderExtra))
            { e.Handled = true; SetFolded(s.Kind, di, true); return; }
            SelectDevice(s.Kind, di, e.KeyModifiers);   // Shift: a range, ⌘/Ctrl: toggle (specs/044)
        };

        DockPanel.SetDock(headerBar, Dock.Top);
        var bodyHost = new Border { Child = body };
        var root = new DockPanel { LastChildFill = true, Children = { headerBar, bodyHost } };
        bool sel = !s.Utility && IsSelected(s.Kind, di);
        // Selection is drawn as a focus ring outside the card, with a small gap (not by
        // thickening the card's own edge border, nor as an inset overlay): drawn on or inside
        // the edge it crowds the header — the title and the preset picker read as touching it.
        // The ring hangs outside the clipped shell; the chain row's margin and spacing leave it room.
        const double RingGap = 3;
        var selRing = new Border
        {
            BorderBrush = Brass, BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(NotaRadius.CardValue + RingGap), Margin = new Thickness(-RingGap),
            IsHitTestVisible = false, IsVisible = sel,
        };
        if (!s.Utility) _selRings.Add(selRing);
        // The outline and top edge are a box shadow (Shadow.Card), so the shell is not
        // clipped: the body clips itself, inside the rounded card.
        var shell = new Border
        {
            Background = ShellBg, CornerRadius = NotaRadius.Card,
            Child = new Border { CornerRadius = NotaRadius.Card, ClipToBounds = true, Child = root },
        };
        shell.BindResource(Border.BoxShadowProperty, "Shadow.Card");
        var card = new Border
        {
            Width = s.Width, Height = s.Height,
            Child = new Panel { Children = { shell, selRing } },
        };
        ValueEntry.SetScope(card, true);   // Tab in a value box walks this card's parameters
        NotaTextSize.SetFixed(card, true);   // a fixed layout (700 × 260; the XL panel keeps the body's own sizes): its text keeps its size
        // Bypassed: the body takes the inactive look but stays playable (no opacity for state).
        if (s.Bypassed) card.AttachedToVisualTree += (_, _) => Inactive.Set(bodyHost, true, interactive: true);
        // The whole header drags the card to a new slot within its domain (audio FX / MIDI FX).
        if (!s.Xl && (s.CanMove || s.IsInstrument) && SelectableKind(s.Kind)) HookDeviceDrag(headerBar, card, s.Kind, di);   // the instrument drags onto other tracks only
        return card;
    }

    private int IndexOfId(string id)
    { if (CurrentDevices is not { } d) return -1; int n = d.GetPluginParameterCount(-1); for (int i = 0; i < n; i++) if (d.GetPluginParameterId(-1, i) == id) return i; return -1; }

}
