// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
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

        using var copyEngine = new Nota.Engine.Engine();
        var original = copyEngine.Tracks.AddAudio();
        original.SetMute(true);
        original.SetSolo(true);
        var duplicate = copyEngine.Tracks.Duplicate(original);
        var like = copyEngine.Tracks.AddLike(original);
        bool copiesSaved = duplicate?.CaptureMuteSolo() == new TrackMuteSolo(false, true, true)
            && like?.CaptureMuteSolo() == new TrackMuteSolo(false, true, true);
        duplicate?.SetSolo(false);
        like?.SetSolo(false);
        bool copiesRestore = duplicate?.CaptureMuteSolo() == new TrackMuteSolo(true, false, false)
            && like?.CaptureMuteSolo() == new TrackMuteSolo(true, false, false);
        yield return (copiesSaved && copiesRestore, "Duplicated and AddLike tracks keep the Mute saved under Solo");

        string bundle = Path.Combine(Path.GetTempPath(), "nota-mute-solo-" + Guid.NewGuid().ToString("N") + ".nota");
        bool projectSaved, projectRestored;
        try
        {
            using var saveEngine = new Nota.Engine.Engine();
            var savedTrack = saveEngine.Tracks.AddAudio();
            savedTrack.SetMute(true);
            savedTrack.SetSolo(true);
            var doc = ProjectService.Capture(saveEngine.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
            projectSaved = doc.Tracks.Count == 1 && doc.Tracks[0].MuteBeforeSolo == true && !doc.Tracks[0].Mute && doc.Tracks[0].Solo;
            ProjectService.Save(doc, bundle, saveEngine.Audio);

            using var loadEngine = new Nota.Engine.Engine();
            var warnings = ProjectService.Apply(ProjectService.Load(bundle), loadEngine.Project(), bundle);
            var loaded = loadEngine.Tracks.FindById(loadEngine.Tracks.TryGetSnapshot(0, out var first) ? first.Id : -1);
            bool loadedSaved = warnings.Count == 0 && loaded?.CaptureMuteSolo() == new TrackMuteSolo(false, true, true);
            loaded?.SetSolo(false);
            projectRestored = loadedSaved && loaded?.CaptureMuteSolo() == new TrackMuteSolo(true, false, false);
        }
        finally { try { if (Directory.Exists(bundle)) Directory.Delete(bundle, recursive: true); } catch { } }
        yield return (projectSaved && projectRestored, "Project save and reopen keep the Mute saved under Solo");

        foreach (var result in SoloSafe()) yield return result;
        foreach (var result in ScriptJournal()) yield return result;
    }

    // specs/156
    // A script's temporary mute and the user's solo safe are told apart when the script stops.
    private static IEnumerable<(bool Ok, string Label)> ScriptJournal()
    {
        using var e = new Nota.Engine.Engine();
        var track = e.Tracks.AddAudio();
        var journal = new Nota.Scripting.Runtime.EditJournal(e.Tracks, e.Transport, e.Mixer);
        void Call(string tool, object args, Action write)
        {
            journal.BeforeCall(tool, System.Text.Json.JsonSerializer.SerializeToElement(args));
            write();
            journal.AfterCall();
        }

        Call("set_track_mute", new { trackId = track.Id, muted = true }, () => track.SetMute(true));
        track.SetSoloSafe(true);   // by hand
        journal.Revert(sparingUserEdits: true);
        yield return (!track.CaptureMuteSolo().IsMuted && track.IsSoloSafe, "A script's mute is put back though the user changed solo safe meanwhile");

        Call("set_track_solo", new { trackId = track.Id, safe = false }, () => track.SetSoloSafe(false));
        track.SetMute(true);      // by hand
        journal.Revert(sparingUserEdits: true);
        yield return (track.CaptureMuteSolo().IsMuted && track.IsSoloSafe, "A script's solo safe is put back though the user changed mute meanwhile");
    }

    private static IEnumerable<(bool Ok, string Label)> SoloSafe()
    {
        using var e = new Nota.Engine.Engine();
        var a = e.Tracks.AddAudio();
        var b = e.Tracks.AddAudio();
        var c = e.Tracks.AddAudio();
        TrackMixState[] mix = [];
        TrackMixFlags Of(Track t)
        {
            int n = e.Tracks.ReadMix(ref mix);
            return mix.Take(n).Single(m => m.TrackId == t.Id).Flags;
        }

        b.SetSoloSafe(true);
        a.SetSolo(true);
        yield return (Of(a) == TrackMixFlags.Soloed && Of(b) == TrackMixFlags.SoloSafe
            && Of(c) == (TrackMixFlags.SoloSilenced | TrackMixFlags.ClipsUnheard), "A solo silences every track but the solo-safe one");
        yield return (e.Tracks.Duplicate(b)?.IsSoloSafe == true && e.Tracks.AddLike(b)?.IsSoloSafe == true
            && e.Tracks.Duplicate(c)?.IsSoloSafe == false, "Copies of a track keep solo safe");

        var doc = ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
        bool written = doc.Tracks[1].SoloSafe == true && doc.Tracks[0].SoloSafe is null;
        using var opened = new Nota.Engine.Engine();
        ProjectService.Apply(doc, opened.Project(), "");
        yield return (written && !opened.Tracks.At(0)!.IsSoloSafe && opened.Tracks.At(1)!.IsSoloSafe, "A project keeps solo safe");
    }
}
