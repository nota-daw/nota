// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.IO;
using Nota.Application;
using Nota.Application.Samples;
using Nota.Engine;

namespace Nota.Infrastructure;

/// <summary>Converts a sliced standalone Sampler track into a new Drum Rack track with
/// one pad per slice sharing the original sample buffer and an ordered MIDI clip.</summary>
public static class SamplerDrumRackExport
{
    /// <summary>Load a one-shot at its original pitch and route the matching MIDI note to it.</summary>
    public static int AddPad(InstrumentRack rack, string path, int note)
    {
        int chain = rack.AddSamplerChain(path, note, loop: false);
        if (chain >= 0) rack.SetChainTriggerNote(chain, note);
        return chain;
    }

    public static int Create(TrackCollection tracks, Track source, AudioIo audio, Transport transport,
        EditHistory history, SampleProvenance samples, SamplerSlice[] slices,
        SamplerSliceProgram program, double position, string clipName)
    {
        if (slices.Length == 0 || !tracks.Contains(source)) return -1;
        if (!source.TryGetSamplerInfo(out var sampInfo) || sampInfo.SampleId == 0) return -1;
        if (!audio.TryGetSampleInfo(sampInfo.SampleId, out var si) || si.Frames <= 0 || si.SampleRate <= 0 || si.Channels <= 0)
            return -1;

        string? tempPath = null;
        string loadPath = samples.GetSource(sampInfo.SampleId);
        if (string.IsNullOrWhiteSpace(loadPath) || !File.Exists(loadPath))
        {
            var pcm = audio.ReadSample(sampInfo.SampleId);
            if (pcm.Length < si.Frames * si.Channels) return -1;
            string dir = Path.Combine(Path.GetTempPath(), "nota-slices");
            Directory.CreateDirectory(dir);
            tempPath = Path.Combine(dir, $"rack_{Guid.NewGuid():N}.wav");
            using (var w = new WavWriter(tempPath, (int)Math.Round(si.SampleRate), si.Channels, WavBitDepth.Float32))
                w.WriteFrames(pcm, (int)si.Frames);
            loadPath = tempPath;
        }

        var devices = source.Devices;
        int srcParamCount = devices.GetPluginParameterCount(-1);
        var srcParams = new Dictionary<string, float>(srcParamCount);
        for (int p = 0; p < srcParamCount; p++)
            srcParams[devices.GetPluginParameterId(-1, p)] = devices.GetPluginParameter(-1, p);

        position = Math.Max(0, position);
        double startSec = transport.BeatToSeconds(position);
        var notes = SamplerSliceProgram.ToMidi(slices, si.SampleRate, program.Bpm,
            elapsed => transport.SecondsToBeat(startSec + elapsed) - position);
        double totalLen = notes.Length > 0 ? Math.Max(0.25, notes[^1].StartBeat + notes[^1].LengthBeats) : 1.0;

        string baseName = clipName.Length > 0 ? clipName : samples.GetName(sampInfo.SampleId);
        if (baseName.Length == 0) baseName = "Slice";

        var padProgram = program with
        {
            Enabled = false,
            OneShotPad = program.Policy != SamplerSlicePolicy.Gate,
            Cuts = Array.Empty<SamplerCut>(),
            FirstNote = 60,
        };
        byte[] padState = padProgram.Encode();

        history.BeginGroup();
        try
        {
            var drumTrack = tracks.AddInstrument(InstrumentKind.DrumRack);
            drumTrack.Name = $"{baseName} Rack";
            var rack = drumTrack.Rack;

            int created = 0;
            for (int i = 0; i < slices.Length; i++)
            {
                var slice = slices[i];
                int chain = AddPad(rack, loadPath, slice.Note);
                if (chain < 0) continue;

                rack.SetChainName(chain, $"{baseName} {i + 1}");
                rack.SetChainInstrumentStateUndoable(chain, padState);
                if (rack.GetChainInstrumentTarget(chain)?.Instrument is not { } instrument) continue;

                float normStart = Math.Clamp((float)((double)slice.Start / si.Frames), 0f, 0.999f);
                float normEnd = Math.Clamp((float)((double)slice.End / si.Frames), Math.Min(1f, normStart + 1f / si.Frames), 1f);
                int cCount = instrument.Target.ParameterCount;
                for (int p = 0; p < cCount; p++)
                {
                    string pid = instrument.GetParameterId(p);
                    switch (pid)
                    {
                        case "start":
                            instrument.Target.TrySetParameter(p, normStart);
                            break;
                        case "end":
                            instrument.Target.TrySetParameter(p, normEnd);
                            break;
                        case "loopstart":
                            instrument.Target.TrySetParameter(p, normStart);
                            break;
                        case "loopend":
                            instrument.Target.TrySetParameter(p, normEnd);
                            break;
                        case "loopmode":
                            instrument.Target.TrySetParameter(p,
                                program.Policy == SamplerSlicePolicy.Gate
                                    ? program.SliceLoop switch
                                    {
                                        SamplerSliceLoop.Forward => 0.5f,
                                        SamplerSliceLoop.PingPong => 1.0f,
                                        _ => 0f,
                                    }
                                    : 0f);
                            break;
                        default:
                            if (srcParams.TryGetValue(pid, out float sv))
                                instrument.Target.TrySetParameter(p, sv);
                            break;
                    }
                }
                created++;
            }

            if (created == 0)
            {
                tracks.Remove(drumTrack);
                return -1;
            }

            var clips = drumTrack.Clips;
            if (clips.TryAddMidi(position, totalLen, out int clip))
            {
                clips.SetNotes(clip, notes);
                clips.SetName(clip, baseName);
            }
            return drumTrack.Id;
        }
        finally
        {
            history.EndGroup();
            if (tempPath is not null)
            {
                try { File.Delete(tempPath); } catch { /* best-effort */ }
            }
        }
    }
}
