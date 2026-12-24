// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Automation on a return track (specs/045-return-master-lanes): a return is a track to the
// engine, so its volume and device-parameter lanes play back and survive save/load like a
// track's. The arrangement footer edits them; this locks in the engine side it relies on.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --return-automation`.

using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class ReturnAutomationTests
{
    private const int Utility = 4;   // unity gain, no tail: the bus level is the send level

    public static IEnumerable<(bool ok, string label)> Run()
    {
        using var eng = new Nota.Engine.Engine();
        var src = eng.Tracks.AddInstrument();
        int clip = src.Clips.AddMidi(0.0, 16.0);
        src.Clips.SetNotes(clip, new[] { new MidiNote(60, 0.0, 16.0, 0.9f) });
        var ret = eng.Tracks.AddReturn()!;
        ret.Devices.AddAudioEffectIndex(Utility);
        src.SetSend(0, 0.8f);

        // Volume lane: silent for the first bar, full from beat 8 on.
        int vol = ret.Automation.Add(Nota.Engine.AutomationTarget.Volume, -1, -1);
        yield return (vol >= 0, $"return automation: a volume lane on a return (lane {vol})");
        ret.Automation.SetPoints(vol, new[]
        {
            new Nota.Engine.AutomationPoint(0.0, 0f), new Nota.Engine.AutomationPoint(4.0, 0f), new Nota.Engine.AutomationPoint(8.0, 1f),
        });
        float quiet = PeakAt(eng, ret, 1.0), loud = PeakAt(eng, ret, 10.0);
        yield return (quiet < 0.0005f && loud > 0.001f,
            $"return automation: the return follows its volume lane (beat 1 peak={quiet:F4}, beat 10 peak={loud:F4})");

        // Device-parameter lane on the return's chain: the device takes the lane's value.
        float lo = ret.Devices.GetAudioEffectParameterMin(0, 0), hi = ret.Devices.GetAudioEffectParameterMax(0, 0);
        float target = lo + (hi - lo) * 0.25f;
        int dev = ret.Automation.Add(Nota.Engine.AutomationTarget.DeviceParameter, 0, 0);
        ret.Automation.SetPoints(dev, new[] { new Nota.Engine.AutomationPoint(0.0, target), new Nota.Engine.AutomationPoint(16.0, target) });
        PeakAt(eng, ret, 2.0);
        float got = ret.Devices.GetAudioEffectParameter(0, 0);
        yield return (dev >= 0 && Math.Abs(got - target) < 1e-3f * Math.Max(1f, hi - lo),
            $"return automation: a device lane drives the return's device (want {target:F3}, got {got:F3})");

        // Undo takes the last point edit back.
        yield return (eng.History.Undo() && ret.Automation.GetPoints(dev).Length == 0,
            "return automation: undo reverts a return lane edit");
        yield return (eng.History.Redo() && ret.Automation.GetPoints(dev).Length == 2,
            "return automation: redo re-applies it");

        // Save/load keeps both lanes and their points on the return.
        string dir = Path.Combine(Path.GetTempPath(), "nota-return-auto-" + Guid.NewGuid().ToString("N"));
        try
        {
            var doc = ProjectService.Capture(eng.Project(), new TransportState(120, 1, false, false), new List<string>());
            ProjectService.Save(doc, dir, eng.Audio);
            using var eng2 = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(dir), eng2.Project(), dir);
            Track? ret2 = null;
            for (int i = 0; i < eng2.Tracks.Count; i++)
                if (eng2.Tracks.TryGetSnapshot(i, out var t) && t.Kind == TrackKind.Return) ret2 = eng2.Tracks.At(i);
            int lanes = ret2 is not null ? ret2.Automation.Count : 0;
            bool volOk = false, devOk = false;
            for (int l = 0; l < lanes; l++)
            {
                ret2!.Automation.TryGetInfo(l, out var info);
                var pts = ret2.Automation.GetPoints(l);
                if (info.Target == Nota.Engine.AutomationTarget.Volume) volOk = pts.Length == 3 && Math.Abs(pts[2].Value - 1f) < 1e-6f;
                if (info.Target == Nota.Engine.AutomationTarget.DeviceParameter) devOk = pts.Length == 2 && Math.Abs(pts[0].Value - target) < 1e-4f;
            }
            yield return (lanes == 2 && volOk && devOk,
                $"return automation: save/load keeps the return's lanes ({lanes} lanes, volume {volOk}, device {devOk})");
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }

    // Peak of the return's meter over one block rendered from `beat`.
    private static float PeakAt(Nota.Engine.Engine eng, Track track, double beat)
    {
        var buf = new float[4096 * 2];
        eng.Transport.Seek(beat);
        eng.Transport.Play();
        eng.RenderOffline(buf, 4096, null);
        eng.Transport.Stop();
        eng.Mixer.TryReadTrackMeter(track.Id, out var m);
        return MathF.Max(m.PeakLeft, m.PeakRight);
    }
}
