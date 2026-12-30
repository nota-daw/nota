// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Generation;

namespace Nota.Infrastructure.Generation;

/// <summary>Copies of results for the panel's play button (specs/152 research R6), stretched by
/// overlapping slices of the sound where they match best (WSOLA). The clip itself is stretched by
/// the engine; this only has to be close enough to choose by. Kept until Nota quits.</summary>
public sealed class AuditionCopies : IAuditionCopies, IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "nota-audition-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<(string, double, int), string> _made = [];

    public async Task<string> CopyAsync(GeneratedAudio audio, double bpm, CancellationToken ct = default)
    {
        if (audio.Semitones == 0 && Math.Abs(audio.FittedBpm / bpm - 1) < 0.0005) return audio.Path;
        var key = (audio.Path, Math.Round(bpm, 2), audio.Semitones);
        lock (_made) if (_made.TryGetValue(key, out var known)) return known;
        string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".wav");
        await Task.Run(() =>
        {
            if (AudioData.FromWav(File.ReadAllBytes(audio.Path)) is not { } a) throw new InvalidDataException(audio.Path);
            Directory.CreateDirectory(_folder);
            Render(a, audio.LengthBeats * 60 / bpm, audio.Semitones, ct).Save(path);
        }, ct).ConfigureAwait(false);
        lock (_made) _made[key] = path;
        return path;
    }

    /// <summary>The audio at exactly <paramref name="seconds"/>, moved by <paramref name="semitones"/>.</summary>
    internal static AudioData Render(AudioData a, double seconds, int semitones, CancellationToken ct = default)
    {
        double pitch = Math.Pow(2, semitones / 12.0);
        var x = semitones == 0 ? a.Channels : Array.ConvertAll(a.Channels, c => Resampler.Convert(c, a.Rate * pitch, a.Rate, ct));
        return new AudioData(a.Rate, Stretch(x, a.Rate, (int)Math.Round(seconds * a.Rate), ct));
    }

    private static float[][] Stretch(float[][] x, int rate, int length, CancellationToken ct)
    {
        int size = (int)(0.04 * rate) & ~1, hop = size / 2, seek = (int)(0.008 * rate), have = x[0].Length;
        var o = Array.ConvertAll(x, _ => new float[length]);
        double step = have / (double)length;
        int last = 0;
        for (int at = 0; at < length; at += hop)
        {
            ct.ThrowIfCancellationRequested();
            int want = (int)(at * step), best = want;
            if (at > 0)
            {
                // The slice that carries on from the last one most smoothly.
                double top = double.MinValue;
                for (int s = Math.Max(0, want - seek); s <= Math.Min(have - hop, want + seek); s += 2)
                {
                    double same = 0, power = 1e-9;
                    for (int i = 0; i < hop; i += 4)
                    {
                        int p = last + hop + i;
                        if (p >= have) break;
                        same += x[0][p] * x[0][s + i];
                        power += x[0][s + i] * x[0][s + i];
                    }
                    same /= Math.Sqrt(power);
                    if (same > top) (top, best) = (same, s);
                }
            }
            for (int c = 0; c < x.Length; c++)
                for (int i = 0; i < size && at + i < length; i++)
                {
                    float v = best + i < have ? x[c][best + i] : 0;
                    float w = i < hop ? at == 0 ? 1 : (i + 0.5f) / hop : 1 - (i - hop + 0.5f) / hop;
                    o[c][at + i] += v * w;
                }
            last = best;
        }
        return o;
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
