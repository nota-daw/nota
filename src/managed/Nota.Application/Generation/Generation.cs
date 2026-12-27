// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Nota.Application.Samples;

namespace Nota.Application.Generation;

[JsonConverter(typeof(JsonStringEnumConverter<GenerationKind>))]
public enum GenerationKind { Loop, Melody, Vocal }

/// <summary>What to make (specs/152). Length is counted in beats, so a selection that isn't whole
/// bars can be filled; <see cref="StepsPerBar"/> is the bar in 16ths (16 for 4/4, 12 for 3/4 and 6/8).</summary>
public sealed record GenerationRequest(GenerationKind Kind, string Description, double LengthBeats, double Bpm)
{
    public int StepsPerBar { get; init; } = 16;
    /// <summary>The time signature as the models take it ("4", "3", "6").</summary>
    public string Metre { get; init; } = "4";

    /// <summary>The models know 2, 3, 4 and 6 beats in a bar; any other signature is asked for as 4.</summary>
    public static string MetreOf(int numerator, int denominator)
        => denominator == 8 && numerator % 3 == 0 ? "6" : numerator is 2 or 3 or 6 ? numerator.ToString(System.Globalization.CultureInfo.InvariantCulture) : "4";

    /// <summary>Null leaves the key to the model, and nothing is transposed.</summary>
    public MusicalKey? Key { get; init; }
    public string Lyrics { get; init; } = "";
    /// <summary>ISO code of the language sung; empty lets the model decide.</summary>
    public string Language { get; init; } = "";
    public bool VoiceOnly { get; init; }
    public int Variations { get; init; } = 1;
    public int Seed { get; init; }

    public double BeatsPerBar => StepsPerBar / 4.0;

    /// <summary>Another order of magnitude than people write music in would only confuse the
    /// models, so the tempo asked for is folded into the range they know.</summary>
    public double AskedBpm
    {
        get
        {
            double b = Bpm;
            while (b < 60) b *= 2;
            while (b > 200) b /= 2;
            return b;
        }
    }

    /// <summary>Seconds of music to ask for: four bars more than needed, and 12 s at least, so
    /// there is something to choose the cut from.</summary>
    public double AskedSeconds => Math.Round(Math.Max(12, (LengthBeats + 4 * BeatsPerBar) * 60 / Bpm), 2);

    /// <summary>The description as the models get it. In the trial these words around it gave
    /// drums alone, or one instrument alone, far more often than the bare description.</summary>
    public string Caption
    {
        get
        {
            var text = Description.Trim().TrimEnd('.', ',');
            return Kind switch
            {
                GenerationKind.Loop => text + ", drum loop, solo drums and percussion, no bass, no melody, instrumental",
                GenerationKind.Melody => text + ", solo instrument, no drums, instrumental",
                _ => text,
            };
        }
    }
}

/// <summary>One generated file: how it was asked for, and what Nota heard and changed. Saved as
/// JSON beside the audio, which stays an ordinary sample without it.</summary>
public sealed record GeneratedAudio
{
    [JsonIgnore] public string Path { get; init; } = "";
    public required GenerationKind Kind { get; init; }
    public required string Description { get; init; }
    public string Lyrics { get; init; } = "";
    public string Language { get; init; } = "";
    public bool VoiceOnly { get; init; }
    /// <summary>The model's id and the name it is shown by.</summary>
    public required string Model { get; init; }
    public required string ModelName { get; init; }
    public int Seed { get; init; }
    /// <summary>The project tempo it was made for, the tempo heard without that hint, and the
    /// tempo it was cut at.</summary>
    public double Bpm { get; init; }
    public double HeardBpm { get; init; }
    public double FittedBpm { get; init; }
    public double LengthBeats { get; init; }
    public double BeatsPerBar { get; init; } = 4;
    /// <summary>False when no beat was found: cut from the first sound at the tempo asked for.</summary>
    public bool Aligned { get; init; }
    /// <summary>The key asked for ("A minor"), or empty.</summary>
    public string Key { get; init; } = "";
    /// <summary>How much of the sound lies on notes of that key after the shift, 0..1.</summary>
    public double NotesFit { get; init; }
    public int Semitones { get; init; }
    public DateTimeOffset Made { get; init; }

    [JsonIgnore] public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
    [JsonIgnore] public bool FitsKey => NotesFit >= KeyFit.Fits;

    // The file may have been edited or be another program's: a clip is shaped by these numbers.
    private bool CanShape => Enum.IsDefined(Kind) && LengthBeats > 0 && BeatsPerBar > 0 && LengthBeats / BeatsPerBar <= 4096
        && Semitones is >= -48 and <= 48;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string SidecarOf(string audio) => audio + ".json";

    public void SaveSidecar() => File.WriteAllText(SidecarOf(Path), JsonSerializer.Serialize(this, Json));

    /// <summary>What is known about a generated file, or null for any other sample.</summary>
    public static GeneratedAudio? Load(string audio)
    {
        try
        {
            var file = SidecarOf(audio);
            return File.Exists(file) && File.Exists(audio)
                && JsonSerializer.Deserialize<GeneratedAudio>(File.ReadAllText(file), Json) is { } known && known.CanShape ? known with { Path = audio } : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}

/// <summary>Whether notes fit a key, and the shift that makes them (research R5). It goes by the
/// notes, never by the name of a detected key: relatives and keys a fifth away share most notes.</summary>
public static class KeyFit
{
    /// <summary>From here on the notes count as fitting.</summary>
    public const double Fits = 0.80;
    /// <summary>A shift has to gain this much to be worth moving someone's music.</summary>
    public const double Gain = 0.10;

    private static readonly int[] Major = [0, 2, 4, 5, 7, 9, 11], Minor = [0, 2, 3, 5, 7, 8, 10];

    /// <summary>The share (0..1) of <paramref name="chroma"/>, C first, on the key's scale after
    /// moving the sound by <paramref name="shift"/> semitones.</summary>
    public static double Share(IReadOnlyList<double> chroma, MusicalKey key, int shift = 0)
    {
        double on = 0, all = 0;
        var scale = key.Mode == KeyMode.Minor ? Minor : Major;
        for (int i = 0; i < 12; i++)
        {
            all += chroma[i];
            if (Array.IndexOf(scale, (((i + shift - key.Tonic) % 12) + 12) % 12) >= 0) on += chroma[i];
        }
        return all > 0 ? on / all : 0;
    }

    public static (int Semitones, double Fit) Choose(IReadOnlyList<double> chroma, MusicalKey key)
    {
        double now = Share(chroma, key);
        if (now >= Fits) return (0, now);
        var moves = Enumerable.Range(-6, 12).Select(s => (Shift: s, Fit: Share(chroma, key, s))).ToArray();
        double top = moves.Max(m => m.Fit);
        if (top < Fits || top - now < Gain) return (0, now);
        var pick = moves.Where(m => m.Fit >= top - 0.02).OrderBy(m => Math.Abs(m.Shift)).First();
        return (pick.Shift, pick.Fit);
    }
}
