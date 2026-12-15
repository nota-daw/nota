// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Presentation.Arrangement;

/// <summary>One Arrangement row as a clip drag sees it when the drag starts. A group or a
/// return row holds no clips.</summary>
public readonly record struct GroupMoveRow(int TrackId, bool Instrument, bool HoldsClips);

/// <summary>One dragged clip: the row it started on and whether a group Link added it.</summary>
public readonly record struct GroupMoveMember(int Row, bool Partner);

/// <summary>
/// The vertical shift of a dragged clip group (#1247, 009). The rows and members are fixed
/// when the drag starts, so the preview and the drop ask the same question and get the same
/// answer. A shift is all or nothing: every clip that has to change track needs a row that
/// exists and takes its kind of clip, or the whole group keeps its tracks.
/// </summary>
public sealed class GroupMovePolicy
{
    private readonly GroupMoveRow[] _rows;
    private readonly GroupMoveMember[] _members;

    public GroupMovePolicy(IReadOnlyList<GroupMoveRow> rows, IReadOnlyList<GroupMoveMember> members)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(members);
        _rows = rows.ToArray();
        _members = members.ToArray();
        foreach (var m in _members)
            if (m.Row < 0 || m.Row >= _rows.Length)
                throw new ArgumentOutOfRangeException(nameof(members), m.Row, "A member must start on a row of the drag.");
    }

    /// <summary>The rows the drag started with.</summary>
    public IReadOnlyList<GroupMoveRow> Rows => _rows;

    /// <summary>
    /// The track member <paramref name="member"/> lands on for a <paramref name="shift"/> that
    /// <see cref="Shift"/> returned: its own track for no shift or a partner on a move.
    /// </summary>
    public int TrackFor(int member, int shift, bool copy)
    {
        var m = _members[member];
        return _rows[!copy && m.Partner ? m.Row : m.Row + shift].TrackId;
    }

    /// <summary>
    /// True while <paramref name="rows"/> show the same tracks in the same order as when the
    /// drag started. Otherwise every captured row index may name another track, and the drag
    /// has to be dropped before it edits anything.
    /// </summary>
    public bool Matches<T>(IReadOnlyList<T> rows, Func<T, int> trackId)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(trackId);
        if (rows.Count != _rows.Length) return false;
        for (int i = 0; i < _rows.Length; i++)
            if (trackId(rows[i]) != _rows[i].TrackId) return false;
        return true;
    }

    /// <summary>
    /// The shift the group takes when the pointer asks for <paramref name="requested"/> rows:
    /// the request itself, or 0. On a move a linked partner keeps its own track, so it does
    /// not count; a copy places every clip, partners included. No clip lands on a group or a
    /// return row, the same rule as ⌥↑/⌥↓.
    /// </summary>
    public int Shift(int requested, bool copy)
    {
        if (requested == 0) return 0;
        foreach (var m in _members)
        {
            if (!copy && m.Partner) continue;
            int to = m.Row + requested;
            if (to < 0 || to >= _rows.Length) return 0;
            if (!_rows[to].HoldsClips) return 0;
            if (_rows[to].Instrument != _rows[m.Row].Instrument) return 0;
        }
        return requested;
    }
}
