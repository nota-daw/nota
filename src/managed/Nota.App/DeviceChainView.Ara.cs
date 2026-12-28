// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — ARA2 (specs/155): the third size of a plug-in that has its track's audio
// clips. Its own editor opens inside the card, which stays 260 high and only gets wider. One that
// needs more height opens in the panel above the chain, where built-in devices open in XL. Which
// of the two is read off the size the editor takes. It can also move to its own window.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

public sealed partial class DeviceChainView
{
    private AraDeck? _ara;
    internal AraDeck Ara => _ara ??= new(this);

    /// <summary>The ARA2 size: which device is in it, where its editor is, and the cards around it.</summary>
    internal sealed class AraDeck(DeviceChainView o)
    {
        /// <summary>What a card offers an editor: the card's height less its header and insets, and the
        /// width it opens at. One that takes less makes the card narrower, down to its header.</summary>
        public static readonly Size Room = new(886, CardH - HeaderH - 2 * NotaSpace.DeviceInset - 2);
        private const double MinWidth = 420;

        private static bool s_ownWindowOnly;   // a plug-in can't be shown inside Nota's window on this system

        private int _index = -1;            // the shown track's device in ARA2, or -1
        private bool _panel;                // ... with its editor in the panel
        private PluginEditorSlot? _slot;    // the open editor; it outlives the cards built around it
        private (int Track, long Device) _key;
        private Border? _holder;            // the frame the slot is in now
        private bool _settled;              // whether it fits the card is known
        private int _clipTrack = -1, _clipIndex = -1;

        /// <summary>The editor open in the card or the panel, for tests.</summary>
        public PluginEditorSlot? Slot => _slot;

        /// <summary>The clip picked in the arrangement: the plug-in that has it shows it.</summary>
        public void FollowClip(int trackId, int clipIndex)
        {
            (_clipTrack, _clipIndex) = (trackId, clipIndex);
            if (o._tracks.FindById(trackId) is { } track && track.AraDeviceIndex >= 0) track.ShowAraClip(clipIndex);
        }

        /// <summary>Opens a plug-in in ARA2 once it has loaded, if it gets the track's clips. False for
        /// any other device.</summary>
        public bool Open(int trackId, int deviceIndex)
        {
            if (deviceIndex < 0 || o._tracks.FindById(trackId) is not { } track || !track.GetAraInfo(deviceIndex).Capable
                || !track.TryGetSnapshot(out var info) || info.Kind != TrackKind.Audio) return false;
            for (int i = 0; i < deviceIndex; i++)
                if (track.GetAraInfo(i).Capable) return false;   // the first one has the clips
            var state = o.ExtraFor(trackId, ChainKind.Effect, deviceIndex).Plugin;
            (state.Ara, state.AraTall) = (true, false);
            if (trackId == o._trackId) o.Rebuild();
            return true;
        }

        /// <summary>Closes the editor in the card or the panel: before the window or the project closes.</summary>
        public void CloseEditor()
        {
            if (_holder != null) _holder.Child = null;
            _holder = null;
            _slot?.Close();
            _slot = null;
            _key = default;
        }

        /// <summary>The shown track's device in ARA2, or -1.</summary>
        public int Index => _index;
        /// <summary>Its editor is in the panel above the chain.</summary>
        public bool InPanel => _panel;

        // What the panel above the chain holds, and which card is in ARA2. The panel goes to whichever
        // asked last.
        public void ResolvePanel()
        {
            bool had = _panel;
            var hadKey = _key;
            Resolve();
            o._xlIndex = o.ResolveXl();
            if (!_panel || o._xlIndex < 0 || o.CurrentDevices is not { } d) return;
            if (had && hadKey == _key)
            {
                o.Extra(ChainKind.Effect, _index).Plugin.Ara = false;
                Resolve();
            }
            else
            {
                DeviceView.SetSize(d, o._xlIndex, CardSize.L);
                o._xlIndex = -1;
            }
        }

        private void Resolve()
        {
            if (_holder != null) _holder.Child = null;
            _holder = null;
            _panel = false;
            _index = o.CurrentTrack is { AraDeviceIndex: >= 0 and var i } track && !track.Devices.IsDeviceFolded(i)
                && o.Extra(ChainKind.Effect, i).Plugin.Ara ? i : -1;
            var key = _index >= 0 ? (o._trackId, o.CurrentDevices!.GetAudioEffectId(_index)) : default;
            if (_slot != null && (_index < 0 || key != _key || !_slot.IsOpen && o.CurrentDevices!.IsPluginEditorOpen(_index)))
                CloseEditor();
            if (_index < 0) return;
            _key = key;
            if (_slot != null) _slot.DeviceIndex = _index;
            _panel = !InOwnWindow && o.Extra(ChainKind.Effect, _index).Plugin.AraTall;
        }

        private bool InOwnWindow => _slot is null && o.CurrentDevices?.IsPluginEditorOpen(_index) == true;

        // The editor's frame, with the editor moved into it. Only one exists at a time.
        private Border Frame(bool panel)
        {
            if (_slot is null)
            {
                var slot = _slot = new PluginEditorSlot(o.CurrentDevices!, _index, Room);
                _settled = panel;
                slot.EditorResized += () => { if (slot == _slot) Resized(slot); };
                slot.Lost += () => { if (slot == _slot) Lost(); };
                slot.Failed += everywhere =>
                {
                    s_ownWindowOnly |= everywhere;
                    if (slot != _slot) return;
                    o.Extra(ChainKind.Effect, _index).Plugin.AraOwnWindow = true;
                    OpenWindow(_index);
                };
                FollowClip(_clipTrack, _clipIndex);
            }
            _slot.Fills = panel;
            return _holder = new Border { Background = NotaPalette.BgSunken, CornerRadius = NotaRadius.Field, ClipToBounds = true, Child = _slot };
        }

        private void Resized(PluginEditorSlot slot)
        {
            if (_panel || _index < 0) return;
            var state = o.Extra(ChainKind.Effect, _index).Plugin;
            // Whether it fits is settled when it opens; one that grows later scrolls where it is.
            if (!state.AraTall && !_settled && slot.EditorSize.Height > Room.Height + 0.5) state.AraTall = true;
            _settled = true;
            Dispatcher.UIThread.Post(o.Rebuild);
        }

        // Closed, or moved to its own window, from another view or a script.
        private void Lost()
        {
            if (_index >= 0 && o.CurrentDevices?.IsPluginEditorOpen(_index) != true) o.Extra(ChainKind.Effect, _index).Plugin.Ara = false;
            CloseEditor();
            o.Rebuild();
        }

        // ---- header -------------------------------------------------------------

        public Control Sizes(DeviceCardContext ctx, int index)
        {
            var state = o.Extra(ChainKind.Effect, index).Plugin;
            var size = Segments(["S", "L", "ARA2"], () => state.Ara ? 2 : state.Mini ? 0 : 1, i =>
            {
                if (i == 2) Pick(index);
                else { state.Ara = false; state.Mini = i == 0; }
                ctx.RequestRebuild();
            }, out _, padX: 3, minSegWidth: 16, fontSize: 8);
            ToolTip.SetTip(size, Loc.T("device.ara.card_size"));
            return size;
        }

        private void Pick(int index)
        {
            if (o.CurrentDevices is not { } d) return;
            var state = o.Extra(ChainKind.Effect, index).Plugin;
            if (state.Ara && _slot != null) return;
            if (s_ownWindowOnly || state.AraOwnWindow) { OpenWindow(index); return; }
            if (d.IsPluginEditorOpen(index)) d.ClosePluginEditor(index);
            (state.Ara, state.AraTall) = (true, false);
        }

        public Control WindowKey(int index) =>
            IconKey(GlyphKind.PopOut, index == _index && InOwnWindow ? Loc.T("device.window.show_window") : Loc.T("device.window.open_in_window"),
                () => OpenWindow(index));

        private void OpenWindow(int index)
        {
            if (o.CurrentDevices is not { } d) return;
            CloseEditor();
            try { d.OpenPluginEditor(index); }
            catch (EngineException e) { o.StatusMessage?.Invoke(Loc.F("device.plugin.couldnt_open_the_window_n", d.GetAudioEffectName(index), e.Message)); }
            o.Extra(ChainKind.Effect, index).Plugin.Ara = d.IsPluginEditorOpen(index);
            o.Rebuild();
        }

        // Which clip the editor shows, and how many the plug-in has or still analyses.
        private IEnumerable<Control> Status(DeviceCardContext ctx, int index)
        {
            TextBlock Line(IBrush ink) => new()
            {
                FontSize = NotaType.Caption, Foreground = ink, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 180,
            };
            var clip = Line(TextSecondary);
            var count = Line(TextTertiary);
            var track = o.CurrentTrack;
            void Sync()
            {
                if (track is not { IsAvailable: true }) return;
                var info = track.GetAraInfo(index);
                string name = _clipTrack == track.Id && track.Clips.TryGetSnapshot(_clipIndex, out _) ? track.Clips.GetName(_clipIndex) : "";
                if (name.Length == 0 && _clipTrack == track.Id && _clipIndex >= 0) name = track.Name; // as the arrangement does
                string text = info.Analysing > 0 ? Loc.F("device.ara.clips_ready", info.Clips - info.Analysing, info.Clips) : Loc.Plural("device.ara.n_clips", info.Clips);
                if (name.Length > 0 && track.GetAraClipInfo(_clipIndex) is { Plays: true, State: AraClipState.Unreadable }) name = Loc.F("device.ara.unreadable", name);
                if (clip.Text != name) { clip.Text = name; ToolTip.SetTip(clip, name.Length > 0 ? name : null); }
                if (count.Text != text) count.Text = text;
            }
            Sync();
            ctx.AddDeviceRefresher(Sync);
            return [clip, count];
        }

        // ---- the card, the panel, and the card while the editor is elsewhere ------

        public Control Card(int index, int count, string name, bool bypassed)
        {
            var ctx = o.NewCardContext();
            var keys = HeaderKeys(Sizes(ctx, index), WindowKey(index));
            if (InOwnWindow || _panel) return Elsewhere(ctx, index, count, name, bypassed, keys);

            var header = (StackPanel)keys;
            foreach (var line in Status(ctx, index)) header.Children.Add(line);
            var frame = Frame(panel: false);
            double inset = 2 * NotaSpace.DeviceInset + 2;
            double width = _slot!.EditorSize.Width > 0 ? Math.Max(_slot.EditorSize.Width + inset, MinWidth) : Room.Width + inset;
            return o.BuildCardShell(Spec(index, count, name, bypassed, header) with { Width = width },
                new Border { Padding = new Thickness(NotaSpace.DeviceInset), Child = frame });
        }

        public Control Panel(int index, int count)
        {
            if (o.CurrentDevices is not { } d) return new Border();
            var ctx = o.NewCardContext();
            void Close() { o.Extra(ChainKind.Effect, index).Plugin.Ara = false; o.Rebuild(); }
            var header = (StackPanel)HeaderKeys(Sizes(ctx, index), WindowKey(index));
            header.Children.Add(IconKey(GlyphKind.Shrink, Loc.T("device.ara.close_the_panel"), Close));
            int at = 0;
            foreach (var line in Status(ctx, index)) header.Children.Insert(at++, line);
            var spec = Spec(index, count, d.GetAudioEffectName(index), d.IsAudioEffectBypassed(index), header)
                with { CanDelete = false, Width = double.NaN, Height = double.NaN, Xl = true };
            var card = o.BuildCardShell(spec, new Border { Padding = new Thickness(NotaSpace.DeviceInset), Child = Frame(panel: true) });
            EditorPlaces.CloseOnCancel(card, Close);
            return card;
        }

        private Control Elsewhere(DeviceCardContext ctx, int index, int count, string name, bool bypassed, Control keys)
        {
            bool window = !_panel;
            var body = EditorPlaces.ElsewhereBody(window ? Loc.T("device.window.open_in_its_own_window") : Loc.T("device.ara.open_above"), null, e =>
            {
                if (window) { OpenWindow(index); return; }
                o.SelectDevice(ChainKind.Effect, index, e.KeyModifiers);
                o._xlHost.BringIntoView();
            });
            if (window)
            {
                // Its close button only hides the window: the editor then comes back to the card.
                long next = 0;
                var devices = o.CurrentDevices;
                ctx.AddDeviceRefresher(() =>
                {
                    long now = Environment.TickCount64;
                    if (now < next) return;
                    next = now + 250;
                    if (devices?.IsPluginEditorOpen(index) != false) return;
                    var state = o.Extra(ChainKind.Effect, index).Plugin;
                    (state.Ara, state.AraTall) = (!s_ownWindowOnly && !state.AraOwnWindow, false);
                    ctx.RequestRebuild();
                });
            }
            return o.BuildCardShell(Spec(index, count, name, bypassed, keys) with { Width = CardLayout.MiniWidth, Compact = true, Placeholder = true },
                new Border { Padding = new Thickness(NotaSpace.DeviceInset), Child = body });
        }

        private ShellSpec Spec(int index, int count, string name, bool bypassed, Control header) => new(
            Name: name, Subtitle: PluginInfo.Of(o.CurrentTrack, index).Format, DeviceIndex: index, Count: count, Bypassed: bypassed, Bypassable: true,
            CanMove: true, CanDelete: true, PresetKind: -1, IsInstrument: false, Width: double.NaN, Kind: ChainKind.Effect, HeaderExtra: header);
    }
}
