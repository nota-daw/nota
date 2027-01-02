// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// M7-6a/b/c: read/write the `.nota` project bundle. C# owns serialization; the
// engine never touches the file (see ARCHITECTURE.md § Project format). Save queries
// live engine state into a ProjectDocument, dumps referenced samples into
// `samples/` and plugin state blobs into `plugin-states/`, and writes
// project.json atomically (temp + rename) with an auto-backup; Load replays the
// document through the existing structural-edit ops. Covered: transport,
// tracks/mixer, sends+return buses, built-in Synth + Sampler, built-in devices
// (params+bypass), hosted AU/VST3 instruments + effects (by stable identifier +
// state blob), MIDI clips/notes, arrangement audio clips, session MIDI/audio
// slots. A plugin missing on the opening machine is reported as a warning and
// downgraded (instrument -> empty Synth; effect -> skipped), never crashing.

using Nota.Application.Samples;
using Nota.Engine;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nota.Application;

namespace Nota.Infrastructure;

public sealed record ProjectTarget(
    Action Reset,
    TrackCollection Tracks,
    Transport Transport,
    Mixer Mixer,
    MidiIo Midi,
    Session Session,
    AudioIo Audio,
    SampleProvenance Samples,
    // Where a SoundFont instrument whose file moved is looked for by name on load (specs/134).
    ISoundFontLibrary? SoundFonts = null,
    // Keeps the silent files that stand for missing samples while the engine streams them (#1573).
    SampleStreaming? Streaming = null);

public sealed partial class ProjectService
{
    /// <summary>On-disk format version. Files with a higher version are refused; older
    /// files are upgraded on Load via <see cref="ProjectMigrations"/>. v2 (M9-A4) adds
    /// automation lanes; v3 (M9-B4) adds hosted-plugin-param lanes (PluginParamId). To
    /// change the schema, bump this and append a migration (M7-9). v4 (M9-D) adds
    /// per-segment curvature (automationPoint.curve). v5 adds audio-clip pitch + warp
    /// (pitchSemitones / warpEnabled / warpMode / warpBeats). v6 adds warp markers.</summary>
    /// v18 (Phase 3) adds CV modulation: per-track LFO modulators + CV links to device params.
    /// v22 (specs/020) adds MIDI controller curves on MIDI clips and Session slot clips.
    /// v23 (specs/022) adds the Devices-panel fold on devices, MIDI effects and instruments.
    /// v25 (specs/044) adds references into rack chains (lanes, CV links, Arp CC targets) and
    /// chain children's sidechain keys / CC targets.
    /// v26 (specs/048) adds Preset on instruments, devices and MIDI effects.
    /// v27 (specs/046) adds Preview on hosted plug-ins: the picture of their window.
    /// v28 (specs/050) lets a sidechain key name one pad, chain or voice of its source.
    /// v29 (specs/067) adds Takes on audio tracks and TakeId on audio clips.
    /// v30 (specs/085) adds MidiOffsetMs and ArticulationMap on tracks and Articulation on notes.
    /// v31 (specs/053) adds Wavetables on Nota Aurora: its imported tables, as samples.
    /// v32 (specs/089) adds Cue on tracks and CueVolume on the mixer.
    /// v33 (specs/086) adds the optional tempo map and curve handles.
    /// v34 (specs/099) makes tempo the master track's Tempo automation lane.
    /// v35 (specs/103) adds FollowBypass on Session slots.
    /// v36 (specs/115) adds MidiInputs on tracks, ExternalMidi on instruments and the project's
    /// MidiOutputRoles.
    /// v37 (#1110) adds independent MainOutput, internal MidiFromTracks lists and Master CV routing.
    /// v38 (specs/127) adds the project's embedded scripts and user tools (Scripting, scripting/).
    /// v39 (specs/145) adds curves to the stages of an audio clip's ADSR.
    /// v40 (specs/142) adds Id on automation lanes, NextLaneId and ReturnTrack on send lanes.
    /// v41 (specs/153) adds Active on tracks: an older build would play the ones that are off.
    /// v42 (specs/155) adds AraVersion on audio clips and takes, and ARA edits in a plug-in's state,
    /// which an older build would hand to the plug-in as they are.
    /// v43 (specs/164) adds automation lanes on CV nodes, which an older build cannot place.
    /// v44 (specs/166) plays send lanes and adds Overridden on them: an older build would not play them.
    public const int CurrentFormatVersion = 44;

    /// <summary>Manifest file name inside the bundle folder.</summary>
    public const string ManifestName = "project.json";

    // The v25 rack-link document stores MIDI rack index i as this value minus i.
    private const int MidiRackHostBase = -1000;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    // --- capture (engine -> document) --------------------------------------

    private static int? CaptureMainOutput(Track track, Track master, Dictionary<int, int> indices, List<string> warnings)
    {
        int destination = track.GetMainOutput();
        if (destination == -2) return null;
        if (destination == -1) return -1;
        if (destination == master.Id) return -2;
        if (indices.TryGetValue(destination, out int index)) return index;
        warnings.Add($"Main destination {destination} on track {track.Id} is missing; its main output was saved disconnected.");
        return -1;
    }

    /// <summary>Snapshots the engine's current state into a document. Content the
    /// format can't represent yet (hosted plugins) is appended to
    /// <paramref name="warnings"/>. Referenced samples are recorded in
    /// <see cref="ProjectDocument.SampleRefs"/> for <see cref="Save"/> to write.
    /// <paramref name="contentNames"/> = false names binaries by session id instead of by
    /// content hash — cheap, for change detection only; such a document must not be saved.</summary>
    public static ProjectDocument Capture(ProjectTarget target, TransportState transportState, List<string> warnings,
                                         bool contentNames = true, bool includeEditorPreviews = true)
    {
        var tracks = target.Tracks;
        var transport = target.Transport;
        var mixer = target.Mixer;
        var midi = target.Midi;
        var session = target.Session;
        var audioIo = target.Audio;
        var samples = target.Samples;
        var master = tracks.Master;
        var meterMarkers = System.Array.ConvertAll(transport.GetMeterMarkers(),
            m => new MeterMarkerDto(m.Bar, m.Numerator, m.Denominator, m.ClickCount, m.ClickAccents, m.GridCount, m.GridAccents));

        var doc = new ProjectDocument
        {
            SessionNames = !contentNames,
            // Not an edit by itself: adding a lane and undoing it leaves the project as saved.
            NextLaneId = contentNames ? tracks.NextAutomationLaneId : null,
            SceneCount = session.SceneCount,
            MidiOutputRoles = midi.GetRoles() is { Count: > 0 } roles   // specs/115 (v36)
                ? roles.Select(r => new MidiOutputRoleDto { Id = r.Id, Name = r.Name, OutputUid = r.OutputUid is { Length: > 0 } u ? u : null, OutputName = r.OutputName is { Length: > 0 } o ? o : null }).ToList()
                : null,
            Session = CaptureSession(session),
            Transport = new TransportDto
            {
                Bpm = transport.IsTempoAutomated ? transport.TempoAt(0) : transportState.Bpm,
                MasterVolume = transportState.MasterVolume,
                MetronomeOn = transportState.MetronomeOn,
                LoopOn = transportState.LoopOn,
                LoopStart = transport.LoopEnd > transport.LoopStart ? transport.LoopStart : null,
                LoopEnd = transport.LoopEnd > transport.LoopStart ? transport.LoopEnd : null,
                TimeSigNumerator = transportState.TimeSigNumerator,
                TimeSigDenominator = transportState.TimeSigDenominator,
                MeterMarkers = meterMarkers.Length > 0 ? meterMarkers : null,
                Key = Nota.Application.Samples.MusicalKey.FromCode(transportState.Key)?.Short,
            },
            Mixer = new MixerDto
            {
                PanLaw = mixer.PanLaw == Nota.Engine.PanLaw.Stereo ? "stereo" : "balance",
                PanLawLegacy = transportState.PanLawLegacy,
                CueVolume = Math.Abs(mixer.CueVolume - 1f) > 1e-6f ? mixer.CueVolume : null,
            },
            // Always written ([] when none), so a load can tell "no sections" from "older file".
            Sections = transport.GetSections().Select(s => new SectionDto { Start = s.StartBeat, Length = s.LengthBeats, Name = s.Name }).ToList(),
        };

        int trackCount = tracks.Count;
        // Track id -> document index, for resolving cross-track references (sidechain, Phase B).
        var liveTracks = new List<(Track Track, TrackSnapshot Info)>(trackCount);
        var idToIndex = new Dictionary<int, int>(trackCount);
        for (int i = 0; i < trackCount; i++)
            if (tracks.At(i) is { } tr && tr.TryGetSnapshot(out var ti0))
            {
                idToIndex[ti0.Id] = liveTracks.Count;
                liveTracks.Add((tr, ti0));
            }

        CaptureTracks(target, doc, warnings, liveTracks, idToIndex, includeEditorPreviews, includeContent: true);

        // Master-volume automation (graph-level, format v7).
        doc.MasterVolumeAutomation = new List<AutomationPointDto>(
            System.Array.ConvertAll(mixer.GetMasterVolumeAutomation(), AutomationPointDto.FromEngine));

        // Master effect chain + its name/colour.
        CaptureCv(master, master.Id, idToIndex, out var masterMods, out var masterCv);
        doc.Master = new MasterDto
        {
            Name = master.Name is { Length: > 0 } mName ? mName : null,
            ColorIndex = master.ColorIndex,
            Devices = CaptureDevices(master.Devices, doc, idToIndex, warnings, "Master", includeEditorPreviews),
            Modulators = masterMods.Count > 0 ? masterMods : null,
            CvLinks = masterCv.Count > 0 ? masterCv : null,
            NestedSidechains = NestedLinks(master, idToIndex).Item1,   // keys inside the master's racks
            Automation = AutomationLaneState.Capture(master, idToIndex) is { Count: > 0 } masterLanes ? masterLanes : null,
            Pan = mixer.MasterPan is var mPan && mPan != 0f ? mPan : null,
        };

        return doc;
    }

    // CV sources are owned identically by ordinary tracks and the Master.
    private static void RestoreCvSources(Track owner, List<ModulatorDto> modulators,
        List<CvLinkDto> links, List<(Track owner, CvLinkDto dto, int modId)> cvLinkDeferred, AutomationLaneState lanes, List<string> warnings)
    {
        var mod = owner.Modulation;
        var modIdMap = new Dictionary<int, int>();
        foreach (var m in modulators)
        {
            var settings = new ModulatorSettings(m.Waveform, m.TempoSync, m.RateHz, m.RateSyncBeats, m.Depth, m.Phase,
                m.Attack, m.Release, m.Decay, m.Sustain, m.MathOffset, m.ScopeWindowMs, m.ScopeSync,
                m.ScopeWindowBeats, m.ScopeZoom, m.ScopeTrigger, m.ScopeHeight);
            int newId = mod.RestoreModulator((ModulatorKind)m.Kind, settings);
            if (newId < 0) { warnings.Add("Couldn't recreate a modulator."); continue; }
            modIdMap[m.Id] = newId;
        }
        lanes.UseModulators(owner, modIdMap);
        // Math/Scope inputs reference other modulators by id → remap after all exist.
        foreach (var m in modulators)
        {
            var kind = (ModulatorKind)m.Kind;
            if (!modIdMap.TryGetValue(m.Id, out int target)) continue;
            if (kind is ModulatorKind.Math or ModulatorKind.Scope)
                mod.SetModulatorInput(target, ModulatorInput.A, modIdMap.GetValueOrDefault(m.InputA, -1));
            if (kind == ModulatorKind.Math)
                mod.SetModulatorInput(target, ModulatorInput.B, modIdMap.GetValueOrDefault(m.InputB, -1));
        }
        // Links are deferred: a cross-track target may be a track created later. Param
        // sources need no modulator; modulator sources remap the saved id.
        foreach (var l in links)
            if (l.SourceKind == 1) cvLinkDeferred.Add((owner, l, -1));
            else if (modIdMap.TryGetValue(l.Source, out int src)) cvLinkDeferred.Add((owner, l, src));
    }


    private static void CaptureCv(Track owner, int masterId, Dictionary<int, int> idToIndex,
        out List<ModulatorDto> modulators, out List<CvLinkDto> links)
    {
        var mod = owner.Modulation;
        modulators = new(); links = new();
        int modCount = mod.Count;
        for (int m = 0; m < modCount; m++)
        {
            if (mod.GetModulatorState(m) is not { } state) continue;
            var s = state.Settings;
            modulators.Add(new ModulatorDto
            {
                Id = state.Id,
                Kind = (int)state.Kind,
                Waveform = s.Waveform,
                TempoSync = s.TempoSync,
                RateHz = s.RateHz,
                RateSyncBeats = s.RateSyncBeats,
                Depth = s.Depth,
                Phase = s.Phase,
                Attack = s.Attack,
                Release = s.Release,
                Decay = s.Decay,
                Sustain = s.Sustain,
                InputA = state.InputA,
                InputB = state.InputB,
                MathOffset = s.MathOffset,
                ScopeWindowMs = s.ScopeWindowMs,
                ScopeSync = s.ScopeSync,
                ScopeWindowBeats = s.ScopeWindowBeats,
                ScopeZoom = s.ScopeZoom,
                ScopeTrigger = s.ScopeTrigger,
                ScopeHeight = s.ScopeHeight,
            });
        }
        int cvCount = mod.CvLinkCount;
        for (int c = 0; c < cvCount; c++)
        {
            if (mod.GetCvRoute(c) is not { } link) continue;
            var route = link.Route;
            int tgtId = route.TargetTrack;   // -1 = self
            links.Add(new CvLinkDto
            {
                SourceChain = route.SourceChain >= 0 ? route.SourceChain : null,
                SourceSlot = route.SourceChain >= 0 ? route.SourceSlot : null,
                TargetChain = route.TargetChain >= 0 ? route.TargetChain : null,
                TargetSlot = route.TargetChain >= 0 ? route.TargetSlot : null,
                Source = route.SourceMod,
                SourceKind = route.SourceKind,
                SourceDevice = route.SourceDevice,
                SourceParam = route.SourceParam,
                TargetKind = route.TargetKind,
                TargetTrack = tgtId == masterId ? -2 : tgtId >= 0 && idToIndex.TryGetValue(tgtId, out var tix) ? tix : -1,
                Device = route.TargetDevice,
                Param = route.TargetParam,
                Depth = route.Depth,
                Mode = route.Mode,
                Base = link.Base,
            });
        }

    }

    // Capture a track's device chain (built-in params / plugin identity+state / rack blob,
    // plus sidechain routing as a doc index). Shared by tracks and the master.
    // A device's preset tag (specs/048): what it was loaded from and the values it left.
    private static PresetTagDto? CapturePresetTag(DeviceChain devices, PresetSurfaceKind surface, int index)
        => devices.GetPresetTagInfo(devices.GetPresetTag(surface, index)) is { Id.Length: > 0 } tag
            ? new PresetTagDto { Id = tag.Id, Name = tag.Name, Loaded = tag.Loaded } : null;

    private static void ApplyPresetTag(DeviceChain devices, PresetSurfaceKind surface, int index, PresetTagDto? tag)
    {
        if (tag is { Id.Length: > 0 })
            devices.SetPresetTag(surface, index, tag.Id, tag.Name, tag.Loaded.Length > 0 ? tag.Loaded : null);
    }

    private static List<DeviceDto> CaptureDevices(DeviceChain devices, ProjectDocument doc,
                                                  Dictionary<int, int> idToIndex, List<string> warnings, string label,
                                                  bool includeEditorPreviews)
    {
        var list = new List<DeviceDto>();
        int deviceCount = devices.AudioEffectCount;
        for (int d = 0; d < deviceCount; d++)
        {
            int bk = devices.GetAudioEffectBuiltinKind(d);
            var dev = new DeviceDto { BuiltinKind = bk, Bypassed = devices.IsAudioEffectBypassed(d), Folded = devices.IsDeviceFolded(d) };
            // Source as a doc index, its part as an index on that track; a key whose part is
            // gone (Missing) saves as no key (specs/050).
            var key = devices.GetAudioEffectSidechainKey(d);
            int si = -1;
            bool keyed = key is { SourceTrackId: >= 0 } k && k.Part != SidechainKey.Missing && idToIndex.TryGetValue(k.SourceTrackId, out si);
            dev.SidechainSource = keyed ? si : -1;
            dev.SidechainPart = keyed ? key!.Value.Part : -1;
            dev.SidechainGain = devices.GetAudioEffectSidechainGain(d);
            dev.SidechainMix = devices.GetAudioEffectSidechainMix(d);
            dev.SidechainTapPre = devices.GetAudioEffectSidechainTapPre(d);
            if (bk < 0) // hosted plugin
            {
                string pid = devices.GetAudioEffectPluginId(d);
                if (pid.Length == 0)
                {
                    warnings.Add($"{label}: plugin effect \"{devices.GetAudioEffectName(d)}\" couldn't be identified and was skipped.");
                    continue;
                }
                dev.PluginId = pid;
                dev.State = RegisterBlob(doc, devices.GetPluginState(d, includeEditorPreviews));
                if (devices.HasUnsavedAraEdits(d))
                    warnings.Add($"{label}: \"{devices.GetAudioEffectName(d)}\" couldn't store its latest edits of the clips. The last ones it stored were saved.");
            }
            else if (bk == 5) // Audio Effect Rack: structural blob
            {
                dev.State = RegisterBlob(doc, devices.GetPluginState(d, includeEditorPreviews));
            }
            else // built-in: generic params (+ an optional state blob, e.g. the looper's PCM)
            {
                int pc = devices.GetAudioEffectParameterCount(d);
                dev.Params = new float[pc];
                for (int p = 0; p < pc; p++) dev.Params[p] = devices.GetAudioEffectParameter(d, p);
                dev.State = RegisterBlob(doc, devices.GetAudioEffectState(d));
            }
            dev.Preset = CapturePresetTag(devices, PresetSurfaceKind.Effect, d);
            if (includeEditorPreviews) dev.Preview = RegisterBlob(doc, devices.GetPluginPreview(d));
            list.Add(dev);
        }
        return list;
    }

    // Recreate a device chain onto a track (or the master). Sidechain sources are deferred
    // (resolved once every track exists).
    // Links on devices inside the track's racks that the rack blob can't hold (specs/044): a
    // chain child's sidechain key (source as a doc index) and a chain MIDI effect's CC target.
    private static void SaveNestedLinks(Track track, TrackDto t, Dictionary<int, int> idToIndex)
    {
        var (scs, ccs) = NestedLinks(track, idToIndex);
        t.NestedSidechains = scs;
        t.NestedCcRoutes = ccs;
    }

    private static (List<NestedSidechainDto>?, List<NestedCcRouteDto>?) NestedLinks(Track track, Dictionary<int, int> idToIndex)
    {
        var devices = track.Devices;
        var scs = new List<NestedSidechainDto>();
        var ccs = new List<NestedCcRouteDto>();
        void Rack(int host, int chains, System.Func<int, int> devCount, System.Func<int, int> midiCount, bool hasInstrument)
        {
            for (int c = 0; c < chains; c++)
            {
                int n = devCount(c);
                for (int slot = hasInstrument ? -1 : 0; slot < n; slot++)
                    if (devices.GetRackChainSidechain(host, c, slot) is { SourceTrack: >= 0 } sc
                        && idToIndex.TryGetValue(sc.SourceTrack, out int src)
                        && devices.GetRackChainSidechainPart(host, c, slot, -1) is var part && part != SidechainKey.Missing)
                        scs.Add(new NestedSidechainDto { Host = host, Chain = c, Slot = slot, Source = src, Part = part, TapPre = sc.TapPre, GainDb = sc.GainDb, Mix = sc.Mix });
                int mn = midiCount(c);
                for (int i = 0; i < mn; i++)
                    if (devices.GetRackChainMidiCcDestination(host, c, i) is { } d && (d.Device >= 0 || d.Chain >= 0) && d.Parameter >= 0)
                        ccs.Add(new NestedCcRouteDto { Host = host, Chain = c, Index = i, DestDevice = d.Device, DestChain = d.Chain, DestSlot = d.Slot, Param = d.Parameter, Depth = d.Depth });
            }
        }
        if (devices.InstrumentKind is 3 or 4 && track.Rack.ChainCount > 0)   // 0 unless the instrument is a rack
            Rack(-1, track.Rack.ChainCount, c => track.Rack.GetChainDeviceCount(c), c => track.Rack.GetChainMidiCount(c), true);
        int devs = devices.AudioEffectCount;
        for (int d = 0; d < devs; d++)
            if (devices.GetAudioEffectBuiltinKind(d) == 5)
            {
                var effectRack = devices.EffectRackAt(d);
                Rack(d, effectRack.ChainCount, c => effectRack.GetChainDeviceCount(c), _ => 0, false);
            }
        int mids = devices.MidiEffectCount;
        for (int m = 0; m < mids; m++)
            if (devices.GetMidiEffectKind(m) == 6)
            {
                var midiRack = devices.MidiRackAt(m);
                Rack(MidiRackHostBase - m, midiRack.ChainCount, _ => 0, c => midiRack.GetChainDeviceCount(c), false);
            }
        return (scs.Count > 0 ? scs : null, ccs.Count > 0 ? ccs : null);
    }

    private static void ApplyDevices(Track track, IEnumerable<DeviceDto> deviceDtos,
                                     string bundleDir, List<(Track track, int dev, int srcIndex, int part)> scDeferred, List<string> warnings, string label)
    {
        var devices = track.Devices;
        byte[] ReadEffectState(int di, string rel) => ReadState(bundleDir, rel, $"{label}: \"{devices.GetAudioEffectName(di)}\"", warnings);
        foreach (var d in deviceDtos)
        {
            int di;
            if (d.BuiltinKind < 0) // hosted plugin
            {
                if (d.PluginId is not { Length: > 0 } pid) continue;
                int idx = PluginHost.FindIndex(pid);
                di = idx >= 0 ? devices.AddAudioPluginIndex(idx) : -1;
                if (di < 0)
                {
                    di = devices.AddMissingAudioPluginIndex(pid);   // keeps its place and state for the next save (specs/155)
                    if (di < 0) { warnings.Add($"Plugin effect \"{pid}\" isn't installed and was skipped."); continue; }
                    warnings.Add($"Plugin effect \"{devices.GetAudioEffectName(di)}\" isn't installed. Its settings are kept.");
                }
                if (d.State is { } stateRel)
                {
                    var blob = ReadEffectState(di, stateRel);
                    if (blob.Length > 0) devices.SetPluginState(di, blob);
                }
            }
            else
            {
                di = devices.AddAudioEffectIndex(d.BuiltinKind);
                if (di < 0) { warnings.Add($"Couldn't recreate a device (kind {d.BuiltinKind})."); continue; }
                if (d.BuiltinKind == 5)
                {
                    if (d.State is { } rackRel)
                    {
                        var blob = ReadEffectState(di, rackRel);
                        if (blob.Length > 0) devices.SetPluginState(di, blob);
                    }
                }
                else
                {
                    int pc = devices.GetAudioEffectParameterCount(di);
                    for (int p = 0; p < d.Params.Length && p < pc; p++) devices.SetAudioEffectParameter(di, p, d.Params[p]);
                    // Nota EQ-3 appended Range (the fader law); a save without it was made in the Classic ±15 dB law.
                    if (d.BuiltinKind == 16 && d.Params.Length <= 10 && pc > 10) devices.SetAudioEffectParameter(di, 10, 0f);
                    if (d.State is { } devRel)
                    {
                        var blob = ReadEffectState(di, devRel);
                        if (blob.Length > 0) devices.SetAudioEffectState(di, blob);
                    }
                }
            }
            if (d.Bypassed) devices.SetAudioEffectBypassed(di, true);
            if (d.Folded) devices.SetDeviceFolded(di, true);
            ApplyPresetTag(devices, PresetSurfaceKind.Effect, di, d.Preset);
            if (d.Preview is { } previewRel) devices.SetPluginPreview(di, ReadPreview(bundleDir, previewRel));
            if (d.SidechainSource >= 0) scDeferred.Add((track, di, d.SidechainSource, d.SidechainPart));
            devices.SetAudioEffectSidechainGain(di, d.SidechainGain);
            devices.SetAudioEffectSidechainMix(di, d.SidechainMix);
            devices.SetAudioEffectSidechainTapPre(di, d.SidechainTapPre);
        }
    }

    // --- apply (document -> engine) ----------------------------------------

    /// <summary>Rebuilds the engine from a document. Resets the engine first, so
    /// call after the user confirms discarding the current project. Transport is
    /// NOT applied here (the UI applies it via its view-model so controls update),
    /// except the tempo as a baseline for the clips.
    /// <paramref name="bundleDir"/> resolves sample paths. Returns warnings for
    /// content downgraded on load.</summary>
    public static IReadOnlyList<string> Apply(ProjectDocument doc, ProjectTarget target, string bundleDir)
    {
        // A plug-in that froze Nota while loading last time comes up "couldn't load" rather than
        // freezing it again on the way in (#979, specs/113); its card offers Try again.
        PluginHost.SetAutoloadScope(true);
        try { return ApplyDocument(doc, target, bundleDir); }
        finally { PluginHost.SetAutoloadScope(false); }
    }

    private static IReadOnlyList<string> ApplyDocument(ProjectDocument doc, ProjectTarget target, string bundleDir)
    {
        var tracks = target.Tracks;
        var transport = target.Transport;
        var mixer = target.Mixer;
        var midi = target.Midi;
        var session = target.Session;
        var audioIo = target.Audio;
        var samples = target.Samples;
        var warnings = new List<string>();

        target.Reset();
        using var bundle = new BundleSamples(doc, bundleDir, audioIo, target.Streaming, warnings);
        var master = tracks.Master;
        if (doc.Transport.TimeSigNumerator > 0 && doc.Transport.TimeSigDenominator > 0)
            transport.SetTimeSignature(doc.Transport.TimeSigNumerator, doc.Transport.TimeSigDenominator);
        if (doc.Transport.MeterMarkers is { Length: > 0 } markers
            && !transport.TrySetMeterMarkers(System.Array.ConvertAll(markers,
                m => new Nota.Engine.MeterMarker(m.Bar, m.Numerator, m.Denominator, m.ClickCount, m.ClickAccents, m.GridCount, m.GridAccents))))
            warnings.Add("The project's time-signature markers could not be loaded.");

        // The saved tempo before any clip (specs/067): take lanes lay their comp out on it, so a
        // section the user moved isn't mistaken for one still on its take when the UI's tempo lands.
        if (doc.Transport.Bpm > 0) transport.SetBpm(doc.Transport.Bpm);
        // The master Tempo lane (specs/099) before any clip too: clips are saved on its beats.
        var masterLanes = doc.Master?.Automation ?? new List<AutomationLaneDto>();
        var laneState = new AutomationLaneState(tracks, doc, warnings);
        laneState.Apply(master, masterLanes.Where(l => l.Target == (int)Nota.Engine.AutomationTarget.Tempo));

        // The loop: its region as saved (#455) and whether it's on; the transport bar reads both back.
        if (doc.Transport.LoopStart is double ls && doc.Transport.LoopEnd is double le && le > ls)
            transport.SetLoop(doc.Transport.LoopOn, ls, le);
        else
            transport.SetLoop(doc.Transport.LoopOn, transport.LoopStart, transport.LoopEnd);

        // Pan law (specs/006) first, as the baseline rather than an undo step. A missing mixer
        // is a pre-v21 project: Balance, so the mix sounds as it was saved.
        mixer.SetPanLaw(ParsePanLaw(doc.Mixer?.PanLaw, warnings), checkpoint: false);
        // The Cue level (specs/089): a listening level, not part of the mix — no undo step.
        mixer.SetCueVolume(doc.Mixer?.CueVolume is float cv && float.IsFinite(cv) ? Math.Clamp(cv, 0f, 2f) : 1f);

        // Arrangement sections (specs/016), also a baseline. A file from before they moved into
        // the project keeps them in the bundle's sidecar.
        var sections = doc.Sections ?? ReadLegacySections(bundleDir);
        transport.SetSections(sections.Select(d => new ArrangementSection(d.Start, d.Length, d.Name ?? "")).ToList(), checkpoint: false);

        // Restore the scene count before tracks so their session slots size to it (the doc may
        // hold more/fewer scenes than the fresh default after add/remove-scene edits).
        while (session.SceneCount < doc.SceneCount) session.AddScene();
        while (session.SceneCount > doc.SceneCount && session.SceneCount > 1) session.RemoveScene(session.SceneCount - 1);
        ApplySession(session, doc.Session);

        // Project MIDI output roles first (specs/115): External MIDI tracks that follow one take its port.
        if (doc.MidiOutputRoles is { Count: > 0 } docRoles)
            midi.SetRoles(docRoles.Where(r => r.Id.Length > 0)
                .Select(r => new Nota.Engine.MidiRoleInfo(r.Id, r.Name, r.OutputUid ?? "", r.OutputName ?? "")).ToList());

        RestoreTracks(target, doc, bundleDir, warnings, laneState: laneState, bundle: bundle);

        // Master-volume automation (graph-level, format v7).
        if (doc.MasterVolumeAutomation.Count > 0)
            mixer.SetMasterVolumeAutomation(
                doc.MasterVolumeAutomation.ConvertAll(p => p.ToEnginePoint()).ToArray());

        return warnings;
    }

    // --- disk I/O ----------------------------------------------------------

    /// <summary>Writes the document (and its referenced samples) into the `.nota`
    /// bundle folder. Binaries are content-named, so ones already on disk are skipped;
    /// each new one is written temp + rename. Atomic manifest (temp + rename); backs up
    /// any existing manifest into <c>backups/</c> (unless the bundle keeps a version history);
    /// then deletes binaries the manifest no
    /// longer references. Sample data is read through <paramref name="audio"/> on the
    /// project that supplied the capture.</summary>
    public static void Save(ProjectDocument doc, string bundleDir, AudioIo audio, List<string>? warnings = null)
    {
        if (doc.SessionNames) throw new InvalidOperationException("A change-detection capture cannot be saved.");
        if (doc.SampleRefs.Count > 0)
        {
            Directory.CreateDirectory(Path.Combine(bundleDir, BundleContent.SamplesDir));
            foreach (var kv in doc.SampleRefs)
                if (BundleSamples.IsMissing(kv.Value, out var missing)) CopyMissing(missing, ResolveInBundle(bundleDir, kv.Key), warnings);
                else if (!WriteSampleWav(audio, kv.Value, ResolveInBundle(bundleDir, kv.Key)))
                    warnings?.Add("The audio of a sample could not be read, because its file was changed or removed, and was not saved.");
        }
        SaveManifestAndState(doc, bundleDir);
    }

    internal static void SaveManifestAndState(ProjectDocument doc, string bundleDir)
    {
        if (doc.SessionNames)
            throw new InvalidOperationException("A change-detection capture (contentNames: false) can't be saved.");
        Directory.CreateDirectory(bundleDir);

        if (doc.TableRefs.Count > 0)
        {
            Directory.CreateDirectory(Path.Combine(bundleDir, BundleContent.SamplesDir));
            foreach (var kv in doc.TableRefs)
            {
                string path = ResolveInBundle(bundleDir, kv.Key);
                if (File.Exists(path) && new FileInfo(path).Length >= kv.Value.Length * sizeof(float)) continue;
                BundleContent.WriteAtomic(path, tmp => AuroraTableWav.Write(tmp, kv.Value));
            }
        }

        if (doc.StateBlobs.Count > 0)
        {
            Directory.CreateDirectory(Path.Combine(bundleDir, BundleContent.StatesDir));
            foreach (var kv in doc.StateBlobs)
            {
                string path = ResolveInBundle(bundleDir, kv.Key);
                if (File.Exists(path) && new FileInfo(path).Length == kv.Value.Length) continue;
                BundleContent.WriteAtomic(path, tmp => File.WriteAllBytes(tmp, kv.Value));
            }
        }

        foreach (var (rel, bytes) in doc.ScriptBlobs)
        {
            string path = ResolveInBundle(bundleDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (File.Exists(path) && new FileInfo(path).Length == bytes.Length) continue; // named by its content
            BundleContent.WriteAtomic(path, tmp => File.WriteAllBytes(tmp, bytes));
        }

        foreach (var (rel, text) in doc.ScriptSources)
        {
            string path = ResolveInBundle(bundleDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (File.Exists(path) && File.ReadAllText(path) == text) continue;
            BundleContent.WriteAtomic(path, tmp => File.WriteAllText(tmp, text));
        }

        string manifest = Path.Combine(bundleDir, ManifestName);
        if (File.Exists(manifest) && !ProjectHistory.HasHistory(bundleDir))   // the version history supersedes backups/
        {
            string backups = Path.Combine(bundleDir, "backups");
            Directory.CreateDirectory(backups);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            File.Copy(manifest, Path.Combine(backups, $"project-{stamp}.json"), overwrite: true);
        }

        string tmp = manifest + ".tmp";
        File.WriteAllText(tmp, SerializeManifest(doc));
        File.Move(tmp, manifest, overwrite: true); // atomic replace (NFR-8)

        // Only now that the new manifest is in place: nothing on disk points at these any more.
        BundleContent.PruneUnreferenced(bundleDir, doc);
        // The sections now live in the manifest; a leftover sidecar would only mislead an older build.
        try { File.Delete(Path.Combine(bundleDir, LegacySectionsSidecar)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Where builds before specs/016 kept the arrangement sections, next to the manifest.</summary>
    public const string LegacySectionsSidecar = "sections.json";

    // Sections of a project saved before they moved into the manifest (absent / corrupt → none).
    private static List<SectionDto> ReadLegacySections(string bundleDir)
    {
        string path = Path.Combine(bundleDir, LegacySectionsSidecar);
        if (!File.Exists(path)) return new();
        try { return JsonSerializer.Deserialize<List<SectionDto>>(File.ReadAllText(path)) ?? new(); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return new(); }
    }

    /// <summary>Serializes just the manifest JSON (same options Save uses). Used by
    /// autosave to detect whether the project changed since the last snapshot (M7-7).</summary>
    public static string SerializeManifest(ProjectDocument doc) => JsonSerializer.Serialize(doc, JsonOpts);

    /// <summary>Reads and validates the document from a `.nota` bundle folder.</summary>
    public static ProjectDocument Load(string bundleDir)
    {
        string manifest = Path.Combine(bundleDir, ManifestName);
        if (!File.Exists(manifest))
            throw new FileNotFoundException($"No {ManifestName} in {bundleDir}", manifest);

        // Parse to the raw JSON tree first: the version gate + migrations (M7-9)
        // run before deserialization, since an older shape may not map onto the
        // current DTOs. Unknown fields still survive via [JsonExtensionData].
        var root = JsonNode.Parse(File.ReadAllText(manifest)) as JsonObject
                   ?? throw new InvalidDataException("Empty or invalid project.json.");
        int version = root["formatVersion"]?.GetValue<int>() ?? 1;
        if (version > CurrentFormatVersion)
            throw new NotSupportedException(
                $"This project uses format v{version}, but this build supports up to v{CurrentFormatVersion}. Update Nota to open it.");
        root = ProjectMigrations.Migrate(root); // no-op at v1; upgrades older files in future
        return root.Deserialize<ProjectDocument>(JsonOpts)
               ?? throw new InvalidDataException("Empty or invalid project.json.");
    }

    // --- helpers -----------------------------------------------------------

    private static Nota.Engine.PanLaw ParsePanLaw(string? value, List<string> warnings)
    {
        switch (value)
        {
            case null or "balance": return Nota.Engine.PanLaw.Balance;
            case "stereo": return Nota.Engine.PanLaw.Stereo;
            default:
                warnings.Add($"Unknown pan law '{value}' — using Balance.");
                return Nota.Engine.PanLaw.Balance;
        }
    }

    // Records `sampleId` under a bundle-relative path named by its content hash
    // (identical audio shares one file) and returns that path, or null if the sample
    // is missing from the live graph.
    // The file a clip's audio came from (spec 092, #581), or null when unknown.
    private static string? SourceOf(SampleProvenance samples, long sampleId)
        => sampleId > 0 && samples.GetSource(sampleId) is { Length: > 0 } p ? p : null;

    private static string? RegisterSample(ProjectDocument doc, AudioIo audio, long sampleId, List<string> warnings)
    {
        if (sampleId <= 0) return null;
        if (!audio.TryGetSampleInfo(sampleId, out var info))
        {
            warnings.Add("A referenced sample was missing and was skipped.");
            return null;
        }
        string rel;
        if (doc.SessionNames || doc.DeferSampleHash) rel = $"{BundleContent.SamplesDir}/sample-{sampleId}.wav";
        else if (BundleSamples.IsMissing(sampleId, out var missing)) rel = missing.Relative;
        else if (BundleContent.SampleHash(audio, sampleId, info) is { } hash) rel = BundleContent.SampleRel(hash);
        else
        {
            warnings.Add("A referenced sample was empty or could not be read and was skipped.");
            return null;
        }
        // The same audio may be back in the project, beside what still stands for the missing file.
        if (!doc.SampleRefs.TryAdd(rel, sampleId) && BundleSamples.IsMissing(doc.SampleRefs[rel], out _))
            doc.SampleRefs[rel] = sampleId;
        return rel;
    }

    // Nota Aurora's imported tables (specs/053): each one a content-named float32 WAV, so two
    // Auroras with the same table share one file. A table a project could not restore stays
    // listed as missing, so the next save keeps its name.
    private static List<WavetableDto>? CaptureWavetables(ProjectDocument doc, Track track)
    {
        List<WavetableDto>? list = null;
        var aurora = track.Aurora;
        for (int o = 0; o < 2; o++)
        {
            if (!aurora.TryGetTableInfo(o, out var info)) return null;
            if (info.HasTable)
            {
                string rel;
                if (doc.SessionNames) rel = $"{BundleContent.SamplesDir}/table-{track.Id}-{o}-{info.Serial}.wav";
                else
                {
                    var frames = aurora.ReadTable(o);
                    if (frames.Length == 0) continue;
                    var bytes = new byte[frames.Length * sizeof(float)];
                    Buffer.BlockCopy(frames, 0, bytes, 0, bytes.Length);
                    rel = BundleContent.SampleRel(BundleContent.BlobHash(bytes));
                    doc.TableRefs.TryAdd(rel, frames);
                }
                (list ??= new()).Add(new WavetableDto
                {
                    Osc = o, Sample = rel, Name = info.Name, Origin = info.Origin, Frames = info.Frames,
                    UseCustom = info.UseCustom,
                });
            }
            else if (info.Missing)
                (list ??= new()).Add(new WavetableDto { Osc = o, Name = info.Name, Missing = true, UseCustom = false });
        }
        return list;
    }

    // Puts each saved table back (no undo step: this is a load). A table that cannot be read
    // leaves its oscillator on the built-in bank, marked missing under the name it had.
    private static void RestoreWavetables(Track track, string bundleDir, List<WavetableDto> tables,
        List<string> warnings, int trackNo)
    {
        var aurora = track.Aurora;
        foreach (var w in tables)
        {
            if (w.Osc is < 0 or > 1) continue;
            bool ok = false;
            if (!w.Missing && w.Sample.Length > 0 && w.Frames is > 0 and <= 256)
            {
                string path = ResolveInBundle(bundleDir, w.Sample);
                float[]? mono = File.Exists(path) ? Nota.Engine.AudioMedia.DecodeMono(path, 60.0, out _) : null;
                if (mono is not null && mono.Length == w.Frames * 2048
                    && AuroraWavetable.FromFrames(mono, w.Frames, w.Name, w.Origin, out var table) == AuroraWavetableResult.Ok
                    && table is not null)
                {
                    using (table)
                        ok = aurora.SetTable(w.Osc, table, undoable: false);
                    if (ok) aurora.SetSource(w.Osc, w.UseCustom);
                }
            }
            if (ok) continue;
            warnings.Add($"Track {trackNo}: Aurora Osc {w.Osc + 1} table \"{w.Name}\" is missing — it plays its built-in table.");
            aurora.SetMissing(w.Osc, w.Name.Length > 0 ? w.Name : "table");
            aurora.SetSource(w.Osc, false);
        }
    }

    // A saved track's hardware input (specs/086): the device channel + width, or — in files
    // saved before 0.60 — the old three-value pick (absent before 0.58: the stereo pair).
    internal static InputPick TrackInputOf(TrackDto t)
    {
        if (t.InputFirst is int first && t.InputWidth is int width && new InputPick(first - 1, width) is { IsValid: true } p)
            return p;
        return InputPick.From((InputChannels)(t.InputChannels ?? 0));
    }

    // A file that was missing when the project was opened (#1573). The engine holds only silence for it, so
    // nothing but the file itself may get its name: it is copied if it has arrived since, for a save to another folder.
    private static void CopyMissing(BundleSamples.Missing missing, string path, List<string>? warnings)
    {
        if (File.Exists(path) || string.Equals(Path.GetFullPath(path), Path.GetFullPath(missing.Path), StringComparison.Ordinal)) return;
        try
        {
            if (File.Exists(missing.Path))
            {
                BundleContent.WriteAtomic(path, tmp => File.Copy(missing.Path, tmp, overwrite: true));
                return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        warnings?.Add(MissingContentText.AudioNotSaved(missing));
    }

    // Writes a sample unless its content-named file is already complete on disk. False when its audio
    // can't be read whole: a part of it must not stand under the name of the whole.
    private static bool WriteSampleWav(AudioIo audio, long sampleId, string path)
    {
        if (!audio.TryGetSampleInfo(sampleId, out var info) || info.Channels <= 0 || info.Frames <= 0) return true;
        long dataBytes = info.Frames * info.Channels * sizeof(float);
        if (File.Exists(path) && new FileInfo(path).Length >= dataBytes) return true;
        var data = audio.ReadSample(sampleId);
        if (!BundleContent.IsWhole(data, info)) return false;
        BundleContent.WriteAtomic(path, tmp =>
        {
            using var w = new WavWriter(tmp, BundleContent.WavSampleRate(info.SampleRate), info.Channels, WavBitDepth.Float32);
            w.WriteFrames(data, (int)info.Frames);
        });
        return true;
    }

    // Records a plugin state blob under a bundle-relative path named by its content hash
    // (identical states share one file), or null if empty.
    private static string? RegisterBlob(ProjectDocument doc, byte[] blob)
    {
        if (blob.Length == 0) return null;
        string rel = doc.SessionNames
            ? $"{BundleContent.StatesDir}/state-{doc.StateBlobs.Count}.bin"
            : BundleContent.StateRel(BundleContent.BlobHash(blob));
        doc.StateBlobs.TryAdd(rel, blob);
        return rel;
    }

    private static byte[] ReadBlob(string bundleDir, string relative)
    {
        string path = ResolveInBundle(bundleDir, relative);
        return File.Exists(path) ? File.ReadAllBytes(path) : Array.Empty<byte>();
    }

    // Reads a device's saved state. A device without one has no reference, so an empty read means
    // the file is missing or not downloaded yet: warn before a save stores the defaults over it.
    private static byte[] ReadState(string bundleDir, string relative, string device, List<string> warnings)
    {
        var blob = ReadBlob(bundleDir, relative);
        if (blob.Length == 0)
            warnings.Add($"{device} opened with its default settings. If you save now, its own settings are lost. Missing file: \"{relative}\".");
        return blob;
    }

    // A plug-in window's picture (specs/046) is decoration: one that can't be read (permissions,
    // a damaged bundle, an odd path) or is larger than the engine takes leaves the card plain
    // instead of stopping the project from opening.
    private const long MaxPreviewBytes = 4 * 1024 * 1024;
    private static byte[] ReadPreview(string bundleDir, string relative)
    {
        try
        {
            var f = new FileInfo(ResolveInBundle(bundleDir, relative));
            return f.Exists && f.Length <= MaxPreviewBytes ? File.ReadAllBytes(f.FullName) : Array.Empty<byte>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Array.Empty<byte>();
        }
    }

    internal static string ResolveInBundle(string bundleDir, string relative)
        => Path.Combine(bundleDir, relative.Replace('/', Path.DirectorySeparatorChar));

    // A note's recorded MPE goes inline with it (notes sharing one curve, like a duplicate,
    // each carry a copy).
    // --- articulation maps (specs/085) ------------------------------------------------------

    private static JsonObject? CaptureArticulationMap(Track track, List<string> warnings)
    {
        if (track.GetArticulationMapJson() is not { Length: > 0 } json) return null;
        try { return JsonNode.Parse(json) as JsonObject; }
        catch (JsonException) { warnings.Add("A track's articulation map couldn't be saved (it isn't valid JSON)."); return null; }
    }

    // A map that can't be read, or that the engine refuses, is a warning: the project still opens.
    private static void ApplyArticulationMap(Track track, JsonObject node, List<string> warnings)
    {
        var read = Nota.Application.Articulations.ArticulationMapFile.Read(node.ToJsonString(), "");
        foreach (var m in read.Warnings) warnings.Add(m.Text);
        if (read.Map is not { } map) return;
        if (!Nota.Application.Articulations.ArticulationMapAssignment.Assign(track, map))
            warnings.Add($"Couldn't restore the articulation map \"{map.Name}\".");
    }

    private static NoteDto[] ToDtos(MidiIo midi, Nota.Engine.MidiNote[] notes)
    {
        var arr = new NoteDto[notes.Length];
        var cache = new Dictionary<int, NoteMpeDto?>();
        for (int i = 0; i < notes.Length; i++)
        {
            arr[i] = NoteDto.FromEngine(notes[i]);
            int id = notes[i].ExpressionId;
            if (id <= 0) continue;
            if (!cache.TryGetValue(id, out var mpe)) cache[id] = mpe = NoteMpeDto.FromEngine(midi.GetNoteExpression(id));
            arr[i].Mpe = mpe;
        }
        return arr;
    }

    private static Nota.Engine.MidiNote[] ToNotes(MidiIo midi, NoteDto[] dtos)
    {
        var arr = new Nota.Engine.MidiNote[dtos.Length];
        var ids = new Dictionary<NoteMpeDto, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < dtos.Length; i++)
        {
            arr[i] = dtos[i].ToEngineNote();
            if (dtos[i].Mpe is not { } mpe) continue;
            if (!ids.TryGetValue(mpe, out int id)) ids[mpe] = id = midi.CreateNoteExpression(mpe.ToEnginePoints());
            arr[i] = arr[i] with { ExpressionId = id };
        }
        return arr;
    }

    // --- Session P0: clip + scene properties ------------------------------------

    private static SessionDto CaptureSession(Session session)
    {
        var dto = new SessionDto
        {
            LaunchQuant = session.LaunchQuantizationBeats,
            Follow = session.FollowEnabled,
            RecordLength = session.RecordLengthBeats,
        };
        for (int s = 0; s < session.SceneCount; s++)
        {
            if (!session.TryGetSceneProps(s, out var p)) continue;
            string name = session.GetSceneName(s);
            if (name.Length == 0 && p.Color < 0 && p.Tempo <= 0 && p.SigNumerator <= 0 && p.Follow == 0) continue;
            dto.Scenes.Add(new SceneDto
            {
                Index = s, Name = name.Length > 0 ? name : null, Color = p.Color, Tempo = p.Tempo,
                SigNum = p.SigNumerator, SigDen = p.SigDenominator, Follow = p.Follow != 0, FollowBeats = p.FollowBeats,
            });
        }
        return dto;
    }

    private static void ApplySession(Session session, SessionDto? dto)
    {
        if (dto is null) return;
        session.SetLaunchQuantization(Math.Max(0, dto.LaunchQuant));
        session.FollowEnabled = dto.Follow;
        session.RecordLengthBeats = Math.Max(0, dto.RecordLength);
        foreach (var sc in dto.Scenes)
        {
            if (sc.Index < 0 || sc.Index >= session.SceneCount) continue;
            if (!string.IsNullOrEmpty(sc.Name)) session.SetSceneName(sc.Index, sc.Name);
            session.SetSceneProps(sc.Index, new SceneProperties(sc.Color, sc.Tempo, sc.SigNum, sc.SigDen, sc.Follow ? 1 : 0, sc.FollowBeats));
        }
    }

    // A clip's controller curves (specs/020); null when it has none, so older files stay alike.
    private static ControllerCurveDto[]? CaptureControllers(int[] ctls, Func<int, Nota.Engine.AutomationPoint[]> get)
    {
        if (ctls.Length == 0) return null;
        var list = new List<ControllerCurveDto>(ctls.Length);
        foreach (int ctl in ctls)
        {
            var pts = get(ctl);
            if (pts.Length > 0) list.Add(ControllerCurveDto.FromEngine(ctl, pts));
        }
        return list.Count > 0 ? list.ToArray() : null;
    }

    private static void ApplyControllers(ControllerCurveDto[]? curves, List<string> warnings, Action<int, Nota.Engine.AutomationPoint[]> set)
    {
        if (curves is null) return;
        foreach (var cc in curves)
        {
            var pts = cc.ToEnginePoints();
            if (MidiController.IsReserved(cc.Ctl) || pts.Length == 0)
            {
                warnings.Add($"Skipped a clip's controller curve for an unsupported controller ({cc.Ctl}).");
                continue;
            }
            set(cc.Ctl, pts);
        }
    }

    private static SessionSlotDto WithClipProps(Session session, Track track, SessionSlotDto dto)
    {
        string name = session.GetClipName(track, dto.Scene);
        dto.Name = name.Length > 0 ? name : null;
        if (!session.TryGetClipProps(track, dto.Scene, out var p)) return dto;
        dto.Color = p.Color; dto.LaunchMode = p.LaunchMode; dto.Quant = p.QuantBeats;
        dto.Legato = p.Legato; dto.Loop = p.Loop; dto.VelocityAmount = p.VelocityAmount;
        dto.FollowA = p.FollowA; dto.FollowB = p.FollowB; dto.ChanceA = p.ChanceA; dto.ChanceB = p.ChanceB;
        dto.FollowBeats = p.FollowBeats; dto.JumpScene = p.JumpScene; dto.FollowBypass = p.FollowBypass;
        return dto;
    }

    private static void ApplyClipProps(Session session, Track track, SessionSlotDto sl)
    {
        if (!string.IsNullOrEmpty(sl.Name)) session.SetClipName(track, sl.Scene, sl.Name);
        session.SetClipProps(track, sl.Scene, new SessionClipProperties(
            sl.Color, sl.LaunchMode, sl.Quant, sl.Legato, sl.Loop, sl.VelocityAmount,
            sl.FollowA, sl.FollowB, sl.ChanceA, sl.ChanceB, sl.FollowBeats, sl.JumpScene, sl.FollowBypass));
    }
}
