// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application.Midi;

// One four-beat pass of MidiRandom. The device and the offline tool use the same
// 480 PPQ keys, draw order and reflection at the Walk boundaries.
public sealed class RandomRoll
{
    private readonly uint _roll;
    private readonly int _distribution;
    private readonly float[] _walk = new float[4];
    private readonly float[] _bar = new float[4];

    public RandomRoll(int seed, int barKey, int distribution)
    {
        _roll = RollKey((uint)seed, (uint)barKey);
        _distribution = distribution;
        uint state = Hash(_roll, 0xB0B5EEDu);
        for (int i = 0; i < 4; i++)
        {
            float start = 0;
            _bar[i] = Draw(distribution, ref state, ref start);
        }
    }

    public readonly record struct Result(bool Hit, bool Drop, int Pitch, float Velocity, double Milliseconds);

    public Result Next(int pitch, double beat, float velocity, bool perBar, float chance, float drop,
        int range, float velocityRange, float milliseconds, float octaves)
    {
        uint key = Hash(_roll, (uint)LRound(beat * 480) * 128u + (uint)pitch);
        uint gates = Hash(key, 0xA5A5A5A5u);
        bool hit = U01(ref gates) < chance;
        bool dropped = U01(ref gates) < drop;
        // Even silent notes advance the walk.
        uint state = Hash(key, 0x3c6ef35fu);
        Span<float> d = stackalloc float[4];
        for (int i = 0; i < 4; i++)
            d[i] = perBar ? _bar[i] : Draw(_distribution, ref state, ref _walk[i]);
        if (!hit || dropped) return new(hit, dropped, pitch, velocity, 0);
        int varied = pitch + LRound(d[0] * range) + 12 * LRound(d[3] * octaves);
        return new(true, false, Math.Clamp(varied, 0, 127),
            Math.Clamp(velocity + d[1] * velocityRange / 127f, 1f / 127f, 1f), d[2] * milliseconds);
    }

    private static uint Hash(uint a, uint b)
    {
        unchecked
        {
            uint h = a * 2654435761u + b * 40503u + 0x9e3779b9u;
            h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12; return h;
        }
    }
    private static float U01(ref uint s) { unchecked { s = s * 1664525u + 1013904223u; } return (s >> 8) / 16777216.0f; }
    private static float Draw(int dist, ref uint s, ref float walk)
    {
        if (dist == 1) return U01(ref s) * 2f - 1f;
        if (dist == 2)
        {
            walk += (U01(ref s) * 2f - 1f) * 0.45f;
            if (walk > 1f) walk = 2f - walk;
            if (walk < -1f) walk = -2f - walk;
            return walk;
        }
        float a = Math.Max(U01(ref s), 1e-9f), b = U01(ref s);
        float g = MathF.Sqrt(-2f * MathF.Log(a)) * MathF.Cos(6.2831853f * b);
        return Math.Clamp(g / 2.6f, -1f, 1f);
    }
    private static uint RollKey(uint seed, uint barKey) { unchecked { return Hash(seed * 7919u + 17u, barKey * 104729u + 3u); } }
    private static int LRound(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);

    /// <summary>Normalised 17-bin histogram of 1500 draws (seeded by the seed) for a distribution.</summary>
    public static double[] Histogram(int dist, int seed)
    {
        const int bins = 17;
        var h = new double[bins];
        uint s; unchecked { s = Hash((uint)seed * 31u + 5u, 0x51EDu); }
        float w = 0;
        for (int i = 0; i < 1500; i++)
        {
            float v = Draw(dist, ref s, ref w);
            h[Math.Min(bins - 1, (int)Math.Floor((v + 1) / 2 * bins))]++;
        }
        double mx = 1; foreach (var b in h) mx = Math.Max(mx, b);
        for (int i = 0; i < bins; i++) h[i] /= mx;
        return h;
    }
}
