// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

/// <summary>Starts a Session slot's take and says why when the engine refuses it (#1026).</summary>
internal static class SessionSlotRecording
{
    internal static void Start(Recorder recorder, Track track, int scene, Action<string> say)
    {
        recorder.RecordSlot(track, scene);
        if (Refusal(recorder) is { } reason) say(reason);
    }

    /// <summary>Why the last slot didn't record, or null when it did.</summary>
    internal static string? Refusal(Recorder recorder) =>
        recorder.StartStatus == RecordingStartStatus.ArrangementTakeRunning ? Loc.T("session.record_refused_arrangement_take") : null;
}
