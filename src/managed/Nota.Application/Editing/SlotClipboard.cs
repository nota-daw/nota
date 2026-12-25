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
        if (Scene < top) return;
        if (Scene >= was.Length - bottom) { Scene += now.Length - was.Length; return; }
        for (int s = top; s < now.Length - bottom; s++)
            if (Equals(was[Scene], now[s])) { Scene = s; return; }
        // Not found as it was: edited in place, unless its slot is empty or a row has gone.
        IsEmpty = now.Length < was.Length || now[Scene] is null;
    }
}
