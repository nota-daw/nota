// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class TempoMappingTests
{
    private const int SampleRate = 48000;
    private static bool SameTime(double a, double b) => Math.Abs(a - b) <= 1.0 / SampleRate;
    private static float[] Render(NotaEngine engine)
    {
        const int frames = SampleRate * 7;
        var pcm = new float[frames * 2];
        engine.Seek(0);
        engine.Play();
        engine.RenderOffline(pcm, frames, SampleRate);
        engine.StopTransport();
        return pcm;
    }

    public static IEnumerable<(bool, string)> Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"nota-time-mapping-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string input = Path.Combine(dir, "source.wav");
            WavWriter.WriteStereo(input, 2, SampleRate, i =>
            {
                double v = i > 24000 && i < 36000 ? .3 * Math.Sin(2 * Math.PI * 220 * i / SampleRate) : 0;
                return (v, v);
            });
            using var e = new NotaEngine();
            e.SetBpm(120);
            e.RenderOffline(new float[2], 1, SampleRate);
            int lane = e.AddAutomationLane(e.MasterTrackId, AutomationTarget.Tempo, -1, -1);
            e.SetAutomationPoints(e.MasterTrackId, lane, [new(0, 120, .2f), new(4, 100, -.3f), new(12, 90)]);
            int audio = e.AddAudioTrack();
            e.AddAudioClip(audio, input, 5);
            e.AddAudioClip(audio, input, 8);
            e.SetClipWarp(audio, 0, true, 5);
            e.SetClipWarpLength(audio, 0, 2);
            e.SetClipReverse(audio, 0, true);
            int midi = e.AddInstrumentTrack();
            int midiClip = e.AddMidiClip(midi, 4, 8);
            e.SetClipNotes(midi, midiClip, [new NotaNote(60, 4, .25, 1)]);
            e.SetClipActive(midi, midiClip, false);
            double left = e.BeatToSeconds(4), right = e.BeatToSeconds(12), before = e.BeatToSeconds(8);
            e.TryGetClipInfo(audio, 0, out var original);
            double start = e.BeatToSeconds(original.StartBeat);
            double end = e.BeatToSeconds(original.StartBeat + original.LengthBeats);
            var originalPcm = Render(e);
            e.ClearUndoHistory();

            ulong cancelled = e.BeginTempoMapping(8);
            bool cancellation = cancelled != 0 && e.TryPreviewTempoMapping(cancelled, before + .2, out _) &&
                SameTime(e.BeatToSeconds(8), before) && e.FinishTempoMapping(cancelled, false) && !e.CanUndo;
            yield return (cancellation, "time mapping: detached preview and cancel leave playback and history unchanged");

            ulong stale = e.BeginTempoMapping(8);
            e.AddAudioTrack();
            yield return (stale != 0 && !e.TryPreviewTempoMapping(stale, before + .2, out _) &&
                !e.FinishTempoMapping(stale, true), "time mapping: another edit invalidates the preview");
            e.ClearUndoHistory();

            ulong handle = e.BeginTempoMapping(8);
            bool committed = handle != 0 && e.TryPreviewTempoMapping(handle, before + .2, out var preview) &&
                SameTime(preview.Seconds, before + .2) && e.FinishTempoMapping(handle, true);
            yield return (committed && SameTime(e.BeatToSeconds(8), before + .2) &&
                SameTime(e.BeatToSeconds(4), left) && SameTime(e.BeatToSeconds(12), right),
                "time mapping: commit moves the boundary while preserving both anchors");
            yield return (e.TryGetClipInfo(midi, midiClip, out var midiInfo) && midiInfo.StartBeat == 4 &&
                e.GetClipNotes(midi, midiClip).Single().StartBeat == 4 &&
                SameTime(e.BeatToSeconds(8), before + .2), "time mapping: MIDI notes keep musical positions and follow the new time");
            yield return (e.TryGetClipInfo(audio, 0, out var after) &&
                SameTime(e.BeatToSeconds(after.StartBeat), start) &&
                SameTime(e.BeatToSeconds(after.StartBeat + after.LengthBeats), end) &&
                e.TryGetRetainedAudioTiming(audio, 0, out var retained, out var points) && points.Length > 0 &&
                SameTime(retained.StartSeconds, start) && SameTime(retained.EndSeconds, end),
                "time mapping: warped clip keeps both physical edges");
            var mappedPcm = Render(e);
            yield return (originalPcm.Any(x => Math.Abs(x) > .01f) &&
                originalPcm.Zip(mappedPcm).Max(pair => Math.Abs(pair.First - pair.Second)) < .001f,
                "time mapping: warped and unwarped audio samples retain their relative and absolute timing");
            yield return (e.Undo() && !e.HasRetainedAudioTiming(audio, 0) && !e.CanUndo &&
                SameTime(e.BeatToSeconds(8), before) && e.Redo() && e.HasRetainedAudioTiming(audio, 0),
                "time mapping: one undo and redo covers tempo and audio timing");

            string project = Path.Combine(dir, "mapping.nota");
            var doc = ProjectService.Capture(e, new TransportState(120, 1, false, false), new List<string>());
            ProjectService.Save(doc, project, e);
            using var reopened = new NotaEngine();
            var warnings = ProjectService.Apply(ProjectService.Load(project), reopened, project);
            yield return (warnings.Count == 0 && reopened.TryGetTrackInfo(0, out var reopenedTrack) &&
                reopened.TryGetRetainedAudioTiming(reopenedTrack.Id, 0, out var restored, out var restoredPoints) &&
                restoredPoints.Length > 0 && SameTime(restored.StartSeconds, start) && SameTime(restored.EndSeconds, end),
                "time mapping: original warp timing survives save and reopen");

            e.TryGetAudioClipInfo(audio, 0, out var warpedInfo);
            var shape = AudioClipState.Capture(e, audio, 0, warpedInfo);
            int stemTrack = e.AddAudioTrack();
            int stem = AudioClipState.Restore(e, stemTrack, shape, input);
            yield return (stem >= 0 && e.TryGetRetainedAudioTiming(stemTrack, stem, out var stemTiming, out _) &&
                SameTime(stemTiming.StartSeconds, start) && SameTime(stemTiming.EndSeconds, end),
                "time mapping: shared stem restore retains audio timing");
            e.SetClipActive(stemTrack, stem, false);

            foreach (string operation in new[] { "move", "move across tracks", "move block", "duplicate" })
            {
                e.BeginUndoGroup();
                string failure = "";
                try
                {
                    int source = e.AddAudioTrack();
                    int mapped = AudioClipState.Restore(e, source, shape, input);
                    int destination = operation == "move across tracks" ? e.AddAudioTrack() : source;
                    double landing = operation == "duplicate" ? after.StartBeat + after.LengthBeats : 13;
                    int tail = e.PasteAudioFrames(destination, new float[SampleRate * 8], SampleRate * 4,
                        landing, "Destination audio");
                    if (mapped < 0 || tail < 0)
                    {
                        failure = "fixture setup failed";
                    }
                    else
                    {
                        switch (operation)
                        {
                            case "move": e.MoveClip(source, mapped, landing); break;
                            case "move across tracks": e.MoveClipToTrack(source, mapped, destination, landing); break;
                            case "move block": e.MoveClipBlock([(source, mapped, destination, landing)]); break;
                            case "duplicate": e.DuplicateClip(source, mapped); break;
                        }
                        double boundary = landing + original.LengthBeats;
                        bool keptTail = false, placedClip = false;
                        for (int i = 0; e.TryGetClipInfo(destination, i, out var clip); ++i)
                        {
                            if (e.GetClipName(destination, i) == "Destination audio")
                                keptTail |= Math.Abs(clip.StartBeat - boundary) < 1e-6;
                            else
                                placedClip |= Math.Abs(clip.StartBeat - landing) < 1e-6 &&
                                    Math.Abs(clip.LengthBeats - original.LengthBeats) < 1e-6 &&
                                    !e.HasRetainedAudioTiming(destination, i);
                        }
                        if (!keptTail || !placedClip) failure = "destination trim differs from placed clip bounds";
                    }
                }
                finally { e.EndUndoGroup(); }
                bool undone = e.Undo();
                yield return (failure.Length == 0 && undone,
                    $"time mapping: {operation} cuts only the placed warp span {failure}".TrimEnd());
            }

            int firstFrame = (int)Math.Round(start * SampleRate);
            int lastFrame = (int)Math.Round(end * SampleRate);
            int peak = Enumerable.Range(firstFrame, lastFrame - firstFrame)
                .MaxBy(frame => Math.Abs(mappedPcm[frame * 2]));
            const int halfCut = SampleRate / 40;
            int cutStart = Math.Max(firstFrame + 1, peak - halfCut);
            int cutEnd = Math.Min(lastFrame - 1, peak + halfCut);
            double cutStartBeat = e.SecondsToBeat((double)cutStart / SampleRate);
            double cutEndBeat = e.SecondsToBeat((double)cutEnd / SampleRate);
            foreach (bool overwrite in new[] { false, true })
            {
                bool edited = overwrite
                    ? e.PasteAudioFrames(audio, new float[2 * (cutEnd - cutStart)], cutEnd - cutStart,
                        cutStartBeat, "Silent overwrite") >= 0
                    : e.DeleteClipsInRange([audio], cutStartBeat, cutEndBeat);
                var editedPcm = Render(e);
                bool keptSamples = true;
                for (int i = 0; i < editedPcm.Length; ++i)
                {
                    float expected = i / 2 >= cutStart && i / 2 < cutEnd ? 0 : mappedPcm[i];
                    keptSamples &= Math.Abs(editedPcm[i] - expected) < .001f;
                }
                bool HasPiece(double from, double to) => Enumerable.Range(0, overwrite ? 4 : 3).Any(i =>
                    e.TryGetRetainedAudioTiming(audio, i, out var piece, out _) &&
                    SameTime(piece.StartSeconds, from) && SameTime(piece.EndSeconds, to));
                bool edges = HasPiece(start, (double)cutStart / SampleRate) &&
                    HasPiece((double)cutEnd / SampleRate, end);
                bool undone = e.Undo();
                yield return (edited && edges && keptSamples && Math.Abs(mappedPcm[peak * 2]) > .01f && undone,
                    $"time mapping: range {(overwrite ? "overwrite" : "delete")} preserves reversed warped remainders");
            }

            e.SplitFades = false;
            double cutSeconds = (start + end) / 2;
            int split = e.SplitClip(audio, 0, e.SecondsToBeat(cutSeconds));
            var splitPcm = Render(e);
            yield return (split == 1 &&
                e.TryGetRetainedAudioTiming(audio, 0, out var splitLeft, out _) &&
                e.TryGetRetainedAudioTiming(audio, 1, out var splitRight, out _) &&
                SameTime(splitLeft.EndSeconds, cutSeconds) && SameTime(splitRight.StartSeconds, cutSeconds) &&
                mappedPcm.Zip(splitPcm).Max(pair => Math.Abs(pair.First - pair.Second)) < .001f,
                "time mapping: splitting a reversed warped clip keeps both pieces aligned and preserves samples");

            using var freeze = new NotaEngine();
            freeze.SetBpm(120);
            freeze.RenderOffline(new float[2], 1, SampleRate);
            int frozenTrack = freeze.AddAudioTrack();
            freeze.AddAudioClip(frozenTrack, input, 2);
            int frozenLane = freeze.AddAutomationLane(freeze.MasterTrackId, AutomationTarget.Tempo, -1, -1);
            freeze.SetAutomationPoints(freeze.MasterTrackId, frozenLane, [new(0, 120), new(16, 120)]);
            int captureFrames = (int)freeze.BeginFreeze(frozenTrack, 8);
            freeze.Seek(0);
            freeze.Play();
            freeze.RenderOffline(new float[captureFrames * 2], captureFrames, SampleRate);
            freeze.EndFreeze(frozenTrack);
            var frozenBefore = Render(freeze);
            ulong frozenMapping = freeze.BeginTempoMapping(4);
            bool frozenCommitted = freeze.TryPreviewTempoMapping(frozenMapping, 2.5, out _) &&
                freeze.FinishTempoMapping(frozenMapping, true);
            var frozenAfter = Render(freeze);
            byte[] state = freeze.GetFreezeState(frozenTrack);
            freeze.UnfreezeTrack(frozenTrack);
            freeze.SetFreezeState(frozenTrack, state);
            var frozenRestored = Render(freeze);
            yield return (frozenCommitted && frozenBefore.Any(x => Math.Abs(x) > .01f) &&
                frozenBefore.Zip(frozenAfter).Max(pair => Math.Abs(pair.First - pair.Second)) < .001f &&
                frozenBefore.Zip(frozenRestored).Max(pair => Math.Abs(pair.First - pair.Second)) < .001f,
                "time mapping: frozen audio retains its rendered timing after remap and state reload");

            foreach (bool variableTempo in new[] { false, true })
            {
                using var source = new NotaEngine();
                source.SetBpm(100);
                source.RenderOffline(new float[2], 1, SampleRate);
                if (variableTempo)
                {
                    int tempo = source.AddAutomationLane(source.MasterTrackId, AutomationTarget.Tempo, -1, -1);
                    source.SetAutomationPoints(source.MasterTrackId, tempo,
                        [new(0, 100), new(6, 100), new(6, 150), new(12, 150)]);
                }
                int track = source.AddAudioTrack();
                source.AddAudioClip(track, input, 4);
                source.SetClipWarp(track, 0, true, 5);
                source.SetClipWarpLength(track, 0, 4);
                if (!variableTempo) source.SetClipReverse(track, 0, true);
                var expected = Render(source);
                ulong mapping = source.BeginTempoMapping(5);
                bool moved = source.TryPreviewTempoMapping(mapping, source.BeatToSeconds(5) + .25, out _) &&
                    source.FinishTempoMapping(mapping, true) &&
                    source.TryGetClipInfo(track, 0, out var shifted) && Math.Abs(shifted.StartBeat - 4) > .01;
                string file = Path.Combine(dir, $"deferred-{variableTempo}.nota");
                var saved = ProjectService.Capture(source, new TransportState(100, 1, false, false), new List<string>());
                ProjectService.Save(saved, file, source);

                foreach (bool background in new[] { false, true })
                {
                    using var loaded = new NotaEngine();
                    loaded.RenderOffline(new float[2], 1, SampleRate);
                    loaded.SetDeferWarpBuild(true);
                    var loadWarnings = ProjectService.Apply(ProjectService.Load(file), loaded, file);
                    loaded.SetDeferWarpBuild(false);
                    long remaining = loaded.WarpBuildRemaining;
                    var timeout = System.Diagnostics.Stopwatch.StartNew();
                    while (remaining > 0 && timeout.Elapsed < TimeSpan.FromSeconds(5))
                    {
                        remaining = background ? loaded.WarpBuildPoll() : loaded.WarpBuildStep(16384);
                        if (background && remaining > 0) Thread.Sleep(1);
                    }
                    string method = background ? "background" : "incremental";
                    string timing = variableTempo ? "tempo lane" : "flat tempo";
                    yield return (moved && loadWarnings.Count == 0 && remaining == 0 &&
                        loaded.WarpBuildPoll() == 0 && loaded.WarpBuildRemaining == 0,
                        $"time mapping: {method} warp rebuild settles after reopening a clip retained from {timing}");
                    var actual = Render(loaded);
                    yield return (loadWarnings.Count == 0 && expected.Any(x => Math.Abs(x) > .01f) &&
                        expected.Zip(actual).Max(pair => Math.Abs(pair.First - pair.Second)) < .001f,
                        $"time mapping: {method} warp rebuild from {timing} preserves playback samples");
                }

                // Bypass the new clip's warp to hear the samples written by the bounce.
                source.BeginUndoGroup();
                bool consolidated = source.ConsolidateRange([track], 0, source.SecondsToBeat(6));
                if (consolidated)
                    source.SetClipWarp(track, source.LastPlacedClips().Single().clipIndex, false, -1);
                source.EndUndoGroup();
                var bounced = Render(source);
                bool restoredSource = consolidated && source.Undo();
                var bounceDiff = expected.Zip(bounced).Max(pair => Math.Abs(pair.First - pair.Second));
                yield return (moved && restoredSource && bounceDiff < .001f,
                    $"time mapping: consolidation preserves audio retained from {(variableTempo ? "a tempo lane" : "flat tempo")}");

                bool copied = source.ArrangementAudioClipToSession(track, 0, 0);
                source.SetLaunchQuant(0);
                source.Seek(0);
                source.LaunchSlot(track, 0);
                var loop = new float[SampleRate * 4];
                source.RenderOffline(loop, loop.Length / 2, SampleRate);
                bool playing = source.SessionSlotState(track, 0) == 3;
                source.StopTransport();
                yield return (moved && copied && playing && loop.Any(x => Math.Abs(x) > .01f),
                    $"time mapping: Session plays audio copied from {(variableTempo ? "a tempo lane" : "flat tempo")}");

                if (!variableTempo)
                {
                    source.SplitFades = false;
                    bool hasTiming = source.TryGetRetainedAudioTiming(track, 0, out var timing, out _);
                    double middle = (timing.StartSeconds + timing.EndSeconds) / 2;
                    double quarter = (timing.StartSeconds + middle) / 2;
                    bool splitTwice = source.SplitClip(track, 0, source.SecondsToBeat(middle)) == 1 &&
                        source.SplitClip(track, 0, source.SecondsToBeat(quarter)) == 1;
                    var actual = Render(source);
                    yield return (hasTiming && splitTwice && expected.Any(x => Math.Abs(x) > .01f) &&
                        expected.Zip(actual).Max(pair => Math.Abs(pair.First - pair.Second)) < .001f,
                        "time mapping: repeated flat-tempo reverse splits preserve playback samples");
                }
            }
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
