// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Session slot on the clip clipboard (#1247, 046). It is a reference, not a copy: a paste reads
// the clip as it is then, and a cut moves it. Slots are addressed by scene, and the clip under a
// scene changes when rows are inserted, moved or deleted or the clip is replaced. So the reference
// follows its clip, and lets go when the clip is gone. Pure, so the unit tests drive it.

using System;
using System.Linq;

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
        // Between them only a clip without an identical copy can be followed. Of several, any may be this one.
        var clip = was[Scene];
        int before = was[top..^bottom].Count(c => Equals(c, clip)), after = now[top..^bottom].Count(c => Equals(c, clip));
        if (after == 0) IsEmpty = now.Length < was.Length || now[Scene] is null;   // else edited in place
        else if (before == 1 && after == 1) Scene = Array.FindIndex(now, top, c => Equals(c, clip));
        else IsEmpty = true;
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
}
