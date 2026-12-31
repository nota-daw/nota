// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a track itself shows (specs/163): the Drum Rack pad that sounded last, the clip an audio
// track plays or the take it records, and the output of a group or an instrument track.

using System.Globalization;
using Nota.Application.Controllers;
using Nota.Engine;

namespace Nota.Application.Displays;

public static partial class DeviceDisplays
{
    private static readonly PageDisplay Pad = Page(DeviceWalk.PadPage, DrawPad, c => c.Pad < 0 ? "" : "PAD " + Int(PadCell(c.Track, c.Pad) + 1));
    private static readonly PageDisplay Audio = Page("Mix", DrawAudio, AudioReadout);
    private static readonly PageDisplay Output = Page("Mix", DrawOutput, c => c.TrackLevelDb() <= -89 ? "-INF" : DbShort(c.TrackLevelDb()));

    /// <summary>The pictures of the pages only a surface has: a pad, a track.</summary>
    private static PageDisplay? OfTrack(string typeKey, string pageName, int pad) => typeKey switch
    {
        DeviceWalk.AudioTrack => Audio,
        DeviceWalk.GroupTrack or DeviceWalk.InstrumentTrack => Output,
        _ => pad >= 0 && pageName == DeviceWalk.PadPage ? Pad : null,
    };

    private static string Int(int v) => v.ToString(CultureInfo.InvariantCulture);

    // ---- a pad -------------------------------------------------------------------------------

    private const int FirstPadNote = 36, PadCells = 16;

    /// <summary>A chain's place among the pads: its note, C1 first; its number when it has a lower one.</summary>
    private static int PadCell(Track track, int chain)
        => track.Rack.GetChainTriggerNote(chain) is >= FirstPadNote and < 128 and var note ? note - FirstPadNote : chain;

    private static void DrawPad(DisplayContext c, LedFrame f)
    {
        const int right = 95, mid = 26, half = 16;
        var rack = c.Track.Rack;
        c.Title = c.Pad >= 0 ? rack.GetChainName(c.Pad) : c.DeviceName;
        double volume = c.Values[0] is { } v ? v <= 0 ? 0 : Math.Pow(10, (-60 + v * 66) / 20) : 1;
        double decay = c.Values[3] is { } d and < 0.999 ? 0.02 * Math.Pow(100, d) : double.PositiveInfinity;
        double start = c.Values[4] ?? 0, end = Math.Max(start, c.Values[5] ?? 1);
        bool filter = c.Turning is 6 or 7;

        if (c.Pad < 0)
        {
            Centred(f, "DROP SAMPLES", 20, Widgets.Mark, 0, right);
            Centred(f, "ON THE PADS", 28, Widgets.Dim, 0, right);
        }
        else if (filter && c.Values[6] is not null)
        {
            // The two filter knobs have nothing to move on a wave: the filter stands in while they turn.
            FilterPane(c, f, 0, right, 20 * Math.Pow(1000, c.Values[6]!.Value), c.Values[7] ?? 0, spectrum: false);
        }
        else if (rack.TryGetChainSamplerInfo(c.Pad, out var sampler) && c.Wave(sampler.SampleId) is { } wave)
        {
            f.HLine(0, right, mid, Widgets.Grid, dotted: true);
            double at = rack.GetChainSamplerPlayPosition(c.Pad);
            double seconds = c.Audio.TryGetSampleInfo(sampler.SampleId, out var info) && info.SampleRate > 0 ? info.Frames / info.SampleRate : 1;
            seconds /= Math.Pow(2, ((c.Values[2] ?? 0.5) * 96 - 48) / 12);
            SampleWave(f, wave, 0, right, mid, half, u => u < start || u > end ? (Widgets.Grid, volume)
                : (at >= 0 && u <= at ? Widgets.Hot : Widgets.Dim + 1, volume * Math.Exp(-6.9 * (u - start) * seconds / decay)));
            f.VLine(start * right, L, B, c.Turning == 4 ? Widgets.Hot : Widgets.Mid);
            f.VLine(end * right, L, B, c.Turning == 5 ? Widgets.Hot : Widgets.Mid);
            if (at >= 0) f.VLine(at * right, L, B, Widgets.Hot);
        }
        else
        {
            // A synth or a plug-in on the pad: the shape of its last hit.
            f.HLine(0, right, mid, Widgets.Grid, dotted: true);
            double X(long ms) => ms / (double)PadFocus.HitMs * right;
            for (int i = 0; i < c.PadHit.Count; i++)
            {
                double x1 = i + 1 < c.PadHit.Count ? X(c.PadHit[i + 1].Ms) : X(c.PadHit[i].Ms) + 1, h = Math.Sqrt(Math.Clamp(c.PadHit[i].Level, 0, 1)) * half;
                bool now = i == c.PadHit.Count - 1 && c.PadHit[i].Ms < PadFocus.HitMs - 100;
                for (double x = X(c.PadHit[i].Ms); x < x1 && x <= right; x++) f.VLine(x, mid - h, mid + h, now ? Widgets.Hot : Widgets.Mark);
            }
        }
        if (c.Turning == 1 && c.Values[1] is { } pan)
        {
            f.HLine(0, right, B, Widgets.Dim, dotted: true);
            f.Rect(Math.Min(pan, 0.5) * right, B - 1, Math.Abs(pan - 0.5) * right + 1, 2, Widgets.Hot);
        }

        // The pads around it, the lowest at the bottom left as on the card.
        int bank = c.Pad >= 0 ? PadCell(c.Track, c.Pad) / PadCells : 0;
        var chains = new int[PadCells];
        Array.Fill(chains, -1);
        for (int k = 0, n = rack.ChainCount; k < n; k++)
            if (PadCell(c.Track, k) is var cell && cell / PadCells == bank && chains[cell % PadCells] < 0) chains[cell % PadCells] = k;
        for (int i = 0; i < PadCells; i++)
        {
            int x = 100 + i % 4 * 7, y = 36 - i / 4 * 9;
            if (chains[i] < 0) { f.Box(x, y, 6, 8, Widgets.Grid); continue; }
            double level = rack.GetChainMeter(chains[i]);
            f.Rect(x, y, 6, 8, level > 0.02 ? (int)Math.Round(Widgets.Mid + 7 * Math.Min(1, Math.Sqrt(level))) : Widgets.Live);
            if (chains[i] == c.Pad) f.Box(x, y, 6, 8, Widgets.Hot);
        }
    }

    // ---- an audio track ----------------------------------------------------------------------

    private const int PlayheadX = 42, DotsPerBeat = 16, ClipPoints = 2048;

    /// <summary>One clip on the way past the playhead: where it lies and its wave there.</summary>
    private sealed record Passing(double Start, double End, string Name, Func<double, (double Lo, double Hi)> At);

    private static string AudioReadout(DisplayContext c)
    {
        double now = c.Beats;
        if (Recording(c)) return Place(c, now);
        if (c.Session.GetPlayingSlot(c.Track) >= 0) return Place(c, c.Session.GetSlotPosition(c.Track));
        var (under, next) = Around(c, now);
        return under >= 0 ? Place(c, now) : next is { } start ? "NEXT " + Place(c, start) : "";
    }

    private static string Place(DisplayContext c, double beats)
    {
        var (bar, beat) = c.BarOf(beats);
        return Int(bar) + "." + Int(beat);
    }

    private static bool Recording(DisplayContext c) => c.Recorder.IsRecording && c.Recorder.GetRecordingTrackIds().Contains(c.TrackId)
        && c.Recorder.GetAudioRecordLengthBeats(c.Track) > 0;

    private static int ClipCount(Track track) => track.TryGetSnapshot(out var info) ? info.ClipCount : 0;

    /// <summary>The clip under a position (−1 for none) and where the next one starts.</summary>
    private static (int Under, double? Next) Around(DisplayContext c, double beats)
    {
        int under = -1;
        double? next = null;
        for (int i = 0, n = ClipCount(c.Track); i < n; i++)
        {
            if (!c.Track.Clips.TryGetSnapshot(i, out var clip) || !clip.IsActive) continue;
            if (clip.StartBeat <= beats && beats < clip.StartBeat + clip.LengthBeats) under = i;
            else if (clip.StartBeat > beats && !(next <= clip.StartBeat)) next = clip.StartBeat;
        }
        return (under, next);
    }

    private static void DrawAudio(DisplayContext c, LedFrame f)
    {
        const int mid = 26, half = 15;
        string track = c.Track.Name;
        f.HLine(0, 127, mid, Widgets.Grid, dotted: true);
        double gain = c.Values[0] is { } v ? Math.Min(1.4, v * 1.25) : 1;
        double now = c.Beats;
        var passing = new List<Passing>();
        bool recording = Recording(c);
        int slot = recording ? -1 : c.Session.GetPlayingSlot(c.Track);
        if (recording)
        {
            double from = c.Recorder.AudioRecordStartBeat, length = c.Recorder.GetAudioRecordLengthBeats(c.Track);
            var peaks = Read(ClipPoints, (b, n) => c.Recorder.ReadAudioRecordPeaks(c.Track, b, n));
            c.Title = "REC " + track;
            passing.Add(new(from, from + length, track, At(peaks, b => (b - from) / length)));
        }
        else if (slot >= 0)
        {
            double length = Math.Max(0.25, c.Session.GetSlotLength(c.Track, slot));
            now = c.Session.GetSlotPosition(c.Track);
            var peaks = c.Kept($"slot {slot} {length}", 1, () => Read(ClipPoints, (b, n) => c.Session.ReadSlotPeaks(c.Track, slot, b, n)));
            string name = c.Track.Clips.GetName(Session.AudioClipIndex(slot));
            c.Title = name.Length > 0 ? name : track;
            // A Session clip goes round: what comes after its end is its beginning.
            passing.Add(new(now - 8, now + 8, name, At(peaks, b => (b % length + length) % length / length)));
        }
        else
        {
            var (under, next) = Around(c, now);
            c.Title = under >= 0 && c.Track.Clips.GetName(under) is { Length: > 0 } name ? name : track;
            for (int i = 0, n = ClipCount(c.Track); i < n; i++)
                if (c.Track.Clips.TryGetSnapshot(i, out var clip) && clip.IsActive && clip.Kind == ClipKind.Audio
                    && clip.StartBeat < now + 6 && clip.StartBeat + clip.LengthBeats > now - 3)
                    passing.Add(ClipOf(c, i, clip));
        }

        for (int x = 0; x < LedFrame.W; x++)
        {
            double beat = now + (x - PlayheadX) / (double)DotsPerBeat;
            if (beat < 0) continue;
            if (beat - Math.Floor(beat + 1e-6) < 1.0 / DotsPerBeat - 1e-6 && slot < 0)
                f.VLine(x, c.BarOf(beat).Beat == 1 ? 37 : 41, B, Widgets.Dim);
            if (recording && x > PlayheadX) continue;
            foreach (var p in passing)
            {
                if (beat < p.Start || beat >= p.End) continue;
                if (beat - p.Start < 1.0 / DotsPerBeat && slot < 0) f.VLine(x, L + 2, B - 2, Widgets.Mid);
                var (lo, hi) = p.At(beat);
                f.VLine(x, mid - Math.Clamp(hi * gain, 0, 1) * half, mid - Math.Clamp(lo * gain, -1, 0) * half, x <= PlayheadX ? Widgets.Mark : Widgets.Dim);
            }
        }
        f.VLine(PlayheadX, L, B, Widgets.Hot);
        if (recording) f.Rect(PlayheadX - 1, L, 3, 3, Widgets.Hot);
        if (c.Turning == 1 && c.Values[1] is { } pan) f.Rect(1 + Math.Min(pan, 0.5) * 125, B - 1, Math.Abs(pan - 0.5) * 125 + 1, 2, Widgets.Hot);
        Sends(c, f);
    }

    private static float[]? Read(int points, Func<float[], int, int> read)
    {
        var data = new float[points * 2];
        int n = read(data, points);
        return n > 0 ? data[..(n * 2)] : null;
    }

    /// <summary>The wave over one dot's beats, from a place in it (0..1) for a beat.</summary>
    private static Func<double, (double Lo, double Hi)> At(float[]? peaks, Func<double, double> place) => beat =>
    {
        if (peaks is null) return (0, 0);
        int n = peaks.Length / 2;
        double a = place(beat), b = place(beat + 1.0 / DotsPerBeat);
        if (a < 0 || a >= 1) return (0, 0);
        int i0 = (int)(a * n), i1 = b > a ? Math.Clamp((int)Math.Ceiling(b * n), i0 + 1, n) : i0 + 1;
        double lo = 0, hi = 0;
        for (int i = i0; i < i1; i++) { lo = Math.Min(lo, peaks[i * 2]); hi = Math.Max(hi, peaks[i * 2 + 1]); }
        return (lo, hi);
    };

    /// <summary>A clip of the arrangement: its wave as it is played, loop and stretch included.</summary>
    private static Passing ClipOf(DisplayContext c, int index, ClipSnapshot clip)
    {
        var clips = c.Track.Clips;
        double end = clip.StartBeat + clip.LengthBeats;
        string name = clips.GetName(index);
        if (!clips.TryGetAudioClipInfo(index, out var info)) return new(clip.StartBeat, end, name, _ => (0, 0));
        // How much of the song the wave covers, in beats.
        double span = 0;
        if (info.WarpEnabled && info.WarpBeats > 0) span = (info.WarpPlayEnd > 0 ? info.WarpPlayEnd : info.WarpBeats) - info.WarpPlayStart;
        else if (c.Audio.TryGetSampleInfo(info.SampleId, out var sample) && sample.SampleRate > 0)
        {
            double frames = sample.Frames - info.SourceOffsetFrames;
            if (info.LengthFrames > 0) frames = Math.Min(frames, info.LengthFrames);
            span = frames / sample.SampleRate / Math.Pow(2, info.PitchSemitones / 12.0) * c.Transport.Bpm / 60;
        }
        if (span <= 0) return new(clip.StartBeat, end, name, _ => (0, 0));
        var peaks = c.State.Clip(index, (clip, info), c.Time, () => Read(ClipPoints, (b, n) => clips.ReadPeaks(index, b, n, useOverview: true)));
        var loop = clips.GetArrangementLoop(index);
        float gain = info.Gain;
        var wave = At(peaks, beat =>
        {
            double local = beat - clip.StartBeat;
            if (loop is { } l && l.End > l.Begin) local = l.Begin + ((local + l.Offset) % (l.End - l.Begin) + (l.End - l.Begin)) % (l.End - l.Begin);
            return local / span;
        });
        return new(clip.StartBeat, end, name, beat => wave(beat) is var (lo, hi) ? (lo * gain, hi * gain) : default);
    }

    // The sends, as small bars in the corner while one of them turns.
    private static void Sends(DisplayContext c, LedFrame f)
    {
        if (c.Turning < 0 || c.TurningName is not { } name || !name.StartsWith("Send ", StringComparison.Ordinal)) return;
        const int w = 40, x = LedFrame.W - w;
        for (int y = L; y < L + 10; y++) for (int i = x - 2; i < LedFrame.W; i++) f.Put(i, y, 0);
        f.Text(name, x, L, Widgets.Hot);
        Bar(f, x, L + 7, w, 3, c.Values[c.Turning] ?? 0, Widgets.Hot, false);
    }

    // ---- a group, an instrument track ----------------------------------------------------------

    private static void DrawOutput(DisplayContext c, LedFrame f)
    {
        const int mid = 26, half = 17;
        c.Title = c.Track.Name;
        var members = new List<Track>();
        if (c.TypeKey == DeviceWalk.GroupTrack)
            for (int i = 0, n = c.Tracks.Count; i < n; i++)
                if (c.Tracks.At(i) is { } t && t.TryGetSnapshot(out var info) && info.GroupId == c.TrackId) members.Add(t);
        int shown = Math.Min(members.Count, 9), x0 = LedFrame.W - shown * 5 + 1, width = shown > 0 ? x0 - 4 : LedFrame.W;

        var past = c.State.Output;
        c.Mixer.TryReadTrackMeter(c.TrackId, out var now);
        past.Add((now.PeakLeft, now.PeakRight));
        if (past.Count > LedFrame.W) past.RemoveAt(0);
        f.HLine(0, width - 1, mid, Widgets.Grid, dotted: true);
        for (int i = 0; i < Math.Min(width, past.Count); i++)
        {
            var (left, right) = past[^(i + 1)];
            int x = width - 1 - i, level = i < 3 ? Widgets.Hot : Widgets.Mid + 1;
            if (left > 0.001f) f.VLine(x, mid - Height(left) * half, mid, level);
            if (right > 0.001f) f.VLine(x, mid, mid + Height(right) * half, level);
        }
        for (int i = 0; i < shown; i++)
        {
            double level = c.Mixer.TryReadTrackMeter(members[i].Id, out var m) ? Height(Math.Max(m.PeakLeft, m.PeakRight)) : 0;
            Widgets.Meter(f, x0 + i * 5, L, 3, B - L + 1, level, Widgets.Mark);
        }
        if (c.Turning == 0 && c.Values[0] is { } volume) f.HLine(0, width - 1, B - volume * (B - L), Widgets.Hot);
        if (c.Turning == 1 && c.Values[1] is { } pan) f.Rect(Math.Min(pan, 0.5) * (width - 1), B - 1, Math.Abs(pan - 0.5) * (width - 1) + 1, 2, Widgets.Hot);
        Sends(c, f);
    }

    /// <summary>A peak as a height: −48 dB is nothing, 0 dB is full.</summary>
    private static double Height(double peak) => Math.Clamp((Db(peak) + 48) / 48, 0, 1);
}
