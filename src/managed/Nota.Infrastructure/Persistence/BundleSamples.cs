// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Loads the samples a `.nota` bundle names, and keeps the place of those whose file isn't there
// yet, for example in a folder a cloud drive hasn't downloaded (#1573). What uses such a file gets
// silence of the right length, and the engine's sample id remembers the file it stands for. A save
// then writes that name back, so the clip stays, and the file isn't pruned when it arrives. The
// silence itself is never saved under the name: see ProjectService.WriteSampleWav.

using System.Collections.Concurrent;
using Nota.Engine;

namespace Nota.Infrastructure;

internal sealed class BundleSamples(ProjectDocument doc, string bundleDir, AudioIo audio,
    SampleStreaming? streaming, List<string> warnings) : IDisposable
{
    /// <summary>The bundle file a silent sample stands for.</summary>
    /// <param name="Relative">Its name in the manifest.</param>
    /// <param name="Path">Where the project was opened from.</param>
    public readonly record struct Missing(string Relative, string Path);

    // For content that plays "to the end" of a file whose length nobody knows.
    private const double UnknownSeconds = 10;
    private const int HeaderBytes = 44;
    private const long MaxFrames = (uint.MaxValue - HeaderBytes) / sizeof(short);

    // Engine sample ids are process-unique, as in BundleContent.
    private static readonly ConcurrentDictionary<long, Missing> StandIns = new();

    private readonly Dictionary<string, (string? Path, long SampleId)> _files = new();

    public static bool IsMissing(long sampleId, out Missing missing) => StandIns.TryGetValue(sampleId, out missing);

    /// <summary>Loads <paramref name="relative"/> through <paramref name="load"/>, which takes a path and
    /// returns the engine's sample id, or 0 when it can't load it. Falls back to silence. Returns 0 only
    /// when that fails too.</summary>
    public long Load(string relative, Func<string, long> load)
    {
        string path = ProjectService.ResolveInBundle(bundleDir, relative);
        long id = File.Exists(path) ? load(path) : 0;
        if (id > 0)
        {
            BundleContent.SeedSample(audio, id, relative);
            return id;
        }
        if (!IsSampleName(relative) || SilentFile(relative) is not { } silent) return 0;
        id = load(silent);
        if (id <= 0) return 0;
        StandIns[id] = new Missing(relative, path);
        streaming?.MarkMissing(id);
        // One reader that streams the file is enough to keep it until the engine closes it.
        if (_files[relative].SampleId is var first && (first == 0 || streaming?.IsStreaming(first) != true))
            _files[relative] = (silent, id);
        return id;
    }

    // A save to another folder copies to this name, so only a plain file name in samples/ may be kept.
    private static bool IsSampleName(string relative)
    {
        const string folder = BundleContent.SamplesDir + "/";
        return relative.StartsWith(folder, StringComparison.Ordinal) && relative.Length > folder.Length
               && relative.AsSpan(folder.Length).IndexOfAny("/\\:") < 0 && !relative.EndsWith('.');
    }

    /// <summary>Hands the silent files over once everything that reads them is loaded.</summary>
    public void Dispose()
    {
        foreach (var (path, id) in _files.Values)
        {
            if (path is null) continue;
            if (streaming is not null) streaming.ReleaseOrRetainTempFile(id, path);
            else try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private string? SilentFile(string relative)
    {
        if (_files.TryGetValue(relative, out var known)) return known.Path;
        string? path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"nota-missing-{Guid.NewGuid():N}.wav");
        try
        {
            WriteSilence(path, FramesNeeded(relative));
            warnings.Add(MissingContentText.Audio(relative));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(path); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            path = null;
        }
        _files[relative] = (path, 0);
        return path;
    }

    // Long enough for every region and warp marker on the file: the engine clamps a take to its sample.
    private long FramesNeeded(string relative)
    {
        double frames = 0;
        bool toTheEnd = false;
        void Region(double offset, long length)
        {
            frames = Math.Max(frames, offset + length);
            toTheEnd |= length <= 0;
        }
        void Clip(AudioClipDto? c)
        {
            if (c is null || c.Sample != relative) return;
            Region(c.SourceOffsetFrames, c.LengthFrames);
            if (c.WarpMarkers is { Count: > 0 } markers) frames = Math.Max(frames, markers.Max(m => m.Src));
        }
        foreach (var t in doc.Tracks)
        {
            foreach (var c in t.AudioClips) Clip(c);
            foreach (var s in t.SessionSlots) Clip(s.Audio);
            foreach (var k in t.Takes ?? [])
                if (k.Sample == relative) Region(k.SourceOffsetFrames, k.LengthFrames);
        }
        if (toTheEnd || !(frames >= 1)) frames = Math.Max(0, frames) + UnknownSeconds * Rate;
        return (long)Math.Min(Math.Ceiling(frames), MaxFrames);
    }

    private int Rate => BundleContent.WavSampleRate(audio.SampleRate);

    // 16-bit mono: the header, then zeros the file system fills in.
    private void WriteSilence(string path, long frames)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using var w = new BinaryWriter(file);
        uint bytes = (uint)(frames * sizeof(short));
        w.Write("RIFF"u8);
        w.Write(HeaderBytes - 8 + bytes);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);                // PCM
        w.Write((short)1);                // mono
        w.Write(Rate);
        w.Write(Rate * sizeof(short));
        w.Write((short)sizeof(short));
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(bytes);
        w.Flush();
        file.SetLength(HeaderBytes + (long)bytes);
    }
}
