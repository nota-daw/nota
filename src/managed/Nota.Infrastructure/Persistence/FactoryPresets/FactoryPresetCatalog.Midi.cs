// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // MIDI effects. The Chord, Scale, Length, Velocity and Random helpers take musical units.
    private void MoreMidi()
    {
        MoreArps();
        Section("Extended & Jazz");
        Chord("Dub Techno m9",       new[] { 3, 7, 10, 2 }, strum: 6, vel: new[] { -10, -6, -14, -22 });
        Chord("Deep House m11",      new[] { 3, 10, 5, -12 }, spread: 34, vel: new[] { -8, -10, -16, -4 });
        Chord("Lydian Maj7♯11",      new[] { 4, 7, 11, 6 }, spread: 67, vel: new[] { 0, -6, -8, -14 });
        Chord("Neo-Soul 6/9",        new[] { 4, 9, 2, 7 }, strum: 18, vel: new[] { -6, -10, -12, -8 });
        Chord("Altered Seventh",     new[] { 4, 10, 3, 8 }, spread: 40);
        Chord("So What Voicing",     new[] { 5, 10, -7, -2 }, keepRoot: true);
        Chord("Upper Structure",     new[] { 4, 10, 2, 6, 9 }, spread: 50, vel: new[] { -4, -4, -14, -14, -14 });
        Section("Voicings & Strums");
        Chord("Rave Stab Minor",     new[] { 3, 7, 12, -12 });
        Chord("Hoover Fifths",       new[] { 7, 12, -12, -5 });
        Chord("Trance Supersaw Spread", new[] { 7, 12, 3, -12 }, spread: 67);
        Chord("Future Bass Bloom",   new[] { 4, 7, 11, 2, 12 }, strum: 40, spread: 34, vel: new[] { -4, -4, -8, -8, -16 });
        Chord("Koto Flick",          new[] { 5, 7, 12 }, strum: 12, vel: new[] { -20, -12, -4 });
        Chord("Gentle Avalanche",    new[] { 12, 7, 4, 2, -5, -12 }, strum: 100, vel: new[] { -30, -24, -18, -12, -8, -4 });
        Chord("Ghost Harmonics",     new[] { 12, 7 }, spread: 67, vel: new[] { -45, -55 });
        Section("Diatonic");
        Chord("Diatonic Sus Am",     new[] { 5, 7 }, fold: true, key: 9, minor: true);
        Chord("Diatonic 11ths Fm",   new[] { 3, 7, 10, 5 }, fold: true, key: 5, minor: true, spread: 34, strum: 8);
        Chord("Diatonic Sixths C",   new[] { 4, 9 }, fold: true, spread: 34);
        Section("Octaves & Layers");
        Chord("Three Octave Stack",  new[] { 12, -12, 0 }, vel: new[] { -18, -6, 0 });
        Chord("Octave Flam",         new[] { 12 }, strum: 45, vel: new[] { -25 });

        Section("Exotic");
        Scl("F Hungarian Minor",     root: 5, degrees: new[] { 0, 2, 3, 6, 7, 8, 11 });
        Scl("C# Neapolitan Minor",   root: 1, degrees: new[] { 0, 1, 3, 5, 7, 8, 11 });
        Scl("D Kumoi",               root: 2, degrees: new[] { 0, 2, 3, 7, 9 });
        Scl("G Pelog",               root: 7, degrees: new[] { 0, 1, 3, 7, 8 }, fold: 1);
        Scl("A Persian",             root: 9, degrees: new[] { 0, 1, 4, 5, 6, 8, 11 });
        Scl("E Lydian Dominant",     root: 4, degrees: new[] { 0, 2, 4, 6, 7, 9, 10 });
        Scl("C Augmented",           root: 0, degrees: new[] { 0, 3, 4, 7, 8, 11 });
        Scl("B Super Locrian",       root: 11, degrees: new[] { 0, 1, 3, 4, 6, 8, 10 });
        Scl("C Enigmatic",           root: 0, degrees: new[] { 0, 1, 4, 6, 8, 10, 11 });
        Section("Modes");
        Scl("F# Phrygian Drill",     root: 6, scale: 4, fold: 1);
        Scl("G Dorian House",        root: 7, scale: 3);
        Scl("C Lydian Ambient",      root: 0, scale: 5, fold: 2);
        Section("Pentatonic & Blues");
        Scl("F Minor Penta Trap",    root: 5, scale: 8);
        Scl("Egyptian Penta D",      root: 2, degrees: new[] { 0, 2, 5, 7, 10 });
        Section("Chord Tones");
        Scl("C Minor 9 Tones",       root: 0, degrees: new[] { 0, 2, 3, 7, 10 });
        Scl("F Maj7 Tones",          root: 5, degrees: new[] { 0, 4, 7, 11 });
        Scl("Sus Only G",            root: 7, degrees: new[] { 0, 5, 7 });
        Section("Ranges & Tools");
        Scl("Bass Root & Fifth Fm",  root: 5, degrees: new[] { 0, 7, 10 }, fold: 1, lo: 24, hi: 55);
        Scl("Up An Octave, Penta Minor", root: 0, scale: 8, transpose: 12);
        Scl("Tritone Up, Whole Tone", root: 0, degrees: new[] { 0, 2, 4, 6, 8, 10 }, transpose: 6);

        Section("Styles");
        Len("Acid Slide Overlap",    mode: 2, pct: 125, vel: 0.6f);
        Len("Garage Stab",           mode: 1, ms: 90, vel: 0.3f, rnd: 0.08f);
        Len("Techno Tick",           mode: 1, ms: 22);
        Len("Trance Pluck Tail",     mode: 0, div: 1, vel: 0.4f, key: 0.3f);
        Len("808 Hold To Next",      mode: 0, div: 4, legato: true, clip: true);
        Len("Dub Chord Chop",        mode: 0, div: 2, vel: -0.4f, clip: true);
        Len("Minimal Blip Drift",    mode: 1, ms: 55, rnd: 0.35f);
        Section("Expressive");
        Len("Hard Is Short",         mode: 2, pct: 110, vel: -0.9f);
        Len("Harp Decay",            mode: 1, ms: 900, key: 0.8f, vel: 0.3f);
        Len("Nervous Fingers",       mode: 2, pct: 60, rnd: 0.5f);
        Section("Gate");
        Len("Three-Quarter Gate",    mode: 2, pct: 75);
        Len("Ten Percent",           mode: 2, pct: 10);
        Section("On Release");
        Len("Call And Response",     mode: 0, div: 2, trig: 1, vel: 0.3f);
        Len("Lift-Off Drone",        mode: 0, div: 5, trig: 1, clip: true);
        Section("Fixed Time");
        Len("Two Seconds",           mode: 1, ms: 2000);
        Len("Tape Splice 180ms",     mode: 1, ms: 180, rnd: 0.05f);

        Section("Humanize");
        Vel("Late Night Drummer",    drive: 0.8f, lo: 20, hi: 105, rnd: 14);
        Vel("Shaker Hand",           mode: 1, drive: 0.6f, lo: 45, hi: 95, rnd: 18, dir: 2);
        Section("Touch Curves");
        Vel("Pad Controller Boost",  drive: 2.6f, lo: 35);
        Vel("Pianissimo World",      drive: 0.45f, hi: 80);
        Vel("Synth Action To Piano", drive: 0.7f, lo: 8, hi: 120, rnd: 3);
        Vel("All Or Nothing",        mode: 1, drive: 4);
        Section("Compress & Expand");
        Vel("Trap Hat Range",        mode: 1, drive: 0.8f, lo: 35, hi: 100, rnd: 10);
        Vel("House Chord Level",     mode: 1, drive: 0.35f, lo: 80, hi: 105);
        Vel("Break Exaggerator",     mode: 1, drive: 3.2f, lo: 5);
        Vel("Whisper Compand",       mode: 1, drive: 1.4f, lo: 5, hi: 55);
        Section("Fixed");
        Vel("Squelch Flat 80",          mode: 2, value: 80);
        Vel("Minimal 72 ±3",         mode: 2, value: 72, rnd: 3);
        Vel("909 Hats Loose",        mode: 2, value: 88, rnd: 24, dir: 2);
        Section("Ranges & Layers");
        Vel("Middle Layer",          lo: 61, hi: 89);
        Vel("Behind The Curtain",    drive: 0.5f, lo: 5, hi: 48, rnd: 4);
        Vel("Texture Below 40",      drive: 0.7f, lo: 3, hi: 40, rnd: 5);

        Section("Drums & Groove");
        Rnd("Broken Beat Hands",     chance: 0.7f, vel: 0.45f, time: 0.35f, skip: 0.08f, dist: 1);
        Rnd("Dusty MPC",             chance: 1,    vel: 0.15f, time: 0.28f);
        Rnd("One Hit In Three",      chance: 1,    skip: 0.67f);
        Rnd("Bar Mute Gamble",       chance: 0.5f, skip: 0.6f, rate: 1, dist: 1);
        Section("Melodic");
        Rnd("Melodic Techno Turn",   chance: 0.2f, note: 7, scale: true, dist: 1);
        Rnd("Acid Mutation",         chance: 0.35f, note: 5, oct: 0.5f, vel: 0.5f, scale: true, dist: 1);
        Rnd("Bell Garden",           chance: 0.9f, note: 9, oct: 0.5f, vel: 0.5f, skip: 0.35f, scale: true, dist: 1);
        Rnd("Slow Weather",          chance: 1,    note: 2, vel: 0.3f, rate: 1, dist: 2, scale: true);
        Section("Octaves & Bass");
        Rnd("Bassline Octave Kick",  chance: 0.15f, oct: 0.5f, dist: 1);
        Rnd("Garage Sub Hop",        chance: 0.25f, note: 5, oct: 0.5f, vel: 0.25f, scale: true, dist: 1);
        Section("Chaos");
        Rnd("Modular On Fire",       chance: 0.9f, note: 7, oct: 1, vel: 0.7f, skip: 0.25f, dist: 2);
        Section("Frozen (Locked Seed)");
        Rnd("Frozen Acid",           chance: 0.7f, note: 7, oct: 0.5f, vel: 0.6f, skip: 0.12f, scale: true, dist: 1, seed: 303);
        Rnd("Frozen Break",          chance: 1,    vel: 0.6f, time: 0.12f, skip: 0.3f, dist: 1, seed: 174);
        Rnd("Frozen Constellation",  chance: 0.9f, note: 12, oct: 0.5f, skip: 0.45f, scale: true, dist: 1, seed: 88);
        Rnd("Frozen Shuffle",        chance: 0.8f, vel: 0.25f, time: 0.4f, seed: 133);
        Rnd("Frozen Bass Hook",      chance: 0.45f, note: 7, skip: 0.1f, scale: true, dist: 1, seed: 21);
    }

    private void MoreArps()
    {
        Section("Grooves");
        Arp("Garage 2-Step Pluck",  new() { ["Rate"] = 5, ["Order"] = 4, ["Octaves"] = 1, ["Gate"] = 0.4f, ["Swing"] = 0.45f }, steps: "x..x.x..x..x..x.",
                                    vel: new[] { 1f, .6f, .6f, .75f, .6f, .9f, .6f, .6f, .85f, .6f, .6f, .7f, .6f, .6f, 1f, .6f });
        Arp("Dembow Chords",        new() { ["Rate"] = 5, ["Order"] = 5, ["Gate"] = 0.45f, ["Loop"] = 8 }, steps: "x..x..x.");
        Arp("Rolling Bass 16ths",   new() { ["Rate"] = 5, ["Order"] = 0, ["Octaves"] = 1, ["Gate"] = 0.55f, ["Loop"] = 4 }, steps: ".xxx",
                                    vel: new[] { .5f, .75f, .85f, 1f });
        Arp("Seven Against Four",   new() { ["Rate"] = 5, ["Order"] = 2, ["Octaves"] = 2, ["Gate"] = 0.6f, ["Loop"] = 7 },
                                    vel: new[] { 1f, .5f, .7f, .5f, .85f, .5f, .6f });
        Arp("Amapiano Shuffle",     new() { ["Rate"] = 5, ["Order"] = 8, ["Octaves"] = 1, ["Gate"] = 0.5f, ["Swing"] = 0.35f }, steps: "x.xx..x.x..xx.x.");
        Section("Ratchets & Rolls");
        Arp("Berlin Ratchet",       new() { ["Rate"] = 5, ["Order"] = 1, ["Octaves"] = 2, ["Gate"] = 0.5f, ["Loop"] = 12 },
                                    rat: new[] { 1, 1, 3, 1, 1, 2, 1, 1, 1, 4, 1, 2 });
        Arp("Hyperpop Spray",       new() { ["Rate"] = 5, ["Order"] = 6, ["Octaves"] = 3, ["Gate"] = 0.4f },
                                    rat: new[] { 1, 4, 1, 2, 6, 1, 2, 1, 8, 1, 1, 3, 1, 2, 4, 6 });
        Arp("Machine Gun Bar",      new() { ["Rate"] = 3, ["Order"] = 0, ["Octaves"] = 1, ["Gate"] = 0.6f, ["Loop"] = 8 },
                                    rat: new[] { 1, 2, 1, 2, 1, 4, 6, 8 });
        Section("Melodic");
        Arp("Uplifting 3-3-2",      new() { ["Rate"] = 5, ["Order"] = 0, ["Octaves"] = 2, ["Gate"] = 0.75f, ["Loop"] = 8 },
                                    vel: new[] { 1f, .55f, .55f, 1f, .55f, .55f, 1f, .55f }, trn: new[] { 0, 0, 0, 12, 0, 0, 7, 0 });
        Arp("Minor Chip Run",       new() { ["Rate"] = 7, ["Order"] = 0, ["Octaves"] = 1, ["Gate"] = 0.95f, ["Loop"] = 3 }, trn: new[] { 0, 3, 7 });
        Arp("Berlin School Walk",   new() { ["Rate"] = 5, ["Order"] = 0, ["Octaves"] = 1, ["Gate"] = 0.5f, ["Loop"] = 8 }, trn: new[] { 0, 0, 12, 0, 7, 0, 10, 12 });
        Arp("Fourths Ladder",       new() { ["Rate"] = 4, ["Order"] = 0, ["Octaves"] = 1, ["Gate"] = 0.7f, ["Loop"] = 6 }, trn: new[] { 0, 5, 10, 15, 10, 5 });
        Arp("Detective Bassline",   new() { ["Rate"] = 3, ["Order"] = 4, ["Octaves"] = 1, ["Gate"] = 0.6f, ["Loop"] = 8, ["Swing"] = 0.3f }, trn: new[] { 0, 0, 3, 5, 6, 5, 3, 0 });
        Section("Ambient & Generative");
        Arp("Raindrop Chance",      new() { ["Rate"] = 4, ["Order"] = 6, ["Octaves"] = 4, ["Gate"] = 1.4f },
                                    chn: new[] { .5f, .2f, .35f, .15f, .6f, .2f, .3f, .1f, .45f, .25f, .3f, .2f, .5f, .15f, .4f, .1f });
        Arp("Phase Drifter",        new() { ["Sync"] = 0, ["FreeRate"] = 4.7f, ["Order"] = 2, ["Octaves"] = 2, ["Gate"] = 1.1f, ["Loop"] = 5 });
        Arp("Slow Tide Harp",       new() { ["Rate"] = 2, ["Order"] = 7, ["Octaves"] = 3, ["Gate"] = 2f, ["Hold"] = 1 });
    }
}
