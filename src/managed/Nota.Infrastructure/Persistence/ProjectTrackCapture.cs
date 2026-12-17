// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Samples;
using Nota.Engine;
using Nota.Application;

namespace Nota.Infrastructure;

public sealed partial class ProjectService
{
    internal static void CaptureTracks(ProjectTarget target, ProjectDocument doc, List<string> warnings,
        List<(Track Track, TrackSnapshot Info)> liveTracks, Dictionary<int, int> idToIndex,
        bool includeEditorPreviews, bool includeContent)
    {
        var tracks = target.Tracks;
        var master = tracks.Master;
        var audioIo = target.Audio;
        var samples = target.Samples;
        var session = target.Session;
        var midi = target.Midi;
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

            if (includeContent)
            {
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
            }

            CaptureCv(track, master.Id, idToIndex, out var modulators, out var cvLinks);
            t.Modulators = modulators; t.CvLinks = cvLinks;
            SaveNestedLinks(track, t, idToIndex);

            doc.Tracks.Add(t);
        }
    }
}
