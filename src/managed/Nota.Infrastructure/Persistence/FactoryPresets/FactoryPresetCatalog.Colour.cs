// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Saturation, amps, filters and lo-fi.
    private void MoreColour()
    {
        Section("Drive");
        Forge("Phonk Cowbell Fry",  FgG(18, outDb: -5, os: 1), FgS(1, FDiode, 72, tone: 3), FgS(2, FDigital, 40));
        Forge("Hard Techno Kick",   FgG(21, outDb: -7, os: 2), FgS(1, FTube, 80, bias: 10, tone: -2), FgS(2, FDigital, 65), FgS(3, FTape, 35, tone: -3));
        Forge("Acid Line Overdrive", FgG(16.5f, outDb: -4, os: 1), FgS(1, FDiode, 60, fb: 15, tone: 2), FgS(2, FTube, 45, bias: -20));
        Section("Destroy");
        Forge("Gabber Furnace",     FgG(27, outDb: -10, os: 2), FgS(1, FFuzz, 90, tone: -2), FgS(2, FDigital, 80), FgS(3, FFold, 25));
        Forge("Neuro Fold",         FgG(15, outDb: -5, lfo: 45, div: 4, os: 2), FgS(1, FFold, 70, bias: 35), FgS(2, FTape, 50, tone: -1), FgS(3, FDiode, 30));
        Forge("Circuit Bent Toy",   FgG(18, outDb: -6), FgS(1, FFold, 80, fb: 55, bias: -45), FgS(2, FDigital, 55, tone: 5));
        Section("Parallel");
        Forge("Sub Harmonics",      FgG(12, routing: 1, wet: 40), FgS(1, FTube, 65, bias: 40, tone: -6), FgS(2, FFold, 20, outDb: -4, tone: -4));
        Forge("Break Dirt Lane",    FgG(18, routing: 1, wet: 35, os: 1), FgS(1, FFuzz, 75, tone: 2), FgS(2, FDigital, 55, tone: 4), FgS(3, FTape, 60, tone: -5));
        Section("Mastering");
        Forge("Clean Low Dirty Top", FgG(10.5f, routing: 3, os: 2), FgS(2, FTape, 30), FgS(3, FDiode, 45, tone: -1, width: 130));
        Forge("Mono Low Tape",      FgG(6, routing: 3, os: 2), FgS(1, FTape, 55, width: 0), FgS(2, FTape, 25), FgS(3, FTape, 20, width: 115));
        Section("Motion");
        Forge("Talking Fuzz",       FgG(15, env: 85, outDb: -4, os: 1), FgS(1, FFuzz, 60, fb: 25, bias: 20), FgS(2, FTube, 40));
        Forge("Slow Burn",          FgG(18, lfo: 90, freeHz: 0.08f, outDb: -4, os: 1), FgS(1, FTube, 70, bias: 25), FgS(2, FFold, 30));
        Forge("Triplet Shredder",   FgG(18, lfo: 100, div: 6, outDb: -5, os: 1), FgS(1, FDigital, 60), FgS(2, FFold, 40, fb: 10));
        Section("Warmth");
        Forge("Sampler Input Stage", FgG(7.5f), FgS(1, FTape, 40, tone: -1), FgS(2, FDigital, 18, tone: -2));
        Forge("Pad Afterglow",      FgG(7.5f, wet: 60, lfo: 15, freeHz: 0.12f), FgS(1, FTape, 45, tone: -2, width: 150), FgS(2, FTube, 25, bias: 30));

        On("amp", 6);
        Section("Beyond Guitar");
        PreFx("Reese Through 4×12",  "Model 5 | Gain 6 | Bass 6 | Middle 6.5 | Treble 4 | Cabinet 3 | Mic 0 | Low Cut .594 | Mix .6 | Oversampling .667 | Output 5.5");
        PreFx("Acid Box Pedal",      "Model 3 | Gain 8 | Bass 5.5 | Middle 7 | Mid Freq .875 | Treble 6 | Cab On 0 | Oversampling .667 | Output 5.5");
        PreFx("Rhodes Suitcase",     "Model 1 | Gain 3.5 | Bass 6 | Middle 4.5 | Treble 6 | Cabinet 2 | Mic 2 | Mic Distance .473 | Even Only 1 | Output 5");
        PreFx("Industrial Snare Cab", "Model 6 | Gain 8.5 | Bass 3 | Middle 8 | Treble 7 | Cabinet 1 | Mic Position 1 | Low Cut .662 | Mix .7 | Oversampling .333 | Output 4");
        PreFx("Vocal Megaphone",     "Model 3 | Gain 6 | Bass 0 | Middle 9 | Mid Freq .875 | Treble 4 | Cabinet 1 | Axis 1 | Low Cut 1 | High Cut .3 | Output 5");
        PreFx("Pad In A Garage",     "Model 2 | Gain 4 | Cabinet 2 | Mic 1 | Mic Distance 1 | Mic Position 1 | Treble 4 | Mix .8 | Output 5.5");
        PreFx("Drum Bus Tubes",      "Model 1 | Gain 5 | Bass 5.5 | Treble 5.5 | Cab On 0 | Even Only 1 | Auto Comp 1 | Mix .5");
        Section("Clean");
        PreFx("Midnight Neo Soul",   "Model 0 | Gain 4 | Bass 6 | Middle 6 | Mid Freq .398 | Treble 4 | Cabinet 2 | Mic 2 | Mic Distance .611 | Output 3.2");
        PreFx("Shoegaze Bed",        "Model 0 | Gain 5 | Bass 4 | Middle 3.5 | Treble 7 | Presence 7 | Bright 1 | Cabinet 2 | Mic 1 | Mic Distance .8 | Output 4.5");
        Section("Heavy");
        PreFx("Blackened Tremolo",   "Model 5 | Gain 8.5 | Bass 3 | Middle 4 | Treble 8.5 | Presence 8 | Cabinet 3 | Axis .5 | Gate .03 | Low Cut .56 | Oversampling .667 | Output 8");
        PreFx("Sludge Bass Wall",    "Model 6 | Gain 9 | Bass 8 | Middle 4 | Treble 3.5 | Deep 1 | Cabinet 4 | Mic 0 | Oversampling .667 | Output 5.5");
        Section("Lead");
        PreFx("Fuzz Violin Lead",    "Model 4 | Gain 9 | Bass 4 | Middle 7.5 | Mid Freq .512 | Treble 3 | Presence 3 | Cabinet 3 | Mic 2 | Oversampling .667 | Output 6");

        On("autofilter", 7);
        Section("LFO Motion");
        PreFx("Triplet Wub Bandpass", "Type .333 | Freq .42 | Res .55 | LFO Amt .7 | LFO Sync 1 | LFO Rate .643 | LFO Wave .25 | Drive .4 | Circuit 1");
        PreFx("Liquid Reese",        "Type 0 | Slope 1 | Freq .5 | Res .35 | LFO Amt .35 | LFO Rate .22 | LFO Stereo .5 | Drive .25 | Circuit 1 | Gain .33");
        PreFx("Growl Resonator",     "Type .333 | Freq .5 | Res .8 | LFO Amt .55 | LFO Sync 1 | LFO Rate .571 | LFO Wave 0 | Mod Target 1 | Drive .6 | Gain .4");
        PreFx("Four Bar Riser",      "Type .667 | Slope 1 | Freq .15 | Res .3 | LFO Amt .8 | LFO Sync 1 | LFO Rate 0 | LFO Wave .5 | LFO Retrig 1 | Gain .38");
        PreFx("Hi-Hat Sprinkler",    "Type .667 | Freq .75 | Res .5 | LFO Amt .4 | LFO Sync 1 | LFO Rate .857 | LFO Wave 1 | Mod Smooth .1");
        PreFx("Seasick Notch Pair",  "Type 1 | Freq .55 | Res .15 | LFO Amt .6 | LFO Rate .3 | LFO Stereo 1 | LFO Morph .5");
        Section("Envelope");
        PreFx("Acid Without A 303",  "Type 0 | Slope 1 | Freq .28 | Res .82 | Env Amt .85 | Env Attack .05 | Env Release .5 | Drive .4 | Circuit 1 | Gain .22");
        PreFx("Disco Filter Pluck",  "Type 0 | Freq .3 | Res .45 | Env Amt .8 | Env Attack .02 | Env Release .62");
        PreFx("Ducking Fog",         "Type 0 | Slope 1 | Freq .75 | Res .2 | Env Amt .12 | Env Attack .1 | Env Release .7");
        PreFx("Zap Every Hit",       "Type .333 | Freq .2 | Res .75 | Env Amt 1 | Env Attack 0 | Env Release .35 | Drive .3");
        Section("Classic");
        PreFx("Dub Chamber Bandpass", "Type .333 | Slope 1 | Freq .5 | Res .3 | LFO Amt .12 | LFO Rate .15 | Drive .2");
        PreFx("French Touch Low-Pass", "Type 0 | Slope 1 | Freq .48 | Res .42 | Drive .35 | Circuit 1 | Gain .27 | LFO Amt .1 | LFO Sync 1 | LFO Rate 0");
        PreFx("Sub Only Monitor",    "Type 0 | Slope 1 | Freq .2 | Res 0");

        On("vintage", 8);
        Section("Tape");
        PreFx("Memory Tape 1984",   "Mode .2 | Drive .3 | Tone .35 | Wow .6 | Wow Rate .35 | Flutter .35 | Noise .25 | Crackle 0 | Wear .5 | Stereo Drift .6");
        PreFx("Dubplate Copy",      "Mode .4 | Drive .6 | Tone .42 | Tone Low .62 | Wow .15 | Flutter .1 | Noise .2 | Crackle .15 | Wear .35 | Output .5");
        PreFx("Slowed Edit Deck",   "Mode .2 | Drive .4 | Tone .3 | Wow .45 | Wow Rate .2 | Flutter .15 | Noise .3 | Crackle 0 | Wear .4 | Tone High .4");
        PreFx("Quarter-Note Flutter", "Mode .4 | Drive .3 | Wow .7 | Wow Sync 1 | Wow Rate .8 | Flutter .3 | Noise .05 | Crackle 0 | Wear .1");
        PreFx("Overbiased Drums",   "Mode .4 | Drive .85 | Tone .55 | Wow 0 | Flutter .05 | Noise .05 | Crackle 0 | Wear 0 | Auto Comp 1 | Oversampling .667 | Output .4");
        Section("Vinyl");
        PreFx("Sampled Soul 45",    "Mode 0 | Drive .45 | Tone .45 | Wow .2 | Flutter .1 | Noise .25 | Crackle .4 | Wear .35 | Tone Low .58 | Mix .9");
        PreFx("Run-Out Groove",     "Mode 0 | Drive .1 | Wow .5 | Wow Rate .3 | Flutter .05 | Noise .55 | Crackle .9 | Wear .7 | Mix 1");
        PreFx("Breathing Dust",     "Mode 0 | Drive .2 | Wow .1 | Flutter .05 | Noise .35 | Crackle .5 | Wear .2 | Wear Follow 1");
        Section("VHS");
        PreFx("Mall At Closing Time", "Mode .6 | Drive .3 | Tone .3 | Wow .75 | Wow Rate .25 | Flutter .5 | Noise .3 | Crackle 0 | Wear .6 | Stereo Drift .9 | Tone High .35");
        PreFx("Tracking Error Beat", "Mode .6 | Drive .5 | Wow .4 | Wow Sync 1 | Wow Rate .6 | Flutter .8 | Flutter Rate .3 | Noise .4 | Crackle 0 | Wear .8");
        Section("Tube");
        PreFx("Exciter For Hats",   "Mode .8 | Drive .55 | Tone .7 | Tone High .62 | Wow 0 | Flutter 0 | Noise 0 | Crackle 0 | Wear 0 | Even Only 1 | Mix .4 | Oversampling .667");
        Section("Special");
        PreFx("Answering Machine",  "Mode .2 | Drive .7 | Tone .6 | Tone Low 0 | Tone High .2 | Wow .3 | Flutter .6 | Noise .5 | Crackle .1 | Wear .7 | Hiss HP .6");
        PreFx("Generation Loss",    "Mode .6 | Drive .8 | Tone .25 | Wow .5 | Flutter .6 | Noise .5 | Crackle .2 | Wear 1 | Output .45");

        On("crush", 12);
        Section("Lo-Fi");
        PreFx("Jungle S950",       "Bits .48 | Rate .72 | Mode .5 | Dither .1 | Jitter .05 | Post Filter .72 | Drive .45 | Output .45 | Anti-Alias 1");
        PreFx("Memphis Tape Rip",  "Bits .32 | Rate .6 | Mode .5 | Dither .35 | Jitter .3 | Noise Floor .2 | Post Filter .58 | Drive .6 | Output .4");
        PreFx("Voicemail Sample",  "Bits .28 | Rate .5 | Mode 0 | Dither .05 | Post Filter .56 | DC Filter 1");
        Section("Retro Machines");
        PreFx("Tracker Module",    "Bits .3 | Rate .8 | Mode 0 | Dither 0 | Post Filter 1 | Anti-Alias 0");
        PreFx("Pager Melody",      "Bits .04 | Rate .55 | Mode 0 | Dither 0 | Post Filter .75 | Drive .55 | Output .3");
        PreFx("Handheld Dungeon",  "Bits .17 | Rate .62 | Mode 0 | Dither 0 | Post Filter .7 | Noise Floor .05");
        Section("Destroy");
        PreFx("Data Mosh",         "Bits .1 | Rate .25 | Mode 0 | Jitter .8 | Dither 0 | Post Filter .9 | Dry/Wet .7 | Output .4");
        PreFx("Speedcore Grater",  "Bits .15 | Rate .5 | Mode 1 | Drive .95 | Post Filter .8 | Output .25");
        PreFx("Ringing Alias Pad", "Bits .6 | Rate .1 | Mode 0 | Dither 0 | Jitter 0 | Post Filter 1 | Dry/Wet .45");
        Section("Fold");
        PreFx("Fold The Reese",    "Bits .7 | Rate .95 | Mode 1 | Drive .72 | Post Filter .7 | Anti-Alias 1 | Output .4 | Dry/Wet .75");
        PreFx("Origami Sub",       "Bits .9 | Rate 1 | Mode 1 | Drive .6 | Post Filter .35 | Anti-Alias 1 | Dry/Wet .5 | Output .45");
        Section("Subtle Texture");
        PreFx("Grain On The Ceiling", "Bits .38 | Rate .85 | Mode .5 | Dither .5 | Post Filter .9 | Dry/Wet .25");
        PreFx("Reverb Decimator",  "Bits .35 | Rate .45 | Mode .5 | Jitter .15 | Post Filter .6 | Dry/Wet .6 | Anti-Alias 1");

        On("color", 27);
        Section("Color bass");
        PreFx("Minor ninth halo",   Notes("C D D# G A#") + "Resonance .7 | Decay .6 | Mix 1 | Output .6");
        PreFx("Major seventh glass", Notes("C E G B") + "Resonance .75 | Decay .7 | Low .45 | High .85 | Output .6");
        PreFx("Suspended growl",    Notes("C F G") + "Resonance .6 | Decay .35 | Morph .2 | Mix 1 | Output .62");
        PreFx("Lydian spray",       Notes("C E F# B") + "Resonance .8 | Decay .5 | Morph .35 | High .9 | Output .58");
        PreFx("Pentatonic rubber",  Notes("C D# F G A#") + "Resonance .45 | Decay .2 | Gate 1 | Gate threshold .2 | Mix 1");
        PreFx("Octave prism",       Notes("C") + "Resonance .85 | Decay .55 | Mix .9 | Output .6");
        PreFx("Tearout chord snap", Notes("C D# G") + "Resonance .9 | Decay .08 | Gate 1 | Gate threshold .35 | Mix 1 | Output .56");
        PreFx("Phrygian dread",     Notes("C C# G G#") + "Resonance .65 | Decay .45 | Low .2 | High .6 | Mix 1");
        Section("Tuned drums & noise");
        PreFx("Hats into chords",   Notes("C D# G A#") + "Resonance .8 | Decay .4 | Low .6 | High 1 | Mix .8 | Output .7");
        PreFx("Break in A minor",   Notes("A C E") + "Resonance .5 | Decay .25 | Mix .6");
        PreFx("Rain becomes choir", Notes("C D G A") + "Resonance .95 | Decay .95 | Mix 1 | Output .62");
        PreFx("Tuned rumble",       Notes("C G") + "Resonance .7 | Decay .7 | Low .1 | High .4 | Mix .8");
        PreFx("Crash of fifths",    Notes("D A") + "Resonance .85 | Decay .85 | Low .4 | Mix .9 | Output .6");
        Section("Pads & vocals");
        PreFx("Voice in a cathedral organ", Notes("C E G A") + "Resonance .6 | Decay .8 | Mix .55");
        PreFx("Whole-tone fog",     Notes("C D E F# G# A#") + "Resonance .55 | Decay .9 | Morph .5 | Mix .7");
        PreFx("Out of focus",       "Amount .6 | Resonance .2 | Decay .6 | Morph .7 | Mix .6");
        PreFx("Harmonic minor lamp", Notes("C D D# F G G# B") + "Resonance .4 | Decay .5 | Mix .7");
        PreFx("In Sen garden",      Notes("C C# F G A#") + "Resonance .7 | Decay .75 | Low .45 | Mix .75 | Output .62");
    }

    // The Custom scale of Nota Color from note names; the rest of the twelve switched off.
    private static string Notes(string on)
    {
        var picked = on.Split(' ');
        string[] all = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        return "Scale 1 | Amount 1 | " + string.Concat(System.Linq.Enumerable.Select(all, n => $"{n} {(System.Array.IndexOf(picked, n) >= 0 ? 1 : 0)} | "));
    }
}
