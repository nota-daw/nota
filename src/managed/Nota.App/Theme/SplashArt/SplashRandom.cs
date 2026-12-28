// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The splash art's random stream, seeded by a string: the same on every machine and run, and
// identical to the agreed mockup's (specs/150-splash-line-art/mockup.html).

namespace Nota.App;

/// <summary>mulberry32 — tiny and well mixed.</summary>
internal sealed class SplashRandom(uint seed)
{
    private uint _a = seed;

    public SplashRandom(string seed) : this(Hash(seed)) { }

    /// <summary>FNV-1a over UTF-16 code units plus a finaliser — not string.GetHashCode, which
    /// is randomised per process.</summary>
    public static uint Hash(string s)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (var c in s) { h ^= c; h *= 16777619; }
            h ^= h >> 15; h *= 2246822507; h ^= h >> 13;
            return h;
        }
    }

    public double Next()
    {
        unchecked
        {
            _a += 0x6D2B79F5;
            uint t = (_a ^ (_a >> 15)) * (1 | _a);
            t = (t + ((t ^ (t >> 7)) * (61 | t))) ^ t;
            return (t ^ (t >> 14)) / 4294967296.0;
        }
    }

    public double Range(double from, double to) => from + Next() * (to - from);
    public bool Flip() => Next() < 0.5;
    public int Sign() => Flip() ? -1 : 1;
    public T Pick<T>(params T[] a) => a[(int)(Next() * a.Length)];
}
