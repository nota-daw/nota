// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.IO;
using Nota.Engine;

namespace Nota.SmokeTest;

internal static class AudioClipStretchTests
{
    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        string wav = Path.Combine(Path.GetTempPath(), $"nota-audio-stretch-{Guid.NewGuid():N}.wav");
        try
        {
            // 2.0 seconds @ 48 kHz = 4.0 beats at 120 BPM.
            WriteSineWav(wav, sampleRate: 48000, frames: 96000);

            using var engine = new Nota.Engine.Engine();
            engine.Transport.SetBpm(120.0);
            var track = engine.Tracks.AddAudio();
            int clip = track.Clips.AddAudio(wav, 4.0);

            bool Geometry(double start, double length) =>
                track.Clips.TryGetSnapshot(clip, out var s)
                && Math.Abs(s.StartBeat - start) < 1e-4
                && Math.Abs(s.LengthBeats - length) < 1e-4;

            // 1. Plain ResizeAudio past source bounds clamps without auto-enabling warp.
            track.Clips.ResizeAudio(clip, 4.0, 12.0);
            yield return (Geometry(4.0, 4.0) && track.Clips.TryGetAudioClipInfo(clip, out var plainR) && !plainR.WarpEnabled,
                "Audio plain resize right past source clamps to max duration without auto-warp");

            track.Clips.ResizeAudio(clip, 1.0, 7.0);
            yield return (Geometry(4.0, 4.0) && track.Clips.TryGetAudioClipInfo(clip, out var plainL) && !plainL.WarpEnabled,
                "Audio plain resize left past frame 0 clamps without sliding or auto-warp");

            // 2. Alt-drag stretch longer (right edge: 4 beats -> 8 beats at beat 4).
            bool stretchedLong = track.Clips.TryStretchAudio(clip, 4.0, 8.0);
            var mSrc = new double[16];
            var mBeat = new double[16];
            int mcLong = track.Clips.GetWarpMarkers(clip, mSrc, mBeat);
            yield return (stretchedLong && Geometry(4.0, 8.0)
                && track.Clips.TryGetAudioClipInfo(clip, out var longInfo) && longInfo.WarpEnabled
                && Math.Abs(longInfo.PitchSemitones) < 1e-6 && Math.Abs(longInfo.WarpBeats - 8.0) < 1e-4
                && mcLong == 2 && Math.Abs(mBeat[0]) < 1e-6 && Math.Abs(mBeat[1] - 8.0) < 1e-4,
                "Audio stretch longer enables warp, preserves pitch, and scales markers");

            // 3. Alt-drag compress shorter (left edge: hold end at 12, start -> 10, len -> 2).
            bool compressed = track.Clips.TryStretchAudio(clip, 10.0, 2.0);
            int mcShort = track.Clips.GetWarpMarkers(clip, mSrc, mBeat);
            yield return (compressed && Geometry(10.0, 2.0)
                && track.Clips.TryGetAudioClipInfo(clip, out var shortInfo) && shortInfo.WarpEnabled
                && Math.Abs(shortInfo.PitchSemitones) < 1e-6 && Math.Abs(shortInfo.WarpBeats - 2.0) < 1e-4
                && mcShort == 2 && Math.Abs(mBeat[0]) < 1e-6 && Math.Abs(mBeat[1] - 2.0) < 1e-4,
                "Audio compress shorter halves warp length while holding opposite edge fixed");

            // 4. Single Undo restores previous stretch, second Undo restores original unwarped clip, Redo reapplies.
            yield return (engine.History.Undo() && Geometry(4.0, 8.0)
                && track.Clips.TryGetAudioClipInfo(clip, out var undo1) && undo1.WarpEnabled
                && Math.Abs(undo1.WarpBeats - 8.0) < 1e-4,
                "One undo restores audio clip state before compression");

            yield return (engine.History.Undo() && Geometry(4.0, 4.0)
                && track.Clips.TryGetAudioClipInfo(clip, out var undo2) && !undo2.WarpEnabled,
                "Second undo restores original unwarped audio clip");

            yield return (engine.History.Redo() && Geometry(4.0, 8.0)
                && track.Clips.TryGetAudioClipInfo(clip, out var redo1) && redo1.WarpEnabled
                && Math.Abs(redo1.WarpBeats - 8.0) < 1e-4,
                "Redo reapplies audio stretch in one step");

            // 5. Interior warp markers scale proportionally.
            track.Clips.SetWarpMarkers(clip, [0.0, 48000.0, 96000.0], [0.0, 4.0, 8.0]);
            bool scaledInterior = track.Clips.TryStretchAudio(clip, 4.0, 4.0);
            int mcInt = track.Clips.GetWarpMarkers(clip, mSrc, mBeat);
            yield return (scaledInterior && Geometry(4.0, 4.0) && mcInt == 3
                && Math.Abs(mBeat[0]) < 1e-6 && Math.Abs(mBeat[1] - 2.0) < 1e-4 && Math.Abs(mBeat[2] - 4.0) < 1e-4,
                "Audio stretch scales interior warp markers proportionally");

            // 6. Trimmed warped clip scales both markers and play window.
            track.Clips.SetWarpTrim(clip, 1.0, 3.0);
            bool stretchedTrimmed = track.Clips.TryStretchAudio(clip, 4.0, 4.0);
            yield return (stretchedTrimmed && Geometry(4.0, 4.0)
                && track.Clips.TryGetAudioClipInfo(clip, out var trimInfo)
                && Math.Abs(trimInfo.WarpBeats - 8.0) < 1e-4
                && Math.Abs(trimInfo.WarpPlayStart - 2.0) < 1e-4
                && Math.Abs(trimInfo.WarpPlayEnd - 6.0) < 1e-4,
                "Audio stretch on trimmed warped clip scales play window and full warp proportionally");

            // 7. Looped clip refuses stretch without mutating.
            var loopTrack = engine.Tracks.AddAudio();
            int looped = loopTrack.Clips.AddAudio(wav, 0.0);
            loopTrack.Clips.SetArrangementLoop(looped, 0.0, 4.0, 0.0, 8.0, checkpoint: true);
            bool loopedOk = loopTrack.Clips.TryStretchAudio(looped, 0.0, 4.0);
            yield return (!loopedOk && loopTrack.Clips.TryGetSnapshot(looped, out var ls) && Math.Abs(ls.LengthBeats - 8.0) < 1e-4,
                "Audio stretch refuses looped clips without mutating");

            // 8. Linked clip refuses stretch without mutating.
            var linkTrack = engine.Tracks.AddAudio();
            int linkedA = linkTrack.Clips.AddAudio(wav, 0.0);
            engine.Tracks.LinkClipBlockAt([new ClipPlacementMove(linkTrack.Id, linkedA, linkTrack.Id, 8.0)]);
            bool linkedOk = linkTrack.Clips.TryStretchAudio(linkedA, 0.0, 2.0);
            yield return (!linkedOk && linkTrack.Clips.TryGetSnapshot(linkedA, out var lks) && Math.Abs(lks.LengthBeats - 4.0) < 1e-4,
                "Audio stretch refuses linked clips without mutating");

            // 9. Time-mapped trimmed warped clip (retainedTiming) scales stored warp uniformly to match requested length.
            using var mapEngine = new Nota.Engine.Engine();
            mapEngine.Transport.SetBpm(120.0);
            var mapTrack = mapEngine.Tracks.AddAudio();
            int mc = mapTrack.Clips.AddAudio(wav, 0.0);
            mapTrack.Clips.SetWarp(mc, true, WarpMode.Complex);
            mapTrack.Clips.SetWarpMarkers(mc, [0.0, 48000.0, 96000.0], [0.0, 2.0, 4.0]);
            mapTrack.Clips.SetWarpTrim(mc, 1.0, 3.0);
            ulong tm = mapEngine.Transport.BeginTempoMapping(4.0);
            bool mapped = tm != 0
                && mapEngine.Transport.TryPreviewTempoMapping(tm, 1.0, out _)
                && mapEngine.Transport.FinishTempoMapping(tm, true)
                && mapTrack.Clips.HasRetainedAudioTiming(mc);
            bool mappedStretch = mapped && mapTrack.Clips.TryStretchAudio(mc, 0.0, 8.0);
            var mmSrc = new double[8];
            var mmBeat = new double[8];
            int mmCount = mapTrack.Clips.GetWarpMarkers(mc, mmSrc, mmBeat);
            yield return (mappedStretch
                && mapTrack.Clips.TryGetSnapshot(mc, out var ms) && Math.Abs(ms.LengthBeats - 8.0) < 1e-4
                && mapTrack.Clips.TryGetAudioClipInfo(mc, out var mi)
                && Math.Abs(mi.WarpBeats - 16.0) < 1e-4
                && Math.Abs(mi.WarpPlayStart - 4.0) < 1e-4
                && Math.Abs(mi.WarpPlayEnd - 12.0) < 1e-4
                && mmCount == 3 && Math.Abs(mmBeat[1] - 8.0) < 1e-4 && Math.Abs(mmBeat[2] - 16.0) < 1e-4,
                "Audio stretch on time-mapped trimmed warped clip scales stored warp and markers uniformly");
        }
        finally
        {
            try { if (File.Exists(wav)) File.Delete(wav); } catch { }
        }
    }

    private static void WriteSineWav(string path, int sampleRate, int frames)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var bw = new BinaryWriter(fs);
        int dataBytes = frames * 2;
        bw.Write("RIFF"u8);
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataBytes);
        for (int i = 0; i < frames; i++)
            bw.Write((short)(Math.Sin(2.0 * Math.PI * 440.0 * i / sampleRate) * 16000.0));
    }
}
