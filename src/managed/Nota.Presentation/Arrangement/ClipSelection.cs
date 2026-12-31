// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Collections;
using Nota.Application.Editing;

namespace Nota.Presentation.Arrangement;

/// <summary>
/// The selected Arrangement clips and why each is selected (#1247, 039). A clip is picked by
/// hand, picked alone (⌥ on a linked track: edits stay on its track and no partners join), or a
/// partner a group Link added (specs/076). Partners keep their own track on a move and leave
/// with the clip that brought them. <c>matches</c> names the clips a Link pairs with one clip.
/// </summary>
public sealed class ClipSelection : IReadOnlyCollection<(int track, int clip)>
{
    private readonly HashSet<(int track, int clip)> _clips = [];
    private readonly HashSet<(int track, int clip)> _partners = [];
    private readonly HashSet<(int track, int clip)> _alone = [];

    public int Count => _clips.Count;
    public bool Contains((int track, int clip) clip) => _clips.Contains(clip);

    /// <summary>True when a Link added the clip.</summary>
    public bool IsPartner((int track, int clip) clip) => _partners.Contains(clip);

    /// <summary>True when the clip was picked alone.</summary>
    public bool IsAlone((int track, int clip) clip) => _alone.Contains(clip);

    public void Clear()
    {
        _clips.Clear();
        _partners.Clear();
        _alone.Clear();
    }

    /// <summary>Selects exactly these clips, all as picked by hand.</summary>
    public void Replace(IEnumerable<(int track, int clip)> clips)
    {
        var next = clips.ToArray();
        Clear();
        _clips.UnionWith(next);
    }

    /// <summary>Marks a selected clip as picked alone.</summary>
    public void KeepAlone((int track, int clip) clip)
    {
        if (_clips.Contains(clip)) _alone.Add(clip);
    }

    /// <summary>Adds the clips a Link pairs with a picked one. Clips already picked stay picked.</summary>
    public void AddPartners(IEnumerable<(int track, int clip)> matches)
    {
        foreach (var match in matches)
            if (_clips.Add(match)) _partners.Add(match);
    }

    /// <summary>Adds the clip and its partners, or removes it with the partners a Link added.
    /// Clips picked by hand stay. True when the clip is selected afterwards.</summary>
    public bool Toggle((int track, int clip) clip, IEnumerable<(int track, int clip)> matches)
    {
        bool removed = _clips.Remove(clip);
        _partners.Remove(clip);
        _alone.Remove(clip);
        if (!removed)
        {
            _clips.Add(clip);
            AddPartners(matches);
            return true;
        }
        foreach (var match in matches)
            if (_partners.Remove(match)) _clips.Remove(match);
        return false;
    }

    /// <summary>The link sets changed: drops the partners no picked clip pairs with any more and
    /// adds the new ones. Clips picked alone bring none.</summary>
    public void Reconcile(Func<(int track, int clip), IEnumerable<(int track, int clip)>> matches)
    {
        var picked = _clips.Where(c => !_partners.Contains(c)).ToHashSet();
        var wanted = picked.Where(c => !_alone.Contains(c)).SelectMany(matches).Where(m => !picked.Contains(m)).ToHashSet();
        foreach (var gone in _partners.Where(p => !wanted.Contains(p)).ToArray())
        {
            _partners.Remove(gone);
            _clips.Remove(gone);
        }
        AddPartners(wanted);
    }

    /// <summary>Tells picked clips from partners again after an edit selected what it placed. In
    /// each link set the clips on the primary's track, or on the set's first selected track, are
    /// the picked ones. A selected clip that matches one of them is its partner.</summary>
    public void Relink(GroupLink link, int primaryTrack, Func<(int track, int clip), IEnumerable<(int track, int clip)>> matches)
    {
        _partners.Clear();
        if (!link.AnyLinked) return;
        foreach (var set in _clips.Where(c => link.IsLinked(c.track)).GroupBy(c => link.RootOf(c.track)))
        {
            int pickedTrack = set.Any(c => c.track == primaryTrack) ? primaryTrack : set.First().track;
            foreach (var picked in set.Where(c => c.track == pickedTrack))
                _partners.UnionWith(matches(picked).Where(_clips.Contains));
        }
    }

    public HashSet<(int track, int clip)>.Enumerator GetEnumerator() => _clips.GetEnumerator();
    IEnumerator<(int track, int clip)> IEnumerable<(int track, int clip)>.GetEnumerator() => GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
