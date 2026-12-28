// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class TempoMapCorrectnessTests
{
    private const int Sr = 48000;
    private static readonly TempoPoint[] Map = { new(0, 120), new(4, 60) };
    private static float[] Render(Nota.Engine.Engine e, int frames)
    {
        var data = new float[frames * 2]; e.RenderOffline(data, frames, Sr); return data;
    }
    private static void Setup(Nota.Engine.Engine e) { e.Transport.SetBpm(120); Render(e, 1); e.SetTempoPoints(Map); }
    private static double Energy(float[] data, double start, double end)
    {
        double sum = 0;
        for (int i = Math.Max(0, (int)(start * Sr) * 2); i < Math.Min(data.Length, (int)(end * Sr) * 2); ++i)
            sum += data[i] * data[i];
        return sum;
    }
    public static IEnumerable<(bool, string)> Run()
    {
        using (var recording = new Nota.Engine.Engine())
            yield return (recording.Session.RunAudioRecordSelfTest(), "tempo correctness: mapped loop capture preserves full and partial passes");
        string dir = Path.Combine(Path.GetTempPath(), "nota-tempo-correctness-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string wav = Path.Combine(dir, "source.wav");
            WavWriter.WriteStereo(wav, 8, Sr, i => (.1 + i / (80.0 * Sr), .1 + i / (80.0 * Sr)));
            foreach (bool reverse in new[] { false, true })
            {
                using var edit = new Nota.Engine.Engine(); Setup(edit); edit.Tracks.SplitFades = false;
                int track = edit.Tracks.AddAudio().Id; edit.Tracks.FindById(track)!.Clips.AddAudio(wav, 0);
                edit.Tracks.FindById(track)!.Clips.SetReverse(0, reverse);
                int right = edit.Tracks.FindById(track)?.Clips.Split(0, 5) ?? -1;
                edit.Tracks.FindById(track)!.Clips.TryGetAudioClipInfo(0, out var a); edit.Tracks.FindById(track)!.Clips.TryGetAudioClipInfo(right, out var b);
                yield return (right == 1 && a.LengthFrames == 3 * Sr &&
                    Math.Abs(a.SourceOffsetFrames - (reverse ? 5 * Sr : 0)) < 1 &&
                    b.LengthFrames == 5 * Sr && Math.Abs(b.SourceOffsetFrames - (reverse ? 0 : 3 * Sr)) < 1,
                    $"tempo correctness: {(reverse ? "reversed" : "forward")} split at beat 5 cuts the 3-second source boundary");
                yield return (edit.History.Undo() && edit.Tracks.TryGetSnapshot(0, out var ti) && ti.ClipCount == 1,
                    "tempo correctness: mapped split undoes in one step");
                edit.Tracks.FindById(track)!.Clips.Trim(0, 5, 1); edit.Tracks.FindById(track)!.Clips.TryGetAudioClipInfo(0, out var trim);
                yield return (trim.LengthFrames == Sr && Math.Abs(trim.SourceOffsetFrames - (reverse ? 4 * Sr : 3 * Sr)) < 1,
                    $"tempo correctness: {(reverse ? "reversed" : "forward")} trim uses both mapped endpoints");
            }
            using (var edit = new Nota.Engine.Engine())
            {
                Setup(edit); edit.Tracks.SplitFades = false;
                int t = edit.Tracks.AddAudio().Id; edit.Tracks.FindById(t)!.Clips.AddAudio(wav, 0);
                edit.Tracks.SplitClipsInRange(new[] { t }, 5, 6);
                edit.Tracks.FindById(t)!.Clips.TryGetAudioClipInfo(1, out var middle);
                yield return (Math.Abs(middle.SourceOffsetFrames - 3 * Sr) < 1 && middle.LengthFrames == Sr,
                    "tempo correctness: range splits preserve the mapped source slice");
            }
            using (var placement = new Nota.Engine.Engine())
            {
                Setup(placement);
                int source = placement.Tracks.AddAudio().Id, dest = placement.Tracks.AddAudio().Id;
                placement.Tracks.FindById(source)!.Clips.AddAudio(wav, 0); placement.Tracks.FindById(source)!.Clips.Trim(0, 0, 4);
                placement.Tracks.FindById(dest)!.Clips.AddAudio(wav, 6); placement.Tracks.FindById(dest)!.Clips.Trim(0, 6, 2);
                placement.Tracks.FindById(source)!.Clips.Copy(0);
                int pasted = placement.Tracks.FindById(dest)?.Clips.Paste(4) ?? -1;
                yield return (placement.Tracks.FindById(dest)!.Clips.TryGetAudioClipInfo(pasted, out var pastedInfo) && pastedInfo.StartBeat == 4,
                    "tempo correctness: paste tests overlap using its mapped destination duration");
                placement.Tracks.FindById(source)!.Clips.AddAudio(wav, 6); placement.Tracks.FindById(source)!.Clips.Trim(1, 6, 2);
                placement.Tracks.FindById(source)?.Clips.Duplicate(0);
                yield return (placement.Tracks.TryGetSnapshot(0, out var info) && info.ClipCount == 3,
                    "tempo correctness: duplicate preserves a neighbor after its mapped destination end");
            }
            using (var capture = new Nota.Engine.Engine())
            {
                Setup(capture);
                int track = capture.Tracks.AddInstrument().Id, clip = capture.Tracks.FindById(track)!.Clips.AddMidi(0, 16);
                capture.Tracks.FindById(track)!.Clips.SetNotes(clip, new[] { new Nota.Engine.MidiNote(60, 5, .15, 1), new Nota.Engine.MidiNote(64, 15, .15, 1) });
                long frames = capture.Tracks.FindById(track)?.BeginFreeze(16) ?? 0;
                yield return (frames == 16L * Sr, "tempo correctness: freeze covers 14 mapped seconds plus its 2-second tail");
                capture.Transport.Seek(0); capture.Transport.Play(); Render(capture, 16 * Sr); capture.Tracks.FindById(track)?.EndFreeze();
                capture.Transport.Seek(0); var frozen = Render(capture, 14 * Sr);
                yield return (Energy(frozen, 3.01, 3.12) > .001 && Energy(frozen, 13.01, 13.12) > .001,
                    "tempo correctness: frozen notes retain their mapped onsets and the ending");
                byte[] state = capture.Tracks.FindById(track)!.GetFreezeState();
                using var reopened = new Nota.Engine.Engine(); Setup(reopened);
                int restored = reopened.Tracks.AddInstrument().Id; reopened.Tracks.FindById(restored)!.SetFreezeState(state);
                reopened.Transport.Seek(0); reopened.Transport.Play(); var replay = Render(reopened, 14 * Sr);
                yield return (Energy(replay, 3.01, 3.12) > .001 && Energy(replay, 13.01, 13.12) > .001,
                    "tempo correctness: freeze save/reload preserves the capture map");
                foreach (var invalid in new[] { state[..30], (byte[])state.Clone() })
                {
                    if (invalid.Length > 30) Array.Fill(invalid, (byte)255, 20, 4); // excessive point count
                    reopened.Tracks.FindById(restored)!.SetFreezeState(invalid);
                    yield return (reopened.Tracks.FindById(restored)!.GetFreezeState().SequenceEqual(state),
                        "tempo correctness: malformed frozen timing leaves the track unchanged");
                }
                reopened.SetTempoPoints(new[] { new TempoPoint(0, 120), new TempoPoint(4, 90) });
                reopened.Transport.Seek(0); replay = Render(reopened, 10 * Sr);
                yield return (Energy(replay, 2.68, 2.75) > .001 && Energy(replay, 9.35, 9.42) > .001,
                    "tempo correctness: frozen notes follow musical beats after the tempo map changes");
                capture.Tracks.FindById(track)?.Unfreeze();
                capture.Transport.Seek(0); Render(capture, 1);
                var bounce = new TrackFreezer().BounceRange(capture, track, 4, 8, false, false);
                yield return (bounce?.Length == 8 * Sr,
                    "tempo correctness: a nonzero range bounce uses mapped start and end times");
                var ending = new TrackFreezer().BounceRange(capture, track, 14, 16, false, false);
                yield return (ending?.Length == 4 * Sr && Energy(ending, 1.01, 1.12) > .001,
                    "tempo correctness: a late nonzero-range note survives the bounce");
            }
            using (var legacy = new Nota.Engine.Engine())
            {
                legacy.Transport.SetBpm(120); Render(legacy, 1);
                int track = legacy.Tracks.AddInstrument().Id;
                using var bytes = new MemoryStream();
                using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    writer.Write(Sr * .5); writer.Write((long)Sr);
                    for (int i = 0; i < Sr * 2; ++i) writer.Write(.25f);
                }
                legacy.Tracks.FindById(track)!.SetFreezeState(bytes.ToArray()); legacy.Transport.Seek(0); legacy.Transport.Play();
                yield return (legacy.Tracks.FindById(track)!.IsFrozen && Energy(Render(legacy, Sr), .1, .9) > 1,
                    "tempo correctness: legacy constant-tempo frozen PCM remains readable");
            }
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
