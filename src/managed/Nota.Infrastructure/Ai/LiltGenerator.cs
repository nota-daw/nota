// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Microsoft.ML.OnnxRuntime;

namespace Nota.Infrastructure;

public readonly record struct LiltControls(double Speed = 5.5, double Depth = 35, double Humanization = .7,
    double Asymmetry = .2, double Onset = .15, double FadeIn = .35, double FadeOut = .25,
    double Attack = .75, double Release = 1, double Drift = .15)
{
    public LiltControls() : this(5.5) { }
}

public readonly record struct LiltSeeds(int Vibrato, int Attack, int Release, int Drift);
public sealed record LiltTake(double[] Vibrato, double[] Attack, double[] Release, double[] Drift);

/// <summary>CPU port of LILT v5. One worker owns both decoder sessions. Output is in cents.</summary>
public sealed partial class LiltGenerator : IDisposable
{
    public const int Rate = 200;
    private readonly InferenceSession _vibrato, _expression;

    public LiltGenerator(string runtimePath, string directory)
    {
        OnnxRuntimeLoader.Use(runtimePath);
        _vibrato = OnnxRuntimeLoader.Session(Path.Combine(directory, "LILT_Vibrato_v1.onnx"), 1);
        try { _expression = OnnxRuntimeLoader.Session(Path.Combine(directory, "LILT_Expression_v2.onnx"), 1); }
        catch { _vibrato.Dispose(); throw; }
    }

    public void Dispose()
    {
        _expression.Dispose();
        _vibrato.Dispose();
    }

    private static double[] Normals(ulong seed, int count)
    {
        double Uniform()
        {
            unchecked
            {
                ulong z = seed += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return (((z ^ (z >> 31)) >> 12) + .5) / 4503599627370496.0;
            }
        }
        var samples = new double[count];
        for (int i = 0; i < count; i += 2)
        {
            double r = Math.Sqrt(-2 * Math.Log(Uniform())), angle = Math.Tau * Uniform();
            samples[i] = r * Math.Cos(angle);
            if (i + 1 < count) samples[i + 1] = r * Math.Sin(angle);
        }
        return samples;
    }

    private static double[] Decode(InferenceSession model, ulong seed, float[] condition)
    {
        bool vibrato = condition.Length == 4;
        float[] latent = Array.ConvertAll(Normals(seed, vibrato ? 8 : 4), x => (float)x);
        using var z = OrtValue.CreateTensorValueFromMemory(latent, [1, latent.Length]);
        using var c = OrtValue.CreateTensorValueFromMemory(condition, [1, condition.Length]);
        using var options = new RunOptions();
        using var result = model.Run(options, ["latent", "condition"], [z, c], ["curve"]);
        var raw = result[0].GetTensorDataAsSpan<float>();
        if (raw.Length != (vibrato ? 400 : 100)) throw new InvalidDataException();
        var data = new double[raw.Length];
        for (int i = 0; i < raw.Length; i++)
        {
            data[i] = raw[i] * 50f;
            if (!double.IsFinite(data[i])) throw new InvalidDataException();
        }
        return data;
    }

    private static double Smooth(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }

    private static double Sample(double[] y, double index)
    {
        int i = Math.Min((int)index, y.Length - 1);
        return i == y.Length - 1 ? y[i] : y[i] + (y[i + 1] - y[i]) * (index - i);
    }

    public LiltTake Generate(double duration, int midi, float dynamics, LiltControls p, LiltSeeds seeds,
        double phaseOffset = 0)
    {
        if (!(duration >= .01 && duration <= 600 && midi is >= 0 and <= 127 && dynamics is >= 0 and <= 1
            && p.Speed is >= 1 and <= 12 && p.Depth is >= 0 and <= 100 && p.Onset is >= 0 and <= 30
            && p.FadeIn is >= 0 and <= 30 && p.FadeOut is >= 0 and <= 30 && p.Attack is >= 0 and <= 2
            && p.Release is >= 0 and <= 2 && p.Drift is >= 0 and <= 2 && p.Asymmetry is >= 0 and <= 1
            && p.Humanization is >= 0 and <= 1)) throw new ArgumentOutOfRangeException();
        int n = (int)Math.Round(duration * Rate);
        var take = new LiltTake(new double[n], new double[n], new double[n], new double[n]);
        float pitch = (midi - 69) / 24f;
        var attack = Decode(_expression, (ulong)seeds.Attack, [pitch, dynamics, 0]);
        var release = Decode(_expression, (ulong)seeds.Release, [pitch, dynamics, 1]);
        Array.Fill(attack, attack[6], 0, 6);
        Array.Fill(release, release[^21], 80, 20);
        attack = Gaussian(attack, 3);
        release = Gaussian(release, 3);
        int size = Math.Min(100, n / 2);
        for (int i = 0; i < size; i++)
        {
            double x = (double)i / Math.Max(1, size - 1);
            take.Attack[i] = Sample(attack, 99 * x) * (1 - Smooth(x)) * p.Attack;
            take.Release[n - size + i] = Sample(release, 99 * x) * Smooth(x) * p.Release;
        }

        var drift = Normals((ulong)seeds.Drift, (int)Math.Ceiling(duration * 2) + 1);
        var (frequency, amplitude) = Motion(n, [pitch, dynamics, 0, .5f], (ulong)seeds.Vibrato);
        double cycles = 0, k = .35 * p.Asymmetry;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            double env = Smooth((t - Math.Min(p.Onset, duration * .25)) / Math.Max(.001, p.FadeIn))
                * Smooth(((n - 1.0) / Rate - t) / Math.Max(.001, p.FadeOut));
            double phase = Math.Tau * cycles / Rate + phaseOffset;
            double wave = (Math.Sin(phase) + k * Math.Cos(2 * phase)) / (1 + k);
            take.Vibrato[i] = wave * p.Depth * (1 + p.Humanization * (amplitude[i] - 1)) * env;
            take.Drift[i] = Sample(drift, 2 * t) * 8 * p.Drift * env;
            cycles += p.Speed * (1 + p.Humanization * frequency[i] / 5.5);
        }
        return take;
    }
}
