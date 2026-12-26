// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;
using Nota.Presentation.OnScreenController;

namespace Nota.App.Input;

/// <summary>Sends notes played in the app to the engine: to one track, or to the armed ones.</summary>
internal sealed class EngineNoteOutput(MidiIo midi) : INoteOutput
{
    public void NoteOn(int trackId, int pitch, float velocity)
    {
        if (trackId == NoteHolds.ArmedTracks) midi.NoteOn(pitch, velocity);
        else if (trackId != NoteHolds.Nowhere) midi.SendTrackNoteOn(trackId, pitch, velocity);
    }

    public void NoteOff(int trackId, int pitch)
    {
        if (trackId == NoteHolds.ArmedTracks) midi.NoteOff(pitch);
        else if (trackId != NoteHolds.Nowhere) midi.SendTrackNoteOff(trackId, pitch);
    }
}
