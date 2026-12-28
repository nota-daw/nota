// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Track freeze (M7). The header Freeze button bounces the selected track's pre-fader
// chain (instrument + MIDI FX + devices) into an audio buffer that plays in place of
// the live chain — the mixer strip stays live. Right-click offers Flatten, which
// replaces the track with a plain audio clip of the frozen sound. Frozen state shows
// as an ice tint + snowflake on the arrangement header and a dimmed device chain.
// The arrangement track context menu exposes the same commands (plus Live Freeze).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Nota.Application;
using Nota.Infrastructure;
using Nota.Application.Localization;

namespace Nota.App;

public partial class MainWindow
{
    private readonly TrackFreezer _freezer = new();
    private int _freezeTrackId = -1;
    private bool _freezeMenuBuilt;
    private MenuItem? _flattenItem;

    // Instrument + audio tracks can be frozen; returns, groups and the master can't.
    private bool IsFreezable(int trackId)
    {
        if (trackId <= 0 || trackId == Engine.Tracks.Master.Id) return false;
        return Engine.Tracks.FindById(trackId) is { } track
            && track.TryGetSnapshot(out var ti)
            && ti.Kind != Nota.Engine.TrackKind.Return
            && ti.Kind != Nota.Engine.TrackKind.Group;
    }

    // Reflect the current track's freeze state onto the header button (called from ShowDevices).
    private void UpdateFreezeButton(int trackId)
    {
        _freezeTrackId = trackId;
        if (FreezeBtn is null) return;
        // A live-freeze source/frozen track owns the header cluster (Edit/Done); the plain
        // in-place Freeze button steps aside so the two features never overlap on one track.
        bool linked = LinkForSource(trackId) is not null || LinkForFrozen(trackId) is not null;
        bool freezable = IsFreezable(trackId) && !linked;
        FreezeBtn.IsVisible = freezable;
        FreezeBtn.IsEnabled = Engine.Tracks.FindById(trackId) is not { IsOff: true, IsFrozen: false };
        UpdateLiveFreezeButtons(trackId);
        EnsureLiveFreezeMenu();
        if (!freezable) return;

        bool frozen = Engine.Tracks.FindById(trackId)?.IsFrozen ?? false;
        FreezeLabel.Text = frozen ? Loc.T("main.freeze.frozen") : Loc.T("common.freeze");
        PaintHeaderKey(FreezeIcon, FreezeLabel, FreezeBtn.IsEnabled);
        if (frozen) FreezeIcon.Foreground = FreezeLabel.Foreground = IceBrush;
        EnsureFreezeMenu();
    }

    private static void PaintHeaderKey(Glyph icon, TextBlock label, bool enabled)
        => icon.Foreground = label.Foreground = enabled ? NotaPalette.TextSecondary : NotaPalette.TextDisabled;

    // Dim the device chain while frozen — its instrument/devices are inactive until unfreeze.
    private void ApplyFrozenChainDim(int trackId)
    {
        if (_deviceChain is null) return;
        // Dim when in-place frozen, or when this is a sleeping live-freeze source (press Edit
        // to wake it). An open edit session leaves the chain fully interactive.
        bool inPlace = IsFreezable(trackId) && (Engine.Tracks.FindById(trackId)?.IsFrozen ?? false);
        bool sleeping = LinkForSource(trackId) is { State: LinkState.Frozen };
        bool off = Engine.Tracks.FindById(trackId)?.IsOff == true;   // specs/153: seen and kept, never edited
        bool dim = inPlace || sleeping || off;
        // Undim only what this dimmed: a pass over a chain that was never dimmed would wipe
        // the off look its own cards keep (a bypassed device, an oscillator switched off).
        if (!dim && !_chainDimmed) return;
        _chainDimmed = dim;
        Inactive.Set(_deviceChain, dim);
        // The undim pass also lifts the off looks the cards keep for themselves; rebuilding
        // the cards gives each its own state back.
        if (!dim) _deviceChain.Refresh();
        // New cards have no content of their own until they are laid out: dim that too.
        else Avalonia.Threading.Dispatcher.UIThread.Post(
            KeepChainDim, Avalonia.Threading.DispatcherPriority.Loaded);
    }
    private bool _chainDimmed;

    private void KeepChainDim()
    {
        if (_chainDimmed && _deviceChain is not null) Inactive.Set(_deviceChain, true);
    }

    private void EnsureFreezeMenu()
    {
        if (_freezeMenuBuilt) return;
        _freezeMenuBuilt = true;
        _flattenItem = MenuKit.Danger(Loc.T("main.freeze.flatten_to_audio_track"), GlyphKind.Flatten,
            () => { if (_freezeTrackId > 0) _ = FlattenTrackAsync(_freezeTrackId); });
        var menu = new ContextMenu();
        menu.Items.Add(_flattenItem);
        // Flatten needs a frozen buffer to bounce, so gate it on the current state.
        menu.Opening += (_, _) =>
        { if (_flattenItem is not null) _flattenItem.IsEnabled = _freezeTrackId > 0 && (Engine.Tracks.FindById(_freezeTrackId)?.IsFrozen ?? false); };
        FreezeBtn.ContextMenu = menu;
    }

    private async void OnFreezeClick(object? sender, RoutedEventArgs e)
    {
        if (_freezeTrackId > 0) await ToggleFreezeAsync(_freezeTrackId);
    }

    private async Task ToggleFreezeAsync(int trackId)
    {
        if (_vm is null || !IsFreezable(trackId)) return;
        if (Engine.Tracks.FindById(trackId)?.IsFrozen ?? false) UnfreezeTrack(trackId);
        else await FreezeTrackAsync(trackId);
    }

    private async Task FreezeTrackAsync(int trackId)
    {
        if (_vm is null) return;
        double endBeats = ProjectEndBeats();
        if (endBeats <= 0.0) { _vm.StatusText = Loc.T("main.nothing_to_freeze_the_arrangement"); return; }

        // Freeze takes over the engine (backend stopped) exactly like an export bounce, so
        // suspend the UI clock and show the modal progress dialog while it renders.
        if (await _ara.BeginRenderAsync(Loc.T("common.freeze")) is not { } render) return;
        using (render)
        try
        {
            bool ok = false;
            await RunBlockingAsync(Loc.T("common.freeze"), Loc.T("main.freeze.freezing_track"), async prog =>
            {
                var frac = new Progress<double>(f => prog.Report(ProgressReport.At(f, Loc.F("main.freeze.freezing_track_n", f * 100))));
                ok = await Task.Run(() => _freezer.Freeze(Engine, trackId, endBeats,
                    _vm.Transport.LoopOn, _vm.Transport.MetronomeOn, frac));
            });
            _vm.StatusText = ok ? Loc.T("main.freeze.track_frozen_its_devices_are") : Loc.T("main.couldnt_freeze_this_track");
        }
        catch (Exception ex) { _vm.StatusText = Loc.F("main.freeze.freeze_failed", ex.Message); }

        AfterFreezeChange();
    }

    private void UnfreezeTrack(int trackId)
    {
        Engine.Tracks.FindById(trackId)?.Unfreeze();
        if (_vm is not null) _vm.StatusText = Loc.T("main.freeze.track_unfrozen");
        AfterFreezeChange();
    }

    // Refresh the header buttons + chain dim for the *shown* track (not necessarily the one
    // acted on), then repaint the arrangement header snowflake / ice tint.
    private void AfterFreezeChange()
    {
        UpdateFreezeButton(_freezeTrackId);
        ApplyFrozenChainDim(_freezeTrackId);
        Timeline.Refresh();
    }

    // --- arrangement track context menu -----------------------------------

    // Freeze entries for a track header's right-click menu, mirroring the header button
    // cluster (spec 034). "Live freeze" is a switch, on for either side of a live-freeze link:
    // switching it on live-freezes the track, switching it off unfreezes the link (wakes the
    // source). While linked, Edit (or Done / Discard mid-session) and Flatten follow; a track
    // frozen in place offers Unfreeze / Flatten instead. Each command first selects its track
    // so the device panel and header buttons follow. The track inspector (specs/060) shows the
    // same entries as buttons.
    private IReadOnlyList<FreezeEntry> TrackFreezeEntries(int trackId)
    {
        var items = new List<FreezeEntry>();
        if ((LinkForSource(trackId) ?? LinkForFrozen(trackId)) is { } link)
        {
            int src = link.SourceId;
            items.Add(new(Loc.T("main.live_freeze"), GlyphKind.ChainLink, () => UnfreezeLink(src), Switch: true));
            if (link.State == LinkState.Editing)
            {
                items.Add(new(Loc.T("main.freeze.done_re_freeze"), GlyphKind.Check,
                    () => { Timeline.Select(trackId, -1); _ = CommitEditSessionAsync(src); }));
                items.Add(new(Loc.T("main.freeze.discard_edits"), GlyphKind.Cross,
                    () => { Timeline.Select(trackId, -1); DiscardEditSession(src); }, Danger: true));
            }
            else
                // Editing changes the source's notes/devices, so land on the source track.
                items.Add(new(Loc.T("main.freeze.edit_source"), GlyphKind.Edit,
                    () => { Timeline.Select(src, -1); BeginEditSession(src); }));
            items.Add(new(Loc.T("main.flatten_remove_source"), GlyphKind.Flatten, () => FlattenLinkAsync(src), Danger: true));
            return items;
        }

        if (!IsFreezable(trackId)) return items;
        // Nothing plays on a track that is off, so there is nothing to freeze (specs/153).
        if (Engine.Tracks.FindById(trackId) is { IsOff: true, IsFrozen: false }) return items;
        if (Engine.Tracks.FindById(trackId)?.IsFrozen ?? false)
        {
            items.Add(new(Loc.T("main.freeze.unfreeze_track"), GlyphKind.Freeze,
                () => { Timeline.Select(trackId, -1); UnfreezeTrack(trackId); }));
            items.Add(new(Loc.T("main.freeze.flatten_to_audio_track"), GlyphKind.Flatten,
                () => { Timeline.Select(trackId, -1); _ = FlattenTrackAsync(trackId); }, Danger: true));
        }
        else
        {
            items.Add(new(Loc.T("main.freeze.freeze_track"), GlyphKind.Freeze,
                () => { Timeline.Select(trackId, -1); _ = FreezeTrackAsync(trackId); }));
            items.Add(new(Loc.T("main.live_freeze"), GlyphKind.ChainLink,
                () => { Timeline.Select(trackId, -1); _ = LiveFreezeAsync(trackId); }, Switch: false));
        }
        return items;
    }

    private IReadOnlyList<Control> BuildTrackFreezeMenu(int trackId)
        => TrackFreezeEntries(trackId).Select(e => (Control)(e.Switch is { } on ? MenuKit.SwitchItem(e.Label, e.Icon, on, e.Run)
                                                            : e.Danger ? MenuKit.Danger(e.Label, e.Icon, e.Run)
                                                            : MenuKit.Item(e.Label, e.Icon, e.Run))).ToList();

    // Freeze entries for the multi-track menu: freeze the live tracks / unfreeze the frozen
    // ones among the selection. Live-freeze pairs are per-track, so they're left to each
    // track's own menu, as are returns and groups (never freezable).
    private IReadOnlyList<Control> BuildTracksFreezeMenu(IReadOnlyList<int> trackIds)
    {
        var items = new List<Control>();
        var plain = trackIds.Where(id => IsFreezable(id) && LinkForSource(id) is null && LinkForFrozen(id) is null).ToList();
        var live = plain.Where(id => Engine.Tracks.FindById(id) is { IsFrozen: false, IsOff: false }).ToList();
        var frozen = plain.Where(id => Engine.Tracks.FindById(id)?.IsFrozen ?? false).ToList();
        if (live.Count > 0)
            items.Add(MenuKit.Item(live.Count == 1 ? Loc.T("main.freeze.freeze_track") : Loc.F("main.freeze.freeze_tracks", live.Count), GlyphKind.Freeze,
                () => _ = FreezeTracksAsync(live)));
        if (frozen.Count > 0)
            items.Add(MenuKit.Item(frozen.Count == 1 ? Loc.T("main.freeze.unfreeze_track") : Loc.F("main.freeze.unfreeze_tracks", frozen.Count), GlyphKind.Freeze,
                () => UnfreezeTracks(frozen)));
        return items;
    }

    // Freeze several tracks behind one progress dialog (each bounce takes over the engine).
    private async Task FreezeTracksAsync(IReadOnlyList<int> trackIds)
    {
        if (_vm is null || trackIds.Count == 0) return;
        double endBeats = ProjectEndBeats();
        if (endBeats <= 0.0) { _vm.StatusText = Loc.T("main.nothing_to_freeze_the_arrangement"); return; }

        if (await _ara.BeginRenderAsync(Loc.T("common.freeze")) is not { } render) return;
        int done = 0;
        using (render)
        try
        {
            await RunBlockingAsync(Loc.T("common.freeze"), Loc.T("main.freeze.freezing_tracks"), async prog =>
            {
                for (int i = 0; i < trackIds.Count; i++)
                {
                    int k = i;
                    var frac = new Progress<double>(f =>
                    {
                        double all = (k + f) / trackIds.Count;
                        prog.Report(ProgressReport.At(all, Loc.F("main.freeze.freezing_track_of", k + 1, trackIds.Count, all * 100)));
                    });
                    if (await Task.Run(() => _freezer.Freeze(Engine, trackIds[k], endBeats,
                            _vm.Transport.LoopOn, _vm.Transport.MetronomeOn, frac)))
                        done++;
                }
            });
            _vm.StatusText = done == trackIds.Count
                ? Loc.F("main.freeze.tracks_frozen_their_devices_are", done)
                : Loc.F("main.freeze.froze_of_tracks", done, trackIds.Count);
        }
        catch (Exception ex) { _vm.StatusText = Loc.F("main.freeze.freeze_failed", ex.Message); }

        AfterFreezeChange();
    }

    private void UnfreezeTracks(IReadOnlyList<int> trackIds)
    {
        foreach (var id in trackIds) Engine.Tracks.FindById(id)?.Unfreeze();
        if (_vm is not null) _vm.StatusText = trackIds.Count == 1 ? Loc.T("main.freeze.track_unfrozen") : Loc.F("main.freeze.tracks_unfrozen", trackIds.Count);
        AfterFreezeChange();
    }

    // The frozen state's ice tint on the header Freeze button (not used in menus: menu icons
    // stay neutral — spec 034).
    private static readonly IBrush IceBrush = NotaPalette.Frozen;

    // --- Flatten -----------------------------------------------------------

    private async Task FlattenTrackAsync(int trackId)
    {
        if (_vm is null || !IsFreezable(trackId)) return;
        if (!(Engine.Tracks.FindById(trackId)?.IsFrozen ?? false)) { _vm.StatusText = Loc.T("main.freeze.freeze_the_track_first_then"); return; }

        bool ok = await new ConfirmWindow(Loc.T("main.flatten_track"),
            Loc.T("main.freeze.flatten_replaces_this_tracks_instrument") +
            Loc.T("main.freeze.this_cant_be_undone_continue"), Loc.T("main.flatten"), Loc.T("common.cancel")).ShowDialog<bool>(this);
        if (!ok) return;

        try
        {
            int newId = FlattenFrozenTrack(trackId);
            Timeline.Refresh();
            if (newId > 0) Timeline.Select(newId, -1);   // selecting rebuilds the device panel
            _vm.StatusText = Loc.T("main.freeze.track_flattened_to_audio");
        }
        catch (Exception ex) { _vm.StatusText = Loc.F("main.freeze.flatten_failed", ex.Message); }
    }

    // Bounce the frozen buffer to a WAV, drop it onto a fresh audio track that inherits the
    // old track's mixer strip + name/colour and its list position, then remove the original.
    private int FlattenFrozenTrack(int trackId)
    {
        var oldTrack = Engine.Tracks.FindById(trackId) ?? throw new InvalidOperationException("Track not found");
        string tmp = WriteFreezeBlobToWav(oldTrack.GetFreezeState());

        // Capture the old track's identity + mixer strip + list index before it's removed.
        int oldIndex = -1; float vol = 1f, pan = 0f;
        for (int i = 0; i < Engine.Tracks.Count; i++)
            if (Engine.Tracks.TryGetSnapshot(i, out var ti) && ti.Id == trackId) { oldIndex = i; vol = ti.Volume; pan = ti.Pan; break; }
        string oldName = oldTrack.Name;
        int color = oldTrack.ColorIndex;
        var sends = new float[4];
        for (int b = 0; b < 4; b++) sends[b] = oldTrack.GetSend(b);

        try
        {
            var newTrack = Engine.Tracks.AddAudio();
            newTrack.Name = oldName is { Length: > 0 } ? oldName : $"Audio {trackId}";
            if (color >= 0) newTrack.ColorIndex = color;
            newTrack.SetVolume(vol);
            newTrack.SetPan(pan);
            for (int b = 0; b < 4; b++) newTrack.SetSend(b, sends[b]);
            newTrack.Clips.AddAudio(tmp, 0);

            Engine.Tracks.Remove(oldTrack);
            if (oldIndex >= 0) Engine.Tracks.Move(newTrack, oldIndex);   // slot it where the original sat
            return newTrack.Id;
        }
        finally
        {
            try { File.Delete(tmp); } catch { /* temp WAV: best-effort cleanup */ }
        }
    }

    // Decode a freeze blob ([spb][frameCount] header + interleaved float PCM) to a temp WAV
    // at the device rate, returning the path. Caller deletes it after the engine loads it.
    private string WriteFreezeBlobToWav(byte[] blob)
    {
        const int header = sizeof(double) + sizeof(long);
        if (blob.Length < header) throw new InvalidOperationException("no frozen audio");
        long frames = BitConverter.ToInt64(blob, sizeof(double));
        if (frames <= 0) throw new InvalidOperationException("empty freeze buffer");
        long pcmBytes = frames * 2 * sizeof(float);
        if (blob.Length < header + pcmBytes) throw new InvalidOperationException("truncated freeze buffer");

        var pcm = new float[frames * 2];
        Buffer.BlockCopy(blob, header, pcm, 0, (int)pcmBytes);
        int sr = Engine.Audio.SampleRate > 0 ? (int)Math.Round(Engine.Audio.SampleRate) : 44100;
        string tmp = Path.Combine(Path.GetTempPath(), $"nota-freeze-{Guid.NewGuid():N}.wav");
        using (var w = new WavWriter(tmp, sr, 2, WavBitDepth.Float32)) w.WriteFrames(pcm, (int)frames);
        return tmp;
    }
}

/// <summary>One freeze command for a track: a plain or destructive action, or a switch
/// (<paramref name="Switch"/> = its current state) whose click flips it.</summary>
internal readonly record struct FreezeEntry(string Label, GlyphKind Icon, Action Run, bool Danger = false, bool? Switch = null);
