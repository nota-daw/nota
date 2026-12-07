// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using System.IO;
using Nota.Application;

namespace Nota.Infrastructure;

/// <summary>Converts a sliced standalone Sampler track into a new Drum Rack track with
/// one pad per slice sharing the original sample buffer and an ordered MIDI clip.</summary>
public static class SamplerDrumRackExport
{
    public static int Create(IAudioEngine engine, int sourceTrackId, SamplerSlice[] slices,
        SamplerSliceProgram program, double position, string clipName)
    {
        if (slices.Length == 0) return -1;
        if (!engine.TryGetSamplerInfo(sourceTrackId, out var sampInfo) || sampInfo.SampleId == 0) return -1;
        if (!engine.TryGetSampleInfo(sampInfo.SampleId, out var si) || si.Frames <= 0 || si.SampleRate <= 0 || si.Channels <= 0)
            return -1;

        string? tempPath = null;
        string loadPath = engine.SampleSource(sampInfo.SampleId);
        if (string.IsNullOrWhiteSpace(loadPath) || !File.Exists(loadPath))
        {
            var pcm = engine.ReadSample(sampInfo.SampleId);
            if (pcm.Length < si.Frames * si.Channels) return -1;
            string dir = Path.Combine(Path.GetTempPath(), "nota-slices");
            Directory.CreateDirectory(dir);
            tempPath = Path.Combine(dir, $"rack_{Guid.NewGuid():N}.wav");
            using (var w = new WavWriter(tempPath, (int)Math.Round(si.SampleRate), si.Channels, WavBitDepth.Float32))
                w.WriteFrames(pcm, (int)si.Frames);
            loadPath = tempPath;
        }

        int srcParamCount = engine.PluginParamCount(sourceTrackId, -1);
        var srcParams = new Dictionary<string, float>(srcParamCount);
        for (int p = 0; p < srcParamCount; p++)
            srcParams[engine.PluginParamId(sourceTrackId, -1, p)] = engine.PluginParamGet(sourceTrackId, -1, p);

        position = Math.Max(0, position);
        double startSec = engine.BeatToSeconds(position);
        var notes = SamplerSliceProgram.ToMidi(slices, si.SampleRate, program.Bpm,
            elapsed => engine.SecondsToBeat(startSec + elapsed) - position);
        double totalLen = notes.Length > 0 ? Math.Max(0.25, notes[^1].StartBeat + notes[^1].LengthBeats) : 1.0;

        string baseName = clipName.Length > 0 ? clipName : engine.SampleName(sampInfo.SampleId);
        if (baseName.Length == 0) baseName = "Slice";

        var padProgram = program with
        {
            Enabled = false,
            Cuts = Array.Empty<SamplerCut>(),
            FirstNote = 60,
        };
        byte[] padState = padProgram.Encode();

        engine.BeginUndoGroup();
        int dr = -1;
        try
        {
            dr = engine.AddDrumRackTrack();
            if (dr <= 0) return -1;
            if (baseName.Length > 0) engine.SetTrackName(dr, $"{baseName} Rack");

            int created = 0;
            for (int i = 0; i < slices.Length; i++)
            {
                var slice = slices[i];
                int chain = engine.RackAddSamplerChain(dr, loadPath, slice.Note, false);
                if (chain < 0) continue;

                engine.RackSetChainTriggerNote(dr, chain, slice.Note);
                engine.RackSetChainName(dr, chain, $"{baseName} {i + 1}");
                engine.RackSetChainInstrumentStateUndoable(dr, chain, padState);

                float normStart = Math.Clamp((float)((double)slice.Start / si.Frames), 0f, 0.999f);
                float normEnd = Math.Clamp((float)((double)slice.End / si.Frames), Math.Min(1f, normStart + 1f / si.Frames), 1f);
                int cCount = engine.RackChainInstrumentParamCount(dr, chain);
                for (int p = 0; p < cCount; p++)
                {
                    string pid = engine.RackChainInstrumentParamId(dr, chain, p);
                    switch (pid)
                    {
                        case "start":
                            engine.RackChainInstrumentParamSet(dr, chain, p, normStart);
                            break;
                        case "end":
                            engine.RackChainInstrumentParamSet(dr, chain, p, normEnd);
                            break;
                        case "loopstart":
                            engine.RackChainInstrumentParamSet(dr, chain, p, normStart);
                            break;
                        case "loopend":
                            engine.RackChainInstrumentParamSet(dr, chain, p, normEnd);
                            break;
                        case "loopmode":
                            engine.RackChainInstrumentParamSet(dr, chain, p, program.SliceLoop switch
                            {
                                SamplerSliceLoop.Forward => 0.5f,
                                SamplerSliceLoop.PingPong => 1.0f,
                                _ => 0f,
                            });
                            break;
                        case "sustain":
                        case "release":
                            if (program.Policy != SamplerSlicePolicy.Gate)
                                engine.RackChainInstrumentParamSet(dr, chain, p, pid == "sustain" ? 1f : 0.05f);
                            break;
                        default:
                            if (pid is "reverse" or "gain" or "filtertype" or "cutoff" or "resonance" or "filterdrive"
                                    or "envcutoff" or "envamount" && srcParams.TryGetValue(pid, out float sv))
                                engine.RackChainInstrumentParamSet(dr, chain, p, sv);
                            break;
                    }
                }
                created++;
            }

            if (created == 0)
            {
                engine.RemoveTrack(dr);
                return -1;
            }

            int mc = engine.AddMidiClip(dr, position, totalLen);
            if (mc >= 0)
            {
                engine.SetClipNotes(dr, mc, notes);
                engine.SetClipName(dr, mc, baseName);
            }
            return dr;
        }
        finally
        {
            engine.EndUndoGroup();
            if (tempPath is not null)
            {
                try { File.Delete(tempPath); } catch { /* best-effort */ }
            }
        }
    }
}
