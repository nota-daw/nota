// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Everything that makes an audio clip play the way it does — region, gain, pitch, reverse,
// warp (mode, markers, trim), clip envelopes, ADSR — read off the engine and put back onto a
// new clip. The project file saves and loads clips through it, and Separate Stems uses it to
// give each stem a clip shaped exactly like the one it came from, over a different file.

using Nota.Engine;

namespace Nota.Infrastructure;

internal static class AudioClipState
{
    /// <summary>The clip's state; <see cref="AudioClipDto.Sample"/> is left for the caller.</summary>
    public static AudioClipDto Capture(Track track, int clipIndex, AudioClipInfo ac)
    {
        var clips = track.Clips;
        var dto = new AudioClipDto
        {
            Name = clips.GetName(clipIndex) is { Length: > 0 } an ? an : null,
            Active = !clips.TryGetSnapshot(clipIndex, out var gci) || gci.IsActive,
            StartBeat = ac.StartBeat,
            SourceOffsetFrames = ac.SourceOffsetFrames,
            LengthFrames = ac.LengthFrames,
            Gain = ac.Gain,
            PitchSemitones = ac.PitchSemitones,
            WarpEnabled = ac.WarpEnabled ? 1 : 0,
            WarpMode = (int)ac.WarpMode,
            WarpBeats = ac.WarpBeats,
            WarpPlayStart = ac.WarpPlayStart,
            WarpPlayEnd = ac.WarpPlayEnd,
            Reversed = ac.Reversed,
        };
        if (clipIndex >= 0 && clips.TryGetRetainedAudioTiming(clipIndex, out var timing, out var tempo))
            dto.RetainedTiming = new RetainedAudioTimingDto
            {
                OriginalStartBeat = timing.OriginalStartBeat,
                FlatBpm = timing.FlatBpm,
                StartSeconds = timing.StartSeconds,
                EndSeconds = timing.EndSeconds,
                TempoPoints = tempo.Length == 0 ? null : Array.ConvertAll(tempo, AutomationPointDto.FromEngine),
            };
        // Warp off keeps its markers for a later re-enable (#310), so they're saved either way.
        if (ac.WarpEnabled || ac.WarpBeats > 0)
        {
            var (ms, mb) = clips.GetWarpMarkers(clipIndex);   // all of them (#537)
            int nm = ms.Length;
            if (nm >= 2)
            {
                dto.WarpMarkers = new List<WarpMarkerDto>(nm);
                for (int k = 0; k < nm; k++) dto.WarpMarkers.Add(new WarpMarkerDto { Src = ms[k], Beat = mb[k] });
            }
        }
        var env = clips.GetVolumeEnvelope(clipIndex);   // clip volume envelope (v8)
        if (env.Length > 0) dto.VolumeEnvelope = Array.ConvertAll(env, AutomationPointDto.FromEngine);
        var penv = clips.GetPanEnvelope(clipIndex);     // clip pan envelope (v9)
        if (penv.Length > 0) dto.PanEnvelope = Array.ConvertAll(penv, AutomationPointDto.FromEngine);
        var adsr = clips.GetAdsr(clipIndex);            // ADSR (v20); identity is omitted
        if (!adsr.IsIdentity) dto.Adsr = ClipAdsrDto.FromEngine(adsr);
        return dto;
    }

    /// <summary>Adds a clip playing <paramref name="path"/> shaped as <paramref name="ac"/> on
    /// <paramref name="track"/>. Returns its index, or -1 when the file can't be loaded.</summary>
    public static int Restore(Track track, AudioClipDto ac, string path,
        Action<string>? warn = null)
    {
        var clips = track.Clips;
        int ci = clips.AddAudio(path, ac.StartBeat, ac.SourceOffsetFrames, ac.LengthFrames, ac.Gain);
        if (ci < 0) return -1;
        if (ac.Name is { Length: > 0 } acn) clips.SetName(ci, acn);
        if (!ac.Active) clips.SetActive(ci, false);   // clip deactivate (v17)
        ApplyShape(track, ci, ac);
        if (ac.RetainedTiming is { } timing && !RestoreTiming(clips, ci, timing))
        {
            string message = $"Couldn't restore the original timing of audio clip \"{ac.Sample}\".";
            if (warn is null) throw new InvalidOperationException(message);
            warn(message);
        }
        return ci;
    }

    private static bool RestoreTiming(ClipCollection clips, int clipIndex, RetainedAudioTimingDto timing)
        => clips.RestoreRetainedAudioTiming(clipIndex,
            new RetainedAudioTimingInfo(timing.OriginalStartBeat, timing.FlatBpm, timing.StartSeconds, timing.EndSeconds),
            timing.TempoPoints is { } points ? Array.ConvertAll(points, p => p.ToEnginePoint()) : Array.Empty<Nota.Engine.AutomationPoint>());

    /// <summary>Pitch, reverse, warp, envelopes and ADSR onto an existing clip — an
    /// arrangement clip, or a Session slot's take addressed by <see cref="Nota.Engine.Session.AudioClipIndex"/>.</summary>
    public static void ApplyShape(Track track, int ci, AudioClipDto ac)
    {
        var clips = track.Clips;
        if (ac.PitchSemitones != 0) clips.SetPitch(ci, ac.PitchSemitones);
        if (ac.Reversed) clips.SetReverse(ci, true);   // reverse (v19)
        // Markers go on first: warp then switches on with them as they were (no tempo
        // detection), and a warp-off clip keeps them for a later re-enable (#310).
        bool markers = ac.WarpMarkers is { Count: >= 2 };
        if (markers)
        {
            var wm = ac.WarpMarkers!;
            var ms = new double[wm.Count]; var mb = new double[wm.Count];
            for (int k = 0; k < wm.Count; k++) { ms[k] = wm[k].Src; mb[k] = wm[k].Beat; }
            clips.SetWarpMarkers(ci, ms, mb);   // also sets warpBeats from the last marker
        }
        if (ac.WarpEnabled != 0)
        {
            clips.SetWarp(ci, true, (Nota.Engine.WarpMode)ac.WarpMode);
            if (!markers && ac.WarpBeats > 0) clips.SetWarpLength(ci, ac.WarpBeats);
        }
        else if (markers) clips.SetWarp(ci, false, (Nota.Engine.WarpMode)ac.WarpMode);   // keep the mode for re-enable
        if ((ac.WarpEnabled != 0 || markers) && ac.WarpPlayEnd > 0)   // restore the trim window (v11); 0 = whole warp
            clips.SetWarpTrim(ci, ac.WarpPlayStart, ac.WarpPlayEnd);
        if (ac.VolumeEnvelope is { Length: > 0 } venv)   // clip volume envelope (v8)
            clips.SetVolumeEnvelope(ci, Array.ConvertAll(venv, p => p.ToEnginePoint()));
        if (ac.PanEnvelope is { Length: > 0 } penv)      // clip pan envelope (v9)
            clips.SetPanEnvelope(ci, Array.ConvertAll(penv, p => p.ToEnginePoint()));
        if (ac.Adsr is { } adsr)                          // ADSR (v20)
            clips.SetAdsr(ci, adsr.ToEngineAdsr());
    }
}
