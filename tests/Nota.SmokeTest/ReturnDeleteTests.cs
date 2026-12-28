// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Deleting a return track (.specify/bugs/return-track-delete): the surviving returns move
// down to bus slots 0..n-1, every send follows its bus, the survivor keeps sounding, undo
// restores the old numbering and sends, a new return takes a free slot, and the result
// survives save/load. Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --returns`.

using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class ReturnDeleteTests
{
    private const int Utility = 4;   // unity gain, no tail: a bus is either fed or silent

    public static IEnumerable<(bool ok, string label)> Run()
    {
        using var eng = new Nota.Engine.Engine();
        int src = eng.Tracks.AddInstrument().Id;
        int clip = eng.Tracks.FindById(src)!.Clips.AddMidi(0.0, 4.0);
        eng.Tracks.FindById(src)!.Clips.SetNotes(clip, new[] { new Nota.Engine.MidiNote(60, 0.0, 4.0, 0.9f) });
        int r0 = eng.Tracks.AddReturn()?.Id ?? 0, r1 = eng.Tracks.AddReturn()?.Id ?? 0;
        eng.Tracks.FindById(r0)?.Devices.AddAudioEffectIndex(Utility);
        eng.Tracks.FindById(r1)?.Devices.AddAudioEffectIndex(Utility);
        eng.Tracks.FindById(src)?.SetSend(0, 0.5f);
        eng.Tracks.FindById(src)?.SetSend(1, 0.7f);
        yield return (eng.Tracks.GetReturnIndex(r0) == 0 && eng.Tracks.GetReturnIndex(r1) == 1, "returns: two returns on buses 0 and 1");

        yield return (eng.Tracks.Remove(new[] { r0 }), "returns: delete the first return");
        yield return (eng.Tracks.ReturnCount == 1 && eng.Tracks.GetReturnIndex(r1) == 0,
            $"returns: the survivor moves to bus 0 (index {eng.Tracks.GetReturnIndex(r1)})");
        yield return (Near(eng.Tracks.FindById(src)?.GetSend(0) ?? 0, 0.7f) && (eng.Tracks.FindById(src)?.GetSend(1) ?? 0) == 0f,
            $"returns: the send follows its bus ({eng.Tracks.FindById(src)?.GetSend(0) ?? 0:F2}, {eng.Tracks.FindById(src)?.GetSend(1) ?? 0:F2})");
        float peak = Peak(eng, r1);
        yield return (peak > 0.001f, $"returns: the surviving return still sounds (peak={peak:F3})");

        yield return (eng.History.Undo(), "returns: undo the delete");
        yield return (eng.Tracks.GetReturnIndex(r0) == 0 && eng.Tracks.GetReturnIndex(r1) == 1
                      && Near(eng.Tracks.FindById(src)?.GetSend(0) ?? 0, 0.5f) && Near(eng.Tracks.FindById(src)?.GetSend(1) ?? 0, 0.7f),
            "returns: undo restores both buses and both sends");

        // The single-track path does the same; a new return then takes the free slot.
        yield return (eng.Tracks.Remove(eng.Tracks.FindById(r0)!) && eng.Tracks.GetReturnIndex(r1) == 0, "returns: RemoveTrack compacts too");
        int r2 = eng.Tracks.AddReturn()?.Id ?? 0;
        yield return (eng.Tracks.GetReturnIndex(r2) == 1 && (eng.Tracks.FindById(src)?.GetSend(1) ?? 0) == 0f,
            $"returns: a new return takes bus 1, unfed (index {eng.Tracks.GetReturnIndex(r2)})");

        // Save/load: the reloaded returns line up with the saved sends.
        eng.Tracks.FindById(src)?.SetSend(1, 0.3f);
        eng.Tracks.FindById(r1)?.Name = "Kept";
        string dir = Path.Combine(Path.GetTempPath(), "nota-returns-" + Guid.NewGuid().ToString("N"));
        try
        {
            var doc = ProjectService.Capture(eng.Project(), new TransportState(120, 1, false, false), new List<string>());
            ProjectService.Save(doc, dir, eng.Audio);
            using var eng2 = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(dir), eng2.Project(), dir);
            int kept = -1, inst = -1;
            for (int i = 0; i < eng2.Tracks.Count; i++)
                if (eng2.Tracks.TryGetSnapshot(i, out var t))
                {
                    if (t.Kind == Nota.Engine.TrackKind.Return && (eng2.Tracks.FindById(t.Id)?.Name ?? "") == "Kept") kept = t.Id;
                    else if (t.Kind == Nota.Engine.TrackKind.Instrument) inst = t.Id;
                }
            yield return (kept > 0 && eng2.Tracks.GetReturnIndex(kept) == 0
                          && Near(eng2.Tracks.FindById(inst)?.GetSend(0) ?? 0, 0.7f) && Near(eng2.Tracks.FindById(inst)?.GetSend(1) ?? 0, 0.3f),
                "returns: save/load keeps each send on its return");
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) < 1e-6f;

    private static float Peak(Nota.Engine.Engine eng, int trackId)
    {
        var buf = new float[4096 * 2];
        eng.Transport.Seek(0);
        eng.Transport.Play();
        eng.RenderOffline(buf, 4096, null);
        eng.Transport.Stop();
        eng.Mixer.TryReadTrackMeter(trackId, out var m);
        return Math.Max(m.PeakLeft, m.PeakRight);
    }
}
