// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Application.Editing;
using Nota.Infrastructure;
using Nota.Presentation;

namespace Nota.SmokeTest;

internal static class MeterMapTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        using var managed = new Nota.Engine.Engine();
        using var engine = new NotaEngine(managed);
        MeterMarker[] meters = [new(0, 4, 4), new(1, 7, 8, 7, 0x1556, 3, 0b100), new(2, 6, 8, GridCount: 6, GridAccents: 0b000100)];
        yield return (engine.GetMeterMarkers().Length == 0, "meter: legacy default has no explicit markers");
        yield return (engine.SetMeterMarkers(meters) && meters.SequenceEqual(engine.GetMeterMarkers()),
            "meter: markers round-trip through the C ABI");
        yield return (!engine.SetMeterMarkers([new(0, 4, 4), new(0, 7, 8)]) &&
            meters.SequenceEqual(engine.GetMeterMarkers()), "meter: invalid markers leave the project unchanged");
        var grid = new MeterGrid(meters);
        var lines = grid.AccentLines(0, 10, 120).ToArray();
        yield return (lines.Length == 2 && Math.Abs(lines[0] - (4 + 7.0 / 3)) < 1e-9 && lines[1] == 8.5,
            "meter: visual accents land on triplets and other subdivisions independently of clicks");
        engine.AddAudioTrack();
        yield return (meters.SequenceEqual(engine.GetMeterMarkers()) && engine.Undo() &&
            meters.SequenceEqual(engine.GetMeterMarkers()) && engine.Undo() && engine.GetMeterMarkers().Length == 0 &&
            engine.Redo() && meters.SequenceEqual(engine.GetMeterMarkers()),
            "meter: unrelated edits preserve markers and undo/redo restores them");

        var path = Path.Combine(Path.GetTempPath(), $"nota-meter-{Guid.NewGuid():N}.nota");
        try
        {
            var doc = ProjectService.Capture(engine, new TransportState(120, 1, false, false), new List<string>());
            ProjectService.Save(doc, path, engine);
            using var reopened = new NotaEngine();
            var warnings = ProjectService.Apply(ProjectService.Load(path), reopened, path);
            yield return (warnings.Count == 0 && meters.SequenceEqual(reopened.GetMeterMarkers()),
                "meter: project save and reopen restores markers");
        }
        finally
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }

        const int rate = 48000;
        engine.SetBpm(120);
        engine.SetClickVolume(1);
        engine.SetMetronome(true);
        engine.Seek(0);
        engine.Play();
        var samples = new float[rate * 10];
        engine.RenderOffline(samples, samples.Length / 2, rate);
        bool ClickAt(double seconds)
        {
            int start = (int)Math.Round(seconds * rate) * 2;
            return samples.AsSpan(start, 256).ContainsAnyExcept(0f);
        }
        yield return (ClickAt(0) && ClickAt(1.5) && !ClickAt(1.75) && ClickAt(2) && ClickAt(2.25) &&
            ClickAt(3.5) && ClickAt(3.75) && ClickAt(4), "meter: audible click follows meter transitions");

        engine.StopTransport();
        MeterMarker[] patterns = [new(0, 4, 4, 8, 2 | (2UL << 4) | (1UL << 6)), new(1, 4, 4, 4, 1UL << 2)];
        bool configured = engine.SetMeterMarkers(patterns) && engine.GetMeterMarkers().SequenceEqual(patterns);
        engine.Seek(0);
        engine.Play();
        Array.Clear(samples);
        engine.RenderOffline(samples, samples.Length / 2, rate);
        yield return (configured && ClickAt(0) && !ClickAt(.25) && ClickAt(.5) && !ClickAt(2) && ClickAt(2.5),
            "meter: same-signature regions play different custom click patterns");
        int PositiveCrossings(double seconds)
        {
            int start = (int)Math.Round(seconds * rate) * 2;
            int crossings = 0;
            for (int i = start + 2; i < start + rate / 25; i += 2)
                if (samples[i - 2] <= 0 && samples[i] > 0) crossings++;
            return crossings;
        }
        int strong = PositiveCrossings(.5), normal = PositiveCrossings(.75);
        yield return (strong is >= 28 and <= 31 && normal is >= 18 and <= 21,
            $"meter: custom Strong plays the accent away from the downbeat ({strong} vs {normal} cycles)");

        engine.Seek(0);
        var beforeEdit = new float[rate / 2];
        engine.RenderOffline(beforeEdit, beforeEdit.Length / 2, rate);
        bool editedWhileRolling = engine.SetMeterMarkers([patterns[0] with { ClickAccents = 2UL << 2 }, patterns[1]]);
        var afterEdit = new float[rate];
        engine.RenderOffline(afterEdit, afterEdit.Length / 2, rate);
        yield return (editedWhileRolling && afterEdit.AsSpan(0, 256).ContainsAnyExcept(0f) &&
            !afterEdit.AsSpan(rate / 2, 256).ContainsAnyExcept(0f),
            "meter: editing a pattern while rolling changes the next subdivision");

        var clickDirectory = Directory.CreateTempSubdirectory("nota-click-");
        try
        {
            var strongPath = Path.Combine(clickDirectory.FullName, "strong.wav");
            var normalPath = Path.Combine(clickDirectory.FullName, "normal.wav");
            var longPath = Path.Combine(clickDirectory.FullName, "long.wav");
            WavWriter.WriteSine(strongPath, .02, 500, 24000);
            WavWriter.WriteSine(normalPath, .02, 100, 48000);
            WavWriter.WriteSine(longPath, 2.1, 100, 48000);
            engine.StopTransport();
            engine.SetMeterMarkers([patterns[0]]);
            bool soundsLoaded = engine.SetClickSound(true, strongPath) && engine.SetClickSound(false, normalPath);
            bool invalidRejected = !engine.SetClickSound(true, strongPath + ".missing") &&
                !engine.SetClickSound(true, longPath);
            engine.Seek(0);
            engine.Play();
            Array.Clear(samples);
            engine.RenderOffline(samples, samples.Length / 2, rate);
            strong = PositiveCrossings(.5);
            normal = PositiveCrossings(.75);
            yield return (soundsLoaded && invalidRejected && strong == 10 && normal == 2 && !ClickAt(.25),
                $"meter: custom audio plays at its source pitch on Strong and Normal pulses ({strong} vs {normal} cycles)");

            engine.StopTransport();
            engine.SetMetronome(false);
            engine.Seek(0);
            engine.RenderOffline(samples, 256, rate);
            engine.SetCountIn(1);
            engine.PlayWithCountIn();
            Array.Clear(samples);
            engine.RenderOffline(samples, rate, rate);
            strong = PositiveCrossings(.5);
            normal = PositiveCrossings(.75);
            yield return (strong == 10 && normal == 2 && !ClickAt(.25),
                $"meter: count-in uses the same custom sounds ({strong} vs {normal} cycles)");

            engine.StopTransport();
            MeterMarker[] countInMeters = [new(0, 4, 4), new(1, 7, 8, 3, 1u | (2u << 4))];
            engine.SetMeterMarkers(countInMeters);
            var transportView = new TransportViewModel(managed) { ProjectMeterGrid = new MeterGrid(countInMeters) };
            engine.Seek(4);
            engine.RenderOffline(samples, 256, rate);
            engine.PlayWithCountIn();
            double remaining = engine.CountInBeats;
            transportView.Tick();
            yield return (transportView.PositionText == "−1.1", "meter: count-in readout uses the starting region");
            Array.Clear(samples);
            int countInFrames = rate * 7 / 4;
            engine.RenderOffline(samples, countInFrames + 256, rate);
            yield return (remaining == 7 && PositiveCrossings(0) == 2 &&
                !ClickAt(7.0 / 12) && PositiveCrossings(7.0 / 6) == 10 &&
                engine.IsPlaying && Math.Abs(engine.PositionBeats - (4 + 256.0 / (rate / 2))) < 1e-6,
                "meter: count-in at a 7/8 boundary uses its triplet pattern and rolls after seven eighth notes");
            transportView.Tick();
            yield return (transportView.PositionText.StartsWith("2.1.", StringComparison.Ordinal),
                "meter: transport position follows the active region");

            yield return (engine.SetClickSound(true, null), "meter: the built-in sound can be restored");
        }
        finally
        {
            clickDirectory.Delete(recursive: true);
        }
    }
}
