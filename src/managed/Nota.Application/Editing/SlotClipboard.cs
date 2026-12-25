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
public sealed class SlotClipboard<TClip>(object project, int trackId, int scene, bool cut, int sceneCount, TClip clip)
    where TClip : class
{
    private int _sceneCount = sceneCount;
    private TClip _clip = clip;

    public int TrackId { get; private set; } = trackId;
    public int Scene { get; private set; } = scene;
    /// <summary>A paste moves the clip.</summary>
    public bool Cut { get; private set; } = cut;
    /// <summary>The clip is gone, so there is nothing to paste.</summary>
    public bool IsEmpty { get; private set; }

    public bool IsFrom(object other) => project.Equals(other);

    /// <summary>The grid inserted, moved or deleted a row: where each scene is now, −1 for a deleted one.</summary>
    public void RowsMoved(Func<int, int> map, int sceneCount)
    {
        Scene = map(Scene);
        _sceneCount = sceneCount;
        IsEmpty |= Scene < 0;
    }

    /// <summary>Another clip was put into a slot.</summary>
    public void Replaced(int trackId, int scene) => IsEmpty |= (trackId, scene) == (TrackId, Scene);

    /// <summary>A cut clip was pasted: it lives there now, and pasting it again copies it.</summary>
    public void Moved(int trackId, int scene) => (TrackId, Scene, Cut, IsEmpty) = (trackId, scene, false, false);

    /// <summary>The slots may have changed in a way the grid did not make itself, such as Undo or an
    /// agent's edit. <paramref name="clipAt"/> reads a scene of <see cref="TrackId"/>, null when empty.</summary>
    public void Look(Func<int, TClip?> clipAt, int sceneCount)
    {
        if (IsEmpty) return;
        var here = clipAt(Scene);
        if (_clip.Equals(here)) { _sceneCount = sceneCount; return; }
        for (int s = 0; s < sceneCount; s++)
            if (s != Scene && _clip.Equals(clipAt(s))) { (Scene, _sceneCount) = (s, sceneCount); return; }
        // Not found as it was: edited in place, unless its slot is empty or a row has gone.
        if (here is null || sceneCount < _sceneCount) { IsEmpty = true; return; }
        (_clip, _sceneCount) = (here, sceneCount);
    }
}
