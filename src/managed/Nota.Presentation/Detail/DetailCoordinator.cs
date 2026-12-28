// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Detail;

// A Session slot can synchronously select a track. Both notifications run under the
// same passive-selection guard, including while controls transfer between windows.
public sealed class DetailCoordinator
{
    private int _depth;
    public bool Following => _depth > 0;

    public void FollowTrack(int trackId, Action<int> arm, Func<int, TrackSelection> capture,
        Action<DetailDecision> apply) => Follow(() =>
    {
        arm(trackId);
        return DetailDecision.FollowTrack(capture(trackId));
    }, apply);

    public void Follow(Func<DetailDecision> capture, Action<DetailDecision> apply)
    {
        _depth++;
        try
        {
            var decision = capture();
            if (decision != DetailDecision.Keep) apply(decision);
        }
        finally { _depth--; }
    }
}
