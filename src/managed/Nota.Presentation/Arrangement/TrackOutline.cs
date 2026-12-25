// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Arrangement;

/// <summary>The group forest of a track list. A track whose parent is a group in the list is that
/// group's child. Any other track is top level, also when its parent is missing or not a group.
/// Children and top-level tracks keep the order of the list.</summary>
public sealed class TrackOutline<T> where T : notnull
{
    /// <summary>One row: a group comes right before its children.</summary>
    public readonly record struct Row(T Item, int Depth, int ParentId);

    private readonly Func<T, int> _id;
    private readonly Dictionary<int, List<T>> _children = [];
    private readonly List<T> _roots = [];

    public TrackOutline(IReadOnlyList<T> items, Func<T, int> id, Func<T, int> parentId, Func<T, bool> isGroup)
    {
        _id = id;
        var groups = new HashSet<int>();
        foreach (var item in items)
            if (isGroup(item)) groups.Add(id(item));
        foreach (var item in items)
        {
            int parent = parentId(item);
            if (parent < 0 || !groups.Contains(parent)) _roots.Add(item);
            else if (_children.TryGetValue(parent, out var siblings)) siblings.Add(item);
            else _children[parent] = [item];
        }
        IsGroup = isGroup;
    }

    private Func<T, bool> IsGroup { get; }

    /// <summary>The rows in order, without the tracks inside a folded group.</summary>
    public List<Row> Rows(Func<int, bool>? isFolded = null)
    {
        var rows = new List<Row>();
        void Add(T item, int depth, int parent)
        {
            rows.Add(new(item, depth, parent));
            int id = _id(item);
            if (isFolded?.Invoke(id) == true || !_children.TryGetValue(id, out var children)) return;
            foreach (var child in children) Add(child, depth + 1, id);
        }
        foreach (var root in _roots) Add(root, 0, -1);
        return rows;
    }

    /// <summary>Every track inside a group at any depth, folded or not, without the groups themselves.</summary>
    public List<T> TracksIn(int groupId)
    {
        var tracks = new List<T>();
        void Add(int id)
        {
            if (!_children.TryGetValue(id, out var children)) return;
            foreach (var child in children)
            {
                if (!IsGroup(child)) tracks.Add(child);
                Add(_id(child));
            }
        }
        Add(groupId);
        return tracks;
    }
}
