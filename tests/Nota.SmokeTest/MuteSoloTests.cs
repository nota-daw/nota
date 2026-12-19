// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Issue #419: Mute and Solo are mutually exclusive on a track; Solo temporarily overrides
// Mute and restores it, while an explicit Mute cancels Solo without restoring it.

using System;
using System.Collections.Generic;
using System.IO;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class MuteSoloTests
{
    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        using var e = new Nota.Engine.Engine();
        var track = e.Tracks.AddAudio();

        (bool Muted, bool Soloed) State()
        {
            track.TryGetSnapshot(out var s);
            return (s.IsMuted, s.IsSoloed);
        }

        yield return (State() == (false, false), "Mute and Solo start off");

        track.SetMute(true);
        yield return (State() == (true, false), "Mute alone leaves Solo off");

        track.SetSolo(true);
        yield return (State() == (false, true), "Solo temporarily overrides Mute");

        track.SetSolo(false);
        yield return (State() == (true, false), "Turning Solo off restores the previous Mute");

        track.SetMute(false);
        yield return (State() == (false, false), "Turning Mute off leaves both off");

        track.SetSolo(true);
        track.SetMute(true);
        yield return (State() == (true, false), "Explicit Mute cancels Solo");
        track.SetMute(false);
        yield return (State() == (false, false), "Cancelling Solo with Mute does not restore Solo");

        track.SetMute(true);
        track.SetSolo(true);
        track.SetMute(true);
        yield return (State() == (true, false), "Explicit Mute on a soloed track cancels Solo");
        track.SetMute(false);
        yield return (State() == (false, false), "The Solo-overridden Mute is discarded by an explicit Mute");

        track.SetMute(true);
        track.SetSolo(true);
        track.SetSolo(true);
        yield return (State() == (false, true), "Repeating Solo keeps the saved Mute intact");
        track.SetSolo(false);
        yield return (State() == (true, false), "Repeating Solo still restores the saved Mute");

        track.SetSolo(true);   // Mute stays saved while Solo overrides it
        var saved = track.CaptureMuteSolo();
        track.ApplyMuteSolo(default);
        bool cleared = State() == (false, false);
        track.ApplyMuteSolo(saved);
        track.SetSolo(false);
        yield return (cleared && saved == new TrackMuteSolo(false, true, true) && State() == (true, false),
            "Restoring a captured Mute/Solo pair keeps the saved Mute");

        track.SetSolo(true);
        track.SetMute(true);
        yield return (State() == (true, false),
            "Every Mute/Solo path leaves at most one of them on");

        using var stemEngine = new Nota.Engine.Engine();
        var left = stemEngine.Tracks.AddAudio();
        var right = stemEngine.Tracks.AddAudio();
        left.SetMute(true);
        left.SetSolo(true);   // Solo overrides Mute, with Mute saved
        var rightBefore = right.CaptureMuteSolo();
        string dir = Path.Combine(Path.GetTempPath(), "nota-mute-solo-" + Guid.NewGuid().ToString("N"));
        bool exported;
        try
        {
            int stems = new AudioExporter(stemEngine).ExportStems(
                new ExportRequest(dir, 1.0, 120.0, 48000, WavBitDepth.Pcm16, false, false));
            exported = stems == 2 && right.CaptureMuteSolo() == rightBefore;
        }
        finally { try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { } }
        left.SetSolo(false);
        yield return (exported && left.CaptureMuteSolo() == new TrackMuteSolo(true, false, false),
            "Stem export restores a Solo-overridden Mute");
    }
}
