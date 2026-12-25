// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.OnScreenController;

namespace Nota.UnitTests.OnScreenController;

/// <summary>Writes down what would be sent to the engine.</summary>
internal sealed class NoteLog : INoteOutput
{
    public List<string> Sent { get; } = [];

    public void NoteOn(int trackId, int pitch, float velocity) => Sent.Add($"on {trackId}:{pitch} {Math.Round(velocity * 127)}");
    public void NoteOff(int trackId, int pitch) => Sent.Add($"off {trackId}:{pitch}");
}
