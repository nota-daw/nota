// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Midi;
using Nota.Application.Samples;
using Xunit;

namespace Nota.UnitTests.Midi;

public sealed class KeyChordsTests
{
    // What Nota Remote plays: the output of src/web/remote/src/lib/music.ts for every key from C3,
    // chords(key, 48) and then degreeNote(key, 48, d) for d = -1, 0, 6, 7, 15.
    private static readonly string[] Remote =
    [
        "0 major | I C 48,52,55 | ii Dm 50,53,57 | iii Em 52,55,59 | IV F 53,57,60 | V G 55,59,62 | vi Am 57,60,64 | vii° B° 59,62,65 | 47,48,59,60,74",
        "0 minor | i Cm 48,51,55 | ii° D° 50,53,56 | III D# 51,55,58 | iv Fm 53,56,60 | v Gm 55,58,62 | VI G# 56,60,63 | VII A# 58,62,65 | 46,48,58,60,74",
        "1 major | I Db 49,53,56 | ii Ebm 51,54,58 | iii Fm 53,56,60 | IV F# 54,58,61 | V Ab 56,60,63 | vi Bbm 58,61,65 | vii° C° 60,63,66 | 48,49,60,61,75",
        "1 minor | i C#m 49,52,56 | ii° D#° 51,54,57 | III E 52,56,59 | iv F#m 54,57,61 | v G#m 56,59,63 | VI A 57,61,64 | VII B 59,63,66 | 47,49,59,61,75",
        "2 major | I D 50,54,57 | ii Em 52,55,59 | iii F#m 54,57,61 | IV G 55,59,62 | V A 57,61,64 | vi Bm 59,62,66 | vii° Db° 61,64,67 | 49,50,61,62,76",
        "2 minor | i Dm 50,53,57 | ii° E° 52,55,58 | III F 53,57,60 | iv Gm 55,58,62 | v Am 57,60,64 | VI A# 58,62,65 | VII C 60,64,67 | 48,50,60,62,76",
        "3 major | I Eb 51,55,58 | ii Fm 53,56,60 | iii Gm 55,58,62 | IV Ab 56,60,63 | V Bb 58,62,65 | vi Cm 60,63,67 | vii° D° 62,65,68 | 50,51,62,63,77",
        "3 minor | i D#m 51,54,58 | ii° F° 53,56,59 | III F# 54,58,61 | iv G#m 56,59,63 | v A#m 58,61,65 | VI B 59,63,66 | VII C# 61,65,68 | 49,51,61,63,77",
        "4 major | I E 52,56,59 | ii F#m 54,57,61 | iii Abm 56,59,63 | IV A 57,61,64 | V B 59,63,66 | vi Dbm 61,64,68 | vii° Eb° 63,66,69 | 51,52,63,64,78",
        "4 minor | i Em 52,55,59 | ii° F#° 54,57,60 | III G 55,59,62 | iv Am 57,60,64 | v Bm 59,62,66 | VI C 60,64,67 | VII D 62,66,69 | 50,52,62,64,78",
        "5 major | I F 53,57,60 | ii Gm 55,58,62 | iii Am 57,60,64 | IV Bb 58,62,65 | V C 60,64,67 | vi Dm 62,65,69 | vii° E° 64,67,70 | 52,53,64,65,79",
        "5 minor | i Fm 53,56,60 | ii° G° 55,58,61 | III G# 56,60,63 | iv A#m 58,61,65 | v Cm 60,63,67 | VI C# 61,65,68 | VII D# 63,67,70 | 51,53,63,65,79",
        "6 major | I F# 54,58,61 | ii Abm 56,59,63 | iii Bbm 58,61,65 | IV B 59,63,66 | V Db 61,65,68 | vi Ebm 63,66,70 | vii° F° 65,68,71 | 53,54,65,66,80",
        "6 minor | i F#m 54,57,61 | ii° G#° 56,59,62 | III A 57,61,64 | iv Bm 59,62,66 | v C#m 61,64,68 | VI D 62,66,69 | VII E 64,68,71 | 52,54,64,66,80",
        "7 major | I G 55,59,62 | ii Am 57,60,64 | iii Bm 59,62,66 | IV C 60,64,67 | V D 62,66,69 | vi Em 64,67,71 | vii° F#° 66,69,72 | 54,55,66,67,81",
        "7 minor | i Gm 55,58,62 | ii° A° 57,60,63 | III A# 58,62,65 | iv Cm 60,63,67 | v Dm 62,65,69 | VI D# 63,67,70 | VII F 65,69,72 | 53,55,65,67,81",
        "8 major | I Ab 56,60,63 | ii Bbm 58,61,65 | iii Cm 60,63,67 | IV Db 61,65,68 | V Eb 63,67,70 | vi Fm 65,68,72 | vii° G° 67,70,73 | 55,56,67,68,82",
        "8 minor | i G#m 56,59,63 | ii° A#° 58,61,64 | III B 59,63,66 | iv C#m 61,64,68 | v D#m 63,66,70 | VI E 64,68,71 | VII F# 66,70,73 | 54,56,66,68,82",
        "9 major | I A 57,61,64 | ii Bm 59,62,66 | iii Dbm 61,64,68 | IV D 62,66,69 | V E 64,68,71 | vi F#m 66,69,73 | vii° Ab° 68,71,74 | 56,57,68,69,83",
        "9 minor | i Am 57,60,64 | ii° B° 59,62,65 | III C 60,64,67 | iv Dm 62,65,69 | v Em 64,67,71 | VI F 65,69,72 | VII G 67,71,74 | 55,57,67,69,83",
        "10 major | I Bb 58,62,65 | ii Cm 60,63,67 | iii Dm 62,65,69 | IV Eb 63,67,70 | V F 65,69,72 | vi Gm 67,70,74 | vii° A° 69,72,75 | 57,58,69,70,84",
        "10 minor | i A#m 58,61,65 | ii° C° 60,63,66 | III C# 61,65,68 | iv D#m 63,66,70 | v Fm 65,68,72 | VI F# 66,70,73 | VII G# 68,72,75 | 56,58,68,70,84",
        "11 major | I B 59,63,66 | ii Dbm 61,64,68 | iii Ebm 63,66,70 | IV E 64,68,71 | V F# 66,70,73 | vi Abm 68,71,75 | vii° Bb° 70,73,76 | 58,59,70,71,85",
        "11 minor | i Bm 59,62,66 | ii° C#° 61,64,67 | III D 62,66,69 | iv Em 64,67,71 | v F#m 66,69,73 | VI G 67,71,74 | VII A 69,73,76 | 57,59,69,71,85",
    ];

    [Fact]
    public void EveryKeyPlaysAsOnThePhone()
    {
        Assert.Equal(24, Remote.Length);
        foreach (string row in Remote)
        {
            string[] name = row.Split(' ', 3);
            var key = new MusicalKey(int.Parse(name[0]), name[1] == "minor" ? KeyMode.Minor : KeyMode.Major);
            string chords = string.Join(" | ", KeyChords.For(key, 48).Select(c => $"{c.Roman} {c.Name} {string.Join(',', c.Pitches)}"));
            string degrees = string.Join(',', new[] { -1, 0, 6, 7, 15 }.Select(d => KeyChords.DegreePitch(key, 48, d)));
            Assert.Equal(row, $"{name[0]} {name[1]} | {chords} | {degrees}");
        }
    }

    [Fact]
    public void WithoutAKeyItPlaysInCMajor()
    {
        var c = new MusicalKey(0, KeyMode.Major);
        Assert.Equal(c, KeyChords.PlayedKey(null));
        Assert.Equal(c, KeyChords.PlayedKey(new(5, KeyMode.Note)));   // a pitch, not a scale
        Assert.Equal(new(9, KeyMode.Minor), KeyChords.PlayedKey(new(9, KeyMode.Minor)));
    }
}
