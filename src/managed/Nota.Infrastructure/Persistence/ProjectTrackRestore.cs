// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Samples;
using Nota.Engine;
using Nota.Application;

namespace Nota.Infrastructure;

public sealed partial class ProjectService
{
    internal static List<Track?> RestoreTracks(ProjectTarget target, ProjectDocument doc, string bundleDir,
        List<string> warnings, IReadOnlyList<Track?>? external = null, IReadOnlyDictionary<string, string>? references = null,
        AutomationLaneState? laneState = null, BundleSamples? bundle = null)
    {
        string SamplePath(string key) => references is not null && references.TryGetValue(key, out var source)
            ? source : ResolveInBundle(bundleDir, key);

        // Only project open can substitute silent stand-ins for missing media.
        // Templates have already checked references and asked about missing files.
        long LoadSample(string key, Func<string, long> load) =>
            bundle is null ? load(SamplePath(key)) : bundle.Load(key, load);

        var tracks = target.Tracks;
        laneState ??= new AutomationLaneState(tracks, null, warnings);
        var master = tracks.Master;
        var mixer = target.Mixer;
        var midi = target.Midi;
        var session = target.Session;
        var audioIo = target.Audio;
        var samples = target.Samples;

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
                    string samplerPath = sd.Sample.Length == 0 ? "" : SamplePath(sd.Sample);
                    if (samplerPath.Length == 0)
                        track = tracks.AddInstrument(InstrumentKind.Sampler);   // empty Sampler
                    else
                        LoadSample(sd.Sample, path =>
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
                        string grainPath = gd.Sample.Length > 0 ? SamplePath(gd.Sample) : "";
                        if (grainPath.Length > 0)
                        {
                            long grainId = LoadSample(gd.Sample, path =>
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
                            string voicePath = SamplePath(vs.Sample);
                            long voiceId = LoadSample(vs.Sample, path =>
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
                    if (blob.Length > 0 && !trackDevices.SetMidiEffectState(mi, blob, false) && external is not null)
                        throw new InvalidDataException(ms);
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
                    long takeSample = LoadSample(tk.Sample, path =>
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
                long clipSample = LoadSample(ac.Sample, path =>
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
                    long slotSample = LoadSample(sa.Sample, path =>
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
        if (external is not null) newTracks.AddRange(external);

        for (int i = 0; i < doc.Tracks.Count; i++)
            if (newTracks[i] is { } laneTrack) laneState.Apply(laneTrack, doc.Tracks[i].Automation, newTracks);

        // Master effect chain + its name/colour (before sidechain resolution so master
        // devices' sidechain sources are wired too).
        if (external is null && doc.Master is { } md)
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
        if (external is null) laneState.Finish();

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
        int[] off = [.. newTracks.Take(doc.Tracks.Count).Where((t, i) => t is not null && doc.Tracks[i] is { Active: false, Type: not 2 }).Select(t => t!.Id)];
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
        if (external is not null) newTracks.RemoveRange(doc.Tracks.Count, external.Count);
        return newTracks;
    }
}
