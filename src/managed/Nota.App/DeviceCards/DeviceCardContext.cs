// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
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
    ModularCardSize? modularSize = null,
    Nota.Engine.Track? targetTrack = null,
    Nota.Engine.EffectRack? nestedDrumRack = null,
    Nota.Engine.DeviceEditTarget? rackEffect = null,
    Func<int, MidiTarget?>? rackEffectLearnTarget = null,
    bool chainEffect = false,
    Nota.Engine.TrackCollection? tracks = null,
    Nota.Engine.ChainInstrument? chainInstrument = null,
    Func<int, MidiTarget?>? rackInstrumentLearnTarget = null,
    Nota.Engine.MidiIo? midi = null,
    Nota.Engine.Transport? transport = null,
    Nota.Engine.AudioIo? audio = null,
    Nota.Application.Samples.SampleProvenance? samples = null,
    Nota.Engine.Mixer? mixer = null,
    Nota.Engine.EditHistory? history = null,
    Action? servicePluginLoads = null,
    Action<Nota.Engine.ChainInstrument>? onChainInstrumentReplaced = null,
    Nota.Application.Presets.UserPresets? userPresets = null)
{
    // The card body and header share the editor so both follow replacements made by the card.
    private InstrumentCardEditing? _instrumentEdit;

    /// <summary>True for a card in a track's own chain, where XL can open the panel above it
    /// (specs/085); false in racks and pop-out windows.</summary>
    public bool CanXl => canXl;

    /// <summary>True for a body built for the device's own window (specs/085): it lays out at L
    /// whatever the card's size, and stretches to the window.</summary>
    public bool Popout => popout;

    public int TrackId => trackId;
    public Nota.Engine.Track? TargetTrack => targetTrack;
    public Nota.Engine.DeviceChain? Devices => targetTrack is { IsAvailable: true } t ? t.Devices : null;
    public Nota.Engine.TrackCollection? Tracks => tracks;
    public Nota.Engine.MidiIo? Midi => midi;
    public Nota.Engine.Transport? Transport => transport;
    public Nota.Engine.AudioIo? Audio => audio;
    public Nota.Engine.Mixer? Mixer => mixer;
    public Nota.Engine.EditHistory? History => history;
    public Nota.Application.Presets.UserPresets? UserPresets => userPresets;
    public Nota.Application.Samples.SampleProvenance? Samples => samples;
    public Nota.Engine.EffectRack? NestedDrumRack => nestedDrumRack;
    public bool IsChainEffect => chainEffect;
    public void ServicePluginLoads() => servicePluginLoads?.Invoke();
    public InstrumentCardEditing EditInstrument() => _instrumentEdit ??= new(this, chainInstrument);
    public void NotifyChainInstrumentReplaced(Nota.Engine.ChainInstrument instrument) => onChainInstrumentReplaced?.Invoke(instrument);
    public MidiTarget? RackInstrumentLearnTarget(int parameter) => rackInstrumentLearnTarget?.Invoke(parameter);
    public EffectCardEditing EditEffect(int index) => new(this, index, rackEffect, rackEffectLearnTarget);
    /// <summary>Whose card this is, for what it remembers across rebuilds: a device of the track, by its place.</summary>
    public Nota.Engine.InstrumentPlace PlaceOf(int device) => new(tracks?.ProjectGeneration ?? 0, trackId, Device: device);

    public double EditBeat => editBeat?.Invoke() ?? transport?.PositionBeats ?? 0.0;

    public CardSize EffectSize(int index)
    {
        if (modularSize is { } size) return size.IsMini ? CardSize.S : CardSize.L;
        if (rackEffect is null) return Devices is { } d ? DeviceView.Size(d, index) : CardSize.L;
        int parameter = RackEffectViewParameter();
        if (!rackEffect.TryGetParameter(parameter, out float value)) return CardSize.L;
        return (int)MathF.Round(value) switch { 1 => CardSize.S, 2 => CardSize.XL, _ => CardSize.L };
    }

    private int RackEffectViewParameter()
    {
        if (rackEffect is null) return -1;
        for (int p = rackEffect.ParameterCount - 1; p >= 0; p--)
            if (rackEffect.GetParameterName(p) == DeviceView.ParamName) return p;
        return -1;
    }

    public bool InstrumentIsMini => modularSize?.IsMini ?? EditInstrument().IsMini;

    public bool MidiIsMini(int index, int sizeParam) => modularSize?.IsMini
        ?? (Devices is { } d
            && d.GetMidiEffectParameterCount(index) > sizeParam
            && d.GetMidiEffectParameter(index, sizeParam) >= 0.5f);

    public void SetEffectMini(int index, bool mini)
    {
        if (modularSize is { } size) size.SetMini(mini);
        else if (rackEffect is { } target) target.TrySetParameter(RackEffectViewParameter(), mini ? 1f : 0f);
        else if (Devices is { } d) DeviceView.SetMini(d, index, mini);
    }

    public void SetInstrumentMini(bool mini)
    {
        if (modularSize is { } size) size.SetMini(mini);
        else EditInstrument().SetMini(mini);
    }

    public void SetMidiMini(int index, int sizeParam, bool mini)
    {
        if (modularSize is { } size) size.SetMini(mini);
        else if (Devices is { } d) d.SetMidiEffectParameter(index, sizeParam, mini ? 1f : 0f);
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
