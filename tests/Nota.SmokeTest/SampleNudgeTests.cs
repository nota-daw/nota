// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Sample nudge (#339, specs/165): the rendered sound moves by exactly the samples asked for,
// wherever the clip is and whatever the tempo did before it.

using Nota.Application.Editing;
using Nota.Application.Input;
using Nota.Engine;

namespace Nota.SmokeTest;

internal static class SampleNudgeTests
{
    private const int Rate = 48000, Block = 512, ClickAt = 2000;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        double Beats(double s) => s * 2;
        double Seconds(double b) => b / 2;
        yield return (Math.Abs(ArrangementMoves.SampleStep(4, 1, 10, Rate, Seconds, Beats) - 20.0 / Rate) < 1e-12, "sample nudge: a step is its samples in beats");
        double near = ArrangementMoves.SampleStep(4.0 / Rate, -1, 10, Rate, Seconds, Beats);
        yield return (ArrangementMoves.NudgeDelta(4.0 / Rate, near, -1) == -4.0 / Rate && ArrangementMoves.SampleStep(0, -1, 1, Rate, Seconds, Beats) == 0,
            "sample nudge: it stops at the song start");

        foreach (bool mac in new[] { true, false })
        {
            var actions = KeyActionCatalog.Create(mac);
            string[] ids = ["arr.nudge10SamplesLeft", "arr.nudge10SamplesRight", "arr.nudgeSampleLeft", "arr.nudgeSampleRight"];
            var platform = mac ? KeyPlatform.Mac : KeyPlatform.Windows;
            bool free = ids.All(id => actions.Single(a => a.Id == id).DefaultPrimary is { } key && ReservedKeys.Reason(key, platform) is null
                && actions.Count(a => a.DefaultPrimary == key || a.DefaultAlternative == key) == 1);
            yield return (free, $"sample nudge: its keys are free on {platform}");
        }

        string folder = Directory.CreateTempSubdirectory("nota-sample-nudge-").FullName;
        try
        {
            string wav = Click(Path.Combine(folder, "click.wav"));
            foreach (var (where, beat, tempoChange) in new[] { ("at 120 bpm", 2.0, false), ("off the sample grid", 2.1, false), ("after a tempo change", 3.3, true) })
            {
                using var engine = new Nota.Engine.Engine();
                engine.RenderOffline(new float[Block * 2], Block, Rate);
                if (where == "off the sample grid") engine.Transport.SetBpm(127.3);
                if (tempoChange)
                {
                    var lanes = engine.MasterTrack.Automation;
                    lanes.SetPoints(lanes.Add(AutomationTarget.Tempo), [new(0, 120, 0), new(2, 120, 0), new(2, 93, 0)]);
                }
                var track = engine.Tracks.AddAudio();
                track.Clips.AddAudio(wav, beat);
                int start = Heard(engine);
                var moved = new List<int>();
                foreach (int samples in new[] { 1, 1, 10, -1, -10 })
                {
                    track.Clips.TryGetSnapshot(0, out var clip);
                    int dir = Math.Sign(samples);
                    double step = ArrangementMoves.SampleStep(clip.StartBeat, dir, Math.Abs(samples), Rate,
                        engine.Transport.BeatToSeconds, engine.Transport.SecondsToBeat);
                    double delta = ArrangementMoves.NudgeDelta(clip.StartBeat, step, dir);
                    engine.Tracks.MoveClipBlock([new ClipPlacementMove(track.Id, 0, track.Id, clip.StartBeat + delta)]);
                    moved.Add(Heard(engine) - start);
                }
                yield return (start > 0 && moved.SequenceEqual([1, 2, 12, 11, 1]), $"sample nudge: the sound moves by exact samples {where} ({start}: {string.Join(", ", moved)})");
            }
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    // The frame the click sounds at.
    private static int Heard(Nota.Engine.Engine engine)
    {
        engine.Transport.Seek(0);
        engine.Transport.Play();
        var block = new float[Block * 2];
        int loudest = -1;
        float peak = 0.1f;
        for (int at = 0; at < Rate * 3; at += Block)
        {
            engine.RenderOffline(block, Block, Rate);
            for (int i = 0; i < Block; i++)
                if (Math.Abs(block[i * 2]) > peak) (peak, loudest) = (Math.Abs(block[i * 2]), at + i);
        }
        engine.Transport.Stop();
        return loudest;
    }

    private static string Click(string path)
    {
        const int frames = Rate / 4;
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + frames * 8); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)3); w.Write((short)2);
        w.Write(Rate); w.Write(Rate * 8); w.Write((short)8); w.Write((short)32); w.Write("data"u8); w.Write(frames * 8);
        for (int i = 0; i < frames; i++) { float v = i == ClickAt ? 0.8f : 0f; w.Write(v); w.Write(v); }
        return path;
    }
}
