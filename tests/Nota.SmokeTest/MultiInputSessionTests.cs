// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Several Session slots recording at once (specs/086, the acceptance case from #353): a
// vocalist and a cellist on two inputs record into two slots in one take; stopping one slot
// lands it and loops it back while the other keeps recording; both survive save and load with
// their own sources. Driven without a device: a pretend input device fed directly.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;

namespace Nota.SmokeTest;

internal static class MultiInputSessionTests
{
    private const double Sr = 48000.0;
    private const int Inputs = 4;
    private const int Beat = 24000;   // frames per beat at 120 BPM / 48 kHz

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in TwoSlotsOneTake()) yield return r;
        foreach (var r in RetryEverySlot()) yield return r;
        foreach (var r in RemoveRowOfJoinedSlot()) yield return r;
        foreach (var r in QuantizedTwoInputs()) yield return r;
        foreach (var r in FixedLanesLoopAtOnce()) yield return r;
        foreach (var r in FixedJoinedLaneKeepsItsLength()) yield return r;
    }

    private static float Level(int channel) => (channel + 1) / 8f;

    private static float[] Device(int frames)
    {
        var buf = new float[frames * Inputs];
        for (int f = 0; f < frames; f++)
            for (int c = 0; c < Inputs; c++) buf[f * Inputs + c] = Level(c);
        return buf;
    }

    private static IEnumerable<(bool, string)> TwoSlotsOneTake()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(0.0);
        e.Diagnostics.SetTestInputDevice(Inputs);
        var buf = new float[512 * 2];
        e.RenderOffline(buf, 512, Sr);
        var vox = e.Tracks.AddAudio(); var cello = e.Tracks.AddAudio();
        vox.SetInput(0, 1);
        cello.SetInput(1, 1);
        vox.SetArmed(true);
        cello.SetArmed(true);

        e.Recorder.RecordSlot(vox, 0);
        e.Recorder.RecordSlot(cello, 0);
        yield return (e.Session.GetSlotState(vox, 0) == SlotState.Recording && e.Session.GetSlotState(cello, 0) == SlotState.Recording,
            $"two slots record at once (states {(int)e.Session.GetSlotState(vox, 0)}, {(int)e.Session.GetSlotState(cello, 0)})");
        yield return (e.Recorder.GetRecordingTrackIds().Length == 2, $"…in one take of two lanes ({e.Recorder.GetRecordingTrackIds().Length})");

        e.Diagnostics.FeedTestInput(Device(2 * Beat), 2 * Beat, Inputs);
        e.Session.StopRecordingSlot(cello);   // the cello stops after two beats
        yield return (e.Session.GetSlotState(vox, 0) == SlotState.Recording, $"stopping the cello's slot leaves the vocal recording (state {(int)e.Session.GetSlotState(vox, 0)})");
        yield return ((int)e.Session.GetSlotState(cello, 0) is 1 or 2 or 3 && e.Session.TryGetAudioSlot(cello, 0, out var c1) && c1.SampleId != 0,
            $"…and the cello's take is in its slot (state {(int)e.Session.GetSlotState(cello, 0)})");

        e.Diagnostics.FeedTestInput(Device(2 * Beat), 2 * Beat, Inputs);
        e.Session.StopRecordingSlot(vox);
        yield return (e.Recorder.GetRecordingTrackIds().Length == 0 && e.Session.GetSlotState(vox, 0) != SlotState.Recording, "stopping the last slot ends the take");

        bool vOk = e.Session.TryGetAudioSlot(vox, 0, out var v), cOk = e.Session.TryGetAudioSlot(cello, 0, out var c);
        yield return (vOk && cOk && v.SampleId != 0 && c.SampleId != 0 && v.SampleId != c.SampleId,
            "each slot holds its own take");
        if (!(vOk && cOk)) yield break;
        e.Audio.TryGetSampleInfo(v.SampleId, out var vi);
        e.Audio.TryGetSampleInfo(c.SampleId, out var ci);
        yield return (vi.Frames == 4 * Beat && ci.Frames == 2 * Beat, $"the vocal take is four beats, the cello's two ({vi.Frames / (double)Beat}, {ci.Frames / (double)Beat})");
        var vd = e.Audio.ReadSample(v.SampleId);
        var cd = e.Audio.ReadSample(c.SampleId);
        yield return (vi.Channels == 1 && ci.Channels == 1 && Math.Abs(vd[vd.Length / 2] - Level(0)) < 1e-5 && Math.Abs(cd[cd.Length / 2] - Level(1)) < 1e-5,
            "each holds its own input, recorded mono");

        // Saved and opened again: both slots, distinct sources.
        var doc = ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-multi-session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            ProjectService.Save(doc, dir, e.Audio);
            using var back = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(dir), back.Project(), dir);
            var ids = new List<Track>();
            for (int i = 0; i < back.Tracks.Count; i++)
                if (back.Tracks.TryGetSnapshot(i, out var t) && t.Kind == TrackKind.Audio) ids.Add(back.Tracks.At(i)!);
            bool both = ids.Count == 2 && back.Session.TryGetAudioSlot(ids[0], 0, out var a) && back.Session.TryGetAudioSlot(ids[1], 0, out var b)
                        && a.SampleId != 0 && b.SampleId != 0 && a.SampleId != b.SampleId;
            yield return (both, "after save and load both slots hold their takes");
        }
        finally { Directory.Delete(dir, true); }
    }

    // Discard and Retry (FR-007): every slot the take still records starts again and keeps only
    // what follows the retry; a slot already stopped keeps its take.
    private static IEnumerable<(bool, string)> RetryEverySlot()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(0.0);
        e.Diagnostics.SetTestInputDevice(Inputs);
        var buf = new float[512 * 2];
        e.RenderOffline(buf, 512, Sr);
        var vox = e.Tracks.AddAudio(); var cello = e.Tracks.AddAudio(); var bass = e.Tracks.AddAudio();
        vox.SetInput(0, 1);
        cello.SetInput(1, 1);
        bass.SetInput(2, 1);
        vox.SetArmed(true);
        cello.SetArmed(true);
        bass.SetArmed(true);

        e.Recorder.RecordSlot(vox, 0);
        e.Recorder.RecordSlot(cello, 0);
        e.Diagnostics.FeedTestInput(Device(Beat), Beat, Inputs);
        var r = e.Recorder.RetryTake();
        yield return (r == TakeRetryResult.Session && e.Recorder.GetRecordingTrackIds().Length == 2
                      && e.Session.GetSlotState(vox, 0) == SlotState.Recording && e.Session.GetSlotState(cello, 0) == SlotState.Recording,
            $"retry restarts both slots of the take ({r}, {e.Recorder.GetRecordingTrackIds().Length} lanes, states {(int)e.Session.GetSlotState(vox, 0)}, {(int)e.Session.GetSlotState(cello, 0)})");
        yield return (!e.Session.TryGetAudioSlot(vox, 0, out var v0) || v0.SampleId == 0,
            "…with nothing of the discarded attempt in a slot");

        e.Diagnostics.FeedTestInput(Device(2 * Beat), 2 * Beat, Inputs);
        e.Recorder.StopSessionRecording();
        bool vOk = e.Session.TryGetAudioSlot(vox, 0, out var v), cOk = e.Session.TryGetAudioSlot(cello, 0, out var c);
        yield return (vOk && cOk && v.SampleId != 0 && c.SampleId != 0, "after the retry both slots land a take");
        if (!(vOk && cOk)) yield break;
        e.Audio.TryGetSampleInfo(v.SampleId, out var vi);
        e.Audio.TryGetSampleInfo(c.SampleId, out var ci);
        yield return (vi.Frames == 2 * Beat && ci.Frames == 2 * Beat,
            $"…each two beats, from the retry on ({vi.Frames / (double)Beat}, {ci.Frames / (double)Beat})");

        // A slot stopped before the retry keeps its take; the retry restarts only the rest.
        e.Recorder.RecordSlot(vox, 1);
        e.Recorder.RecordSlot(bass, 1);
        e.Diagnostics.FeedTestInput(Device(Beat), Beat, Inputs);
        e.Session.StopRecordingSlot(bass);
        e.Session.TryGetAudioSlot(bass, 1, out var b1);
        e.Diagnostics.FeedTestInput(Device(Beat), Beat, Inputs);
        e.Recorder.RetryTake();
        yield return (e.Recorder.GetRecordingTrackIds().Length == 1 && e.Session.GetSlotState(vox, 1) == SlotState.Recording,
            $"retry after one slot stopped restarts only the one still recording ({e.Recorder.GetRecordingTrackIds().Length} lanes)");
        yield return (b1.SampleId != 0 && e.Session.TryGetAudioSlot(bass, 1, out var b2) && b2.SampleId == b1.SampleId,
            "…and the stopped slot keeps its take");
        e.Recorder.StopSessionRecording();
    }

    // Removing the row a joined slot records in ends that slot's lane; its take must not land
    // in the row that moves up into the removed one's place.
    private static IEnumerable<(bool, string)> RemoveRowOfJoinedSlot()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(0.0);
        e.Diagnostics.SetTestInputDevice(Inputs);
        var buf = new float[512 * 2];
        e.RenderOffline(buf, 512, Sr);
        var vox = e.Tracks.AddAudio(); var cello = e.Tracks.AddAudio();
        vox.SetInput(0, 1);
        cello.SetInput(1, 1);
        vox.SetArmed(true);
        cello.SetArmed(true);

        e.Recorder.RecordSlot(vox, 0);
        e.Recorder.RecordSlot(cello, 1);
        e.Diagnostics.FeedTestInput(Device(Beat), Beat, Inputs);
        e.Session.RemoveScene(1);
        yield return (e.Recorder.GetRecordingTrackIds().Length == 1,
            $"removing a joined slot's row ends that slot's recording ({e.Recorder.GetRecordingTrackIds().Length} lanes)");
        e.Diagnostics.FeedTestInput(Device(Beat), Beat, Inputs);
        e.Recorder.StopSessionRecording();
        yield return (!e.Session.TryGetAudioSlot(cello, 1, out var c) || c.SampleId == 0,
            "…and its take does not land in the row that moved up");
    }

    // Rolls the clock while feeding the pretend input: what is fed is what the take captures.
    private static void AdvanceFeeding(Nota.Engine.Engine e, double beats)
    {
        var b = new float[512 * 2];
        int frames = (int)Math.Round(beats * Beat);
        for (int done = 0; done < frames; done += 512)
        {
            int n = Math.Min(512, frames - done);
            e.Diagnostics.FeedTestInput(Device(n), n, Inputs);
            e.RenderOffline(b, n, Sr);
            e.Poll();
        }
    }

    private static bool Near(double a, double b, double tol) => Math.Abs(a - b) <= tol;

    // Two hardware inputs pressed off a quantum boundary join one take (specs/086): each records
    // as a lane of it, and every lane's frames before the boundary are dropped where the capture
    // crosses it — both takes open on the boundary itself, not a poll late.
    private static IEnumerable<(bool, string)> QuantizedTwoInputs()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(4.0);
        e.Diagnostics.SetTestInputDevice(Inputs);
        var buf = new float[512 * 2];
        e.RenderOffline(buf, 512, Sr);
        var vox = e.Tracks.AddAudio(); var cello = e.Tracks.AddAudio();
        vox.SetInput(0, 1);
        cello.SetInput(1, 1);
        vox.SetArmed(true);
        cello.SetArmed(true);

        e.Transport.Play();
        AdvanceFeeding(e, 1.0); // mid-quantum, not a boundary: the take's start pins to beat 4
        e.Recorder.RecordSlot(vox, 0);
        e.Recorder.RecordSlot(cello, 0);
        yield return (e.Recorder.GetRecordingTrackIds().Length == 2,
            $"both inputs pressed off a boundary join one take ({e.Recorder.GetRecordingTrackIds().Length} lanes)");
        yield return (e.Session.GetSlotState(vox, 0) == SlotState.RecordPending,
            $"…whose slot waits for its boundary (state {(int)e.Session.GetSlotState(vox, 0)})");

        AdvanceFeeding(e, 4.0); // ~beat 5: one beat of content past the boundary at 4
        e.Session.StopRecordingSlot(cello);
        e.Session.StopRecordingSlot(vox);
        yield return (e.Recorder.GetRecordingTrackIds().Length == 0, "stopping the last slot ends the take");
        bool vOk = e.Session.TryGetAudioSlot(vox, 0, out var v), cOk = e.Session.TryGetAudioSlot(cello, 0, out var c);
        yield return (vOk && cOk && v.SampleId != 0 && c.SampleId != 0 && v.SampleId != c.SampleId,
            "each slot holds its own take");
        if (!(vOk && cOk)) yield break;
        e.Audio.TryGetSampleInfo(v.SampleId, out var vi);
        e.Audio.TryGetSampleInfo(c.SampleId, out var ci);
        yield return (Near(vi.Frames / (double)Beat, 1.0, 0.1) && Near(ci.Frames / (double)Beat, 1.0, 0.1),
            $"…each one beat long: what preceded the boundary is gone ({vi.Frames / (double)Beat:F2}, {ci.Frames / (double)Beat:F2})");
        var vd = e.Audio.ReadSample(v.SampleId);
        var cd = e.Audio.ReadSample(c.SampleId);
        yield return (vi.Channels == 1 && ci.Channels == 1 && Math.Abs(vd[vd.Length / 2] - Level(0)) < 1e-5 && Math.Abs(cd[cd.Length / 2] - Level(1)) < 1e-5,
            "each holds its own input, recorded mono");
        e.Transport.Stop();
    }

    // Two fixed-length lanes of one take with a long launch quantum: each stops at its own length
    // and loops at once — the first lane through the per-slot stop, not only the last through
    // finalize — so neither waits for the quantum while the other already plays.
    private static IEnumerable<(bool, string)> FixedLanesLoopAtOnce()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(16.0);
        e.Diagnostics.SetTestInputDevice(Inputs);
        var buf = new float[512 * 2];
        e.RenderOffline(buf, 512, Sr);
        var vox = e.Tracks.AddAudio(); var cello = e.Tracks.AddAudio();
        vox.SetInput(0, 1);
        cello.SetInput(1, 1);
        vox.SetArmed(true);
        cello.SetArmed(true);
        var oneBar = new SlotTakeLengthInfo(TakeLengthMode.Fixed, 1, 0); // 4 beats at 4/4
        e.Session.SetSlotTakeLength(vox, 0, oneBar);
        e.Session.SetSlotTakeLength(cello, 0, oneBar);

        e.Recorder.RecordSlot(vox, 0);   // from beat 0, a boundary: the take starts at once
        e.Recorder.RecordSlot(cello, 0); // joins the take as a lane
        AdvanceFeeding(e, 4.0);           // ~beat 4: both lanes reach their length
        e.RenderOffline(buf, 512, Sr); e.Poll(); // the launches land on the next block
        yield return (e.Session.GetSlotState(vox, 0) == SlotState.Playing && e.Session.GetSlotState(cello, 0) == SlotState.Playing,
            $"both fixed lanes loop at once, not at the quantum (states {(int)e.Session.GetSlotState(vox, 0)}, {(int)e.Session.GetSlotState(cello, 0)})");
        yield return (e.Recorder.GetRecordingTrackIds().Length == 0, "the take ends with its last lane");
        e.Transport.Stop();
    }

    // Two fixed-length lanes pressed off a quantum boundary (#1442 review): the press pins the
    // take's start to the boundary and the frames before it are trimmed when the take lands, so a
    // lane that joined must count its length from the boundary too — not from its press, which
    // would spend its length on frames that are dropped and land a clip a beat long.
    private static IEnumerable<(bool, string)> FixedJoinedLaneKeepsItsLength()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(4.0);
        e.Diagnostics.SetTestInputDevice(Inputs);
        var buf = new float[512 * 2];
        e.RenderOffline(buf, 512, Sr);
        var vox = e.Tracks.AddAudio(); var cello = e.Tracks.AddAudio();
        vox.SetInput(0, 1);
        cello.SetInput(1, 1);
        vox.SetArmed(true);
        cello.SetArmed(true);
        var oneBar = new SlotTakeLengthInfo(TakeLengthMode.Fixed, 1, 0); // 4 beats at 4/4
        e.Session.SetSlotTakeLength(vox, 0, oneBar);
        e.Session.SetSlotTakeLength(cello, 0, oneBar);

        e.Transport.Play();
        AdvanceFeeding(e, 1.0); // mid-quantum, not a boundary: the press pins the start to beat 4
        e.Recorder.RecordSlot(vox, 0);
        e.Recorder.RecordSlot(cello, 0); // joins the take as a lane
        AdvanceFeeding(e, 7.5);           // ~beat 8.5: both lanes are past their length
        e.RenderOffline(buf, 512, Sr); e.Poll();
        yield return (e.Recorder.GetRecordingTrackIds().Length == 0, "the take ends with its last lane");
        bool vOk = e.Session.TryGetAudioSlot(vox, 0, out var v), cOk = e.Session.TryGetAudioSlot(cello, 0, out var c);
        yield return (vOk && cOk && v.SampleId != 0 && c.SampleId != 0 && v.SampleId != c.SampleId,
            "each slot holds its own take");
        if (!(vOk && cOk)) yield break;
        e.Audio.TryGetSampleInfo(v.SampleId, out var vi);
        e.Audio.TryGetSampleInfo(c.SampleId, out var ci);
        yield return (Near(vi.Frames / (double)Beat, 4.0, 0.15) && Near(ci.Frames / (double)Beat, 4.0, 0.15),
            $"both fixed lanes keep a whole four beats past the boundary ({vi.Frames / (double)Beat:F2}, {ci.Frames / (double)Beat:F2})");
        e.Transport.Stop();
    }
}
