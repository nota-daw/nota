// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class TempoMappingTests
{
    private const int SampleRate = 48000;
    private static bool SameTime(double a, double b) => Math.Abs(a - b) <= 1.0 / SampleRate;
    private static float[] Render(Nota.Engine.Engine engine)
    {
        const int frames = SampleRate * 7;
        var pcm = new float[frames * 2];
        engine.Transport.Seek(0);
        engine.Transport.Play();
        engine.RenderOffline(pcm, frames, SampleRate);
        engine.Transport.Stop();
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
            using var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            e.RenderOffline(new float[2], 1, SampleRate);
            int lane = e.MasterTrack.Automation.Add(AutomationTarget.Tempo);
            e.MasterTrack.Automation.SetPoints(lane, [new(0, 120, .2f), new(4, 100, -.3f), new(12, 90)]);
            int audio = e.Tracks.AddAudio().Id;
            e.Tracks.FindById(audio)!.Clips.AddAudio(input, 5);
            e.Tracks.FindById(audio)!.Clips.AddAudio(input, 8);
            e.Tracks.FindById(audio)!.Clips.SetWarp(0, true, (Nota.Engine.WarpMode)5);
            e.Tracks.FindById(audio)!.Clips.SetWarpLength(0, 2);
            e.Tracks.FindById(audio)!.Clips.SetReverse(0, true);
            int midi = e.Tracks.AddInstrument().Id;
            int midiClip = e.Tracks.FindById(midi)!.Clips.AddMidi(4, 8);
            e.Tracks.FindById(midi)!.Clips.SetNotes(midiClip, [new Nota.Engine.MidiNote(60, 4, .25, 1)]);
            e.Tracks.FindById(midi)!.Clips.SetActive(midiClip, false);
            double left = e.Transport.BeatToSeconds(4), right = e.Transport.BeatToSeconds(12), before = e.Transport.BeatToSeconds(8);
            e.Tracks.TryGetClipSnapshot(audio, 0, out var original);
            double start = e.Transport.BeatToSeconds(original.StartBeat);
            double end = e.Transport.BeatToSeconds(original.StartBeat + original.LengthBeats);
            var originalPcm = Render(e);
            e.History.Clear();

            ulong cancelled = e.Transport.BeginTempoMapping(8);
            bool cancellation = cancelled != 0 && e.Transport.TryPreviewTempoMapping(cancelled, before + .2, out _) &&
                SameTime(e.Transport.BeatToSeconds(8), before) && e.Transport.FinishTempoMapping(cancelled, false) && !e.History.CanUndo;
            yield return (cancellation, "time mapping: detached preview and cancel leave playback and history unchanged");

            ulong stale = e.Transport.BeginTempoMapping(8);
            e.Tracks.AddAudio();
            yield return (stale != 0 && !e.Transport.TryPreviewTempoMapping(stale, before + .2, out _) &&
                !e.Transport.FinishTempoMapping(stale, true), "time mapping: another edit invalidates the preview");
            e.History.Clear();

            ulong handle = e.Transport.BeginTempoMapping(8);
            bool committed = handle != 0 && e.Transport.TryPreviewTempoMapping(handle, before + .2, out var preview) &&
                SameTime(preview.Seconds, before + .2) && e.Transport.FinishTempoMapping(handle, true);
            yield return (committed && SameTime(e.Transport.BeatToSeconds(8), before + .2) &&
                SameTime(e.Transport.BeatToSeconds(4), left) && SameTime(e.Transport.BeatToSeconds(12), right),
                "time mapping: commit moves the boundary while preserving both anchors");
            yield return (e.Tracks.TryGetClipSnapshot(midi, midiClip, out var midiInfo) && midiInfo.StartBeat == 4 &&
                (e.Tracks.FindById(midi)?.Clips.GetNotes(midiClip) ?? []).Single().StartBeat == 4 &&
                SameTime(e.Transport.BeatToSeconds(8), before + .2), "time mapping: MIDI notes keep musical positions and follow the new time");
            yield return (e.Tracks.TryGetClipSnapshot(audio, 0, out var after) &&
                SameTime(e.Transport.BeatToSeconds(after.StartBeat), start) &&
                SameTime(e.Transport.BeatToSeconds(after.StartBeat + after.LengthBeats), end) &&
                e.Tracks.FindById(audio)!.Clips.TryGetRetainedAudioTiming(0, out var retained, out var points) && points.Length > 0 &&
                SameTime(retained.StartSeconds, start) && SameTime(retained.EndSeconds, end),
                "time mapping: warped clip keeps both physical edges");
            var mappedPcm = Render(e);
            yield return (originalPcm.Any(x => Math.Abs(x) > .01f) &&
                originalPcm.Zip(mappedPcm).Max(pair => Math.Abs(pair.First - pair.Second)) < .001f,
                "time mapping: warped and unwarped audio samples retain their relative and absolute timing");
            yield return (e.History.Undo() && !e.Tracks.FindById(audio)!.Clips.HasRetainedAudioTiming(0) && !e.History.CanUndo &&
                SameTime(e.Transport.BeatToSeconds(8), before) && e.History.Redo() && e.Tracks.FindById(audio)!.Clips.HasRetainedAudioTiming(0),
                "time mapping: one undo and redo covers tempo and audio timing");

            string project = Path.Combine(dir, "mapping.nota");
            var doc = ProjectService.Capture(e.Project(), new TransportState(120, 1, false, false), new List<string>());
            ProjectService.Save(doc, project, e.Audio);
            using var reopened = new Nota.Engine.Engine();
            var warnings = ProjectService.Apply(ProjectService.Load(project), reopened.Project(), project);
            yield return (warnings.Count == 0 && reopened.Tracks.TryGetSnapshot(0, out var reopenedTrack) &&
                reopened.Tracks.FindById(reopenedTrack.Id)!.Clips.TryGetRetainedAudioTiming(0, out var restored, out var restoredPoints) &&
                restoredPoints.Length > 0 && SameTime(restored.StartSeconds, start) && SameTime(restored.EndSeconds, end),
                "time mapping: original warp timing survives save and reopen");

            var audioTrack = e.Tracks.FindById(audio)!;
            audioTrack.Clips.TryGetAudioClipInfo(0, out var warpedInfo);
            var shape = AudioClipState.Capture(audioTrack, 0, warpedInfo);
            int stemTrack = e.Tracks.AddAudio().Id;
            int stem = AudioClipState.Restore(e.Tracks.FindById(stemTrack)!, shape, input);
            yield return (stem >= 0 && e.Tracks.FindById(stemTrack)!.Clips.TryGetRetainedAudioTiming(stem, out var stemTiming, out _) &&
                SameTime(stemTiming.StartSeconds, start) && SameTime(stemTiming.EndSeconds, end),
                "time mapping: shared stem restore retains audio timing");
            e.Tracks.FindById(stemTrack)!.Clips.SetActive(stem, false);

            foreach (string operation in new[] { "move", "move across tracks", "move block", "duplicate" })
            {
                e.History.BeginGroup();
                string failure = "";
                try
                {
                    int source = e.Tracks.AddAudio().Id;
                    int mapped = AudioClipState.Restore(e.Tracks.FindById(source)!, shape, input);
                    int destination = operation == "move across tracks" ? e.Tracks.AddAudio().Id : source;
                    double landing = operation == "duplicate" ? after.StartBeat + after.LengthBeats : 13;
                    int tail = e.Tracks.FindById(destination)!.PasteAudioFrames(new float[SampleRate * 8], SampleRate * 4,
                        landing, "Destination audio");
                    if (mapped < 0 || tail < 0)
                    {
                        failure = "fixture setup failed";
                    }
                    else
                    {
                        switch (operation)
                        {
                            case "move": e.Tracks.FindById(source)!.Clips.Move(mapped, landing); break;
                            case "move across tracks": e.Tracks.FindById(source)!.Clips.MoveTo(mapped, e.Tracks.FindById(destination)!, landing); break;
                            case "move block": e.Tracks.MoveClipBlock([new(source, mapped, destination, landing)]); break;
                            case "duplicate": e.Tracks.FindById(source)?.Clips.Duplicate(mapped); break;
                        }
                        double boundary = landing + original.LengthBeats;
                        bool keptTail = false, placedClip = false;
                        for (int i = 0; e.Tracks.TryGetClipSnapshot(destination, i, out var clip); ++i)
                        {
                            if ((e.Tracks.FindById(destination)?.Clips.GetName(i) ?? "") == "Destination audio")
                                keptTail |= Math.Abs(clip.StartBeat - boundary) < 1e-6;
                            else
                                placedClip |= Math.Abs(clip.StartBeat - landing) < 1e-6 &&
                                    Math.Abs(clip.LengthBeats - original.LengthBeats) < 1e-6 &&
                                    !e.Tracks.FindById(destination)!.Clips.HasRetainedAudioTiming(i);
                        }
                        if (!keptTail || !placedClip) failure = "destination trim differs from placed clip bounds";
                    }
                }
                finally { e.History.EndGroup(); }
                bool undone = e.History.Undo();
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
            double cutStartBeat = e.Transport.SecondsToBeat((double)cutStart / SampleRate);
            double cutEndBeat = e.Transport.SecondsToBeat((double)cutEnd / SampleRate);
            foreach (bool overwrite in new[] { false, true })
            {
                bool edited = overwrite
                    ? e.Tracks.FindById(audio)!.PasteAudioFrames(new float[2 * (cutEnd - cutStart)], cutEnd - cutStart,
                        cutStartBeat, "Silent overwrite") >= 0
                    : e.Tracks.DeleteClipsInRange([audio], cutStartBeat, cutEndBeat);
                var editedPcm = Render(e);
                bool keptSamples = true;
                for (int i = 0; i < editedPcm.Length; ++i)
                {
                    float expected = i / 2 >= cutStart && i / 2 < cutEnd ? 0 : mappedPcm[i];
                    keptSamples &= Math.Abs(editedPcm[i] - expected) < .001f;
                }
                bool HasPiece(double from, double to) => Enumerable.Range(0, overwrite ? 4 : 3).Any(i =>
                    e.Tracks.FindById(audio)!.Clips.TryGetRetainedAudioTiming(i, out var piece, out _) &&
                    SameTime(piece.StartSeconds, from) && SameTime(piece.EndSeconds, to));
                bool edges = HasPiece(start, (double)cutStart / SampleRate) &&
                    HasPiece((double)cutEnd / SampleRate, end);
                bool undone = e.History.Undo();
                yield return (edited && edges && keptSamples && Math.Abs(mappedPcm[peak * 2]) > .01f && undone,
                    $"time mapping: range {(overwrite ? "overwrite" : "delete")} preserves reversed warped remainders");
            }

            e.Tracks.SplitFades = false;
            double cutSeconds = (start + end) / 2;
            int split = e.Tracks.FindById(audio)?.Clips.Split(0, e.Transport.SecondsToBeat(cutSeconds)) ?? -1;
            var splitPcm = Render(e);
            yield return (split == 1 &&
                e.Tracks.FindById(audio)!.Clips.TryGetRetainedAudioTiming(0, out var splitLeft, out _) &&
                e.Tracks.FindById(audio)!.Clips.TryGetRetainedAudioTiming(1, out var splitRight, out _) &&
                SameTime(splitLeft.EndSeconds, cutSeconds) && SameTime(splitRight.StartSeconds, cutSeconds) &&
                mappedPcm.Zip(splitPcm).Max(pair => Math.Abs(pair.First - pair.Second)) < .001f,
                "time mapping: splitting a reversed warped clip keeps both pieces aligned and preserves samples");

            using var freeze = new Nota.Engine.Engine();
            freeze.Transport.SetBpm(120);
            freeze.RenderOffline(new float[2], 1, SampleRate);
            int frozenTrack = freeze.Tracks.AddAudio().Id;
            freeze.Tracks.FindById(frozenTrack)!.Clips.AddAudio(input, 2);
            int frozenLane = freeze.Tracks.FindById(freeze.MasterTrackId)?.Automation.Add(AutomationTarget.Tempo) ?? -1;
            freeze.Tracks.FindById(freeze.MasterTrackId)!.Automation.SetPoints(frozenLane, [new(0, 120), new(16, 120)]);
            int captureFrames = (int)(freeze.Tracks.FindById(frozenTrack)?.BeginFreeze(8) ?? 0);
            freeze.Transport.Seek(0);
            freeze.Transport.Play();
            freeze.RenderOffline(new float[captureFrames * 2], captureFrames, SampleRate);
            freeze.Tracks.FindById(frozenTrack)?.EndFreeze();
            var frozenBefore = Render(freeze);
            ulong frozenMapping = freeze.Transport.BeginTempoMapping(4);
            bool frozenCommitted = freeze.Transport.TryPreviewTempoMapping(frozenMapping, 2.5, out _) &&
                freeze.Transport.FinishTempoMapping(frozenMapping, true);
            var frozenAfter = Render(freeze);
            byte[] state = freeze.Tracks.FindById(frozenTrack)!.GetFreezeState();
            freeze.Tracks.FindById(frozenTrack)?.Unfreeze();
            freeze.Tracks.FindById(frozenTrack)!.SetFreezeState(state);
            var frozenRestored = Render(freeze);
            yield return (frozenCommitted && frozenBefore.Any(x => Math.Abs(x) > .01f) &&
                frozenBefore.Zip(frozenAfter).Max(pair => Math.Abs(pair.First - pair.Second)) < .001f &&
                frozenBefore.Zip(frozenRestored).Max(pair => Math.Abs(pair.First - pair.Second)) < .001f,
                "time mapping: frozen audio retains its rendered timing after remap and state reload");

            foreach (bool variableTempo in new[] { false, true })
            {
                using var source = new Nota.Engine.Engine();
                source.Transport.SetBpm(100);
                source.RenderOffline(new float[2], 1, SampleRate);
                if (variableTempo)
                {
                    int tempo = source.Tracks.FindById(source.MasterTrackId)?.Automation.Add(AutomationTarget.Tempo) ?? -1;
                    source.Tracks.FindById(source.MasterTrackId)!.Automation.SetPoints(tempo, [new(0, 100), new(6, 100), new(6, 150), new(12, 150)]);
                }
                int track = source.Tracks.AddAudio().Id;
                source.Tracks.FindById(track)!.Clips.AddAudio(input, 4);
                source.Tracks.FindById(track)!.Clips.SetWarp(0, true, (Nota.Engine.WarpMode)5);
                source.Tracks.FindById(track)!.Clips.SetWarpLength(0, 4);
                if (!variableTempo) source.Tracks.FindById(track)!.Clips.SetReverse(0, true);
                var expected = Render(source);
                ulong mapping = source.Transport.BeginTempoMapping(5);
                bool moved = source.Transport.TryPreviewTempoMapping(mapping, source.Transport.BeatToSeconds(5) + .25, out _) &&
                    source.Transport.FinishTempoMapping(mapping, true) &&
                    source.Tracks.TryGetClipSnapshot(track, 0, out var shifted) && Math.Abs(shifted.StartBeat - 4) > .01;
                string file = Path.Combine(dir, $"deferred-{variableTempo}.nota");
                var saved = ProjectService.Capture(source.Project(), new TransportState(100, 1, false, false), new List<string>());
                ProjectService.Save(saved, file, source.Audio);

                foreach (bool background in new[] { false, true })
                {
                    using var loaded = new Nota.Engine.Engine();
                    loaded.RenderOffline(new float[2], 1, SampleRate);
                    loaded.Tracks.SetDeferWarpBuild(true);
                    var loadWarnings = ProjectService.Apply(ProjectService.Load(file), loaded.Project(), file);
                    loaded.Tracks.SetDeferWarpBuild(false);
                    long remaining = loaded.Tracks.WarpBuildRemaining;
                    var timeout = System.Diagnostics.Stopwatch.StartNew();
                    while (remaining > 0 && timeout.Elapsed < TimeSpan.FromSeconds(5))
                    {
                        remaining = background ? loaded.Tracks.WarpBuildPoll() : loaded.Tracks.WarpBuildStep(16384);
                        if (background && remaining > 0) Thread.Sleep(1);
                    }
                    string method = background ? "background" : "incremental";
                    string timing = variableTempo ? "tempo lane" : "flat tempo";
                    yield return (moved && loadWarnings.Count == 0 && remaining == 0 &&
                        loaded.Tracks.WarpBuildPoll() == 0 && loaded.Tracks.WarpBuildRemaining == 0,
                        $"time mapping: {method} warp rebuild settles after reopening a clip retained from {timing}");
                    var actual = Render(loaded);
                    yield return (loadWarnings.Count == 0 && expected.Any(x => Math.Abs(x) > .01f) &&
                        expected.Zip(actual).Max(pair => Math.Abs(pair.First - pair.Second)) < .001f,
                        $"time mapping: {method} warp rebuild from {timing} preserves playback samples");
                }

                // Bypass the new clip's warp to hear the samples written by the bounce.
                source.History.BeginGroup();
                bool consolidated = source.Tracks.ConsolidateRange([track], 0, source.Transport.SecondsToBeat(6));
                if (consolidated)
                    source.Tracks.FindById(track)!.Clips.SetWarp(source.Tracks.GetLastPlacedClips().Single().Index, false, (Nota.Engine.WarpMode)(-1));
                source.History.EndGroup();
                var bounced = Render(source);
                bool restoredSource = consolidated && source.History.Undo();
                var bounceDiff = expected.Zip(bounced).Max(pair => Math.Abs(pair.First - pair.Second));
                yield return (moved && restoredSource && bounceDiff < .001f,
                    $"time mapping: consolidation preserves audio retained from {(variableTempo ? "a tempo lane" : "flat tempo")}");

                bool copied = source.Session.CopyAudioFromArrangement(source.Tracks.FindById(track)!, 0, 0);
                source.Session.SetLaunchQuantization(0);
                source.Transport.Seek(0);
                source.Session.LaunchSlot(source.Tracks.FindById(track)!, 0);
                var loop = new float[SampleRate * 4];
                source.RenderOffline(loop, loop.Length / 2, SampleRate);
                bool playing = (int)source.Session.GetSlotState(source.Tracks.FindById(track)!, 0) == 3;
                source.Transport.Stop();
                yield return (moved && copied && playing && loop.Any(x => Math.Abs(x) > .01f),
                    $"time mapping: Session plays audio copied from {(variableTempo ? "a tempo lane" : "flat tempo")}");

                if (!variableTempo)
                {
                    source.Tracks.SplitFades = false;
                    bool hasTiming = source.Tracks.FindById(track)!.Clips.TryGetRetainedAudioTiming(0, out var timing, out _);
                    double middle = (timing.StartSeconds + timing.EndSeconds) / 2;
                    double quarter = (timing.StartSeconds + middle) / 2;
                    bool splitTwice = (source.Tracks.FindById(track)?.Clips.Split(0, source.Transport.SecondsToBeat(middle)) ?? -1) == 1 &&
                        (source.Tracks.FindById(track)?.Clips.Split(0, source.Transport.SecondsToBeat(quarter)) ?? -1) == 1;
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
