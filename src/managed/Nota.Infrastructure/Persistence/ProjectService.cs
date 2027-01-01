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

public sealed class ProjectService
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

        for (int i = 0; i < liveTracks.Count; i++)
        {
            var (track, ti) = liveTracks[i];
            var muteSolo = track.CaptureMuteSolo();
            bool isInstrument = ti.Kind == TrackKind.Instrument;
            bool isGroup = ti.Kind == TrackKind.Group;
            bool isAudio = ti.Kind == TrackKind.Audio;
            var (inFirst, inWidth) = track.GetInput();
            var inputPick = new InputPick(inFirst, inWidth);

            var t = new TrackDto
            {
                Type = (int)ti.Kind,
                Name = track.Name is { Length: > 0 } tn ? tn : null,
                Volume = ti.Volume,
                Pan = ti.Pan,
                Mute = muteSolo.IsMuted,
                Solo = muteSolo.IsSoloed,
                MuteBeforeSolo = muteSolo.MuteBeforeSolo ? true : null,
                SoloSafe = track.IsSoloSafe ? true : null,
                Armed = ti.IsArmed,
                Cue = track.IsCued ? true : null,
                ReturnIndex = tracks.GetReturnIndex(ti.Id),
                GroupId = ti.GroupId >= 0 && idToIndex.TryGetValue(ti.GroupId, out var gix) ? gix : -1,   // parent → doc index
                MainOutput = CaptureMainOutput(track, master, idToIndex, warnings),
                ColorIndex = track.ColorIndex,
                PianoFold = track.IsPianoFolded ? true : null,
                EditLink = isGroup && track.IsEditLinked ? true : null,
                Active = track.IsActive ? null : false,
                RecordInput = track.RecordInputSource is var rin && rin > 0
                    ? (idToIndex.TryGetValue(rin, out var rix) ? rix + 2 : 0)   // track source → doc index + 2
                    : rin,                                                       // 0 hardware / -1 master
                Monitor = track.Monitor,
                InputChannels = inputPick.AsChannels is { } oldPick ? (int)oldPick : null,
                InputFirst = inputPick.First + 1,
                InputWidth = inputPick.Width,
                MidiFrom = track.GetMidiSource() is var mfrom && mfrom > 0
                    && idToIndex.TryGetValue(mfrom, out var mix) ? mix : -1,      // source → doc index, else off
                MidiOffsetMs = track.GetMidiOffsetMs() is var moff && moff != 0.0 ? moff : null,   // v30; 0 = omitted
                ArticulationMap = isInstrument ? CaptureArticulationMap(track, warnings) : null,   // v30
            };
            if (isInstrument && track.GetMidiSources() is { Length: > 1 } internalSources)
            {
                t.MidiFromTracks = new List<int>();
                foreach (int source in internalSources)
                {
                    if (idToIndex.TryGetValue(source, out int index)) t.MidiFromTracks.Add(index);
                    else warnings.Add($"Internal MIDI source {source} on track {ti.Id} is missing; its route was omitted.");
                }
            }
            if (isInstrument && track.GetMidiInput() is var midiIn)   // MIDI input (specs/086)
            {
                t.MidiInputUid = midiIn.Uid;
                t.MidiInputChannel = midiIn.Channel > 0 ? midiIn.Channel : null;
                // specs/115: a list when it is more than one port on one channel (or all).
                var list = track.GetMidiInputs();
                static bool OneOrAll(ushort m) => m == TrackMidiRoute.AllChannels || (m != 0 && (m & (m - 1)) == 0);
                // No port at all (every channel turned off) is saved as an empty list: no input.
                if (!list.AllInputs && (list.Routes.Count != 1 || list.Routes.Any(r => !OneOrAll(r.Channels))))
                {
                    var ports = midi.GetPorts();
                    t.MidiInputs = list.Routes.Select(r => new MidiInputRouteDto
                    {
                        Uid = r.Uid,
                        Name = ports.FirstOrDefault(p => p.Uid == r.Uid).Name is { Length: > 0 } live ? live
                             : r.Name.Length > 0 ? r.Name : null,
                        Channels = r.Channels,
                    }).ToList();
                }
            }
            for (int b = 0; b < t.Sends.Length; b++) t.Sends[b] = track.GetSend(b);

            var devices = track.Devices;
            if (isInstrument)
            {
                int kind = devices.InstrumentKind;
                var instDto = new InstrumentDto { Kind = kind };
                if (kind == -2)
                {
                    // Empty instrument track (#451): no instrument state or plugin to bundle.
                }
                else if (kind == 1 || kind == 10)   // Sampler + Nota Grain both bundle their sample
                {
                    var sd = new SamplerDto();
                    SamplerInfo si;
                    bool ok = kind == 1 ? track.TryGetSamplerInfo(out si) : track.TryGetGrainInfo(out si);
                    if (ok)
                    {
                        sd.RootNote = si.RootNote;
                        sd.Loop = si.Loop;
                        if (si.SampleId != 0) sd.Sample = RegisterSample(doc, audioIo, si.SampleId, warnings) ?? "";
                        if (si.SampleId != 0) sd.Name = samples.GetName(si.SampleId);
                    }
                    int pc = devices.GetPluginParameterCount(-1);
                    sd.Params = new float[pc];
                    for (int p = 0; p < pc; p++) sd.Params[p] = devices.GetPluginParameter(-1, p);
                    instDto.Sampler = sd;
                    if (kind == SamplerModel.Kind) instDto.State = RegisterBlob(doc, devices.GetPluginState(-1));
                }
                else if (kind < 0)
                {
                    string pid = devices.InstrumentPluginId;
                    if (pid.Length == 0)
                        warnings.Add($"Track {i + 1}: plugin instrument couldn't be identified and was skipped.");
                    else
                    {
                        instDto.PluginId = pid;
                        instDto.State = RegisterBlob(doc, devices.GetPluginState(-1, includeEditorPreviews));
                    }
                }
                else if (kind == 5)   // Nota Aurora: the blob without its tables, which go to samples/
                {
                    instDto.State = RegisterBlob(doc, track.Aurora.GetState(includeTables: false));
                    instDto.Wavetables = CaptureWavetables(doc, track);
                }
                else if (kind == ExternalMidiInfo.Kind && track.GetExternalMidi() is { } dest)
                {      // External MIDI (specs/115): its destination, by port or by role — no state blob
                    bool byRole = dest.RoleId.Length > 0;
                    instDto.ExternalMidi = new ExternalMidiDto
                    {
                        OutputUid = byRole || dest.OutputUid.Length == 0 ? null : dest.OutputUid,
                        OutputName = byRole || dest.OutputName.Length == 0 ? null : dest.OutputName,
                        RoleId = byRole ? dest.RoleId : null,
                        Channel = dest.Channel,
                    };
                }
                else   // every other built-in instrument (Synth/Physical/Volt/Instrument
                {      // Rack/Drum Rack/Flux) persists its state blob — the load path rebuilds from it.
                    instDto.State = RegisterBlob(doc, devices.GetPluginState(-1, includeEditorPreviews));
                }
                // Nota Rhythm Phase 2: bundle each sample-source voice's one-shot separately
                // (the state blob holds only the source flags, not the audio).
                if (kind == 12)
                {
                    var vs = new System.Collections.Generic.List<VoiceSampleDto>();
                    for (int v = 0; v < 8; v++)
                    {
                        // A voice keeps its one-shot while it plays the synth, so save it either way.
                        if (!track.Rhythm.TryGetVoiceInfo(v, out var vi) || vi.SampleId == 0) continue;
                        string? rel = RegisterSample(doc, audioIo, vi.SampleId, warnings);
                        if (rel != null)
                        {
                            // The bundle stores the one-shot under a content hash, so the name the
                            // Kit list shows travels beside the path (specs/092, #608). The source
                            // is only a fallback for samples loaded before the name was saved.
                            string? source = SourceOf(samples, vi.SampleId);
                            string name = samples.GetName(vi.SampleId);
                            if (name.Length == 0 && source != null)
                                name = Path.GetFileNameWithoutExtension(source);
                            vs.Add(new VoiceSampleDto
                            {
                                Voice = v,
                                Sample = rel,
                                Name = name,
                                Source = source,
                                Synth = track.Rhythm.GetVoiceSource(v) != 1,
                            });
                        }
                    }
                    if (vs.Count > 0) instDto.VoiceSamples = vs;
                }
                // React source (Nota Flux): store as a doc index, resolved on load.
                // A key whose part is gone (Missing) saves as no key (specs/050).
                int isi = -1;
                var instKey = devices.GetInstrumentSidechainKey();
                bool instKeyed = instKey is { SourceTrackId: >= 0 } ik && ik.Part != SidechainKey.Missing && idToIndex.TryGetValue(ik.SourceTrackId, out isi);
                instDto.SidechainSource = instKeyed ? isi : -1;
                instDto.SidechainPart = instKeyed ? instKey!.Value.Part : -1;
                instDto.Folded = devices.IsDeviceFolded(-1);
                instDto.Bypassed = devices.IsAudioEffectBypassed(-1);
                instDto.Preset = CapturePresetTag(devices, PresetSurfaceKind.Instrument, -1);
                if (includeEditorPreviews)
                    instDto.Preview = RegisterBlob(doc, devices.GetPluginPreview(-1));
                t.Instrument = instDto;
            }

            // MIDI effects (before the instrument): built-in kind + generic params.
            int midiCount = devices.MidiEffectCount;
            for (int m = 0; m < midiCount; m++)
            {
                var mdev = new MidiDeviceDto { Kind = devices.GetMidiEffectKind(m), Bypassed = devices.IsMidiEffectBypassed(m), Folded = devices.IsMidiEffectFolded(m) };
                int pc = devices.GetMidiEffectParameterCount(m);
                mdev.Params = new float[pc];
                for (int p = 0; p < pc; p++) mdev.Params[p] = devices.GetMidiEffectParameter(m, p);
                mdev.CcDestDevice = devices.GetMidiEffectCcDestinationDevice(m);
                mdev.CcDestParam = devices.GetMidiEffectCcDestinationParameter(m);
                var (ccChain, ccSlot) = devices.GetMidiEffectCcDestinationPath(m);
                if (ccChain >= 0) { mdev.CcDestChain = ccChain; mdev.CcDestSlot = ccSlot; }
                mdev.CcDepth = devices.GetMidiEffectCcDepth(m);
                var mstate = devices.GetMidiEffectState(m);   // the MIDI Effect Rack's structure
                if (mstate.Length > 0) mdev.State = RegisterBlob(doc, mstate);
                mdev.Preset = CapturePresetTag(devices, PresetSurfaceKind.MidiEffect, m);
                t.MidiEffects.Add(mdev);
            }

            // Devices: built-in parameters, or hosted-plugin identity + state.
            t.Devices.AddRange(CaptureDevices(devices, doc, idToIndex, warnings, $"Track {i + 1}", includeEditorPreviews));

            // Freeze (M7): bundle the frozen-audio blob so the track re-opens frozen.
            if (track.IsFrozen)
                t.FrozenState = RegisterBlob(doc, track.GetFreezeState());

            var clips = track.Clips;
            // Arrangement clips.
            if (isInstrument)
            {
                for (int c = 0; c < ti.ClipCount; c++)
                {
                    if (!clips.TryGetSnapshot(c, out var ci) || ci.Kind != ClipKind.Midi) continue;
                    var vel = clips.GetMidiEnvelope(c, MidiEnvelopeKind.Velocity);   // v10
                    var vol = clips.GetMidiEnvelope(c, MidiEnvelopeKind.Volume);
                    ulong sourceId = clips.GetSourceId(c);
                    t.MidiClips.Add(new MidiClipDto
                    {
                        Loop = clips.GetArrangementLoop(c) is { } loop
                            ? new ArrangementClipLoopDto(loop.Begin, loop.End, loop.Offset) : null,
                        ClipSourceId = sourceId == 0 ? null : sourceId,
                        Name = clips.GetName(c) is { Length: > 0 } mn ? mn : null,
                        Active = ci.IsActive,
                        StartBeat = ci.StartBeat,
                        LengthBeats = ci.LengthBeats,
                        Notes = ToDtos(midi, clips.GetNotes(c)),
                        VelocityEnvelope = vel.Length > 0 ? System.Array.ConvertAll(vel, AutomationPointDto.FromEngine) : null,
                        VolumeEnvelope = vol.Length > 0 ? System.Array.ConvertAll(vol, AutomationPointDto.FromEngine) : null,
                        Controllers = CaptureControllers(clips.GetMidiControllers(c), ctl => clips.GetMidiController(c, ctl)),
                    });
                }
            }
            else if (isAudio) // audio track
            {
                for (int c = 0; c < ti.ClipCount; c++)
                {
                    if (!clips.TryGetAudioClipInfo(c, out var ac)) continue;
                    string? rel = RegisterSample(doc, audioIo, ac.SampleId, warnings);
                    if (rel == null) continue;
                    var dto = AudioClipState.Capture(track, c, ac);
                    ulong sourceId = clips.GetSourceId(c);
                    if (sourceId != 0) dto.ClipSourceId = sourceId;
                    if (clips.GetArrangementLoop(c) is { } loop &&
                        clips.TryGetSnapshot(c, out var clipInfo))
                        dto.Loop = new ArrangementClipLoopDto(loop.Begin, loop.End, loop.Offset, clipInfo.LengthBeats);
                    if (dto.Loop is not null && clips.GetAudioLoopTiming(c) is { } timing)
                        dto.LoopTiming = new AudioLoopTimingDto(timing.Offset, timing.Duration, timing.Fades);
                    dto.Sample = rel;
                    dto.Source = SourceOf(samples, ac.SampleId);
                    int take = track.GetClipTakeId(c);
                    if (take != 0) dto.TakeId = take;
                    int joined = track.GetClipJoinedEdges(c);
                    if (joined != 0) dto.JoinedEdges = joined;
                    if (track.GetClipAraVersion(c) is > 0 and var ara) dto.AraVersion = ara;
                    t.AudioClips.Add(dto);
                }
                for (int k = 0; k < track.TakeCount; k++)
                {
                    if (!track.TryGetTakeInfo(k, out var tk)) continue;
                    string? rel = RegisterSample(doc, audioIo, tk.SampleId, warnings);
                    if (rel == null) continue;
                    (t.Takes ??= new List<AudioTakeDto>()).Add(new AudioTakeDto
                    {
                        Id = tk.Id, Number = tk.Number, Group = tk.Group, Sample = rel, Source = SourceOf(samples, tk.SampleId),
                        OriginBeat = tk.OriginBeat, SourceOffsetFrames = tk.SourceOffsetFrames, LengthFrames = tk.LengthFrames,
                        AraVersion = track.GetTakeAraVersion(tk.Id) is > 0 and var takeAra ? takeAra : null,
                    });
                }
            }

            // Session slots.
            for (int s = 0; s < session.SceneCount; s++)
            {
                var slotState = session.GetSlotState(track, s);
                if (!session.GetSlotStopButton(track, s) && slotState == SlotState.Empty)
                    (t.SessionNoStop ??= new List<int>()).Add(s);
                if (session.TryGetSlotTakeLength(track, s, out var take) && take.Mode != TakeLengthMode.Global)
                    (t.SessionTakeLengths ??= new List<SlotTakeLengthDto>()).Add(new SlotTakeLengthDto
                    {
                        Scene = s, Mode = (int)take.Mode, Bars = take.Bars, Beats = take.Beats,
                    });
                if (session.TryGetSlotLandingRule(track, s, out var landing) && landing.Action != TakeLandingAction.Off)
                    (t.SessionLandingRules ??= new List<SlotLandingRuleDto>()).Add(new SlotLandingRuleDto
                    {
                        Scene = s, Action = (int)landing.Action, TargetScene = landing.Scene, QuantBeats = landing.QuantBeats,
                    });
                // Persist any slot that holds a clip — skip only truly empty ones. (A slot
                // that's playing/queued/recording is state 2-4, not 1, but still has content;
                // gating on == 1 dropped it when saving mid-jam.)
                if (slotState == SlotState.Empty) continue;
                if (isInstrument)
                {
                    t.SessionSlots.Add(WithClipProps(session, track, new SessionSlotDto
                    {
                        Scene = s,
                        LengthBeats = session.GetSlotLength(track, s),
                        Notes = ToDtos(midi, session.GetNotes(track, s)),
                        Controllers = CaptureControllers(session.GetControllers(track, s), ctl => session.GetController(track, s, ctl)),
                    }));
                }
                else if (isAudio && session.TryGetAudioSlot(track, s, out var sa))
                {
                    string? rel = RegisterSample(doc, audioIo, sa.SampleId, warnings);
                    if (rel == null) continue;
                    // The take is a full audio clip (region, warp, pitch, envelopes): saved like one.
                    var audioDto = clips.TryGetAudioClipInfo(Nota.Engine.Session.AudioClipIndex(s), out var sac)
                        ? AudioClipState.Capture(track, Nota.Engine.Session.AudioClipIndex(s), sac)
                        : new AudioClipDto { SourceOffsetFrames = sa.SourceOffsetFrames, LengthFrames = sa.LengthFrames, Gain = sa.Gain };
                    audioDto.Sample = rel;
                    audioDto.Source = SourceOf(samples, sa.SampleId);
                    audioDto.Name = null;   // the slot carries its own name
                    t.SessionSlots.Add(WithClipProps(session, track, new SessionSlotDto
                    {
                        Scene = s,
                        LengthBeats = sa.LengthBeats,
                        Audio = audioDto,
                    }));
                }
            }

            // Automation lanes (M9-A4; plugin-param lanes carry a stable id, M9-B4).
            t.Automation.AddRange(AutomationLaneState.Capture(track, idToIndex));

            CaptureCv(track, master.Id, idToIndex, out var modulators, out var cvLinks);
            t.Modulators = modulators; t.CvLinks = cvLinks;
            SaveNestedLinks(track, t, idToIndex);

            doc.Tracks.Add(t);
        }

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

        // Doc index -> new live track, and deferred sidechain wiring (a source may be
        // a track created later), both resolved after every track exists (Phase B).
        var newTracks = new List<Track?>();
        var scDeferred = new List<(Track track, int dev, int srcIndex, int part)>();
        var nestedScDeferred = new List<(Track track, NestedSidechainDto dto)>();
        var instScDeferred = new List<(Track track, int srcIndex, int part)>();   // instrument React source (Nota Flux)
        var recInputDeferred = new List<(Track track, int encoded)>();
        var monitorDeferred = new List<(Track track, bool on)>();
        var groupDeferred = new List<(Track track, int parentDocIndex)>();   // group membership
        var midiFromDeferred = new List<(Track track, List<int> sourceDocIndices)>();
        var mainOutputDeferred = new List<(Track track, int destination)>();
        // CV links resolved after all tracks exist (cross-track targets are doc-indices).
        var cvLinkDeferred = new List<(Track owner, CvLinkDto dto, int modId)>();

        // Project MIDI output roles first (specs/115): External MIDI tracks that follow one take its port.
        if (doc.MidiOutputRoles is { Count: > 0 } docRoles)
            midi.SetRoles(docRoles.Where(r => r.Id.Length > 0)
                .Select(r => new Nota.Engine.MidiRoleInfo(r.Id, r.Name, r.OutputUid ?? "", r.OutputName ?? "")).ToList());

        foreach (var t in doc.Tracks)
        {
            string label = $"Track {newTracks.Count + 1}";
            Track? track = null;
            if (t.Type == 2)
            {
                track = tracks.AddReturn();
            }
            else if (t.Type == 1)
            {
                if (t.Instrument is { Kind: 1, Sampler: { } sd })
                {
                    string samplerPath = sd.Sample.Length == 0 ? "" : ResolveInBundle(bundleDir, sd.Sample);
                    if (samplerPath.Length == 0)
                        track = tracks.AddInstrument(InstrumentKind.Sampler);   // empty Sampler
                    else
                        bundle.Load(sd.Sample, path =>
                        {
                            try { track = tracks.AddSampler(path, sd.RootNote, sd.Loop); } catch (InvalidOperationException) { return 0; }
                            return track.TryGetSamplerInfo(out var loaded) ? loaded.SampleId : 0;
                        });
                    if (track is null || track.Id <= 0)
                    {
                        warnings.Add($"Couldn't reload sampler \"{sd.Sample}\" — using an empty Volt track.");
                        track = tracks.AddInstrument(InstrumentKind.VoltSynth);
                    }
                    else
                    {
                        var devices = track.Devices;
                        int pc = devices.GetPluginParameterCount(-1);
                        var byId = new Dictionary<string, int>(pc);
                        for (int p = 0; p < pc; p++) byId[devices.GetPluginParameterId(-1, p)] = p;
                        for (int p = 0; p < sd.Params.Length && p < pc; p++) devices.SetPluginParameter(-1, p, sd.Params[p]);
                        if (byId.TryGetValue("fattack", out int fAtk) && sd.Params.Length <= fAtk)
                        {
                            (string Src, string Dst)[] map =
                                [("attack", "fattack"), ("decay", "fdecay"), ("sustain", "fsustain"), ("release", "frelease")];
                            foreach (var (sId, dId) in map)
                                if (byId.TryGetValue(sId, out int srcIdx) && srcIdx < sd.Params.Length
                                    && byId.TryGetValue(dId, out int dstIdx))
                                    devices.SetPluginParameter(-1, dstIdx, sd.Params[srcIdx]);
                        }
                        if (t.Instrument.State is { } samplerState)
                        {
                            var blob = ReadState(bundleDir, samplerState, $"{label}: the instrument", warnings);
                            if (blob.Length > 0) devices.SetPluginState(-1, blob);
                        }
                        if (track.TryGetSamplerInfo(out var nsi))
                        {
                            if (samplerPath.Length > 0) samples.RememberSample(nsi.SampleId, samplerPath);
                            if (sd.Name.Length > 0) samples.SetName(nsi.SampleId, sd.Name);
                        }
                    }
                }
                else if (t.Instrument is { Kind: 10, Sampler: { } gd })   // Nota Grain: sample + params
                {
                    track = tracks.AddInstrument(InstrumentKind.GrainSynth);
                    if (track.Id > 0)
                    {
                        string grainPath = gd.Sample.Length > 0 ? ResolveInBundle(bundleDir, gd.Sample) : "";
                        if (grainPath.Length > 0)
                        {
                            long grainId = bundle.Load(gd.Sample, path =>
                                track.SetGrainSample(path, gd.RootNote) && track.TryGetGrainInfo(out var ggi) ? ggi.SampleId : 0);
                            if (grainId > 0) samples.RememberSample(grainId, grainPath, keepBundleCopy: true);
                            else warnings.Add($"Couldn't reload Grain sample \"{gd.Sample}\".");
                        }
                        int pc = track.Devices.GetPluginParameterCount(-1);
                        for (int p = 0; p < gd.Params.Length && p < pc; p++) track.Devices.SetPluginParameter(-1, p, gd.Params[p]);
                    }
                }
                else if (t.Instrument is { Kind: -2 })
                {
                    track = tracks.AddEmptyInstrument();
                }
                else if (t.Instrument is { Kind: < 0, PluginId: { Length: > 0 } pid })
                {
                    int idx = PluginHost.FindIndex(pid);
                    if (idx >= 0) try { track = tracks.AddPluginInstrument(idx); } catch (InvalidOperationException) { }
                    if (track is null || track.Id <= 0)
                    {
                        track = tracks.AddMissingPluginInstrument(pid);   // keeps its place and state for the next save (#1572)
                        warnings.Add(MissingContentText.Instrument(track.Devices.GetAudioEffectName(-1)));
                    }
                    if (t.Instrument.State is { } stateRel)
                    {
                        var blob = ReadState(bundleDir, stateRel, $"{label}: the instrument", warnings);
                        if (blob.Length > 0) track.Devices.SetPluginState(-1, blob);
                    }
                }
                else if (t.Instrument is { Kind: 3 or 4 })   // Instrument / Drum Rack: the blob rebuilds every chain/pad
                {
                    track = tracks.AddInstrument(t.Instrument.Kind == 4 ? InstrumentKind.DrumRack : InstrumentKind.InstrumentRack);
                    if (t.Instrument.State is { } rackState)
                    {
                        var blob = ReadState(bundleDir, rackState, $"{label}: the instrument", warnings);
                        if (blob.Length > 0) track.Devices.SetPluginState(-1, blob);
                    }
                }
                else
                {
                    var instKind = t.Instrument is { Kind: >= 0 and <= 20 } inst ? (InstrumentKind)inst.Kind : InstrumentKind.Synth;
                    track = tracks.AddInstrument(instKind);
                    // External MIDI: its saved port by uid alone (a missing one stays missing, FR-006),
                    // or its role's port — the roles are applied first (ApplyMidiOutputRoles).
                    if (track.Id > 0 && t.Instrument is { Kind: ExternalMidiInfo.Kind, ExternalMidi: { } em })
                    {
                        var role = em.RoleId is { Length: > 0 } rid ? doc.MidiOutputRoles?.FirstOrDefault(r => r.Id == rid) : null;
                        track.SetExternalMidi(role?.OutputUid ?? em.OutputUid ?? "", Math.Clamp(em.Channel, 0, 16),
                            role?.OutputName ?? em.OutputName ?? "", role?.Id ?? "");
                    }
                    if (t.Instrument?.State is { } synthState)
                    {
                        var blob = ReadState(bundleDir, synthState, $"{label}: the instrument", warnings);
                        if (blob.Length > 0) track.Devices.SetPluginState(-1, blob);
                    }
                    // Nota Aurora: its imported tables, from samples/ (specs/053).
                    if (track.Id > 0 && t.Instrument is { Kind: 5, Wavetables: { } wts })
                        RestoreWavetables(track, bundleDir, wts, warnings, newTracks.Count + 1);
                    // Nota Rhythm Phase 2: reload each voice's one-shot from the bundle.
                    if (track.Id > 0 && t.Instrument is { Kind: 12, VoiceSamples: { } vsl })
                        foreach (var vs in vsl)
                        {
                            if (vs.Sample is not { Length: > 0 }) continue;
                            string voicePath = ResolveInBundle(bundleDir, vs.Sample);
                            long voiceId = bundle.Load(vs.Sample, path =>
                                track.Rhythm.SetVoiceSample(vs.Voice, path) && track.Rhythm.TryGetVoiceInfo(vs.Voice, out var lvi) ? lvi.SampleId : 0);
                            if (voiceId <= 0)
                                warnings.Add($"Couldn't reload Rhythm voice sample \"{vs.Sample}\".");
                            else
                            {
                                if (track.Rhythm.TryGetVoiceInfo(vs.Voice, out var rvi))
                                {
                                    samples.RememberSample(rvi.SampleId, voicePath);
                                    // RememberSample seeded the name from the bundle's hash file; the
                                    // saved name wins. A pre-fix document (no Name) gets the original
                                    // file's name from its Source (specs/092), and remembers that
                                    // file as the source so a later save keeps both.
                                    string name = vs.Name;
                                    if (vs.Source is { Length: > 0 } voiceSource)
                                    {
                                        samples.RememberSource(rvi.SampleId, voiceSource);
                                        if (name.Length == 0) name = Path.GetFileNameWithoutExtension(voiceSource);
                                    }
                                    if (name.Length > 0)
                                    {
                                        samples.SetName(rvi.SampleId, name);
                                        vs.Name = name;
                                    }
                                }
                                if (vs.Synth)
                                    track.SendInstrumentAction(RhythmModel.A_SetSource, vs.Voice, 0f);   // loading switches to Sample
                            }
                        }
                }
            }
            else if (t.Type == 3)
            {
                track = tracks.AddGroup();
            }
            else
            {
                track = tracks.AddAudio();
            }

            if (track is { Id: > 0 } created)
            {
                var devices = created.Devices;
                if (t.Instrument is { Folded: true }) devices.SetDeviceFolded(-1, true);
                ApplyPresetTag(devices, PresetSurfaceKind.Instrument, -1, t.Instrument?.Preset);
                // Not onto an instrument that took the saved one's place.
                if (t.Instrument is { Preview: { } instPreview } && devices.InstrumentKind == t.Instrument.Kind)
                    devices.SetPluginPreview(-1, ReadPreview(bundleDir, instPreview));
                if (t.Instrument is { Bypassed: true })
                    devices.SetAudioEffectBypassed(-1, true);           // the instrument card's switch is off (#148)
                if (t.Instrument is { SidechainSource: >= 0 } insc)
                    instScDeferred.Add((created, insc.SidechainSource, insc.SidechainPart));   // wire React source once every track exists
                if (t.GroupId >= 0)
                    groupDeferred.Add((created, t.GroupId));               // reparent into its group once every track exists
                SoundFonts.SoundFontRelink.RelinkMosaics(created, target.SoundFonts, warnings.Add);  // a moved SF2 (specs/138)
            }
            newTracks.Add(track is { Id: > 0 } valid ? valid : null);   // keep index aligned with doc.Tracks even on failure
            if (track is not { Id: > 0 })
            {
                warnings.Add($"Couldn't recreate a track (type {t.Type}).");
                continue;
            }

            track.SetVolume(t.Volume);
            track.SetPan(t.Pan);
            // Legacy projects could save both on: Solo wins and keeps that Mute saved.
            bool savedMute = t.Solo && (t.MuteBeforeSolo == true || t.Mute);
            track.ApplyMuteSolo(new TrackMuteSolo(t.Mute && !t.Solo, t.Solo, savedMute));
            if (t.SoloSafe == true) track.SetSoloSafe(true);
            track.SetCue(t.Cue == true);
            track.SetArmed(t.Armed);
            if (t.Name is { Length: > 0 } trackName) track.Name = trackName;
            if (t.ColorIndex >= 0) track.ColorIndex = t.ColorIndex;
            if (t.PianoFold == true) track.IsPianoFolded = true;
            if (t.EditLink == true) track.SetEditLink(true);   // group Link (specs/076)
            if (t.RecordInput != 0) recInputDeferred.Add((track, t.RecordInput));   // resolve after all tracks exist
            if (t.Monitor) monitorDeferred.Add((track, true));                        // after record inputs resolve
            var input = TrackInputOf(t);
            track.SetInput(input.First, input.Width);
            if (t.MidiFromTracks is { } internalSources) midiFromDeferred.Add((track, internalSources));
            else if (t.MidiFrom >= 0) midiFromDeferred.Add((track, [t.MidiFrom]));
            if (t.MainOutput is { } mainOutput) mainOutputDeferred.Add((track, mainOutput));
            if (t.MidiInputs is { } ins)    // specs/115: a list of ports, each on its channels; empty = no input
            {
                var routes = new List<TrackMidiRoute>();
                foreach (var r in ins)
                {
                    ushort ch = (ushort)(r.Channels & 0xFFFF);
                    if (r.Uid.Length == 0 || ch == 0) continue;   // no channel: dropped (FR-002)
                    int at = routes.FindIndex(x => x.Uid == r.Uid);
                    if (at >= 0) routes[at] = routes[at] with { Channels = (ushort)(routes[at].Channels | ch) };
                    else routes.Add(new TrackMidiRoute(r.Uid, ch, r.Name ?? ""));
                }
                track.SetMidiInputs(false, TrackMidiRoute.AllChannels, routes);
            }
            else if (t.MidiInputUid is { Length: > 0 } || t.MidiInputChannel is > 0)    // MIDI input (specs/086)
                track.SetMidiInput(t.MidiInputUid, t.MidiInputChannel ?? 0);
            if (t.MidiOffsetMs is { } offMs && double.IsFinite(offMs)) track.SetMidiOffsetMs(offMs);   // v30; absent = 0, engine clamps
            if (t.Type == 1 && t.ArticulationMap is { } artMap) ApplyArticulationMap(track, artMap, warnings);   // v30
            for (int b = 0; b < t.Sends.Length && b < 4; b++) track.SetSend(b, t.Sends[b]);

            var trackDevices = track.Devices;
            var ccPaths = new List<(int mi, int chain, int slot)>();   // CC targets inside racks: after the devices
            foreach (var m in t.MidiEffects)
            {
                int mi = trackDevices.AddMidiEffect(m.Kind);
                if (mi < 0) { warnings.Add($"Couldn't recreate a MIDI effect (kind {m.Kind})."); continue; }
                int mpc = trackDevices.GetMidiEffectParameterCount(mi);
                for (int p = 0; p < m.Params.Length && p < mpc; p++) trackDevices.SetMidiEffectParameter(mi, p, m.Params[p]);
                if (m.Kind == 1 && m.Params.Length <= 16) PresetService.ChordLegacySwitches(track, mi);   // pre-switch Nota Chord
                if (m.Kind == 3 && m.Params.Length <= 11) PresetService.LengthLegacy(track, mi);          // pre-Division Nota Length
                if (m.Kind == 4 && m.Params.Length <= 7) PresetService.VelocityLegacy(track, mi);         // pre-switch Nota Velocity
                if (m.State is { } ms)
                {
                    var blob = ReadState(bundleDir, ms, $"{label}: \"{trackDevices.GetMidiEffectName(mi)}\"", warnings);
                    if (blob.Length > 0) trackDevices.SetMidiEffectState(mi, blob, false);
                }
                if (m.Bypassed) trackDevices.SetMidiEffectBypassed(mi, true);
                if (m.Folded) trackDevices.SetMidiEffectFolded(mi, true);
                ApplyPresetTag(trackDevices, PresetSurfaceKind.MidiEffect, mi, m.Preset);
                if ((m.CcDestDevice >= 0 || m.CcDestChain is not null) && m.CcDestParam >= 0)
                {
                    trackDevices.SetMidiEffectCcDestination(mi, m.CcDestDevice, m.CcDestParam);
                    trackDevices.SetMidiEffectCcDepth(mi, m.CcDepth);
                    if (m.CcDestChain is int cc) ccPaths.Add((mi, cc, m.CcDestSlot ?? 0));
                }
            }

            ApplyDevices(track, t.Devices, bundleDir, scDeferred, warnings, label);
            foreach (var (mi, cc, cs) in ccPaths)
                if (!trackDevices.SetMidiEffectCcDestinationPath(mi, cc, cs)) warnings.Add("Couldn't reconnect an Arp's CC lane to a device in a rack.");
            foreach (var r in t.NestedCcRoutes ?? new())
                if (!trackDevices.SetRackChainMidiCcDestination(r.Host, r.Chain, r.Index, new NestedCcDestination(r.DestDevice, r.DestChain, r.DestSlot, r.Param, r.Depth)))
                    warnings.Add("Couldn't reconnect the CC lane of an Arp in a rack.");
            foreach (var n in t.NestedSidechains ?? new())
                if (n.Source >= 0) nestedScDeferred.Add((track, n));

            var clips = track.Clips;
            foreach (var c in t.MidiClips)
            {
                if (!clips.TryAddMidi(c.StartBeat, c.LengthBeats, out int ci)) continue;
                if (c.Name is { Length: > 0 } mcn) clips.SetName(ci, mcn);
                if (!c.Active) clips.SetActive(ci, false);   // clip deactivate (v17)
                if (c.Notes.Length > 0) clips.SetNotes(ci, ToNotes(midi, c.Notes));
                if (c.VelocityEnvelope is { Length: > 0 } ve)   // MIDI clip envelopes (v10)
                    clips.SetMidiEnvelope(ci, MidiEnvelopeKind.Velocity, System.Array.ConvertAll(ve, p => p.ToEnginePoint()));
                if (c.VolumeEnvelope is { Length: > 0 } vo)
                    clips.SetMidiEnvelope(ci, MidiEnvelopeKind.Volume, System.Array.ConvertAll(vo, p => p.ToEnginePoint()));
                ApplyControllers(c.Controllers, warnings, (ctl, pts) => clips.SetMidiController(ci, ctl, pts));
                if (c.Loop is { } loop)
                    clips.SetArrangementLoop(ci, loop.Begin, loop.End, loop.Offset, c.LengthBeats, checkpoint: false);
                if (c.ClipSourceId is ulong sourceId && sourceId != 0)
                    clips.RestoreSourceId(ci, sourceId);
            }

            // Takes before clips: a comp section is re-linked to its take (and shares its buffer).
            var takeIds = new Dictionary<int, int>();
            if (t.Takes != null)
                foreach (var tk in t.Takes)
                {
                    int nid = 0;
                    long takeSample = bundle.Load(tk.Sample, path =>
                    {
                        nid = track.RestoreTake(path, tk.Number, tk.Group, tk.OriginBeat, tk.SourceOffsetFrames, tk.LengthFrames);
                        for (int k = track.TakeCount - 1; nid > 0 && k >= 0; k--)
                            if (track.TryGetTakeInfo(k, out var lti) && lti.Id == nid) return lti.SampleId;
                        return 0;
                    });
                    if (takeSample <= 0) { warnings.Add($"Couldn't reload take \"{tk.Sample}\"."); continue; }
                    takeIds[tk.Id] = nid;
                    if (tk.AraVersion is > 0 and var takeAra) track.RestoreTakeAraVersion(nid, takeAra);
                    if (tk.Source is { Length: > 0 } tsrc) samples.SetSource(takeSample, tsrc);
                }

            var joinedEdges = new List<(int Clip, int Edges)>();
            foreach (var ac in t.AudioClips)
            {
                int ci = -1;
                long clipSample = bundle.Load(ac.Sample, path =>
                {
                    ci = AudioClipState.Restore(track, ac, path, warnings.Add);
                    return ci >= 0 && clips.TryGetAudioClipInfo(ci, out var lci) ? lci.SampleId : 0;
                });
                if (clipSample <= 0) { warnings.Add($"Couldn't reload audio clip \"{ac.Sample}\"."); continue; }
                if (ac.Loop is { Duration: double duration } loop)
                    clips.SetArrangementLoop(ci, loop.Begin, loop.End, loop.Offset, duration, checkpoint: false);
                if (ac.LoopTiming is { } timing)
                    clips.RestoreAudioLoopTiming(ci, timing.Offset, timing.Duration, timing.Fades);
                if (ac.ClipSourceId is ulong sourceId && sourceId != 0)
                    clips.RestoreSourceId(ci, sourceId);
                if (ac.TakeId is int oldTake && takeIds.TryGetValue(oldTake, out int newTake))
                    track.SetClipTakeId(ci, newTake);
                if (ac.AraVersion is > 0 and var ara) track.RestoreClipAraVersion(ci, ara);
                if (ac.JoinedEdges is int je && je != 0) joinedEdges.Add((ci, je));
                if (ac.Source is { Length: > 0 } src) samples.SetSource(clipSample, src);
            }
            // After every clip is in: a join is kept only where both of its clips are there.
            if (joinedEdges.Count > 0)
            {
                var edges = new int[joinedEdges.Max(j => j.Clip) + 1];
                foreach (var (clip, e) in joinedEdges) edges[clip] = e;
                track.RestoreJoinedEdges(edges);
            }

            // Freeze (M7): restore the frozen-audio buffer so the track re-opens frozen
            // (the live chain above is kept intact for a later unfreeze). cloneTrack carries
            // the buffer through the automation/session edits that follow.
            if (t.FrozenState is { } frozenRel)
            {
                var blob = ReadBlob(bundleDir, frozenRel);
                if (blob.Length > 0) track.SetFreezeState(blob);
                else warnings.Add($"{label}: its frozen audio \"{frozenRel}\" is missing — it opens unfrozen.");
            }

            foreach (var sl in t.SessionSlots)
            {
                if (sl.Audio is { } sa)
                {
                    long slotSample = bundle.Load(sa.Sample, path =>
                        session.AddAudioClip(track, sl.Scene, path, sl.LengthBeats, sa.SourceOffsetFrames, sa.LengthFrames, sa.Gain)
                        && session.TryGetAudioSlot(track, sl.Scene, out var lsa) ? lsa.SampleId : 0);
                    if (slotSample <= 0)
                        warnings.Add($"Couldn't reload session take \"{sa.Sample}\".");
                    else
                    {
                        if (sa.Source is { Length: > 0 } ssrc) samples.SetSource(slotSample, ssrc);
                        AudioClipState.ApplyShape(track, Nota.Engine.Session.AudioClipIndex(sl.Scene), sa);
                        session.SetSlotLength(track, sl.Scene, sl.LengthBeats);   // clip edits resync it; the saved loop wins
                    }
                }
                else
                {
                    session.AddMidiClip(track, sl.Scene, sl.LengthBeats);
                    if (sl.Notes.Length > 0) session.SetNotes(track, sl.Scene, ToNotes(midi, sl.Notes));
                    ApplyControllers(sl.Controllers, warnings, (ctl, pts) => session.SetController(track, sl.Scene, ctl, pts));
                }
                ApplyClipProps(session, track, sl);
            }
            if (t.SessionNoStop is { } noStop)
                foreach (int sc in noStop) session.SetSlotStopButton(track, sc, false);
            if (t.SessionTakeLengths is { } takeLens)
                foreach (var tl in takeLens)
                    if (!session.SetSlotTakeLength(track, tl.Scene, new SlotTakeLengthInfo((TakeLengthMode)tl.Mode, tl.Bars, tl.Beats)))
                        warnings.Add($"Scene {tl.Scene + 1}: a Session slot's take length couldn't be restored.");
            // Landing rules (#481): configuration only — restoring them never fires anything.
            if (t.SessionLandingRules is { } landings)
                foreach (var lr in landings)
                    if (!session.SetSlotLandingRule(track, lr.Scene,
                            new SlotLandingRuleInfo((TakeLandingAction)lr.Action, lr.TargetScene, lr.QuantBeats)))
                        warnings.Add($"Scene {lr.Scene + 1}: a Session slot's landing rule couldn't be restored.");

            RestoreCvSources(track, t.Modulators, t.CvLinks, cvLinkDeferred, laneState, warnings);
        }

        // Automation lanes (M9-A4), now that every device is rebuilt and every return a send lane
        // can name exists.
        for (int i = 0; i < newTracks.Count; i++)
            if (newTracks[i] is { } laneTrack) laneState.Apply(laneTrack, doc.Tracks[i].Automation, newTracks);

        // Master effect chain + its name/colour (before sidechain resolution so master
        // devices' sidechain sources are wired too).
        if (doc.Master is { } md)
        {
            if (md.Name is { Length: > 0 } mnm) master.Name = mnm;
            if (md.ColorIndex >= 0) master.ColorIndex = md.ColorIndex;
            mixer.SetMasterPan(md.Pan is { } mp && float.IsFinite(mp) ? mp : 0f);
            ApplyDevices(master, md.Devices, bundleDir, scDeferred, warnings, "Master");
            RestoreCvSources(master, md.Modulators ?? new(), md.CvLinks ?? new(), cvLinkDeferred, laneState, warnings);
            foreach (var n in md.NestedSidechains ?? new())
                if (n.Source >= 0) nestedScDeferred.Add((master, n));
            // Master lanes other than Tempo (applied first, above), now that its devices exist.
            laneState.Apply(master, (md.Automation ?? new()).Where(l => l.Target != (int)Nota.Engine.AutomationTarget.Tempo));
        }
        laneState.Finish();

        // CV links (Phase 3/5/14) — resolved after every track exists so cross-track
        // targets (a doc-index into the track list) map to their created ids.
        foreach (var (owner, l, modId) in cvLinkDeferred)
        {
            int targetTrack = l.TargetTrack == -2 ? master.Id : l.TargetTrack >= 0 && l.TargetTrack < newTracks.Count && newTracks[l.TargetTrack] is { } tt ? tt.Id : -1;
            var route = new CvRoute(l.SourceKind, modId, l.SourceDevice, l.SourceChain ?? -1, l.SourceSlot ?? -1,
                l.SourceParam, l.TargetKind, targetTrack, l.Device, l.TargetChain ?? -1, l.TargetSlot ?? -1,
                l.Param, l.Depth, l.Mode);
            if (!owner.Modulation.RestoreCvRoute(route, l.Base)) warnings.Add("Couldn't recreate a CV link.");
        }

        // Sidechain wiring, now that every track exists (Phase B). Source is a doc index.
        // A key may name a part of its source's instrument (specs/050); the route pool is shared,
        // so a key past it is dropped and reported once.
        int unrouted = 0;
        foreach (var (track, dev, srcIndex, part) in scDeferred)
        {
            if (srcIndex < newTracks.Count && newTracks[srcIndex] is { } srcTrack)
                if (track.Devices.SetAudioEffectSidechainKey(dev, srcTrack.Id, part) == -2) unrouted++;
        }
        // Keys of devices inside racks (specs/044), same deferral and the same route check: a key
        // the pool can't take is cleared and counted.
        foreach (var (track, n) in nestedScDeferred)
        {
            if (n.Source >= newTracks.Count || newTracks[n.Source] is not { } srcTrack) continue;
            var sc = new NestedSidechainInfo(srcTrack.Id, n.TapPre, n.GainDb, n.Mix);
            // Source and part together: only the saved key itself meets the route check.
            if (track.Devices.SetRackChainSidechainKey(n.Host, n.Chain, n.Slot, sc, n.Part) == -2) unrouted++;
        }
        // Instrument React source (Nota Flux), same deferral.
        foreach (var (track, srcIndex, part) in instScDeferred)
        {
            if (srcIndex < newTracks.Count && newTracks[srcIndex] is { } srcTrack)
                if (track.Devices.SetInstrumentSidechainKey(srcTrack.Id, part) == -2) unrouted++;
        }
        if (unrouted > 0)
            warnings.Add($"{unrouted} sidechain key{(unrouted == 1 ? " was" : "s were")} cleared: all {master.Devices.SidechainRouteCapacity} sidechain routes are in use.");
        // Group membership (parent stored as a doc index), now that every track exists.
        foreach (var (track, parentDocIndex) in groupDeferred)
        {
            if (parentDocIndex < newTracks.Count && newTracks[parentDocIndex] is { } parentTrack)
                tracks.TrySetGroup(track, parentTrack);
        }
        // specs/153: one call, once the groups are whole. It services the plug-in loader, which would
        // otherwise start on a plug-in whose track is off or not yet in the group that is.
        int[] off = [.. newTracks.Where((t, i) => t is not null && doc.Tracks[i] is { Active: false, Type: not 2 }).Select(t => t!.Id)];
        if (off.Length > 0) tracks.SetActive(off, false);

        // Record-input routing (internal resampling): decode master / track-source now
        // that every track exists (encoded = -1 master, or doc index + 2 for a track).
        foreach (var (track, enc) in recInputDeferred)
        {
            int source = enc == -1 ? -1
                : (enc >= 2 && enc - 2 < newTracks.Count && newTracks[enc - 2] is { } st ? st.Id : 0);
            if (source != 0) track.RecordInputSource = source;
        }
        // Input monitoring last, so a track-source monitor never briefly opens the hardware input.
        foreach (var (track, on) in monitorDeferred) if (on) track.Monitor = true;
        // MIDI routing source ("MIDI In", stored as a doc index), now that every track exists.
        foreach (var (track, sourceDocIndices) in midiFromDeferred)
        {
            var resolved = sourceDocIndices.Where(i => i >= 0 && i < newTracks.Count && newTracks[i] is not null)
                .Select(i => newTracks[i]!.Id).Distinct().ToArray();
            if (resolved.Length != sourceDocIndices.Count)
                warnings.Add($"Some internal MIDI sources on track {track.Id} were missing or repeated and were omitted.");
            if (!track.SetMidiSources(resolved))
                warnings.Add($"Internal MIDI sources on track {track.Id} were rejected by the routing engine.");
        }
        // Clear every explicit destination first. Restoring in document order while other
        // tracks still follow their default Group could otherwise falsely reject a valid DAG.
        foreach (var (track, _) in mainOutputDeferred) track.DisconnectOutput();
        foreach (var (track, enc) in mainOutputDeferred)
        {
            int destination = enc == -2 ? master.Id
                : enc >= 0 && enc < newTracks.Count && newTracks[enc] is { } dt ? dt.Id : -1;
            if (enc < -2 || enc >= newTracks.Count || (enc >= 0 && newTracks[enc] is null))
                warnings.Add($"Main destination on track {track.Id} is missing; its main output remains disconnected.");
            if (track.SetMainOutput(destination) != RoutingResult.Ok)
                warnings.Add($"Main destination on track {track.Id} was rejected; its main output remains disconnected.");
        }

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
        if (doc.SessionNames)
            throw new InvalidOperationException("A change-detection capture (contentNames: false) can't be saved.");
        Directory.CreateDirectory(bundleDir);

        if (doc.SampleRefs.Count > 0)
        {
            Directory.CreateDirectory(Path.Combine(bundleDir, BundleContent.SamplesDir));
            foreach (var kv in doc.SampleRefs)
                if (BundleSamples.IsMissing(kv.Value, out var missing)) CopyMissing(missing, ResolveInBundle(bundleDir, kv.Key), warnings);
                else if (!WriteSampleWav(audio, kv.Value, ResolveInBundle(bundleDir, kv.Key)))
                    warnings?.Add("The audio of a sample could not be read, because its file was changed or removed, and was not saved.");
        }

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
        if (doc.SessionNames) rel = $"{BundleContent.SamplesDir}/sample-{sampleId}.wav";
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
