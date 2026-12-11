// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Devices — the seam a device-card builder is handed instead of reaching
// into DeviceChainView's private state. It carries the engine + current track and
// exposes the live-refresh registry and orchestration callbacks as methods, so the
// underlying List<Action>/event wiring (and its 60 Hz tick contract) stays owned by
// the view. Card strategies stay stateless; all per-rebuild state lives here.

using System;
using Avalonia.Controls;
using Nota.Application;

namespace Nota.App;

internal sealed class DeviceCardContext(
    IAudioEngine engine,
    int trackId,
    Action<Action> addDeviceRefresher,
    Action notifyChanged,
    Action<int, Knob, TextBlock, Func<float, string>?> addInstFader,
    Action<Action?> setInstLiveViz,
    Action<int> requestPresetSave,
    Func<int> getSelectedChain,
    Action<int> setSelectedChain,
    Action<Action> addRackParamRefresher,
    Action invokeRackParamRefreshers,
    Action requestRebuild,
    Action<int> requestRackPresetSave,
    Action hideDropGlow,
    IFactoryPresets? factory = null,
    Action<string>? status = null,
    Func<RackDeviceSel?>? rackSelection = null,
    Action<RackDeviceSel?, RackDeviceCommands?>? selectRackDevice = null,
    Action? rackCopied = null,
    bool canXl = false,
    bool popout = false,
    Func<double>? editBeat = null,
    ModularCardSize? modularSize = null)
{
    /// <summary>True for a card in a track's own chain, where XL can open the panel above it
    /// (specs/085); false in racks and pop-out windows.</summary>
    public bool CanXl => canXl;

    /// <summary>True for a body built for the device's own window (specs/085): it lays out at L
    /// whatever the card's size, and stretches to the window.</summary>
    public bool Popout => popout;

    public IAudioEngine Engine => engine;
    public int TrackId => trackId;
    public double EditBeat => editBeat?.Invoke() ?? engine.PositionBeats;

    public CardSize EffectSize(int index) => modularSize is { } size
        ? (size.IsMini ? CardSize.S : CardSize.L)
        : DeviceView.Size(engine, trackId, index);

    public bool InstrumentIsMini => modularSize?.IsMini ?? InstrumentView.IsMini(engine, trackId);

    public bool MidiIsMini(int index, int sizeParam) => modularSize?.IsMini
        ?? (engine.MidiEffectParamCount(trackId, index) > sizeParam
            && engine.MidiEffectGetParam(trackId, index, sizeParam) >= 0.5f);

    public void SetEffectMini(int index, bool mini)
    {
        if (modularSize is { } size) size.SetMini(mini);
        else DeviceView.SetMini(engine, trackId, index, mini);
    }

    public void SetInstrumentMini(bool mini)
    {
        if (modularSize is { } size) size.SetMini(mini);
        else InstrumentView.SetMini(engine, trackId, mini);
    }

    public void SetMidiMini(int index, int sizeParam, bool mini)
    {
        if (modularSize is { } size) size.SetMini(mini);
        else engine.MidiEffectSetParam(trackId, index, sizeParam, mini ? 1f : 0f);
    }

    /// <summary>The shipped preset library — rack chain full-UI popups list their kind's presets from it.</summary>
    public IFactoryPresets? Factory => factory;

    /// <summary>Register a closure invoked on every UI tick (compressor GR meter, param
    /// faders following automation, …). Kept as a plain list append — no per-frame cost.</summary>
    public void AddDeviceRefresher(Action refresher) => addDeviceRefresher(refresher);

    /// <summary>Signal a change that affects track headers / timeline (e.g. sidechain source).</summary>
    public void NotifyChanged() => notifyChanged();

    /// <summary>Register a built-in-instrument knob for automation live-follow: the tick
    /// re-reads plugin-param <paramref name="paramIndex"/> and moves the knob (unless dragged).</summary>
    public void AddInstFader(int paramIndex, Knob knob, TextBlock value, Func<float, string>? fmt = null) => addInstFader(paramIndex, knob, value, fmt);

    /// <summary>Set the single closure that redraws the active instrument's live graphs
    /// (synth ADSR/filter, physical glyph, aurora morph, volt). Null for device-only cards.</summary>
    public void SetInstLiveViz(Action? viz) => setInstLiveViz(viz);

    /// <summary>Request saving this device/instrument as a preset (index -1 = the instrument).</summary>
    public void RequestPresetSave(int index) => requestPresetSave(index);

    // ---- rack / drum-rack seam --------------------------------------------

    /// <summary>The rack chain whose device area is shown; persists across rebuilds.</summary>
    public int SelectedChain { get => getSelectedChain(); set => setSelectedChain(value); }

    /// <summary>Register a chain param fader so it follows its mapped macro (and automation)
    /// on the UI tick; also invoked immediately when a macro is turned.</summary>
    public void AddRackParamRefresher(Action refresher) => addRackParamRefresher(refresher);

    /// <summary>Run all rack param refreshers now (a macro moved → mapped faders follow live).</summary>
    public void InvokeRackParamRefreshers() => invokeRackParamRefreshers();

    /// <summary>Rebuild the whole card row (after a structural change: add/remove/reorder/select).</summary>
    public void RequestRebuild() => requestRebuild();

    /// <summary>Request saving a rack chain's instrument as a preset (arg is the chain index).</summary>
    public void RequestRackPresetSave(int chain) => requestRackPresetSave(chain);

    /// <summary>Hide the panel-wide drag glow (a per-chain / per-pad target owns the highlight).</summary>
    public void HideDropGlow() => hideDropGlow();

    /// <summary>Show a one-line message in the app's status bar (e.g. a plug-in window that
    /// failed to open). A no-op where the card isn't hosted by the chain view.</summary>
    public void Status(string message) => status?.Invoke(message);

    /// <summary>The selected rack chain device (specs/042), or null. The device panel keeps one
    /// selection: a rack chain device or a track-chain device, never both.</summary>
    public RackDeviceSel? RackSelection => rackSelection?.Invoke();

    /// <summary>Select a rack chain device (null clears it) and hand the panel the commands its
    /// keys run on it. A no-op where the card isn't hosted by the chain view.</summary>
    public void SelectRackDevice(RackDeviceSel? sel, RackDeviceCommands? commands) => selectRackDevice?.Invoke(sel, commands);

    /// <summary>A rack chain device went onto the shared device clipboard.</summary>
    public void RackCopied() => rackCopied?.Invoke();
}

/// <summary>Size to render for a Modular node and the callback that updates its layout.</summary>
internal sealed record ModularCardSize(bool IsMini, Action<bool> SetMini);

/// <summary>A device in a rack chain: the rack (its RackDev address), the chain, the section
/// (audio effects or MIDI effects) and the index in it (specs/042).</summary>
internal sealed record RackDeviceSel(int Rack, int Chain, bool Midi, int Index);

/// <summary>What the device panel's keys do to the selected rack chain device.</summary>
internal sealed record RackDeviceCommands(Action Copy, Action Cut, Action Paste, Action Duplicate, Action Delete);
