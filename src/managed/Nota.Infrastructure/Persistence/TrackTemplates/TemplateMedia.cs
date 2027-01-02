// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Security.Cryptography;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.Infrastructure;

internal static class TemplateMedia
{
    internal static async Task Write(ProjectTarget target, ProjectDocument document, string directory,
        long generation, CancellationToken cancellation)
    {
        var paths = new Dictionary<string, string>();
        foreach (var (relative, id) in document.SampleRefs)
        {
            cancellation.ThrowIfCancellationRequested();
            if (generation != target.Tracks.ProjectGeneration) throw new StaleTemplateException();
            // Project recovery can give a missing recording a playable, silent stand-in.
            // The engine keeps that buffer until the project is reopened.
            if (BundleSamples.IsMissing(id, out var missing))
                throw new FileNotFoundException(Loc.F("track_templates.missing_recording", missing.Path), missing.Path);
            using var reader = target.Audio.OpenSampleReader(id);
            paths[relative] = await Task.Run(() => Copy(reader, directory, relative, cancellation), cancellation);
        }
        if (paths.Count == 0) return;
        string Remap(string key) => paths.GetValueOrDefault(key, key);
        foreach (var row in document.Tracks)
        {
            if (row.Instrument?.Sampler is { Sample.Length: > 0 } sampler) sampler.Sample = Remap(sampler.Sample);
            foreach (var voice in row.Instrument?.VoiceSamples ?? []) voice.Sample = Remap(voice.Sample);
            foreach (var clip in row.AudioClips) clip.Sample = Remap(clip.Sample);
            foreach (var take in row.Takes ?? []) take.Sample = Remap(take.Sample);
            foreach (var slot in row.SessionSlots)
                if (slot.Audio is { } audio) audio.Sample = Remap(audio.Sample);
        }
        // Project bundle pruning uses these keys, even when the WAV is already written.
        var ids = document.SampleRefs.ToArray();
        document.SampleRefs.Clear();
        foreach (var (name, id) in ids) document.SampleRefs.TryAdd(paths[name], id);
    }

    private static string Copy(SampleReader reader, string directory, string relative, CancellationToken cancellation)
    {
        var info = reader.Info;
        string path = Path.Combine(directory, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var hash = BundleContent.BeginSampleHash(info.Frames, info.Channels, info.SampleRate);
        var block = new float[checked(8192 * info.Channels)];
        using (var writer = new WavWriter(path, BundleContent.WavSampleRate(info.SampleRate), info.Channels, WavBitDepth.Float32))
        {
            long total = 0;
            while (total < info.Frames)
            {
                cancellation.ThrowIfCancellationRequested();
                int frames = reader.ReadFrames(block);
                if (frames == 0) throw new EndOfStreamException(relative);
                hash.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(block.AsSpan(0, frames * info.Channels)));
                writer.WriteFrames(block, frames);
                total += frames;
            }
        }
        string key = BundleContent.SampleRel(BundleContent.Hex(hash.GetHashAndReset()));
        string destination = Path.Combine(directory, key);
        if (File.Exists(destination)) File.Delete(path);
        else File.Move(path, destination);
        return key;
    }

    internal static string Digest(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file));
    }

    internal static HashSet<string> Verify(string directory, TemplateDocument metadata)
    {
        var missing = new HashSet<string>();
        if (!metadata.Digests.ContainsKey(ProjectService.ManifestName)) throw new InvalidDataException();
        foreach (var (key, hash) in metadata.Digests)
        {
            if (Path.IsPathRooted(key) || key.Split('/', '\\').Any(p => p is ".." or "." or ""))
                throw new InvalidDataException(key);
            var source = metadata.References.GetValueOrDefault(key);
            string path = source ?? Path.Combine(directory, key);
            try
            {
                if (Digest(path) != hash) throw new InvalidDataException(path);
            }
            catch (IOException ex) when (source is not null && ex is FileNotFoundException or DirectoryNotFoundException)
            {
                missing.Add(key);
            }
        }
        return missing;
    }

    // Only edit the detached restore document. A later insertion can use the originals again.
    internal static void OmitMissing(ProjectDocument doc, HashSet<string> missing)
    {
        foreach (var row in doc.Tracks)
        {
            if (row.Instrument?.Sampler is { } sampler && missing.Contains(sampler.Sample))
                sampler.Sample = "";
            row.Instrument?.VoiceSamples?.RemoveAll(v => missing.Contains(v.Sample));
            row.AudioClips.RemoveAll(c => missing.Contains(c.Sample));
            row.Takes?.RemoveAll(t => missing.Contains(t.Sample));
            row.SessionSlots.RemoveAll(s => s.Audio is { } audio && missing.Contains(audio.Sample));
        }
    }
}
