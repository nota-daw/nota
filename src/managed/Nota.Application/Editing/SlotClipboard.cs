// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Session slot on the clip clipboard (#1247, 046). It is a reference, not a copy: a paste reads
// the clip as it is then, and a cut moves it. Slots are addressed by scene, and the clip under a
// scene changes when rows are inserted, moved or deleted or the clip is replaced. So the reference
// follows its clip, and lets go when the clip is gone. Pure, so the unit tests drive it.

using System;

namespace Nota.Application.Editing;

/// <summary>A cut or copied slot. <typeparamref name="TClip"/> is what a slot holds, compared by value.</summary>
/// <param name="project">The project it was taken from: another one has no such clip.</param>
/// <param name="clips">What the track holds in each scene, null for an empty one. The other clips tell a
/// moved row from an edit, also when one of them is a copy of this clip.</param>
public sealed class SlotClipboard<TClip>(object project, int trackId, int scene, bool cut, TClip?[] clips)
    where TClip : class
{
    private TClip?[] _clips = clips;

    public int TrackId { get; private set; } = trackId;
    public int Scene { get; private set; } = scene;
    /// <summary>A paste moves the clip.</summary>
    public bool Cut { get; private set; } = cut;
    /// <summary>The clip is gone, so there is nothing to paste.</summary>
    public bool IsEmpty { get; private set; }

    public bool IsFrom(object other) => project.Equals(other);

    /// <summary>The grid inserted, moved or deleted a row: where each scene is now, −1 for a deleted one.</summary>
    public void RowsMoved(Func<int, int> map, TClip?[] clips)
    {
        (Scene, _clips) = (map(Scene), clips);
        IsEmpty |= Scene < 0;
    }

    /// <summary>Another clip was put into a slot.</summary>
    public void Replaced(int trackId, int scene) => IsEmpty |= (trackId, scene) == (TrackId, Scene);

    /// <summary>A cut clip was pasted: it lives there now, and pasting it again copies it.</summary>
    public void Moved(int trackId, int scene, TClip?[] clips)
        => (TrackId, Scene, Cut, IsEmpty, _clips) = (trackId, scene, false, false, clips);

    /// <summary>The slots may have changed in a way the grid did not make itself, such as Undo or an
    /// agent's edit. The scenes that read as before at the top and at the bottom kept their clips, so
    /// only what lies between them can have been edited, moved or deleted.</summary>
    public void Look(TClip?[] clips)
    {
        if (IsEmpty) return;
        var (was, now) = (_clips, clips);
        int shorter = Math.Min(was.Length, now.Length), top = 0, bottom = 0;
        while (top < shorter && Equals(was[top], now[top])) top++;
        while (bottom < shorter - top && Equals(was[^(bottom + 1)], now[^(bottom + 1)])) bottom++;
        _clips = now;
        if (MayBeDeleted(was, now, Scene)) { IsEmpty = true; return; }
        if (Scene < top) return;
        if (Scene >= was.Length - bottom) { Scene += now.Length - was.Length; return; }
        // Rows move with their neighbours, so of identical clips it is the one with the most of its own.
        int found = -1, most = 0;
        for (int s = top; s < now.Length - bottom; s++)
            if (Shared(was, Scene, now, s) is var shared && shared > most) (found, most) = (s, shared);
        // Not found as it was: edited in place, unless its slot is empty or a row has gone.
        if (found >= 0) Scene = found;
        else IsEmpty = now.Length < was.Length || now[Scene] is null;
    }

    // Rows were only deleted, and which of several identical ones it was cannot be told: this clip may be gone.
    private static bool MayBeDeleted(TClip?[] was, TClip?[] now, int scene)
    {
        int gone = was.Length - now.Length, top = 0, bottom = 0;
        if (gone <= 0) return false;
        while (top < now.Length && Equals(was[top], now[top])) top++;
        while (bottom < now.Length && Equals(was[^(bottom + 1)], now[^(bottom + 1)])) bottom++;
        // The deleted block started at one of the rows from now.Length - bottom to top.
        return top + bottom >= now.Length && scene >= now.Length - bottom && scene < top + gone;
    }

    // How many slots in a row around the two read the same, 0 when the two themselves do not.
    private static int Shared(TClip?[] a, int i, TClip?[] b, int j)
    {
        int from = 0, to = 0;
        while (i + to < a.Length && j + to < b.Length && Equals(a[i + to], b[j + to])) to++;
        if (to == 0) return 0;
        while (i > from && j > from && Equals(a[i - from - 1], b[j - from - 1])) from++;
        return from + to;
    }
}
