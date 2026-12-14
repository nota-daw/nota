// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Devices — a uniform view over a rack (Instrument Rack via Rack*, Audio
// Effect Rack via RackDev*, MIDI Effect Rack via MidiRack*), so the one card renders all. HasInstrumentChains hides
// the per-chain instrument selector for effect racks; AutomationDeviceIndex is the
// plugin-param device index used when driving/recording the macros.

using System;
using Nota.Application;
using Nota.Engine;


namespace Nota.App;

/// <summary>Which rack a card shows (specs/040): the three share one card.</summary>
internal enum RackKind { Instrument, AudioEffect, MidiEffect }

internal interface IRackAccess
{
    bool HasInstrumentChains { get; }
    Func<int, int, Nota.Engine.DeviceEditTarget?>? BindEffect => null;
    Func<int, int, Nota.Engine.DeviceEditTarget?>? BindMidi => null;
    Func<int, Nota.Engine.DeviceEditTarget?>? BindInstrument => null;
    int AutomationDeviceIndex { get; }
    /// <summary>The rack in a MIDI Learn rack target (MidiTarget.DeviceIndex).</summary>
    int LearnDeviceIndex => AutomationDeviceIndex;
    /// <summary>The rack's address for the engine's RackDev* calls (−1 the track's Instrument or
    /// Drum Rack, ≥0 an Audio Effect Rack, −1000 − mi a MIDI Effect Rack), used by the chain
    /// device clipboard (specs/042); null for a strip that isn't a rack (Nota Rhythm's voices).</summary>
    int? RackAddress => null;
    /// <summary>Make the in-place edits that follow one undo step (fork the rack now).</summary>
    void Checkpoint() { }
    int ChainCount();
    int AddChain(int instKind);
    bool RemoveChain(int chain);
    bool SetChainInstrument(int chain, int instKind);
    int ChainInstrumentKind(int chain);
    string ChainInstrumentName(int chain);
    int ChainInstrumentParamCount(int chain);
    string ChainInstrumentParamName(int chain, int param);
    float ChainInstrumentParamGet(int chain, int param);
    void ChainInstrumentParamSet(int chain, int param, float v);
    int ChainDeviceCount(int chain);
    int AddChainDevice(int chain, int kind);
    int AddPluginInstrumentChain(int catalogIndex);   // hosted plugin instrument as a new chain (-1 for effect racks)
    int AddPluginChainDevice(int chain, int catalogIndex);   // hosted plugin effect into a chain
    bool RemoveChainDevice(int chain, int dev);
    void MoveChainDevice(int chain, int from, int to);
    string ChainDeviceName(int chain, int dev);
    int ChainDeviceParamCount(int chain, int dev);
    string ChainDeviceParamName(int chain, int dev, int p);
    float ChainDeviceParamMin(int chain, int dev, int p);
    float ChainDeviceParamMax(int chain, int dev, int p);
    float ChainDeviceParamGet(int chain, int dev, int p);
    void ChainDeviceParamSet(int chain, int dev, int p, float v);
    bool ChainDeviceBypassed(int chain, int dev);
    void SetChainDeviceBypassed(int chain, int dev, bool b);
    int ChainDeviceBuiltinKind(int chain, int dev);   // -1 = hosted plug-in
    float ChainGain(int chain); void SetChainGain(int chain, float v);
    float ChainPan(int chain); void SetChainPan(int chain, float v);
    bool ChainMute(int chain); void SetChainMute(int chain, bool b);
    bool ChainSolo(int chain); void SetChainSolo(int chain, bool b);
    int ChainTriggerNote(int chain); void SetChainTriggerNote(int chain, int note);
    int AddMacroMapping(int macro, int chain, int targetDevice, int param, float lo, float hi);
    int MappingCount();
    bool TryGetMapping(int index, out RackMapping m);
    bool RemoveMapping(int index);
    // Shared macro-name + meter + mapping-edit surface (di-agnostic), so the macro strip
    // and macro-map view render for both rack kinds.
    string MacroName(int i); void SetMacroName(int i, string name);
    float ChainMeter(int chain);
    bool SetMappingRange(int index, float lo, float hi);
    int MappingCurve(int index); bool SetMappingCurve(int index, int curve);
    /// <summary>Whether a chain can take a hosted plug-in effect (not Nota Rhythm's voices).</summary>
    bool HostsPlugins => true;
    // Live telemetry of a chain device (meters, scopes, curves) for its pop-out card; none by default.

    // ---- shared rack card surface (specs/040) --------------------------------
    // Defaults describe "not supported", so an access only implements what its rack has.
    RackKind Kind => HasInstrumentChains ? RackKind.Instrument : RackKind.AudioEffect;
    float MacroGet(int i) => 0f;
    void MacroSet(int i, float v) { }
    string ChainName(int chain) => "";
    void SetChainName(int chain, string name) { }
    /// <summary>Key and velocity zone (Instrument and MIDI racks).</summary>
    void ChainZone(int chain, out int keyLo, out int keyHi, out int velLo, out int velHi) { keyLo = 0; keyHi = 127; velLo = 0; velHi = 127; }
    void SetChainZone(int chain, int keyLo, int keyHi, int velLo, int velHi) { }
    /// <summary>Select-mode range, 0..127 (Audio Effect and MIDI racks). Which engine fields hold
    /// it is the access's business: the Audio Effect Rack keeps it in its velocity fields.</summary>
    void SelectRange(int chain, out int lo, out int hi) { lo = 0; hi = 127; }
    void SetSelectRange(int chain, int lo, int hi) { }
    bool MoveChain(int from, int to) => false;
    /// <summary>Copies a chain (devices, controls, its mappings) after itself; the new index or &lt;0.</summary>
    int DuplicateChain(int chain) => -1;

    // Chain MIDI effects: a MIDI Effect Rack chain, or the MIDI section in front of an
    // Instrument Rack chain's instrument (issue #329). None by default.
    int ChainMidiCount(int chain) => 0;
    int AddChainMidi(int chain, int kind) => -1;
    bool RemoveChainMidi(int chain, int idx) => false;
    void MoveChainMidi(int chain, int from, int to) { }
    int ChainMidiKind(int chain, int idx) => -1;
    string ChainMidiName(int chain, int idx) => "";
    int ChainMidiParamCount(int chain, int idx) => 0;
    string ChainMidiParamName(int chain, int idx, int p) => "";
    float ChainMidiParamMin(int chain, int idx, int p) => 0f;
    float ChainMidiParamMax(int chain, int idx, int p) => 1f;
    float ChainMidiParamGet(int chain, int idx, int p) => 0f;
    void ChainMidiParamSet(int chain, int idx, int p, float v) { }
    bool ChainMidiBypassed(int chain, int idx) => false;
    void SetChainMidiBypassed(int chain, int idx, bool b) { }

    // Rack output and routing (what each rack has: see RackKindProfile).
    int RackMode() => 0;                      // 0 Parallel, 1 Serial, 2 Select
    void SetRackMode(int mode) { }
    float Selector() => 0.5f;                 // Select-mode selector, 0..1 (the manual one)
    void SetSelector(float v) { }
    bool SelectorFollows() => false;          // Audio Effect Rack: the selector follows the input level
    void SetSelectorFollows(bool on) { }
    float LiveSelector() => Selector();       // where the selector is now (follow or manual)
    float RackVolume() => 1f;                 // linear
    void SetRackVolume(float v) { }
    float RackGlide() => 0f;                  // 0..1 = 0..500 ms
    void SetRackGlide(float v) { }
    bool RackMono() => false;
    void SetRackMono(bool on) { }
    float RackDryWet() => 1f;
    void SetRackDryWet(float v) { }
    bool RackPdc() => false;
    void SetRackPdc(bool on) { }
    bool RackMerge() => true;
    void SetRackMerge(bool on) { }
    bool RackThru() => true;
    void SetRackThru(bool on) { }
    int ChainTranspose(int chain) => 0;       // MIDI chains, semitones
    void SetChainTranspose(int chain, int st) { }
    float ChainVelScale(int chain) => 1f;     // MIDI chains' Volume, 0..2
    void SetChainVelScale(int chain, float v) { }

    /// <summary>Where a macro's moves are recorded as automation, and what MIDI Learn binds it to.</summary>
    (AutomationTarget Target, int Device, int Param, string Id) MacroAutomation(int i) => (AutomationTarget.PluginParameter, AutomationDeviceIndex, -1, $"macro{i + 1}");
    MidiTarget MacroLearnTarget(int track, int i) => MidiTarget.PluginParam(track, AutomationDeviceIndex, i);
}

internal sealed class InstrumentRackAccess(InstrumentRack rack) : IRackAccess
{
    public Func<int, int, DeviceEditTarget?> BindEffect => rack.GetChainDeviceTarget;
    public Func<int, DeviceEditTarget?> BindInstrument => rack.GetChainInstrumentTarget;
    public Func<int, int, DeviceEditTarget?> BindMidi => rack.GetChainMidiTarget;
    public int? RackAddress => -1;
    public void Checkpoint() => rack.Checkpoint();
    public bool HasInstrumentChains => true;
    public int AutomationDeviceIndex => -1;
    public int ChainCount() => rack.ChainCount;
    public int AddChain(int k) => rack.AddChain(k);
    public bool RemoveChain(int c) => rack.RemoveChain(c);
    public bool SetChainInstrument(int c, int k) => rack.SetChainInstrument(c, k);
    public int ChainInstrumentKind(int c) => rack.GetChainInstrumentKind(c);
    public string ChainInstrumentName(int c) => rack.GetChainInstrumentName(c);
    public int ChainInstrumentParamCount(int c) => rack.GetChainInstrumentParameterCount(c);
    public string ChainInstrumentParamName(int c, int p) => rack.GetChainInstrumentParameterName(c, p);
    public float ChainInstrumentParamGet(int c, int p) => rack.GetChainInstrumentParameter(c, p);
    public void ChainInstrumentParamSet(int c, int p, float v) => rack.SetChainInstrumentParameter(c, p, v);
    public int ChainDeviceCount(int c) => rack.GetChainDeviceCount(c);
    public int AddChainDevice(int c, int k) => rack.AddChainDevice(c, k);
    public int AddPluginInstrumentChain(int catalogIndex) => rack.AddPluginInstrumentChain(catalogIndex);
    public int AddPluginChainDevice(int c, int catalogIndex) => rack.AddPluginChainDevice(c, catalogIndex);
    public bool RemoveChainDevice(int c, int d) => rack.RemoveChainDevice(c, d);
    public void MoveChainDevice(int c, int f, int to) => rack.MoveChainDevice(c, f, to);
    public string ChainDeviceName(int c, int d) => rack.GetChainDeviceName(c, d);
    public int ChainDeviceParamCount(int c, int d) => rack.GetChainDeviceParameterCount(c, d);
    public string ChainDeviceParamName(int c, int d, int p) => rack.GetChainDeviceParameterName(c, d, p);
    public float ChainDeviceParamMin(int c, int d, int p) => rack.GetChainDeviceParameterMin(c, d, p);
    public float ChainDeviceParamMax(int c, int d, int p) => rack.GetChainDeviceParameterMax(c, d, p);
    public float ChainDeviceParamGet(int c, int d, int p) => rack.GetChainDeviceParameter(c, d, p);
    public void ChainDeviceParamSet(int c, int d, int p, float v) => rack.SetChainDeviceParameter(c, d, p, v);
    public bool ChainDeviceBypassed(int c, int d) => rack.IsChainDeviceBypassed(c, d);
    public void SetChainDeviceBypassed(int c, int d, bool b) => rack.SetChainDeviceBypassed(c, d, b);
    public int ChainDeviceBuiltinKind(int c, int d) => rack.GetChainDeviceBuiltinKind(c, d);
    public float ChainGain(int c) => rack.GetChainGain(c);
    public void SetChainGain(int c, float v) => rack.SetChainGain(c, v);
    public float ChainPan(int c) => rack.GetChainPan(c);
    public void SetChainPan(int c, float v) => rack.SetChainPan(c, v);
    public bool ChainMute(int c) => rack.IsChainMuted(c);
    public void SetChainMute(int c, bool b) => rack.SetChainMute(c, b);
    public bool ChainSolo(int c) => rack.IsChainSoloed(c);
    public void SetChainSolo(int c, bool b) => rack.SetChainSolo(c, b);
    public int ChainTriggerNote(int c) => rack.GetChainTriggerNote(c);
    public void SetChainTriggerNote(int c, int note) => rack.SetChainTriggerNote(c, note);
    public int AddMacroMapping(int m, int c, int td, int p, float lo, float hi) => rack.AddMacroMapping(m, c, td, p, lo, hi);
    public int MappingCount() => rack.MappingCount;
    public bool TryGetMapping(int i, out RackMapping m)
    {
        bool found = rack.TryGetMapping(i, out var value);
        m = new(value.Macro, value.Chain, value.Device, value.Parameter, value.RangeMin, value.RangeMax);
        return found;
    }
    public bool RemoveMapping(int i) => rack.RemoveMapping(i);
    public string MacroName(int i) => rack.GetMacroName(i);
    public void SetMacroName(int i, string name) => rack.SetMacroName(i, name);
    public float ChainMeter(int c) => rack.GetChainMeter(c);
    public bool SetMappingRange(int i, float lo, float hi) => rack.SetMappingRange(i, lo, hi);
    public int MappingCurve(int i) => rack.GetMappingCurve(i);
    public bool SetMappingCurve(int i, int curve) => rack.SetMappingCurve(i, curve);
    public RackKind Kind => RackKind.Instrument;
    public float MacroGet(int i) => rack.GetMacro(i);
    public void MacroSet(int i, float v) => rack.SetMacro(i, v);
    public string ChainName(int c) => rack.GetChainName(c);
    public void SetChainName(int c, string name) => rack.SetChainName(c, name);
    public void ChainZone(int c, out int kl, out int kh, out int vl, out int vh) => rack.GetChainZone(c, out kl, out kh, out vl, out vh);
    public void SetChainZone(int c, int kl, int kh, int vl, int vh) => rack.SetChainZone(c, kl, kh, vl, vh);
    public int DuplicateChain(int c) => rack.DuplicateChain(c);
    public float RackVolume() => rack.Volume;
    public void SetRackVolume(float v) => rack.Volume = v;
    public float RackGlide() => rack.Glide;
    public void SetRackGlide(float v) => rack.Glide = v;
    public bool RackMono() => rack.Mono;
    public void SetRackMono(bool on) => rack.Mono = on;
    // MIDI effects in front of a chain's instrument (#329).
    public int ChainMidiCount(int c) => rack.GetChainMidiCount(c);
    public int AddChainMidi(int c, int kind) => rack.AddChainMidi(c, kind);
    public bool RemoveChainMidi(int c, int i) => rack.RemoveChainMidi(c, i);
    public void MoveChainMidi(int c, int f, int to) => rack.MoveChainMidi(c, f, to);
    public int ChainMidiKind(int c, int i) => rack.GetChainMidiKind(c, i);
    public string ChainMidiName(int c, int i) => rack.GetChainMidiName(c, i);
    public int ChainMidiParamCount(int c, int i) => rack.GetChainMidiParameterCount(c, i);
    public string ChainMidiParamName(int c, int i, int p) => rack.GetChainMidiParameterName(c, i, p);
    public float ChainMidiParamMin(int c, int i, int p) => rack.GetChainMidiParameterMin(c, i, p);
    public float ChainMidiParamMax(int c, int i, int p) => rack.GetChainMidiParameterMax(c, i, p);
    public float ChainMidiParamGet(int c, int i, int p) => rack.GetChainMidiParameter(c, i, p);
    public void ChainMidiParamSet(int c, int i, int p, float v) => rack.SetChainMidiParameter(c, i, p, v);
    public bool ChainMidiBypassed(int c, int i) => rack.IsChainMidiBypassed(c, i);
    public void SetChainMidiBypassed(int c, int i, bool b) => rack.SetChainMidiBypassed(c, i, b);
}

internal sealed class EffectRackAccess(EffectRack rack, int di) : IRackAccess
{
    public Func<int, int, DeviceEditTarget?> BindEffect => rack.GetChainDeviceTarget;
    public Func<int, DeviceEditTarget?>? BindInstrument => HasInstrumentChains ? rack.GetChainInstrumentTarget : null;
    public EffectRack Rack => rack;
    public int? RackAddress => di;
    public void Checkpoint() => rack.Checkpoint();
    public bool HasInstrumentChains => rack.ParentChain.HasValue;
    public int AutomationDeviceIndex => di;
    public int ChainCount() => rack.ChainCount;
    public int AddChain(int k) => rack.AddChain(k);
    public bool RemoveChain(int c) => rack.RemoveChain(c);
    public bool SetChainInstrument(int c, int k) => rack.SetChainInstrument(c, k);
    public int ChainInstrumentKind(int c) => rack.GetChainInstrumentKind(c);
    public string ChainInstrumentName(int c) => rack.GetChainInstrumentName(c);
    public int ChainInstrumentParamCount(int c) => rack.GetChainInstrumentParameterCount(c);
    public string ChainInstrumentParamName(int c, int p) => rack.GetChainInstrumentParameterName(c, p);
    public float ChainInstrumentParamGet(int c, int p) => rack.GetChainInstrumentParameter(c, p);
    public void ChainInstrumentParamSet(int c, int p, float v) => rack.SetChainInstrumentParameter(c, p, v);
    public int ChainDeviceCount(int c) => rack.GetChainDeviceCount(c);
    public int AddChainDevice(int c, int k) => rack.AddAudioEffect(c, k);
    public int AddPluginInstrumentChain(int catalogIndex) => HasInstrumentChains ? rack.AddPluginInstrumentChain(catalogIndex) : -1;
    public int AddPluginChainDevice(int c, int catalogIndex) => rack.AddPluginChainDevice(c, catalogIndex);
    public bool RemoveChainDevice(int c, int d) => rack.RemoveChainDevice(c, d);
    public void MoveChainDevice(int c, int f, int to) => rack.MoveChainDevice(c, f, to);
    public string ChainDeviceName(int c, int d) => rack.GetChainDeviceName(c, d);
    public int ChainDeviceParamCount(int c, int d) => rack.GetChainDeviceParameterCount(c, d);
    public string ChainDeviceParamName(int c, int d, int p) => rack.GetChainDeviceParameterName(c, d, p);
    public float ChainDeviceParamMin(int c, int d, int p) => rack.GetChainDeviceParameterMin(c, d, p);
    public float ChainDeviceParamMax(int c, int d, int p) => rack.GetChainDeviceParameterMax(c, d, p);
    public float ChainDeviceParamGet(int c, int d, int p) => rack.GetChainDeviceParameter(c, d, p);
    public void ChainDeviceParamSet(int c, int d, int p, float v) => rack.SetChainDeviceParameter(c, d, p, v);
    public bool ChainDeviceBypassed(int c, int d) => rack.IsChainDeviceBypassed(c, d);
    public void SetChainDeviceBypassed(int c, int d, bool b) => rack.SetChainDeviceBypassed(c, d, b);
    public int ChainDeviceBuiltinKind(int c, int d) => rack.GetChainDeviceBuiltinKind(c, d);
    public float ChainGain(int c) => rack.GetChainGain(c);
    public void SetChainGain(int c, float v) => rack.SetChainGain(c, v);
    public float ChainPan(int c) => rack.GetChainPan(c);
    public void SetChainPan(int c, float v) => rack.SetChainPan(c, v);
    public bool ChainMute(int c) => rack.IsChainMuted(c);
    public void SetChainMute(int c, bool b) => rack.SetChainMute(c, b);
    public bool ChainSolo(int c) => rack.IsChainSoloed(c);
    public void SetChainSolo(int c, bool b) => rack.SetChainSolo(c, b);
    public int ChainTriggerNote(int c) => rack.GetChainTriggerNote(c);
    public void SetChainTriggerNote(int c, int note) => rack.SetChainTriggerNote(c, note);
    public int AddMacroMapping(int m, int c, int td, int p, float lo, float hi) => rack.AddMacroMapping(m, c, td, p, lo, hi);
    public int MappingCount() => rack.MappingCount;
    public bool TryGetMapping(int i, out RackMapping m)
    {
        bool found = rack.TryGetMapping(i, out var value);
        m = new(value.Macro, value.Chain, value.Device, value.Parameter, value.RangeMin, value.RangeMax);
        return found;
    }
    public bool RemoveMapping(int i) => rack.RemoveMapping(i);
    public string MacroName(int i) => rack.GetMacroName(i);
    public void SetMacroName(int i, string name) => rack.SetMacroName(i, name);
    public float ChainMeter(int c) => rack.GetChainMeter(c);
    public bool SetMappingRange(int i, float lo, float hi) => rack.SetMappingRange(i, lo, hi);
    public int MappingCurve(int i) => rack.GetMappingCurve(i);
    public bool SetMappingCurve(int i, int curve) => rack.SetMappingCurve(i, curve);
    public RackKind Kind => HasInstrumentChains ? RackKind.Instrument : RackKind.AudioEffect;
    public string ChainName(int chain) => rack.GetChainName(chain);
    public void SetChainName(int chain, string name) => rack.SetChainName(chain, name);
    public float MacroGet(int i) => rack.GetMacro(i);
    public void MacroSet(int i, float v) => rack.SetMacro(i, v);
    // The Audio Effect Rack keeps its select range in the chain's velocity fields (v7 blobs).
    public void SelectRange(int c, out int lo, out int hi) => rack.GetChainZone(c, out lo, out hi);
    public void SetSelectRange(int c, int lo, int hi) => rack.SetChainZone(c, lo, hi);
    public int DuplicateChain(int c) => rack.DuplicateChain(c);
    public int RackMode() => rack.Mode;
    public void SetRackMode(int mode) => rack.Mode = mode;
    public float Selector() => rack.ChainSelect;
    public void SetSelector(float v) => rack.ChainSelect = v;
    public bool SelectorFollows() => rack.SelectorFollows;
    public void SetSelectorFollows(bool on) => rack.SelectorFollows = on;
    public float LiveSelector() => rack.SelectorFollows ? rack.LiveSelector : rack.ChainSelect;
    public float RackVolume() => rack.Volume;
    public void SetRackVolume(float v) => rack.Volume = v;
    public float RackDryWet() => rack.DryWet;
    public void SetRackDryWet(float v) => rack.DryWet = v;
    public bool RackPdc() => rack.PdcEnabled;
    public void SetRackPdc(bool on) => rack.PdcEnabled = on;
}

// Nota Rhythm's eight voices as effect-only "chains": each voice's insert chain through the
// same surface a rack chain has, so the rack's device slots, add menu and full device cards
// work on a voice unchanged. The instrument / mix / macro members have no Rhythm meaning.
internal sealed class RhythmVoiceAccess(Nota.Engine.RhythmMachine rhythm) : IRackAccess
{
    public Func<int, int, Nota.Engine.DeviceEditTarget?> BindEffect => rhythm.GetVoiceDeviceTarget;
    public bool HasInstrumentChains => false;
    public int AutomationDeviceIndex => -1;
    public bool HostsPlugins => false;
    public int ChainCount() => RhythmModel.Voices;
    public int AddChain(int k) => -1;
    public bool RemoveChain(int c) => false;
    public bool SetChainInstrument(int c, int k) => false;
    public int ChainInstrumentKind(int c) => -2;
    public string ChainInstrumentName(int c) => "";
    public int ChainInstrumentParamCount(int c) => 0;
    public string ChainInstrumentParamName(int c, int p) => "";
    public float ChainInstrumentParamGet(int c, int p) => 0f;
    public void ChainInstrumentParamSet(int c, int p, float v) { }
    public int ChainDeviceCount(int c) => rhythm.GetVoiceDeviceCount(c);
    public int AddChainDevice(int c, int k) => rhythm.AddVoiceDevice(c, k);
    public int AddPluginInstrumentChain(int catalogIndex) => -1;
    public int AddPluginChainDevice(int c, int catalogIndex) => -1;
    public bool RemoveChainDevice(int c, int d) => rhythm.RemoveVoiceDevice(c, d);
    public void MoveChainDevice(int c, int f, int to) => rhythm.MoveVoiceDevice(c, f, to);
    public string ChainDeviceName(int c, int d) => rhythm.GetVoiceDeviceName(c, d);
    public int ChainDeviceParamCount(int c, int d) => rhythm.GetVoiceDeviceParameterCount(c, d);
    public string ChainDeviceParamName(int c, int d, int p) => rhythm.GetVoiceDeviceParameterName(c, d, p);
    public float ChainDeviceParamMin(int c, int d, int p) => rhythm.GetVoiceDeviceParameterMin(c, d, p);
    public float ChainDeviceParamMax(int c, int d, int p) => rhythm.GetVoiceDeviceParameterMax(c, d, p);
    public float ChainDeviceParamGet(int c, int d, int p) => rhythm.GetVoiceDeviceParameter(c, d, p);
    public void ChainDeviceParamSet(int c, int d, int p, float v) => rhythm.SetVoiceDeviceParameter(c, d, p, v);
    public bool ChainDeviceBypassed(int c, int d) => rhythm.IsVoiceDeviceBypassed(c, d);
    public void SetChainDeviceBypassed(int c, int d, bool b) => rhythm.SetVoiceDeviceBypassed(c, d, b);
    public int ChainDeviceBuiltinKind(int c, int d) => rhythm.GetVoiceDeviceBuiltinKind(c, d);
    public float ChainGain(int c) => 1f; public void SetChainGain(int c, float v) { }
    public float ChainPan(int c) => 0f; public void SetChainPan(int c, float v) { }
    public bool ChainMute(int c) => false; public void SetChainMute(int c, bool b) { }
    public bool ChainSolo(int c) => false; public void SetChainSolo(int c, bool b) { }
    public int ChainTriggerNote(int c) => c is >= 0 and < RhythmModel.Voices ? RhythmModel.MidiNotes[c] : -1;
    public void SetChainTriggerNote(int c, int note) { }
    public int AddMacroMapping(int m, int c, int td, int p, float lo, float hi) => -1;
    public int MappingCount() => 0;
    public bool TryGetMapping(int i, out RackMapping m) { m = default; return false; }
    public bool RemoveMapping(int i) => false;
    public string MacroName(int i) => "";
    public void SetMacroName(int i, string name) { }
    public float ChainMeter(int c) => 0f;
    public bool SetMappingRange(int i, float lo, float hi) => false;
    public int MappingCurve(int i) => 0;
    public bool SetMappingCurve(int i, int curve) => false;
}

// The MIDI Effect Rack (MIDI kind 6, specs/040) at MIDI effect index mi. Its chains hold MIDI
// effects only. The card addresses a chain's MIDI effect j as RackMapping.MidiDeviceBase − j;
// the MidiRack* calls take plain j, so mappings translate on the way in and out. Its macros
// are the MIDI effect's parameters 0..7 (automation, MIDI Learn).
internal sealed class MidiRackAccess(MidiEffectRack rack, int mi) : IRackAccess
{
    public Func<int, int, DeviceEditTarget?> BindMidi => rack.GetChainDeviceTarget;
    public int? RackAddress => -1000 - mi; // the engine's MIDI Effect Rack address
    public void Checkpoint() => rack.Checkpoint();
    private static int Plain(int target) => target <= RackMapping.MidiDeviceBase ? RackMapping.MidiDeviceIndex(target) : target;
    private static int Card(int device) => device >= 0 ? RackMapping.MidiDeviceAddress(device) : device;

    public RackKind Kind => RackKind.MidiEffect;
    public bool HasInstrumentChains => false;
    public bool HostsPlugins => false;
    public int AutomationDeviceIndex => mi;
    public int LearnDeviceIndex => MidiEffectRack.AddressOf(mi); // not an audio rack's index
    public (AutomationTarget Target, int Device, int Param, string Id) MacroAutomation(int i) => (AutomationTarget.MidiEffectParameter, mi, i, "");
    public MidiTarget MacroLearnTarget(int track, int i) => MidiTarget.MidiDeviceParam(track, mi, i);

    public int ChainCount() => rack.ChainCount;
    public int AddChain(int instKind) => rack.AddChain();
    public bool RemoveChain(int c) => rack.RemoveChain(c);
    public int DuplicateChain(int c) => rack.DuplicateChain(c);
    public string ChainName(int c) => rack.GetChainName(c);
    public void SetChainName(int c, string name) => rack.SetChainName(c, name);

    // No instrument, no audio devices.
    public bool SetChainInstrument(int c, int k) => false;
    public int ChainInstrumentKind(int c) => -2;
    public string ChainInstrumentName(int c) => "";
    public int ChainInstrumentParamCount(int c) => 0;
    public string ChainInstrumentParamName(int c, int p) => "";
    public float ChainInstrumentParamGet(int c, int p) => 0f;
    public void ChainInstrumentParamSet(int c, int p, float v) { }
    public int ChainDeviceCount(int c) => 0;
    public int AddChainDevice(int c, int k) => -1;
    public int AddPluginInstrumentChain(int catalogIndex) => -1;
    public int AddPluginChainDevice(int c, int catalogIndex) => -1;
    public bool RemoveChainDevice(int c, int d) => false;
    public void MoveChainDevice(int c, int f, int to) { }
    public string ChainDeviceName(int c, int d) => "";
    public int ChainDeviceParamCount(int c, int d) => 0;
    public string ChainDeviceParamName(int c, int d, int p) => "";
    public float ChainDeviceParamMin(int c, int d, int p) => 0f;
    public float ChainDeviceParamMax(int c, int d, int p) => 1f;
    public float ChainDeviceParamGet(int c, int d, int p) => 0f;
    public void ChainDeviceParamSet(int c, int d, int p, float v) { }
    public bool ChainDeviceBypassed(int c, int d) => false;
    public void SetChainDeviceBypassed(int c, int d, bool b) { }
    public int ChainDeviceBuiltinKind(int c, int d) => -1;

    // Chain MIDI effects.
    public int ChainMidiCount(int c) => rack.GetChainDeviceCount(c);
    public int AddChainMidi(int c, int kind) => rack.AddChainDevice(c, kind);
    public bool RemoveChainMidi(int c, int i) => rack.RemoveChainDevice(c, i);
    public void MoveChainMidi(int c, int f, int to) => rack.MoveChainDevice(c, f, to);
    public int ChainMidiKind(int c, int i) => rack.GetChainDeviceKind(c, i);
    public string ChainMidiName(int c, int i) => rack.GetChainDeviceName(c, i);
    public int ChainMidiParamCount(int c, int i) => rack.GetChainDeviceParameterCount(c, i);
    public string ChainMidiParamName(int c, int i, int p) => rack.GetChainDeviceParameterName(c, i, p);
    public float ChainMidiParamMin(int c, int i, int p) => rack.GetChainDeviceParameterMin(c, i, p);
    public float ChainMidiParamMax(int c, int i, int p) => rack.GetChainDeviceParameterMax(c, i, p);
    public float ChainMidiParamGet(int c, int i, int p) => rack.GetChainDeviceParameter(c, i, p);
    public void ChainMidiParamSet(int c, int i, int p, float v) => rack.SetChainDeviceParameter(c, i, p, v);
    public bool ChainMidiBypassed(int c, int i) => rack.IsChainDeviceBypassed(c, i);
    public void SetChainMidiBypassed(int c, int i, bool b) => rack.SetChainDeviceBypassed(c, i, b);

    // Chain controls: Volume scales velocity; Transpose instead of Pan.
    public float ChainGain(int c) => rack.GetChainVelocityScale(c);
    public void SetChainGain(int c, float v) => rack.SetChainVelocityScale(c, v);
    public float ChainPan(int c) => 0f;
    public void SetChainPan(int c, float v) { }
    public bool ChainMute(int c) => rack.IsChainMuted(c);
    public void SetChainMute(int c, bool b) => rack.SetChainMute(c, b);
    public bool ChainSolo(int c) => rack.IsChainSoloed(c);
    public void SetChainSolo(int c, bool b) => rack.SetChainSolo(c, b);
    public int ChainTriggerNote(int c) => -1;
    public void SetChainTriggerNote(int c, int note) { }
    public float ChainMeter(int c) => rack.GetChainActivity(c);
    public void ChainZone(int c, out int kl, out int kh, out int vl, out int vh) => rack.GetChainZone(c, out kl, out kh, out vl, out vh);
    public void SetChainZone(int c, int kl, int kh, int vl, int vh) => rack.SetChainZone(c, kl, kh, vl, vh);
    public void SelectRange(int c, out int lo, out int hi) => rack.GetChainSelectRange(c, out lo, out hi);
    public void SetSelectRange(int c, int lo, int hi) => rack.SetChainSelect(c, lo, hi);
    public int ChainTranspose(int c) => rack.GetChainTranspose(c);
    public void SetChainTranspose(int c, int st) => rack.SetChainTranspose(c, st);
    public float ChainVelScale(int c) => rack.GetChainVelocityScale(c);
    public void SetChainVelScale(int c, float v) => rack.SetChainVelocityScale(c, v);

    // Rack.
    public int RackMode() => rack.Mode;
    public void SetRackMode(int mode) => rack.Mode = mode;
    public float Selector() => rack.Selector;
    public void SetSelector(float v) => rack.Selector = v;
    public bool RackMerge() => rack.Merge;
    public void SetRackMerge(bool on) => rack.Merge = on;
    public bool RackThru() => rack.Thru;
    public void SetRackThru(bool on) => rack.Thru = on;

    // Macros and mappings.
    public float MacroGet(int i) => rack.GetMacro(i);
    public void MacroSet(int i, float v) => rack.SetMacro(i, v);
    public string MacroName(int i) => rack.GetMacroName(i);
    public void SetMacroName(int i, string name) => rack.SetMacroName(i, name);
    public int AddMacroMapping(int m, int c, int td, int p, float lo, float hi) => rack.AddMacroMapping(m, c, Plain(td), p, lo, hi);
    public int MappingCount() => rack.MappingCount;
    public bool TryGetMapping(int i, out RackMapping m)
    {
        if (rack.GetMappingInfo(i, out int macro, out int chain, out int device, out int param, out float lo, out float hi, out _) == 0) { m = default; return false; }
        m = new RackMapping(macro, chain, Card(device), param, lo, hi);
        return true;
    }
    public bool RemoveMapping(int i) => rack.RemoveMapping(i);
    public bool SetMappingRange(int i, float lo, float hi) => rack.SetMappingRange(i, lo, hi);
    public int MappingCurve(int i) => rack.GetMappingInfo(i, out _, out _, out _, out _, out _, out _, out int curve) != 0 ? curve : 0;
    public bool SetMappingCurve(int i, int curve) => rack.SetMappingCurve(i, curve);
}
