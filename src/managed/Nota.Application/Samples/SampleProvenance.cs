// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;
using Nota.Application.Browser;

namespace Nota.Application.Samples;

/// <summary>Source paths and display names used to locate and save the current project's samples.</summary>
public sealed class SampleProvenance(TrackCollection tracks)
{
    private readonly object _gate = new();
    private readonly Dictionary<long, string> _names = new();
    private readonly Dictionary<long, string> _sources = new();
    private long _generation = tracks.ProjectGeneration;

    public int PlaceImport(Track track, AudioImport import, double startBeat)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (!tracks.Contains(track)) return -1;
        int clip = track.Clips.AddImported(import, startBeat);
        if (clip >= 0 && track.Clips.TryGetAudioClipInfo(clip, out var info))
            RememberSource(info.SampleId, import.Path);
        return clip;
    }

    public void RememberSample(long id, string path, bool keepBundleCopy = false)
    {
        SetName(id, Path.GetFileNameWithoutExtension(path));
        RememberSource(id, path, keepBundleCopy);
    }

    public void RememberSource(long id, string path, bool keepBundleCopy = false)
    {
        if (id == 0 || string.IsNullOrEmpty(path)) return;
        string full;
        try { full = Path.GetFullPath(path); }
        catch (ArgumentException) { return; }
        catch (NotSupportedException) { return; }
        catch (PathTooLongException) { return; }

        if (IsBundleCopy(full) ? !keepBundleCopy : SampleFolderRules.IsSameOrInside(full, Path.GetTempPath()))
            return;
        SetSource(id, full);
    }

    public string GetName(long id) => Read(_names, id);
    public string GetSource(long id) => Read(_sources, id);
    public void SetName(long id, string? name) => Write(_names, id, name);
    public void SetSource(long id, string? path) => Write(_sources, id, path);

    private string Read(Dictionary<long, string> values, long id)
    {
        lock (_gate)
        {
            RefreshGeneration();
            return values.GetValueOrDefault(id) ?? "";
        }
    }

    private void Write(Dictionary<long, string> values, long id, string? value)
    {
        if (id == 0) return;
        lock (_gate)
        {
            RefreshGeneration();
            if (string.IsNullOrEmpty(value)) values.Remove(id);
            else values[id] = value;
        }
    }

    /// <summary>Transfer names and paths collected by a successful, isolated track restore.</summary>
    public void MergeFrom(SampleProvenance staged)
    {
        if (ReferenceEquals(staged, this)) return;
        KeyValuePair<long, string>[] names, sources;
        lock (staged._gate)
        {
            staged.RefreshGeneration();
            names = staged._names.ToArray();
            sources = staged._sources.ToArray();
        }
        foreach (var (id, name) in names) SetName(id, name);
        foreach (var (id, source) in sources) SetSource(id, source);
    }

    private void RefreshGeneration()
    {
        long generation = tracks.ProjectGeneration;
        if (_generation == generation) return;
        _names.Clear();
        _sources.Clear();
        _generation = generation;
    }

    private static bool IsBundleCopy(string path)
    {
        var dir = Path.GetDirectoryName(path);
        return dir is not null && string.Equals(Path.GetFileName(dir), "samples", StringComparison.OrdinalIgnoreCase)
            && Path.GetDirectoryName(dir)?.EndsWith(".nota", StringComparison.OrdinalIgnoreCase) == true;
    }
}
