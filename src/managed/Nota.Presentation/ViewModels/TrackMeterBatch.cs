// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation;

/// <summary>Reusable per-view scratch cache for single-call batch track meter polling.</summary>
public sealed class TrackMeterBatch
{
    private Nota.Engine.TrackMeter[] _buffer = [];
    private readonly System.Collections.Generic.Dictionary<int, Nota.Engine.StereoMeter> _byTrack = new();

    public void Refresh(Nota.Engine.Mixer mixer)
    {
        _byTrack.Clear();
        int total = mixer.ReadTrackMeters(_buffer);
        if (total > _buffer.Length)
        {
            _buffer = new Nota.Engine.TrackMeter[total];
            total = mixer.ReadTrackMeters(_buffer);
        }
        int count = System.Math.Min(total, _buffer.Length);
        for (int i = 0; i < count; i++)
        {
            ref readonly var entry = ref _buffer[i];
            if (entry.TrackId >= 0) _byTrack[entry.TrackId] = entry.Meter;
        }
    }

    public bool TryGet(int trackId, out Nota.Engine.StereoMeter meter) => _byTrack.TryGetValue(trackId, out meter);
}
