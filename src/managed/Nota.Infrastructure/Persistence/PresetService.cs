// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// M7-4c: capture/save/list/load/apply device & instrument presets. Built on the
// existing device param API (built-in devices) and plugin-state + stable
// plugin-id API (AU/VST3), mirroring ProjectService's ownership model. Presets
// are *.notapreset JSON files in an app-managed folder.

using Nota.Application.Samples;
using Nota.Engine;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Nota.Application.Localization;

namespace Nota.Infrastructure;

public static class PresetService
{
    public const string Extension = ".notapreset";
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    /// <summary>Snapshot a track's device (deviceIndex &lt; 0 = its instrument) into a preset.
    /// Returns null if the target has nothing capturable (e.g. a built-in synth).</summary>
    /// <param name="sampleData">False leaves the Sampler's audio out: for a sound that stays in this session.</param>
    public static PresetDocument? Capture(Track track, AudioIo audio, SampleProvenance samples, int deviceIndex, string displayName,
        IProjectCustomDevices? custom = null, bool sampleData = true)
    {
        var devices = track.Devices;
        var doc = new PresetDocument { DisplayName = displayName, DeviceName = devices.GetAudioEffectName(deviceIndex) };
        if (deviceIndex < 0)
        {
            int ik = devices.InstrumentKind;
            if (ik == -1)   // hosted plugin: opaque state blob
            {
                doc.Type = "plugin-instrument";
                doc.PluginId = devices.InstrumentPluginId;
                doc.StateBase64 = Convert.ToBase64String(devices.GetPluginState(-1));
                return string.IsNullOrEmpty(doc.PluginId) ? null : doc;
            }
            // Built-in instrument: capture normalized plugin params by id (+ a Mosaic program).
            // Racks carry structural state and Sampler user presets include the slice
            // program and its source. Rhythm (12) saves its kit — every voice's
            // sound, the groove and the bus — and applying it keeps the steps, the loaded
            // samples and their regions. Everything else (Synth, Physical, Aurora, Volt, Bass,
            // Pendulum, Operator, Flux, …) is a param-only synth and saves cleanly.
            {
                int pc = devices.GetPluginParameterCount(-1);
                if (pc <= 0 && ik != (int)InstrumentKind.Custom) return null;   // a script may have no knobs
                doc.Type = "builtin-instrument";
                doc.BuiltinKind = ik;
                doc.NamedParams = new Dictionary<string, float>(pc);
                for (int i = 0; i < pc; i++)
                {
                    string id = devices.GetPluginParameterId(-1, i);
                    if (InstrumentView.IsViewParam(id)) continue;   // the card size is editor state, not sound
                    doc.NamedParams[id] = devices.GetPluginParameter(-1, i);
                }
                // Nota Mosaic: the zone map travels with the sound (its samples stay referenced).
                if (ik == MosaicModel.Kind && track.GetMosaicProgram() is { Length: > 0 } prog) doc.MosaicProgram = prog;
                // Nota Aurora: its imported tables travel with the sound (specs/053).
                if (ik == 5) doc.AuroraTables = CaptureAuroraTables(track);
                // Nota Twin: its sequencer patterns travel with the sound (a params-free state blob).
                if (ik == Nota.Application.Twin.TwinMatrix.Kind && Nota.Application.Twin.TwinPatterns.FromState(devices.GetPluginState(-1)) is { } pats)
                    doc.StateBase64 = Convert.ToBase64String(Nota.Application.Twin.TwinPatterns.StateWithPatterns(pats));
                if (ik is 3 or 4)
                {
                    doc.StateBase64 = Convert.ToBase64String(devices.GetPluginState(-1));
                    doc.RackGrainSamples = CaptureRackGrainSamples(track, samples, -1);
                }
                if (ik == SamplerModel.Kind && track.TryGetSamplerInfo(out var sampler))
                {
                    doc.StateBase64 = Convert.ToBase64String(devices.GetPluginState(-1));
                    if (sampleData) doc.SamplerSource = SamplerPresetSource.Capture(audio, samples, sampler);
                }
                // A Custom instrument: its state, script and samples travel with the sound (specs/127).
                if (ik == (int)InstrumentKind.Custom && !CaptureCustomInstrument(doc, track, custom)) return null;
                if (ik == 10 && track.TryGetGrainInfo(out var grain))
                {
                    doc.GrainRootNote = grain.RootNote;
                    if (grain.SampleId != 0 && samples.GetSource(grain.SampleId) is { Length: > 0 } source)
                        doc.GrainSample = source;
                }
                return doc;
            }
        }

        int bk = devices.GetAudioEffectBuiltinKind(deviceIndex);
        if (bk >= 0)
        {
            doc.Type = "builtin-effect";
            doc.BuiltinKind = bk;
            int pc = devices.GetAudioEffectParameterCount(deviceIndex);
            doc.NamedParams = new Dictionary<string, float>(pc);
            for (int i = 0; i < pc; i++)
                if (DeviceView.IsPresetParam(devices, deviceIndex, i) &&
                    devices.GetAudioEffectParameterName(deviceIndex, i) is var pn)
                    doc.NamedParams[pn] = devices.GetAudioEffectParameter(deviceIndex, i);
            if (SupportsBandText(bk)) doc.BandText = CaptureBandText(devices, deviceIndex);
            if (bk == 5) doc.StateBase64 = Convert.ToBase64String(devices.GetPluginState(deviceIndex));
            else if (bk == FusionKind && devices.GetAudioEffectState(deviceIndex) is { Length: > 0 } st)
                doc.StateBase64 = Convert.ToBase64String(st);
            return doc;
        }

        doc.Type = "plugin-effect";
        doc.PluginId = devices.GetAudioEffectPluginId(deviceIndex);
        doc.StateBase64 = Convert.ToBase64String(devices.GetPluginState(deviceIndex));
        return string.IsNullOrEmpty(doc.PluginId) ? null : doc;
    }

    /// <summary>Snapshot a MIDI effect: its params by name, and its state blob when it has one
    /// (the MIDI Effect Rack's chains, devices and macros, specs/040).</summary>
    public static PresetDocument? CaptureMidiEffect(Track track, int index, string displayName,
        IProjectCustomDevices? custom = null)
    {
        var devices = track.Devices;
        int kind = devices.GetMidiEffectKind(index);
        if (kind < 0) return null;
        var doc = new PresetDocument
        {
            DisplayName = displayName, DeviceName = devices.GetMidiEffectName(index),
            Type = "builtin-midi-effect", BuiltinKind = kind,
        };
        int pc = devices.GetMidiEffectParameterCount(index);
        doc.NamedParams = new Dictionary<string, float>(pc);
        for (int i = 0; i < pc; i++) doc.NamedParams[devices.GetMidiEffectParameterName(index, i)] = devices.GetMidiEffectParameter(index, i);
        var state = devices.GetMidiEffectState(index);
        if (state.Length > 0) doc.StateBase64 = Convert.ToBase64String(state);
        // A Custom MIDI effect: its script travels with the state that names it (specs/127).
        if (kind == CustomMidiKind && custom?.CaptureDevice(track.Id, index, MidiChain) is { } sources)
            doc.CustomScripts = new Dictionary<string, string>(sources.Scripts, StringComparer.Ordinal);
        return doc;
    }

    private const int CustomMidiKind = 7, MidiChain = 1;

    // A Custom MIDI effect's state names its script: give the device that script too.
    private static void ApplyCustomScripts(PresetDocument doc, IProjectCustomDevices? custom)
    {
        if (doc.BuiltinKind == CustomMidiKind && doc.CustomScripts is { Count: > 0 } scripts) custom?.Apply(scripts);
    }

    private static void ApplyMidiState(DeviceChain devices, int index, string base64, bool checkpoint)
    {
        if (string.IsNullOrEmpty(base64)) return;
        try { devices.SetMidiEffectState(index, Convert.FromBase64String(base64), checkpoint); }
        catch (FormatException) { /* a damaged preset keeps the params it had */ }
    }

    /// <summary>Snapshot a rack chain's instrument (only hosted plugins carry recallable
    /// state) into a preset. Returns null for built-in chain instruments.</summary>
    public static PresetDocument? CaptureRackChainInstrument(ChainInstrument instrument, string displayName)
    {
        if (!instrument.Target.IsAvailable || instrument.Target.BuiltinKind.HasValue || instrument.PluginId.Length == 0) return null;
        return new PresetDocument
        {
            DisplayName = displayName,
            Type = "plugin-instrument",
            DeviceName = instrument.Name,
            PluginId = instrument.PluginId,
            StateBase64 = Convert.ToBase64String(instrument.CaptureState()),
        };
    }

    public static string ApplyRackInstrumentInPlace(PresetDocument doc, ChainInstrument instrument,
        EditHistory history, SampleProvenance samples, Action<ChainInstrument>? onReplaced = null)
    {
        var target = instrument.Target;
        bool hosted = doc.Type == "plugin-instrument" && !target.BuiltinKind.HasValue && doc.PluginId == instrument.PluginId;
        bool builtin = doc.Type == "builtin-instrument" && doc.BuiltinKind == target.BuiltinKind;
        if (!target.IsAvailable || (!hosted && !builtin)) return Loc.T("persistence.preset.preset_cant_be_applied_in");

        history.BeginGroup();
        try
        {
            if (instrument.DrumRack is { } rack)
            {
                if (doc.StateBase64.Length != 0 && rack.Checkpoint()) RestoreChainState(instrument, doc.StateBase64);
                return LoadNestedRackGrainSamples(doc, rack, samples);
            }
            if (hosted)
            {
                RestoreChainState(instrument, doc.StateBase64);
                return "";
            }

            bool sampler = target.BuiltinKind == SamplerModel.Kind;
            if (sampler && doc.StateBase64.Length != 0) return SamplerPresetSource.ApplyToChain(doc, instrument, samples, onReplaced);
            int count = target.ParameterCount;
            for (int i = 0; i < count; i++)
            {
                string id = instrument.GetParameterId(i);
                if (InstrumentView.IsViewParam(id)) continue;
                bool named = TrySamplerPresetParam(sampler, doc.NamedParams, id, out float value);
                if (!named && sampler && id is "start" or "end" or "loopstart" or "loopend") continue;
                target.TrySetParameter(i, named ? value : instrument.GetParameterDefault(i));
            }

            if (target.BuiltinKind == Nota.Application.Twin.TwinMatrix.Kind) RestoreChainState(instrument, doc.StateBase64);
            if (target.BuiltinKind == 10)
                return LoadGrainSample(doc, (source, root) => SetChainGrainSample(instrument, samples, source, root, onReplaced));
            if (target.BuiltinKind == MosaicModel.Kind)
                return LoadMosaicProgram(doc, program =>
                {
                    if (instrument.ReplaceMosaicProgram(program) is { } replacement) onReplaced?.Invoke(replacement);
                });
            return "";
        }
        finally { history.EndGroup(); }
    }

    public static string ApplyMosaicInPlace(PresetDocument doc, Track track)
    {
        if (!track.IsAvailable || track.Devices.InstrumentKind != MosaicModel.Kind
            || doc.BuiltinKind != MosaicModel.Kind || doc.Type != "builtin-instrument")
            return Loc.T("persistence.preset.preset_cant_be_applied_in");
        var devices = track.Devices;
        int count = devices.GetPluginParameterCount(-1);
        for (int p = 0; p < count; p++)
        {
            string id = devices.GetPluginParameterId(-1, p);
            if (InstrumentView.IsViewParam(id)) continue;
            float value = doc.NamedParams is { } named && named.TryGetValue(id, out float parameter)
                ? parameter : devices.GetInstrumentParameterDefault(p);
            devices.SetPluginParameter(-1, p, value);
        }
        return LoadMosaicProgram(doc, program => track.SetMosaicProgram(program));
    }

    private static void RestoreChainState(ChainInstrument instrument, string base64)
    {
        if (base64.Length == 0) return;
        try { instrument.RestoreStateUndoable(Convert.FromBase64String(base64)); }
        catch (FormatException) { }
    }

    private static bool SetChainGrainSample(ChainInstrument instrument, SampleProvenance samples, string source, int root,
        Action<ChainInstrument>? onReplaced = null)
    {
        if (instrument.ReplaceGrainSample(source, root) is not { } replacement) return false;
        if (replacement.TryGetGrainInfo(out var info)) samples.RememberSample(info.SampleId, source, keepBundleCopy: true);
        onReplaced?.Invoke(replacement);
        return true;
    }

    private static string LoadNestedRackGrainSamples(PresetDocument doc, EffectRack rack, SampleProvenance samples)
    {
        if (doc.RackGrainSamples is not { Count: > 0 } grains) return "";
        string? warning = null;
        foreach (var grain in grains)
        {
            if (grain.DeviceIndex == -1 && rack.GetChainInstrumentTarget(grain.Chain)?.Instrument is { } child
                && File.Exists(grain.Sample) && SetChainGrainSample(child, samples, grain.Sample, grain.RootNote)) continue;
            warning ??= Loc.F("persistence.preset.couldnt_load_the_sample", Path.GetFileName(grain.Sample));
        }
        return warning ?? "";
    }

    /// <summary>Writes the preset atomically; returns the file path.</summary>
    public static string Save(PresetDocument doc, string presetsDir)
    {
        Directory.CreateDirectory(presetsDir);
        string name = Sanitize(string.IsNullOrWhiteSpace(doc.DisplayName) ? "Preset" : doc.DisplayName);
        string path = Path.Combine(presetsDir, name + Extension);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(doc, JsonOpts));
        File.Move(tmp, path, overwrite: true);
        return path;
    }

    /// <summary>All presets in the folder (path + parsed doc), name-sorted.</summary>
    public static IEnumerable<(string Path, PresetDocument Doc)> List(string presetsDir)
    {
        foreach (var file in Files(presetsDir))
            if (TryLoad(file.FullName) is { } doc)
                yield return (file.FullName, doc);
    }

    /// <summary>The preset files in the folder; none when it can't be read.</summary>
    internal static IReadOnlyList<FileInfo> Files(string presetsDir)
    {
        try { return new DirectoryInfo(presetsDir).GetFiles("*" + Extension); }
        catch { return []; }
    }

    /// <summary>A preset with its name (the file's, when it has none), or null for a file that can't be read.</summary>
    internal static PresetDocument? TryLoad(string path)
    {
        try
        {
            var doc = Load(path);
            if (string.IsNullOrEmpty(doc.DisplayName)) doc.DisplayName = Path.GetFileNameWithoutExtension(path);
            return doc;
        }
        catch { return null; }
    }

    public static PresetDocument Load(string path)
        => JsonSerializer.Deserialize<PresetDocument>(File.ReadAllText(path))
           ?? throw new InvalidDataException("empty preset");

    /// <summary>Applies a preset. Effect presets add to <paramref name="targetTrackId"/> (must be &gt; 0);
    /// instrument presets always create a new track. Returns "" on success or a user-facing warning.</summary>
    // Nota EQ-3 (kind 16) appended Range, the fader law. A preset saved before it names no
    // Range (or holds only the first 10 values) and was made in the Classic ±15 dB law.
    /// <summary>Nota Chord (MIDI kind 1) before the almanac rework had no per-slot switches —
    /// a slot was off when its offset was 0. Derive On 1..6 (params 16..21) from Voice 1..6.</summary>
    public static void ChordLegacySwitches(Track track, int index) =>
        ChordLegacySwitches(track.Devices.GetMidiEffectParameterCount(index),
            p => track.Devices.GetMidiEffectParameter(index, p), (p, value) => track.Devices.SetMidiEffectParameter(index, p, value));

    internal static void ChordLegacySwitches(int count, Func<int, float> read, Action<int, float> set)
    {
        if (count < 22) return;
        for (int v = 0; v < 6; v++)
            set(16 + v, Math.Abs(read(v)) >= 0.5f ? 1f : 0f);
    }

    /// <summary>Nota Length (MIDI kind 3) before the almanac rework: four sync rates in Rate
    /// (1/16 · 1/8 · 1/8D · 1/4) — now Division (8 values) — and a Key to Len where + made HIGH
    /// notes longer (now + makes low notes longer). Maps both onto the new params.</summary>
    public static void LengthLegacy(Track track, int index) =>
        LengthLegacy(track.Devices.GetMidiEffectParameterCount(index),
            p => track.Devices.GetMidiEffectParameter(index, p), (p, value) => track.Devices.SetMidiEffectParameter(index, p, value));

    internal static void LengthLegacy(int count, Func<int, float> read, Action<int, float> set)
    {
        if (count < 12) return;
        int[] rateToDivision = { 1, 2, 6, 3 };
        int rate = Math.Clamp((int)Math.Round(read(0)), 0, 3);
        set(11, rateToDivision[rate]);
        set(7, -read(7));
    }

    /// <summary>Nota Velocity (MIDI kind 4) before the almanac rework had no Random switch — any
    /// Random amount was live. Turns the switch on when the old amount was above zero.</summary>
    public static void VelocityLegacy(Track track, int index) =>
        VelocityLegacy(track.Devices.GetMidiEffectParameterCount(index),
            p => track.Devices.GetMidiEffectParameter(index, p), (p, value) => track.Devices.SetMidiEffectParameter(index, p, value));

    internal static void VelocityLegacy(int count, Func<int, float> read, Action<int, float> set)
    {
        if (count < 8) return;
        set(7, read(3) > 0f ? 1f : 0f);
    }

    private static void ApplyMidiParameters(Dictionary<string, float> named, int kind, int count,
        Func<int, string> name, Func<int, float> read, Action<int, float> set, Func<int, float>? defaultValue = null)
    {
        for (int i = 0; i < count; i++)
        {
            string parameter = name(i);
            if (named.TryGetValue(parameter, out float value)) set(i, value);
            else if (defaultValue is not null && parameter != "View") set(i, defaultValue(i));
        }
        if (kind == 1 && !named.ContainsKey("On 1")) ChordLegacySwitches(count, read, set);
        if (kind == 3 && named.ContainsKey("Rate") && !named.ContainsKey("Division")) LengthLegacy(count, read, set);
        if (kind == 4 && !named.ContainsKey("Random On")) VelocityLegacy(count, read, set);
    }

    internal static string ApplyRackMidiInPlace(PresetDocument doc, DeviceEditTarget target)
    {
        if (doc.Type != "builtin-midi-effect" || target.Family != DeviceEditFamily.MidiEffect
            || target.BuiltinKind != doc.BuiltinKind || !target.IsAvailable)
            return Loc.T("persistence.preset.not_a_midi_effect");
        if (doc.NamedParams is { Count: > 0 } named)
        {
            float Read(int parameter) => target.TryGetParameter(parameter, out float value) ? value : 0f;
            // Each drop creates a new rack child, with the defaults for unnamed parameters.
            ApplyMidiParameters(named, doc.BuiltinKind, target.ParameterCount, target.GetParameterName, Read,
                (parameter, value) => target.TrySetParameter(parameter, value), defaultValue: Read);
        }
        return "";
    }

    private const int FusionKind = 29;
    private const int LensKind = 22; // Nota Lens
    private const int PrismKind = 21;

    // An effect preset's named params as today's device names them. Nota Lens called its graph
    // "View" until the card got an S / L size (#531), which took that name: an older Lens
    // preset's "View" is its graph, and it never sets the card size.
    private static System.Collections.Generic.Dictionary<string, float>? EffectNamed(PresetDocument doc, int kind)
    {
        var named = doc.NamedParams;
        if (kind != LensKind || named is null || named.ContainsKey("Graph") || !named.TryGetValue("View", out var graph)) return named;
        var moved = new System.Collections.Generic.Dictionary<string, float>(named);
        moved.Remove("View");
        moved["Graph"] = graph;
        return moved;
    }

    private static void ApplyEffectParameters(PresetDocument doc, int kind, int count,
        Func<int, bool> isPresetParameter, Func<int, string> name, Func<int, float> defaultValue,
        Action<int, float> set, bool resetUnnamed)
    {
        var named = EffectNamed(doc, kind);
        for (int i = 0; i < count; i++)
        {
            if (!isPresetParameter(i)) continue;
            if (named is { Count: > 0 })
            {
                if (named.TryGetValue(name(i), out float value)) set(i, value);
                else if (resetUnnamed) set(i, defaultValue(i));
            }
            else if (i < doc.Params.Length) set(i, doc.Params[i]);
            // Positional Prism presets predate these controls. Reset them when replacing
            // a sound so that, for example, its input trim does not carry over.
            else if (kind == PrismKind && name(i) is ("Time" or "Upward" or "Downward" or "Input"
                or "Low On" or "Mid On" or "High On" or "Stereo Link" or "Mid/Side"
                or "Low Side Suppress" or "Feedback" or "Delta" or "Depth Scale"))
                set(i, defaultValue(i));
            else if (kind == 27 && name(i) is ("Mute low" or "Mute high" or "Pre" or "Post" or "Pre enabled"))
                set(i, defaultValue(i));
        }

        // Old EQ-3 presets were made for the Classic ±15 dB law, before Range was appended.
        if (doc.BuiltinKind == 16 && count > 10
            && (doc.NamedParams is { Count: > 0 } raw ? !raw.ContainsKey("Range") : doc.Params.Length <= 10))
            set(10, 0f);
    }

    internal static string ApplyRackEffectInPlace(PresetDocument doc, DeviceEditTarget target)
    {
        if (doc.Type != "builtin-effect" || target.AudioEffect is not { } effect
            || target.BuiltinKind is not int kind || kind != doc.BuiltinKind || !target.IsAvailable)
            return Loc.T("persistence.preset.not_an_effect");

        const DeviceParamFlags excluded = DeviceParamFlags.EditorView | DeviceParamFlags.NoPreset;
        ApplyEffectParameters(doc, kind, target.ParameterCount, p => ((DeviceParamFlags)effect.GetParameterFlags(p) & excluded) == 0,
            target.GetParameterName, effect.GetParameterDefault, (p, value) => target.TrySetParameter(p, value), resetUnnamed: true);
        if (kind == FusionKind && DecodeEffectState(doc.StateBase64) is { } state) effect.TrySetState(state);
        return "";
    }

    internal static bool TrySamplerPresetParam(bool sampler, IReadOnlyDictionary<string, float>? named, string id, out float value)
    {
        value = 0f;
        if (named is null) return false;
        if (named.TryGetValue(id, out value)) return true;
        if (!sampler) return false;
        // Pre-filter-ADSR presets routed the main amp envelope when envcutoff was enabled.
        if (named.ContainsKey("fattack") || named.ContainsKey("fdecay")
            || named.ContainsKey("fsustain") || named.ContainsKey("frelease"))
            return false;
        string? ampKey = id switch
        {
            "fattack" => "attack",
            "fdecay" => "decay",
            "fsustain" => "sustain",
            "frelease" => "release",
            _ => null,
        };
        return ampKey is not null && named.TryGetValue(ampKey, out value);
    }

    public static string Apply(PresetDocument doc, TrackCollection tracks, EditHistory history, SampleProvenance samples, Track? targetTrack = null,
        IProjectCustomDevices? custom = null)
    {
        switch (doc.Type)
        {
            case "builtin-effect":
            {
                if (targetTrack is null || !targetTrack.IsAvailable) return Loc.T("common.select_a_track_first");
                var devices = targetTrack.Devices;
                int di = devices.AddAudioEffectIndex(doc.BuiltinKind);
                if (di < 0) return Loc.T("persistence.preset.failed_to_add_device");
                ApplyEffectParameters(doc, doc.BuiltinKind, devices.GetAudioEffectParameterCount(di),
                    p => DeviceView.IsPresetParam(devices, di, p), p => devices.GetAudioEffectParameterName(di, p),
                    p => devices.GetAudioEffectParameterDefault(di, p), (p, value) => devices.SetAudioEffectParameter(di, p, value),
                    resetUnnamed: false);
                if (SupportsBandText(doc.BuiltinKind)) ApplyBandText(doc.BandText, devices, di);
                if (doc.BuiltinKind == 5) ApplyState(devices, di, doc.StateBase64);
                else if (doc.BuiltinKind == FusionKind) ApplyAudioEffectState(devices, di, doc.StateBase64);
                return "";
            }
            case "builtin-midi-effect":
            {
                if (targetTrack is null || !targetTrack.IsAvailable) return Loc.T("common.select_a_track_first");
                var devices = targetTrack.Devices;
                int mi = devices.AddMidiEffect(doc.BuiltinKind);
                if (mi < 0) return Loc.T("persistence.preset.failed_to_add_midi_effect");
                if (doc.NamedParams is { Count: > 0 } named)
                    ApplyMidiParameters(named, doc.BuiltinKind, devices.GetMidiEffectParameterCount(mi),
                        p => devices.GetMidiEffectParameterName(mi, p), p => devices.GetMidiEffectParameter(mi, p),
                        (p, value) => devices.SetMidiEffectParameter(mi, p, value));
                ApplyMidiState(devices, mi, doc.StateBase64, false);
                ApplyCustomScripts(doc, custom);
                return "";
            }
            case "builtin-instrument":
            {
                InstrumentKind kind = doc.BuiltinKind is >= 1 and <= 20
                    ? (InstrumentKind)doc.BuiltinKind : InstrumentKind.Synth;
                Track track = tracks.AddInstrument(kind);
                if (track.Id <= 0) return Loc.T("persistence.preset.failed_to_add_instrument");
                var devices = track.Devices;
                if (doc.NamedParams is { Count: > 0 })
                {
                    int pc = devices.GetPluginParameterCount(-1);
                    for (int i = 0; i < pc; i++)
                        if (devices.GetPluginParameterId(-1, i) is var pid && !InstrumentView.IsViewParam(pid)
                            && TrySamplerPresetParam(doc.BuiltinKind == SamplerModel.Kind, doc.NamedParams, pid, out var v))
                            devices.SetPluginParameter(-1, i, v);
                }
                if (doc.BuiltinKind == (int)InstrumentKind.Custom) return ApplyCustomInstrument(doc, track, custom, undoable: false);
                if (doc.BuiltinKind == SamplerModel.Kind)
                    return SamplerPresetSource.Apply(doc, track, history, samples, undoable: false);
                if (doc.BuiltinKind == Nota.Application.Twin.TwinMatrix.Kind) LoadTwinPatterns(doc, track);
                if (doc.BuiltinKind == 5) return LoadAuroraTables(doc, track, undoable: false);
                if (doc.BuiltinKind is 3 or 4)
                {
                    ApplyState(devices, -1, doc.StateBase64);
                    return LoadRackGrainSamples(doc, track, samples);
                }
                string mw = LoadMosaicProgram(doc, track);
                return mw.Length > 0 ? mw : LoadGrainSample(doc, (path, root) => SetTrackGrainSample(track, samples, path, root));
            }
            case "plugin-effect":
            {
                if (targetTrack is null || !targetTrack.IsAvailable) return Loc.T("common.select_a_track_first");
                int idx = PluginHost.FindIndex(doc.PluginId);
                if (idx < 0) return Loc.F("persistence.preset.plugin_not_installed", doc.PluginId);
                var devices = targetTrack.Devices;
                int di = devices.AddAudioPluginIndex(idx);
                if (di < 0) return Loc.T("persistence.preset.failed_to_load_plugin");
                ApplyState(devices, di, doc.StateBase64);
                return "";
            }
            case "plugin-instrument":
            {
                int idx = PluginHost.FindIndex(doc.PluginId);
                if (idx < 0) return Loc.F("persistence.preset.plugin_not_installed", doc.PluginId);
                Track track;
                try { track = tracks.AddPluginInstrument(idx); }
                catch (InvalidOperationException) { return Loc.T("persistence.preset.failed_to_load_instrument"); }
                ApplyState(track.Devices, -1, doc.StateBase64);
                return "";
            }
            default:
                return Loc.T("persistence.preset.unknown_preset_type");
        }
    }

    private static bool SetTrackGrainSample(Track track, SampleProvenance samples, string path, int root)
    {
        if (!track.SetGrainSample(path, root)) return false;
        if (track.TryGetGrainInfo(out var info)) samples.RememberSample(info.SampleId, path, keepBundleCopy: true);
        return true;
    }

    internal static string LoadGrainSample(PresetDocument doc, Func<string, int, bool> setSample)
    {
        if (doc.BuiltinKind != 10) return "";
        if (!string.IsNullOrEmpty(doc.GrainSample))
            return File.Exists(doc.GrainSample) && setSample(doc.GrainSample, doc.GrainRootNote ?? 60)
                ? "" : Loc.F("persistence.preset.couldnt_load_the_sample", Path.GetFileName(doc.GrainSample));

        // Factory presets render their source on first use.
        if (string.IsNullOrEmpty(doc.GrainSource)) return "";
        var src = Grain.GrainSources.ById(doc.GrainSource);
        var path = Grain.GrainSourceLibrary.Ensure(doc.GrainSource);
        if (src is null || path is null) return Loc.F("persistence.preset.couldnt_prepare_the_sample", doc.GrainSource);
        return setSample(path, src.Root) ? "" : Loc.F("persistence.preset.couldnt_load_the_sample", src.Name);
    }

    private static List<RackGrainSample>? CaptureRackGrainSamples(Track track, SampleProvenance sampleProvenance, int deviceIndex)
    {
        List<RackGrainSample>? samples = null;
        Capture(deviceIndex);
        return samples;

        void Capture(int rackAddress)
        {
            var rack = track.Devices.EffectRackAt(rackAddress);
            for (int chain = 0, count = rack.ChainCount; chain < count; chain++)
            {
                if (rack.TryGetChainGrainInfo(chain, out var grain) && grain.SampleId != 0
                    && sampleProvenance.GetSource(grain.SampleId) is { Length: > 0 } source)
                    (samples ??= new()).Add(new RackGrainSample { DeviceIndex = rackAddress, Chain = chain, Sample = source, RootNote = grain.RootNote });

                int kind = rack.GetChainInstrumentKind(chain);
                if (kind is 3 or 4) Capture(InstrumentRack.NestedRackAddress(chain));
            }
        }
    }

    private static string LoadRackGrainSamples(PresetDocument doc, Track track, SampleProvenance samples)
    {
        // The rack's Nota Mosaics read their SF2 from the browser's sample folders when it moved (specs/138).
        global::Nota.Infrastructure.SoundFonts.SoundFontRelink.RelinkMosaics(track, SoundFonts, _ => { });
        if (doc.RackGrainSamples is not { Count: > 0 }) return "";
        string? warning = null;
        foreach (var grain in doc.RackGrainSamples)
        {
            var rack = track.Devices.EffectRackAt(grain.DeviceIndex);
            if (!File.Exists(grain.Sample) || !rack.SetChainGrainSample(grain.Chain, grain.Sample, grain.RootNote))
                warning ??= Loc.F("persistence.preset.couldnt_load_the_sample", Path.GetFileName(grain.Sample));
            else if (rack.TryGetChainGrainInfo(grain.Chain, out var info))
                samples.RememberSample(info.SampleId, grain.Sample, keepBundleCopy: true);
        }
        return warning ?? "";
    }

    // A built-in instrument's parameters in place: the named ones, every other one back to its
    // default (the card size excepted). The Aurora path above shares it.
    private static void ApplyInstrumentParams(PresetDocument doc, DeviceChain devices)
    {
        int pc = devices.GetPluginParameterCount(-1);
        for (int i = 0; i < pc; i++)
        {
            string id = devices.GetPluginParameterId(-1, i);
            if (InstrumentView.IsViewParam(id)) continue;
            bool named = doc.NamedParams is { Count: > 0 } && doc.NamedParams.ContainsKey(id);
            devices.SetPluginParameter(-1, i, named ? doc.NamedParams![id] : devices.GetInstrumentParameterDefault(i));
        }
    }

    // Nota Aurora's imported tables into a preset: the frames, as base64 float32.
    private static List<PresetAuroraTable>? CaptureAuroraTables(Track track)
    {
        List<PresetAuroraTable>? list = null;
        var aurora = track.Aurora;
        for (int o = 0; o < 2; o++)
        {
            if (!aurora.TryGetTableInfo(o, out var info) || !info.HasTable) continue;
            var frames = aurora.ReadTable(o);
            if (frames.Length == 0) continue;
            var bytes = new byte[frames.Length * sizeof(float)];
            Buffer.BlockCopy(frames, 0, bytes, 0, bytes.Length);
            (list ??= new()).Add(new PresetAuroraTable
            {
                Osc = o, Name = info.Name, Origin = info.Origin, Frames = info.Frames, UseCustom = info.UseCustom,
                Data = Convert.ToBase64String(bytes),
            });
        }
        return list;
    }

    // A Nota Aurora preset sets exactly its tables: the ones it carries, and the built-in bank
    // on every oscillator it does not name (so a factory preset clears an imported table).
    private static string LoadAuroraTables(PresetDocument doc, Track track, bool undoable)
    {
        string warn = "";
        var aurora = track.Aurora;
        for (int o = 0; o < 2; o++)
        {
            var entry = doc.AuroraTables?.Find(x => x.Osc == o);
            if (entry is null)
            {
                if (aurora.TryGetTableInfo(o, out var cur))
                {
                    if (cur.HasTable) aurora.ClearTable(o);
                    else if (cur.Missing) aurora.SetMissing(o, "");
                    if (cur.UseCustom) aurora.SetSource(o, false, undoable && !cur.HasTable);
                }
                continue;
            }
            float[]? frames = null;
            try
            {
                var bytes = Convert.FromBase64String(entry.Data);
                if (entry.Frames is > 0 and <= 256 && bytes.Length == entry.Frames * 2048 * sizeof(float))
                {
                    frames = new float[bytes.Length / sizeof(float)];
                    Buffer.BlockCopy(bytes, 0, frames, 0, bytes.Length);
                }
            }
            catch (FormatException) { }
            if (frames is null || AuroraWavetable.FromFrames(frames, entry.Frames, entry.Name, entry.Origin, out var table) != AuroraWavetableResult.Ok
                || table is null)
            {
                warn = $"The preset's Osc {o + 1} table \"{entry.Name}\" couldn't be read.";
                continue;
            }
            using (table)
                aurora.SetTable(o, table, undoable);
            aurora.SetSource(o, entry.UseCustom);
        }
        return warn;
    }

    // A Nota Mosaic preset loads its program: a factory multisample (rendered on first use) or
    // the program text it carries. Loading itself runs in the background in the engine.
    private static string LoadMosaicProgram(PresetDocument doc, Track track) =>
        LoadMosaicProgram(doc, program => track.SetMosaicProgram(program));

    /// <summary>The SoundFonts in the browser's sample folders (specs/138): a preset whose SF2 moved
    /// reads the same-named file found there instead. Set once at start; null in tools and tests that don't scan.</summary>
    public static global::Nota.Application.ISoundFontLibrary? SoundFonts { get; set; }

    private static string LoadMosaicProgram(PresetDocument doc, Action<string> setProgram)
    {
        if (doc.BuiltinKind != MosaicModel.Kind) return "";
        if (!string.IsNullOrEmpty(doc.MosaicSource))
        {
            var prog = global::Nota.Infrastructure.Mosaic.MosaicSourceLibrary.Program(doc.MosaicSource);
            if (prog is null) return Loc.F("persistence.preset.couldnt_prepare_the_multisample", doc.MosaicSource);
            prog.Name = doc.DisplayName.Length > 0 ? doc.DisplayName : prog.Name;
            setProgram(prog.Serialize());
            return "";
        }
        if (!string.IsNullOrEmpty(doc.MosaicProgram))
            setProgram(global::Nota.Infrastructure.SoundFonts.SoundFontRelink.ResolveMosaic(doc.MosaicProgram, SoundFonts, _ => { }) ?? doc.MosaicProgram);
        return "";
    }

    /// <summary>Init for a built-in device in place: every parameter back to its default, as on a
    /// freshly added device (#57). An instrument goes through an empty preset, so it keeps its
    /// card size, a loaded sample (and the Sampler's / Rhythm's sample regions) like any preset.</summary>
    public static string ResetInPlace(Track track, EditHistory history, SampleProvenance samples, int deviceIndex, bool midiEffect)
    {
        if (!track.IsAvailable) return Loc.T("common.select_a_track_first");
        if (deviceIndex < 0)
        {
            string warn = ApplyInPlace(new PresetDocument { Type = "builtin-instrument", NamedParams = new() }, track, history, samples, -1);
            // Mosaic's sound is its program, not its params: Init empties it, as on a fresh Mosaic (#165).
            if (warn.Length == 0 && track.Devices.InstrumentKind == MosaicModel.Kind && track.GetMosaicProgram().Length > 0)
                track.SetMosaicProgram("");
            return warn;
        }
        var devices = track.Devices;
        if (midiEffect)
        {
            int pc = devices.GetMidiEffectParameterCount(deviceIndex);
            for (int i = 0; i < pc; i++)
                if (devices.GetMidiEffectParameterName(deviceIndex, i) != "View")   // the card size
                    devices.SetMidiEffectParameter(deviceIndex, i, devices.GetMidiEffectParameterDefault(deviceIndex, i));
        }
        else
        {
            int pc = devices.GetAudioEffectParameterCount(deviceIndex);
            for (int i = 0; i < pc; i++)
                if (DeviceView.IsPresetParam(devices, deviceIndex, i))
                    devices.SetAudioEffectParameter(deviceIndex, i, devices.GetAudioEffectParameterDefault(deviceIndex, i));
            int kind = devices.GetAudioEffectBuiltinKind(deviceIndex);
            if (SupportsBandText(kind)) ApplyBandText(null, devices, deviceIndex);
            if (kind == FusionKind) ApplyAudioEffectState(devices, deviceIndex, "");
        }
        return "";
    }

    private const int EqKind = 0;       // Nota EQ-8
    private const int DynEqKind = 13;   // Nota Dynamic EQ-8
    private static bool SupportsBandText(int builtinKind) => builtinKind == EqKind || builtinKind == DynEqKind;

    /// <summary>An EQ-8's band labels and notes for a preset (specs/049); null when it has none.</summary>
    private static List<PresetBandText>? CaptureBandText(DeviceChain devices, int deviceIndex)
    {
        List<PresetBandText>? list = null;
        for (int b = 0; b < 8; b++)
        {
            string label = devices.GetEqBandText(deviceIndex, b, 0), note = devices.GetEqBandText(deviceIndex, b, 1);
            if (label.Length > 0 || note.Length > 0) (list ??= new()).Add(new PresetBandText { Band = b + 1, Label = label, Note = note });
        }
        return list;
    }

    /// <summary>Give an EQ-8 exactly the preset's band labels and notes (null clears them all).</summary>
    private static void ApplyBandText(List<PresetBandText>? text, DeviceChain devices, int deviceIndex)
    {
        for (int b = 0; b < 8; b++)
        {
            var t = text?.Find(x => x.Band == b + 1);
            devices.SetEqBandText(deviceIndex, b, t?.Label ?? "", t?.Note ?? "");
        }
    }

    /// <summary>Applies a preset to an EXISTING instrument/device in place (no new track/
    /// device is created) — for the in-header preset picker. Built-in instruments reset all
    /// params to default first so the patch is clean; effects set the preset's named params.</summary>
    // A Nota Twin preset's patterns (a params-free state blob): applied after its params; a preset
    // without patterns leaves the track's own (a sound preset doesn't wipe a sequence). On a Twin
    // already there (undoable) the old patterns come back with the old sound on undo.
    private static void LoadTwinPatterns(PresetDocument doc, Track track, bool undoable = false)
    {
        if (string.IsNullOrEmpty(doc.StateBase64)) return;
        byte[] state;
        try { state = Convert.FromBase64String(doc.StateBase64); }
        catch (FormatException) { return; }
        if (undoable) track.SetInstrumentStateUndoable(state);
        else track.Devices.SetPluginState(-1, state);
    }

    public static string ApplyInPlace(PresetDocument doc, Track track, EditHistory history, SampleProvenance samples, int deviceIndex,
        IProjectCustomDevices? custom = null)
    {
        if (!track.IsAvailable) return Loc.T("common.select_a_track_first");
        var devices = track.Devices;
        switch (doc.Type)
        {
            case "builtin-instrument" when doc.BuiltinKind == (int)InstrumentKind.Custom &&
                devices.InstrumentKind == doc.BuiltinKind:
                return ApplyCustomInstrument(doc, track, custom, undoable: true);
            case "builtin-instrument" when doc.BuiltinKind == SamplerModel.Kind &&
                devices.InstrumentKind == SamplerModel.Kind && doc.StateBase64.Length != 0:
                return SamplerPresetSource.Apply(doc, track, history, samples, undoable: true);
            case "builtin-instrument" when devices.InstrumentKind == 5:
            {
                // Nota Aurora: the parameters and the imported tables are one undo step.
                history.BeginGroup();
                try
                {
                    var parms = new PresetDocument { Type = "builtin-instrument-params", NamedParams = doc.NamedParams };
                    ApplyInstrumentParams(parms, devices);
                    return LoadAuroraTables(doc, track, undoable: true);
                }
                finally { history.EndGroup(); }
            }
            case "builtin-instrument":
            {
                int kind = devices.InstrumentKind;
                if (kind is 3 or 4 && doc.BuiltinKind == kind)
                {
                    history.BeginGroup();
                    try
                    {
                        if (!string.IsNullOrEmpty(doc.StateBase64) && devices.EffectRackAt(-1).Checkpoint()) ApplyState(devices, -1, doc.StateBase64);
                        return LoadRackGrainSamples(doc, track, samples);
                    }
                    finally { history.EndGroup(); }
                }
                int pc = devices.GetPluginParameterCount(-1);
                // The Sampler's trim and loop points belong to the loaded sample, not the
                // sound: a preset that doesn't name them leaves them where they are. Likewise
                // a Rhythm voice's sample region (v{n}_start / _length / _reverse).
                bool sampler = kind == 1, rhythm = kind == 12;
                for (int i = 0; i < pc; i++)
                {
                    string id = devices.GetPluginParameterId(-1, i);
                    if (InstrumentView.IsViewParam(id)) continue;   // a preset keeps the card's S / L size
                    float nv = 0f;
                    bool named = doc.NamedParams is { Count: > 0 } && TrySamplerPresetParam(sampler, doc.NamedParams, id, out nv);
                    if (!named && sampler && id is "start" or "end" or "loopstart" or "loopend") continue;
                    if (!named && rhythm && (id.EndsWith("_start") || id.EndsWith("_length") || id.EndsWith("_reverse"))) continue;
                    float v = named ? nv : devices.GetInstrumentParameterDefault(i);
                    devices.SetPluginParameter(-1, i, v);
                }
                if (kind == Nota.Application.Twin.TwinMatrix.Kind) LoadTwinPatterns(doc, track, undoable: true);
                return kind == 10 ? LoadGrainSample(doc, (path, root) => SetTrackGrainSample(track, samples, path, root))
                     : kind == MosaicModel.Kind ? LoadMosaicProgram(doc, track) : "";
            }
            case "builtin-effect":
            {
                if (deviceIndex < 0) return Loc.T("persistence.preset.not_an_effect");
                int kind = devices.GetAudioEffectBuiltinKind(deviceIndex);
                if (kind == 5 && doc.BuiltinKind == 5 && !string.IsNullOrEmpty(doc.StateBase64))
                {
                    if (devices.EffectRackAt(deviceIndex).Checkpoint()) ApplyState(devices, deviceIndex, doc.StateBase64);
                    return "";
                }
                ApplyEffectParameters(doc, kind, devices.GetAudioEffectParameterCount(deviceIndex),
                    p => DeviceView.IsPresetParam(devices, deviceIndex, p), p => devices.GetAudioEffectParameterName(deviceIndex, p),
                    p => devices.GetAudioEffectParameterDefault(deviceIndex, p), (p, value) => devices.SetAudioEffectParameter(deviceIndex, p, value),
                    resetUnnamed: true);
                if (SupportsBandText(kind)) ApplyBandText(doc.BandText, devices, deviceIndex);
                if (kind == FusionKind) ApplyAudioEffectState(devices, deviceIndex, doc.StateBase64);
                return "";
            }
            case "builtin-midi-effect":
            {
                if (deviceIndex < 0) return Loc.T("persistence.preset.not_a_midi_effect");
                if (doc.NamedParams is { Count: > 0 } named)
                    ApplyMidiParameters(named, devices.GetMidiEffectKind(deviceIndex), devices.GetMidiEffectParameterCount(deviceIndex),
                        p => devices.GetMidiEffectParameterName(deviceIndex, p), p => devices.GetMidiEffectParameter(deviceIndex, p),
                        (p, value) => devices.SetMidiEffectParameter(deviceIndex, p, value),
                        p => devices.GetMidiEffectParameterDefault(deviceIndex, p));
                ApplyMidiState(devices, deviceIndex, doc.StateBase64, true);
                ApplyCustomScripts(doc, custom);
                return "";
            }
            case "plugin-effect":
                if (deviceIndex < 0) return Loc.T("persistence.preset.not_an_effect");
                ApplyState(devices, deviceIndex, doc.StateBase64);
                return "";
            case "plugin-instrument":
                ApplyState(devices, -1, doc.StateBase64);
                return "";
            default:
                return Loc.T("persistence.preset.preset_cant_be_applied_in");
        }
    }

    // A Custom instrument's preset: the state (which names its program, values and samples),
    // with the script and the samples it names. A script this Nota has not allowed stays off
    // until the user allows it, as one from a project does.
    private static bool CaptureCustomInstrument(PresetDocument doc, Track track, IProjectCustomDevices? custom)
    {
        if (custom is null) return false;
        doc.StateBase64 = Convert.ToBase64String(track.Devices.GetPluginState(-1));
        if (custom.CaptureDevice(track.Id, -1, 0) is { } sources)
        {
            doc.CustomScripts = new Dictionary<string, string>(sources.Scripts, StringComparer.Ordinal);
            doc.CustomSamples = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (fp, wav) in sources.Samples) doc.CustomSamples[fp] = Convert.ToBase64String(wav);
        }
        return true;
    }

    private static string ApplyCustomInstrument(PresetDocument doc, Track track, IProjectCustomDevices? custom, bool undoable)
    {
        if (custom is null || string.IsNullOrEmpty(doc.StateBase64)) return Loc.T("persistence.preset.custom_unavailable");
        byte[] state;
        try { state = Convert.FromBase64String(doc.StateBase64); }
        catch (FormatException) { return Loc.T("persistence.preset.custom_unavailable"); }
        var sampleFiles = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (fp, wav) in doc.CustomSamples ?? [])
        {
            try { sampleFiles[fp] = Convert.FromBase64String(wav); }
            catch (FormatException) { /* a damaged sample stays missing; the card says so */ }
        }
        custom.ApplySamples(sampleFiles);
        // One undo step that swaps the whole state back (a Custom instrument has no edit state).
        byte[] before = undoable ? track.Devices.GetPluginState(-1) : [];
        track.Devices.SetPluginState(-1, state);
        if (undoable) track.Rack.RecordChainInstrumentStateUndo(-1, before);
        custom.Apply(doc.CustomScripts ?? new Dictionary<string, string>());
        return "";
    }

    private static void ApplyState(DeviceChain devices, int deviceIndex, string base64)
    {
        if (string.IsNullOrEmpty(base64)) return;
        try { devices.SetPluginState(deviceIndex, Convert.FromBase64String(base64)); }
        catch { /* mismatched state — leave plugin at defaults */ }
    }

    private static byte[]? DecodeEffectState(string? base64)
    {
        if (string.IsNullOrEmpty(base64)) return [];
        try { return Convert.FromBase64String(base64); }
        catch (FormatException) { return null; }
    }

    private static void ApplyAudioEffectState(DeviceChain devices, int deviceIndex, string? base64)
    {
        if (DecodeEffectState(base64) is not { } state) return;
        if (state.Length > 0) devices.SetAudioEffectState(deviceIndex, state);
        else devices.SendAudioEffectAction(deviceIndex, 0, 0, 0);
    }

    private static string Sanitize(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Trim();
    }
}
