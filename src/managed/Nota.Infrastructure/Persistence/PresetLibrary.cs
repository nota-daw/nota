// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Collections.Concurrent;

namespace Nota.Infrastructure;

/// <summary>IPresetLibrary over PresetService, mapping the on-disk DTO to the
/// browser-facing PresetInfo so callers never see the persistence model. A file is read
/// again only when it changes: a preset can carry samples, and the preset panel lists the
/// folder each time it opens (specs/159).</summary>
public sealed class PresetLibrary : IPresetLibrary
{
    private readonly ConcurrentDictionary<string, (DateTime Written, long Length, PresetInfo? Info)> _read = new();

    public IReadOnlyList<PresetInfo> List(string folder)
    {
        var list = new List<PresetInfo>();
        foreach (var file in PresetService.Files(folder))
        {
            DateTime written;
            long length;
            try { written = file.LastWriteTimeUtc; length = file.Length; }
            catch (IOException) { continue; }   // deleted since it was listed
            if (!_read.TryGetValue(file.FullName, out var known) || known.Written != written || known.Length != length)
                _read[file.FullName] = known = (written, length, Read(file.FullName));
            if (known.Info is { } info) list.Add(info);
        }
        return list;
    }

    private static PresetInfo? Read(string path) => PresetService.TryLoad(path) is { } doc
        ? new PresetInfo(path, doc.DisplayName, doc.Type, doc.DeviceName, doc.BuiltinKind, doc.PluginId)
        : null;
}
