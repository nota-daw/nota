// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace Nota.Application;

public enum SamplerPlayback { Repitch, Stretch, Sync }
public enum SamplerSlicePolicy { Trigger, Gate, Thru }
public enum SamplerSliceLoop { Off, Forward, PingPong }
public enum SamplerWarpMode { Complex, ComplexPro, Beats, Tones, Texture }

public readonly record struct SamplerCut(long Frame, bool Manual);
public readonly record struct SamplerWarpMarker(long Frame, double Beat);
public readonly record struct SamplerSlice(long Start, long End, int Note);

public sealed record SamplerSliceProgram
{
    private const uint MagicV1 = 0x31434c53;
    private const uint MagicV2 = 0x32434c53;
    private const int HeaderV1 = 24;
    private const int HeaderV2 = 48;
    public const int MaxSlices = 64;
    public const int MaxWarpMarkers = 64;
    public static readonly SamplerSliceProgram Default = new();

    public bool Enabled { get; init; }
    public bool OneShotPad { get; init; }
    public SamplerSlicePolicy Policy { get; init; } = SamplerSlicePolicy.Trigger;
    public bool Gate { get => Policy == SamplerSlicePolicy.Gate; init => Policy = value ? SamplerSlicePolicy.Gate : SamplerSlicePolicy.Trigger; }
    public SamplerPlayback Playback { get; init; }
    public SamplerSliceLoop SliceLoop { get; init; } = SamplerSliceLoop.Off;
    public SamplerWarpMode WarpMode { get; init; } = SamplerWarpMode.Complex;
    public int FirstNote { get; init; } = 36;
    public int VoiceLimit { get; init; } = 16;
    public double Bpm { get; init; }
    public float FadeInSec { get; init; } = 0.001f;
    public float FadeOutSec { get; init; } = 0.001f;
    public float FormantShift { get; init; }
    public IReadOnlyList<SamplerCut> Cuts { get; init; } = Array.Empty<SamplerCut>();
    public IReadOnlyList<SamplerWarpMarker> WarpMarkers { get; init; } = Array.Empty<SamplerWarpMarker>();

    public bool StructuralEquals(SamplerSliceProgram? other)
    {
        if (other is null) return false;
        return Enabled == other.Enabled
            && OneShotPad == other.OneShotPad
            && Policy == other.Policy
            && Playback == other.Playback
            && SliceLoop == other.SliceLoop
            && WarpMode == other.WarpMode
            && FirstNote == other.FirstNote
            && VoiceLimit == other.VoiceLimit
            && Math.Abs(Bpm - other.Bpm) < 1e-9
            && Math.Abs(FadeInSec - other.FadeInSec) < 1e-6f
            && Math.Abs(FadeOutSec - other.FadeOutSec) < 1e-6f
            && Math.Abs(FormantShift - other.FormantShift) < 1e-6f
            && Cuts.SequenceEqual(other.Cuts)
            && WarpMarkers.SequenceEqual(other.WarpMarkers);
    }

    public byte[] Encode()
    {
        int cutN = Math.Min(Cuts.Count, MaxSlices - 1);
        int warpN = Math.Min(WarpMarkers.Count, MaxWarpMarkers);
        var bytes = new byte[HeaderV2 + cutN * sizeof(long) + warpN * 16];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, MagicV2);
        int flags = (Enabled ? 1 : 0) | ((int)Policy << 1) | ((int)Playback << 3) | ((int)SliceLoop << 5)
            | ((int)WarpMode << 7) | (OneShotPad ? (1 << 10) : 0);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), flags);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), Math.Clamp(FirstNote, 0, 127));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), cutN);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(16), Bpm);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24), Math.Clamp(VoiceLimit, 1, 16));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28), warpN);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(32), Math.Clamp(FadeInSec, 0f, 0.5f));
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(36), Math.Clamp(FadeOutSec, 0f, 0.5f));
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(40), Math.Clamp(FormantShift, -12f, 12f));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(44), 0);

        int offset = HeaderV2;
        for (int i = 0; i < cutN; i++)
        {
            BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(offset), Cuts[i].Manual ? Cuts[i].Frame : -Cuts[i].Frame);
            offset += 8;
        }
        for (int i = 0; i < warpN; i++)
        {
            BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(offset), WarpMarkers[i].Frame);
            BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(offset + 8), WarpMarkers[i].Beat);
            offset += 16;
        }
        return bytes;
    }

    public static SamplerSliceProgram Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 4) return Default;
        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        return magic switch
        {
            MagicV1 => ReadV1(bytes),
            MagicV2 => ReadV2(bytes),
            _ => Default,
        };
    }

    private static SamplerSliceProgram ReadV1(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderV1) return Default;
        int flags = BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]);
        int note = BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]);
        int count = BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]);
        double bpm = BinaryPrimitives.ReadDoubleLittleEndian(bytes[16..]);
        if (count is < 0 or >= MaxSlices || bytes.Length < HeaderV1 + count * sizeof(long)
            || flags is < 0 or > 11 || note is < 0 or > 127
            || !double.IsFinite(bpm) || (bpm != 0 && bpm is < 20 or > 400))
            return Default;
        var cuts = ReadCuts(bytes[HeaderV1..], count);
        return cuts is null ? Default : new SamplerSliceProgram
        {
            Enabled = (flags & 1) != 0,
            Policy = (flags & 2) != 0 ? SamplerSlicePolicy.Gate : SamplerSlicePolicy.Trigger,
            Playback = (SamplerPlayback)(flags >> 2),
            FirstNote = note,
            Bpm = bpm,
            Cuts = cuts,
        };
    }

    private static SamplerSliceProgram ReadV2(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderV2) return Default;
        int flags = BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]);
        int note = BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]);
        int count = BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]);
        double bpm = BinaryPrimitives.ReadDoubleLittleEndian(bytes[16..]);
        int voices = BinaryPrimitives.ReadInt32LittleEndian(bytes[24..]);
        int warpCount = BinaryPrimitives.ReadInt32LittleEndian(bytes[28..]);
        float fadeIn = BinaryPrimitives.ReadSingleLittleEndian(bytes[32..]);
        float fadeOut = BinaryPrimitives.ReadSingleLittleEndian(bytes[36..]);
        float formant = BinaryPrimitives.ReadSingleLittleEndian(bytes[40..]);

        int pol = (flags >> 1) & 3, pb = (flags >> 3) & 3, sl = (flags >> 5) & 3, wm = (flags >> 7) & 7;
        if (pol > 2 || pb > 2 || sl > 2 || wm > 4 || note is < 0 or > 127
            || count is < 0 or >= MaxSlices || warpCount is < 0 or > MaxWarpMarkers
            || voices is < 0 or > 16 || bytes.Length < HeaderV2 + count * 8 + warpCount * 16
            || !double.IsFinite(bpm) || (bpm != 0 && bpm is < 20 or > 400)
            || !float.IsFinite(fadeIn) || fadeIn is < 0 or > 0.5f
            || !float.IsFinite(fadeOut) || fadeOut is < 0 or > 0.5f
            || !float.IsFinite(formant) || formant is < -12f or > 12f)
            return Default;

        var cuts = ReadCuts(bytes[HeaderV2..], count);
        if (cuts is null) return Default;
        var warps = new SamplerWarpMarker[warpCount];
        int wOff = HeaderV2 + count * 8;
        long prevF = -1;
        double prevB = -1;
        for (int i = 0; i < warpCount; i++)
        {
            long wf = BinaryPrimitives.ReadInt64LittleEndian(bytes[(wOff + i * 16)..]);
            double wb = BinaryPrimitives.ReadDoubleLittleEndian(bytes[(wOff + i * 16 + 8)..]);
            if (wf < 0 || wf <= prevF || !double.IsFinite(wb) || wb < 0 || wb <= prevB) return Default;
            warps[i] = new SamplerWarpMarker(wf, wb);
            prevF = wf;
            prevB = wb;
        }
        return new SamplerSliceProgram
        {
            Enabled = (flags & 1) != 0,
            OneShotPad = ((flags >> 10) & 1) != 0,
            Policy = (SamplerSlicePolicy)pol,
            Playback = (SamplerPlayback)pb,
            SliceLoop = (SamplerSliceLoop)sl,
            WarpMode = (SamplerWarpMode)wm,
            FirstNote = note,
            VoiceLimit = voices == 0 ? 16 : voices,
            Bpm = bpm,
            FadeInSec = fadeIn,
            FadeOutSec = fadeOut,
            FormantShift = formant,
            Cuts = cuts,
            WarpMarkers = warps,
        };
    }

    private static SamplerCut[]? ReadCuts(ReadOnlySpan<byte> span, int count)
    {
        var cuts = new SamplerCut[count];
        long last = 0;
        for (int i = 0; i < count; i++)
        {
            long signed = BinaryPrimitives.ReadInt64LittleEndian(span[(i * 8)..]);
            if (signed == long.MinValue || Math.Abs(signed) <= last) return null;
            last = Math.Abs(signed);
            cuts[i] = new SamplerCut(last, signed > 0);
        }
        return cuts;
    }

    public static (long Start, long End) Window(long frames, float start, float end)
    {
        if (frames < 1) return (0, 0);
        long from = Math.Clamp((long)Math.Round(start * (double)frames, MidpointRounding.AwayFromZero), 0, frames - 1);
        long to = Math.Clamp((long)Math.Round(end * (double)frames, MidpointRounding.AwayFromZero), from + 1, frames);
        return (from, to);
    }

    public SamplerSlice[] Slices(long start, long end)
    {
        if (start >= end) return Array.Empty<SamplerSlice>();
        int note = Math.Min(FirstNote, 127 - Cuts.Count(c => c.Frame > start && c.Frame < end));
        var regions = new List<SamplerSlice>();
        foreach (var cut in Cuts)
        {
            if (cut.Frame <= start || cut.Frame >= end) continue;
            regions.Add(new(start, cut.Frame, note++));
            if (note > 127) return regions.ToArray();
            start = cut.Frame;
        }
        regions.Add(new(start, end, note));
        return regions.ToArray();
    }

    public static Nota.Engine.MidiNote[] ToMidi(SamplerSlice[] slices, double sampleRate, double bpm,
        Func<double, double> secondsToOffset)
    {
        if (slices.Length == 0 || sampleRate <= 0) return [];
        long first = slices[0].Start;
        double Offset(long frame)
        {
            double elapsed = (frame - first) / sampleRate;
            return bpm > 0 ? elapsed * bpm / 60 : secondsToOffset(elapsed);
        }

        return slices.Select(slice =>
        {
            double beat = Offset(slice.Start);
            return new Nota.Engine.MidiNote(slice.Note, beat, Offset(slice.End) - beat, 1f);
        }).ToArray();
    }

    public SamplerSliceProgram WithCuts(IEnumerable<SamplerCut> cuts, long activeStart, long activeEnd)
    {
        var sorted = cuts.Where(c => c.Frame > 0).GroupBy(c => c.Frame)
            .Select(g => new SamplerCut(g.Key, g.Any(c => c.Manual)))
            .OrderByDescending(c => c.Manual).ThenBy(c => c.Frame)
            .Take(MaxSlices - 1).OrderBy(c => c.Frame).ToArray();
        int regions = sorted.Count(c => c.Frame > activeStart && c.Frame < activeEnd) + 1;
        return this with { Cuts = sorted, FirstNote = Math.Min(FirstNote, 128 - regions) };
    }

    public SamplerSliceProgram WithWarpMarkers(IEnumerable<SamplerWarpMarker> markers)
    {
        var sorted = markers.Where(m => m.Frame >= 0 && double.IsFinite(m.Beat) && m.Beat >= 0)
            .GroupBy(m => m.Frame).Select(g => g.First()).OrderBy(m => m.Frame)
            .Take(MaxWarpMarkers).ToArray();
        // Ensure strictly increasing beats for monotonic playback.
        var clean = new List<SamplerWarpMarker>(sorted.Length);
        double lastBeat = -1;
        foreach (var m in sorted)
        {
            if (m.Beat <= lastBeat) continue;
            clean.Add(m);
            lastBeat = m.Beat;
        }
        return this with { WarpMarkers = clean.ToArray() };
    }

    private static double InterpolateClipBeat(
        ReadOnlySpan<double> srcFrames, ReadOnlySpan<double> beats, int count, double fallbackRate, double srcFrame)
    {
        if (srcFrame <= srcFrames[0])
        {
            double df = srcFrames[1] - srcFrames[0];
            double rate = df > 0 ? (beats[1] - beats[0]) / df : fallbackRate;
            return beats[0] - (srcFrames[0] - srcFrame) * rate;
        }
        for (int i = 0; i + 1 < count; i++)
        {
            if (srcFrame <= srcFrames[i + 1])
            {
                double df = srcFrames[i + 1] - srcFrames[i];
                double t = df > 0 ? (srcFrame - srcFrames[i]) / df : 0.0;
                return beats[i] + (beats[i + 1] - beats[i]) * t;
            }
        }
        int last = count - 1;
        double lastDf = srcFrames[last] - srcFrames[last - 1];
        double lastRate = lastDf > 0 ? (beats[last] - beats[last - 1]) / lastDf : fallbackRate;
        return beats[last] + (srcFrame - srcFrames[last]) * lastRate;
    }

    public static SamplerSliceProgram FromClipWarp(long offsetFrames, long regionFrames, double sampleRate,
        bool warpEnabled, int clipWarpMode, double warpBeats, ReadOnlySpan<double> srcFrames, ReadOnlySpan<double> beats,
        double fallbackBpm = 120.0)
    {
        var warpMode = clipWarpMode switch
        {
            0 => SamplerWarpMode.Beats,
            1 => SamplerWarpMode.Tones,
            2 => SamplerWarpMode.Texture,
            4 => SamplerWarpMode.ComplexPro,
            _ => SamplerWarpMode.Complex,
        };
        if (!warpEnabled || regionFrames <= 0 || sampleRate <= 0)
            return Default;

        double durSec = regionFrames / sampleRate;
        if (clipWarpMode == 5)
        {
            double repitchBpm = warpBeats > 0 && durSec > 0 ? Math.Clamp(warpBeats * 60.0 / durSec, 20.0, 400.0) : fallbackBpm;
            return Default with { Playback = SamplerPlayback.Repitch, Bpm = repitchBpm };
        }

        var markers = new List<SamplerWarpMarker>();
        int count = Math.Min(srcFrames.Length, beats.Length);
        if (count >= 2)
        {
            double fallbackRate = fallbackBpm / 60.0 / sampleRate;
            double startBeat = InterpolateClipBeat(srcFrames, beats, count, fallbackRate, offsetFrames);
            double endBeat = InterpolateClipBeat(srcFrames, beats, count, fallbackRate, offsetFrames + regionFrames);
            markers.Add(new SamplerWarpMarker(0, 0.0));
            for (int i = 0; i < count; i++)
            {
                long f = (long)Math.Round(srcFrames[i]) - offsetFrames;
                if (f <= 0 || f >= regionFrames) continue;
                double b = beats[i] - startBeat;
                if (b > 0 && b < endBeat - startBeat) markers.Add(new SamplerWarpMarker(f, b));
            }
            if (endBeat > startBeat) markers.Add(new SamplerWarpMarker(regionFrames, endBeat - startBeat));
        }
        double totalBeats = markers.Count >= 2 ? markers[^1].Beat - markers[0].Beat : warpBeats;
        double derivedBpm = totalBeats > 0 && durSec > 0 ? Math.Clamp(totalBeats * 60.0 / durSec, 20.0, 400.0) : fallbackBpm;
        var baseProg = Default with
        {
            Playback = SamplerPlayback.Sync,
            WarpMode = warpMode,
            Bpm = derivedBpm,
        };
        return markers.Count >= 2 ? baseProg.WithWarpMarkers(markers) : baseProg;
    }
}
