// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The key actions that move the selected arrangement clips (#301, #302, #339).

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.App;

internal static class ClipMoves
{
    private static readonly Dictionary<string, Func<ArrangementView, bool>> Moves = new(StringComparer.Ordinal)
    {
        ["arr.nudgeLeft"] = view => view.NudgeSelectedClips(-1, fine: false),
        ["arr.nudgeRight"] = view => view.NudgeSelectedClips(1, fine: false),
        ["arr.nudgeFineLeft"] = view => view.NudgeSelectedClips(-1, fine: true),
        ["arr.nudgeFineRight"] = view => view.NudgeSelectedClips(1, fine: true),
        ["arr.nudge10SamplesLeft"] = view => view.NudgeSelectedClips(-1, fine: true, samples: 10),
        ["arr.nudge10SamplesRight"] = view => view.NudgeSelectedClips(1, fine: true, samples: 10),
        ["arr.nudgeSampleLeft"] = view => view.NudgeSelectedClips(-1, fine: true, samples: 1),
        ["arr.nudgeSampleRight"] = view => view.NudgeSelectedClips(1, fine: true, samples: 1),
        ["arr.moveToTrackUp"] = view => view.MoveSelectedClipsToTrack(-1),
        ["arr.moveToTrackDown"] = view => view.MoveSelectedClipsToTrack(1),
    };

    public static readonly string[] Actions = [.. Moves.Keys];

    /// <summary>Runs one of <see cref="Actions"/>. False when no clip is selected.</summary>
    public static bool Run(ArrangementView view, string action) => Moves[action](view);

    /// <summary>Whole samples as a step in beats, measured from <paramref name="start"/>: at the audio device's
    /// rate, or at 44.1 kHz while no device has started.</summary>
    public static double SampleStep(AudioIo audio, Transport transport, double start, int dir, int samples)
        => ArrangementMoves.SampleStep(start, dir, samples, audio.SampleRate > 0 ? audio.SampleRate : 44100,
            transport.BeatToSeconds, transport.SecondsToBeat);
}
