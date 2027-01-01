// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;

namespace Nota.Application;

public readonly record struct TemplateTrack(int Id, string Name, TrackKind Kind, int Parent);

public static class TemplateRouting
{
    // A blank name cannot identify an external destination, even if it is the only blank row.
    public static (int? Id, bool Ambiguous) Match(IEnumerable<TemplateTrack> tracks, string name, TrackKind kind)
    {
        if (string.IsNullOrEmpty(name)) return (null, false);
        int? found = null;
        foreach (var track in tracks)
        {
            if (track.Name != name || track.Kind != kind) continue;
            if (found.HasValue) return (null, true);
            found = track.Id;
        }
        return (found, false);
    }

    public static (int Parent, int Index)? Position(IReadOnlyList<TemplateTrack> rows, TemplatePlacement placement)
    {
        if (placement is TemplatePlacement.Append) return (-1, -1);
        if (placement is TemplatePlacement.Gap gap)
        {
            if (gap.Index < 0 || gap.Index > rows.Count ||
                (gap.GroupId is int id && !rows.Any(t => t.Id == id && t.Kind == TrackKind.Group))) return null;
            return (gap.GroupId ?? -1, gap.Index);
        }
        int anchor = ((TemplatePlacement.Header)placement).TrackId;
        int row = 0;
        while (row < rows.Count && rows[row].Id != anchor) row++;
        if (row == rows.Count) return null;
        if (rows[row].Kind != TrackKind.Group) return (rows[row].Parent, row + 1);
        var descendants = new HashSet<int> { anchor };
        int end = row + 1;
        while (end < rows.Count && descendants.Contains(rows[end].Parent))
            descendants.Add(rows[end++].Id);
        return (anchor, end);
    }
}
