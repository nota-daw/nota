// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Collections.Generic;

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Equalizers and dynamics. Units and value maps: the comments above each device's block in
    // FactoryPresetCatalog.cs.
    private void MoreDynamics()
    {
        MoreEq();
        MoreCompressors();
        MoreGates();
    }

    private void MoreEq()
    {
        const int HP = 0, LS = 1, BL = 2, NT = 3, HS = 4, LP = 5, S24 = 1, S48 = 2, M = 1, SD = 2, L = 3, R = 4;
        Section("Drums");
        Eq8("808 vs Kick Notch",    B(1, HP, 24, 0, 0.71f, S24), B(2, BL, 55, -5, 2.2f), B(3, BL, 110, 3, 1.2f), B(5, BL, 900, 2.5f, 1));
        Eq8("Rumble Kick Carve",    B(1, HP, 28, 0, 0.9f, S48), B(2, BL, 48, 3, 1.6f), B(3, BL, 180, -6, 0.9f), B(8, LP, 1200, 0, 0.71f, S24));
        Eq8("Breakbeat Lift",       B(1, HP, 90, 0, 0.71f, S24), B(3, BL, 220, 3, 1.4f), B(4, BL, 480, -4, 1.6f), B(7, HS, 7500, 4, 0.71f));
        Eq8("Clap Snap",            B(1, HP, 220, 0, 0.71f, S24), B(3, BL, 1150, 4, 1.3f), B(5, BL, 2600, -2, 2), B(7, HS, 9000, 3, 0.71f));
        Section("Instruments");
        Eq8("Reese Split",          B(1, HP, 32, 0, 0.71f, S24), B(2, HP, 140, 0, 0.71f, S24, SD), B(4, BL, 320, -3, 1.2f), B(5, BL, 1400, 3, 1, ch: SD));
        Eq8("Supersaw Seat",        B(1, HP, 180, 0, 0.71f, S24), B(3, BL, 420, -3, 1), B(5, BL, 2800, -2, 1.4f, ch: M), B(7, HS, 8500, 3, 0.71f, ch: SD));
        Eq8("Rhodes Under Vocal",   B(1, HP, 110, 0, 0.71f), B(3, BL, 260, -2.5f, 1), B(5, BL, 2400, -4, 1, ch: M), B(6, BL, 2400, 1.5f, 1, ch: SD));
        Eq8("Resampled Bass Comb",  B(2, BL, 210, 7, 6), B(3, BL, 470, -9, 5), B(4, BL, 840, 8, 7), B(5, BL, 1500, -9, 6), B(6, BL, 2700, 7, 7));
        Section("Mix & Bus");
        Eq8("Dub Send Shaper",      B(1, HP, 380, 0, 0.9f, S24), B(4, BL, 1100, 3, 0.8f), B(8, LP, 3800, 0, 0.8f, S24));
        Eq8("Drop Contrast",        B(1, HP, 160, 0, 0.71f, S48), B(4, BL, 900, 2, 0.6f), B(8, LP, 6500, 0, 0.71f, S24));
        Eq8("Hard Pan Decorrelate", B(2, BL, 350, 3, 1.5f, ch: L), B(3, BL, 350, -3, 1.5f, ch: R), B(5, BL, 3200, -3, 1.5f, ch: L), B(6, BL, 3200, 3, 1.5f, ch: R));
        Section("Mastering");
        Eq8("Festival Tilt",        [("Scale", 70f)], B(1, HP, 26, 0, 0.71f, S48), B(2, LS, 65, 3, 0.8f), B(4, BL, 420, -2, 0.8f), B(7, HS, 11000, 3, 0.6f));
        Eq8("Tape Head Bump",       B(1, HP, 32, 0, 1.3f, S24), B(2, BL, 72, 2.5f, 1.1f), B(3, BL, 145, -1.5f, 1.2f), B(8, LP, 16000, 0, 0.71f));
        Section("Repair & Lo-Fi");
        Eq8("Next Room Party",      [("Output", 3f)], B(2, BL, 90, 5, 1), B(8, LP, 260, 0, 0.9f, S48));
        Eq8("Hollow Phase Notches", B(2, NT, 250, 0, 2), B(3, NT, 500, 0, 2), B(4, NT, 1000, 0, 2), B(5, NT, 2000, 0, 2), B(6, NT, 4000, 0, 2));
        Eq8("Vowel Ah",             B(1, HP, 120, 0, 0.71f), B(3, BL, 730, 10, 5), B(4, BL, 1090, 8, 6), B(6, BL, 2440, 6, 7), B(8, LP, 6000, 0, 0.71f));
        Eq8("Vowel Ee",             B(1, HP, 120, 0, 0.71f), B(3, BL, 280, 10, 5), B(5, BL, 2290, 10, 7), B(6, BL, 3010, 8, 7), B(4, BL, 900, -8, 1));

        // Isolator law: band .8 = 0 dB, 30 dB over the range.
        Section("DJ");
        Eq3("Filter House Low", ("High Kill", 1), ("Mid", .75f), ("High Freq", .12f), ("Slope", 1));
        Eq3("Hats Over Next Track", ("Low Kill", 1), ("Mid", .35f), ("High", .87f), ("High Freq", .68f), ("Slope", 1));
        Eq3("Dub Siren Window", ("Low Kill", 1), ("High", .3f), ("Mid", .92f), ("Low Freq", .7f), ("High Freq", .42f));
        Eq3("Half Bass Hold", ("Low", .55f), ("Low Freq", .24f), ("Slope", 1));
        Section("Tone Shaping");
        Eq3("Warehouse System", ("Low", .97f), ("Mid", .68f), ("High", .84f), ("Low Freq", .13f), ("High Freq", .66f));
        Eq3("Nineties Loudness", ("Low", .93f), ("High", .95f), ("Low Freq", .19f), ("High Freq", .78f), ("Gain", .47f));
        Eq3("Soft Focus", ("Mid", .84f), ("High", .62f), ("Low", .74f), ("High Freq", .5f));
        Section("Mix & Bus");
        Eq3("Sub Lane Clear", ("Low Kill", 1), ("Low Freq", .1f), ("Slope", 1));
        Eq3("Drum Loop Skeleton", ("Low", .9f), ("Mid", .35f), ("High", .9f), ("Low Freq", .3f), ("High Freq", .62f), ("Slope", 1));
        Eq3("Chord Glue", ("Low", .5f), ("Mid", .85f), ("High", .78f), ("Low Freq", .4f), ("High Freq", .56f));
        Section("Lo-Fi & Character");
        Eq3("Laptop Speaker", ("Low Kill", 1), ("Mid", .9f), ("High", .7f), ("Low Freq", .52f), ("High Freq", .72f), ("Slope", 1));
        Eq3("Underwater Rave", ("High Kill", 1), ("Mid", .45f), ("Low", .92f), ("Low Freq", .36f), ("High Freq", .02f), ("Slope", 1));

        On("dyneq", 13);
        Section("Drums");
        PreFx("Break Bus Breather",  "2 Freq 180 | 2 Q .9 | 2 Mode 1 | 2 Thr -26 | 2 Rng -5 | 2 Rel 90 | 7 Freq 9000 | 7 Mode 2 | 7 Thr -38 | 7 Rng 4 | 7 Atk 3");
        PreFx("Hat Spit Catcher",    "4 Freq 7600 | 4 Q 3 | 4 Mode 1 | 4 Thr -30 | 4 Rng -9 | 4 Atk .5 | 4 Rel 40 | 1 Freq 250");
        PreFx("Rimshot Pop",         "3 Freq 1700 | 3 Q 2 | 3 Mode 1 | 3 Thr -28 | 3 Rng 7 | 3 Atk .5 | 3 Rel 60 | 2 Freq 320 | 2 Gain -3");
        Section("Bass");
        PreFx("Growl Resonance Net", "2 Freq 240 | 2 Q 3 | 2 Mode 1 | 2 Thr -40 | 2 Rng -8 | 3 Freq 700 | 3 Q 4 | 3 Mode 1 | 3 Thr -44 | 3 Rng -10 | 4 Freq 2300 | 4 Q 4 | 4 Mode 1 | 4 Thr -48 | 4 Rng -10 | 4 Atk 2");
        PreFx("808 Tail Lift",       "2 Freq 52 | 2 Q .9 | 2 Mode 2 | 2 Thr -20 | 2 Rng 6 | 2 Atk 40 | 2 Rel 400 | 3 Freq 260 | 3 Gain -3 | 1 Freq 24");
        PreFx("Reese Mid Pump",      "3 Freq 420 | 3 Q .6 | 3 Mode 1 | 3 Thr -34 | 3 Rng -12 | 3 Atk 20 | 3 Rel 260 | 4 Freq 1800 | 4 Gain 2");
        Section("Instruments");
        PreFx("Supersaw Bite Tamer", "4 Freq 3600 | 4 Q 1.2 | 4 Mode 1 | 4 Thr -30 | 4 Rng -7 | 4 Atk 4 | 7 Freq 10000 | 7 Gain 2.5 | 1 Freq 140");
        PreFx("Rave Stab Vowel",     "3 Freq 760 | 3 Q 5 | 3 Mode 1 | 3 Thr -36 | 3 Rng 12 | 3 Atk 1 | 3 Rel 220 | 4 Freq 1900 | 4 Q 6 | 4 Mode 1 | 4 Thr -36 | 4 Rng 10 | 4 Atk 30 | 4 Rel 300");
        PreFx("Pluck Opens Up",      "7 Freq 4200 | 7 Mode 1 | 7 Thr -32 | 7 Rng 9 | 7 Atk .5 | 7 Rel 140 | 8 Freq 14000");
        Section("Mix & Bus");
        PreFx("Reverb Return Cleaner", "1 Freq 220 | 2 Freq 420 | 2 Q .8 | 2 Mode 1 | 2 Thr -36 | 2 Rng -8 | 2 Rel 500 | 4 Freq 3000 | 4 Mode 1 | 4 Thr -36 | 4 Rng -6 | 8 Freq 9000");
        PreFx("Quiet Part Loudness", "2 Freq 90 | 2 Mode 2 | 2 Thr -34 | 2 Rng 4 | 2 Atk 80 | 2 Rel 600 | 7 Freq 8000 | 7 Mode 2 | 7 Thr -44 | 7 Rng 4 | 7 Atk 80 | 7 Rel 600");
        Section("Sidechain");
        PreFx("Kick Hollows Pads",   "2 Freq 140 | 2 Q .5 | 2 Mode 1 | 2 Key 1 | 2 Thr -34 | 2 Rng -16 | 2 Atk 1 | 2 Rel 190 | 3 Freq 500 | 3 Mode 1 | 3 Key 1 | 3 Thr -30 | 3 Rng -6 | 3 Rel 160");
        PreFx("Snare Opens Synth",   "4 Freq 2400 | 4 Q .7 | 4 Mode 1 | 4 Key 1 | 4 Thr -34 | 4 Rng 8 | 4 Atk 1 | 4 Rel 260");
    }

    private void MoreCompressors()
    {
        On("comp", 1);
        Section("Drums");
        PreFx("Amen Crusher",      "Character 4 | Thresh -34 | Ratio 12 | Attack .3 | Release 45 | Knee 0 | Makeup 9 | Mix 70");
        PreFx("Garage Shuffle Snap", "Character 2 | Thresh -24 | Ratio 5 | Attack 28 | Release 70 | Knee 2 | Makeup 4");
        PreFx("Techno Rumble Bed", "Character 1 | Thresh -32 | Ratio 8 | Attack .8 | Release 210 | Knee 6 | Makeup 7 | SC HP 90");
        PreFx("Lo-Fi Pump Loop",   "Character 3 | Thresh -36 | Ratio 9 | Attack 6 | Release 330 | Knee 8 | Makeup 8 | Mix 85");
        PreFx("Ghost Note Lifter", "Character 0 | Thresh -42 | Ratio 4 | Attack 1 | Release 60 | Range 12 | Makeup 8 | Mix 50 | Detection 1");
        Section("Bass & Instruments");
        PreFx("Log Drum Leash",    "Character 4 | Thresh -20 | Ratio 6 | Attack 14 | Release 110 | Knee 3 | Makeup 4 | SC HP 45");
        PreFx("Neuro Bass Pin",    "Character 4 | Thresh -30 | Ratio 20 | Attack .5 | Release 30 | Knee 0 | Makeup 8 | Lookahead 2");
        PreFx("Arp Leveller",      "Character 3 | Thresh -26 | Ratio 4 | Attack 3 | Release 90 | Knee 12 | Makeup 5 | AutoRelease 1");
        PreFx("Supersaw Wall",     "Character 1 | Thresh -24 | Ratio 4 | Attack 30 | Release 180 | Knee 9 | Makeup 4 | Stereo Link 0 | SC HP 120");
        Section("Vocals");
        PreFx("Hyperpop Vocal Brick", "Character 4 | Thresh -38 | Ratio 16 | Attack .2 | Release 35 | Knee 0 | Makeup 12 | Lookahead 1.5");
        PreFx("Whisper Up Close",  "Character 3 | Thresh -44 | Ratio 5 | Attack 8 | Release 240 | Knee 14 | Makeup 11 | SC HP 140");
        Section("Mix & Bus");
        PreFx("Upfront Parallel",  "Character 4 | Thresh -40 | Ratio 20 | Attack .1 | Release 90 | Knee 0 | Makeup 10 | Mix 28");
        PreFx("Tide Table",        "Character 3 | Thresh -30 | Ratio 3 | Attack 100 | Release 1000 | Knee 18 | Makeup 4 | Detection 1");
        Section("Sidechain");
        PreFx("Tech House Bite",   "Character 0 | Thresh -34 | Ratio 10 | Attack .1 | Release 95 | Knee 2 | Hold 25 | Range 18");
        PreFx("Slow Tide Pump",    "Character 3 | Thresh -40 | Ratio 14 | Attack 1 | Release 420 | Knee 6 | Hold 60 | Range 22");
        PreFx("Trance Offbeat Gap", "Character 0 | Thresh -42 | Ratio 20 | Attack .1 | Release 60 | Knee 0 | Hold 100 | Range 24");

        On("ceiling", 14);
        Section("Mastering");
        PreFx("DJ Tool −6",         "Ceiling -.8 | Gain 7 | Release 60 | AutoRelease 1 | Character 1 | Lookahead 2 | Target -6 | SC HP 60");
        PreFx("Ambient Long Breath", "Ceiling -1 | Gain 2 | Release 800 | Character 2 | Lookahead 10 | Target -18 | True Peak 1");
        PreFx("Drum & Bass Loud",   "Ceiling -.5 | Gain 6.5 | Release 35 | Character 1 | Lookahead 1.5 | Target -7 | SC HP 90 | StereoLink 80");
        PreFx("Codec Headroom −2",  "Ceiling -2 | Gain 3 | Release 140 | Character 0 | Lookahead 4 | True Peak 1 | Target -14");
        PreFx("Cassette Transfer",  "Ceiling -4 | Gain 5 | Release 220 | Character 2 | Lookahead 5 | Target -16");
        Section("Mix & Bus");
        PreFx("Hoover Lid",         "Ceiling -3 | Gain 5 | Release 90 | Character 2 | Lookahead 3 | StereoLink 50");
        PreFx("Break Flattener",    "Ceiling -4 | Gain 11 | Release 25 | Character 1 | Lookahead .5");
        PreFx("Sub Line Straightener", "Ceiling -5 | Gain 8 | Release 320 | Character 0 | Lookahead 8");
        PreFx("Reverb Wash Lid",    "Ceiling -9 | Gain 6 | Release 500 | Character 2 | Lookahead 6");
        Section("Live & FX");
        PreFx("Gabber Overload",    "Ceiling -.3 | Gain 20 | Release 1 | Character 1 | Lookahead 0 | StereoLink 100");
        PreFx("Breathing Room Mic", "Ceiling -8 | Gain 18 | Release 650 | Character 2 | Lookahead 4");
        PreFx("Split Ear Smash",    "Ceiling -6 | Gain 16 | Release 120 | Character 2 | Lookahead 1 | StereoLink 0");

        // Prism: three bands of up- and downward dynamics.
        On("prism", 21);
        const string up = "Low Below On 1 | Mid Below On 1 | High Below On 1 | ";
        Section("Drums & Bass");
        PreFx("Break Reanimator",   up + "Low Below Thresh .45 | Mid Below Thresh .5 | High Below Thresh .5 | Mid Below Ratio .25 | High Below Ratio .2 | Low Below Ratio .4 | Low Attack .7 | Mid Attack .6 | High Attack .45 | Amount .8 | Output .46");
        PreFx("Kick Body Hat Air",  "Crossover Low .3 | Crossover High .78 | Mid Above Thresh .55 | Mid Above Ratio .8 | Low Above Ratio .3 | High Above Ratio .3 | Mid Release .45 | Low Gain .54 | High Gain .54");
        PreFx("Room Tail Gate",     up + "Low Below Ratio .85 | Mid Below Ratio .85 | High Below Ratio .85 | Low Below Thresh .6 | Mid Below Thresh .6 | High Below Thresh .55 | Low Above Ratio 0 | Mid Above Ratio 0 | High Above Ratio 0 | Low Below Release .5 | Mid Below Release .45 | High Below Release .4");
        Section("Drums & Bass");
        PreFx("Color Bass Polish",  up + "Crossover Low .27 | Crossover High .66 | Low Above Thresh .6 | Low Above Ratio .8 | Mid Below Ratio .15 | High Below Ratio .12 | Mid Below Thresh .55 | High Below Thresh .5 | Soft Clip 1 | Output .44");
        PreFx("Sub Locked Growl Free", "Crossover Low .23 | Low Above Thresh .55 | Low Above Ratio 1 | Low Attack .4 | Low Release .7 | Mid Above Ratio .15 | High Above Ratio .5 | High Above Thresh .6 | Low Gain .54");
        PreFx("Reese Glass Top",    up + "Bands .5 | Crossover Low .45 | Low Above Ratio .6 | High Below Ratio .1 | High Below Thresh .55 | High Gain .53 | Mix .7 | Output .46");
        Section("Mix & Bus");
        PreFx("Upward Dust",        up + "Low Above Ratio 0 | Mid Above Ratio 0 | High Above Ratio 0 | Low Below Ratio .4 | Mid Below Ratio .35 | High Below Ratio .3 | Low Below Thresh .4 | Mid Below Thresh .4 | High Below Thresh .35 | Mix .5 | Output .47");
        PreFx("Slow Three-Way Glue", "Low Attack .82 | Mid Attack .8 | High Attack .75 | Low Release .8 | Mid Release .78 | High Release .75 | Low Above Ratio .35 | Mid Above Ratio .35 | High Above Ratio .35 | Low Knee .6 | Mid Knee .6 | High Knee .6");
        Section("Creative");
        PreFx("Hyper Detail",       up + "Low Below Ratio .1 | Mid Below Ratio 0 | High Below Ratio 0 | Low Below Thresh .6 | Mid Below Thresh .62 | High Below Thresh .6 | Low Above Ratio .9 | Mid Above Ratio .9 | High Above Ratio .9 | Soft Clip 1 | Output .36");
        PreFx("Inside Out",         "Low Above Ratio 1 | Mid Above Ratio 0 | High Above Ratio 1 | Low Above Thresh .4 | High Above Thresh .4 | Mid Gain .56 | Low Release .4 | High Release .35 | Crossover Low .4 | Crossover High .6 | Output .54");
        PreFx("Treble Pump",        "Crossover High .6 | High Above Thresh .4 | High Above Ratio 1 | High Attack .1 | High Release .82 | High Gain .58 | Low Above Ratio .2 | Mid Above Ratio .2");
        PreFx("Granny Radio Squash", "Bands 1 | Low Above Thresh .4 | Low Above Ratio 1 | Low Attack .3 | Low Release .6 | Low Gain .68 | Soft Clip 1 | Output .48");

        // Transient shaper: raw units.
        On("transient", 31);
        Section("Transient");
        PreFx("Amen edge",        "Attack 70 | Sustain -30 | Speed 5 | Release 90 | Clip 1 | Gain -2");
        PreFx("Rumble maker",     "Attack -80 | Sustain 90 | Speed 12 | Release 600 | Focus 1 | Split 180 | Gain -4");
        PreFx("Ghost kick",       "Attack -100 | Sustain 30 | Speed 20 | Release 250");
        PreFx("Only the clicks",  "Attack 100 | Sustain -100 | Speed 2 | Release 40");
        PreFx("Garage rim",       "Attack 55 | Sustain -40 | Speed 3 | Release 70 | Focus 2 | Split 1200");
        PreFx("808 knock",        "Attack 90 | Sustain 25 | Speed 6 | Release 500 | Focus 1 | Split 120 | Clip 1 | Gain -3");
        PreFx("Reverb squeezer",  "Attack 20 | Sustain -85 | Speed 14 | Release 500");
        PreFx("Reverb lifter",    "Attack -25 | Sustain 85 | Speed 14 | Release 800 | Gain -5");
        PreFx("Stab sharpener",   "Attack 65 | Sustain -20 | Speed 7 | Release 260 | Clip 1");
        PreFx("Bowed loop",       "Attack -90 | Sustain 60 | Speed 30 | Release 700 | Gain -2");
        PreFx("Parallel smack",   "Attack 100 | Sustain -60 | Speed 9 | Release 120 | Clip 1 | Dry/Wet 40");
        PreFx("Hiss trimmer",     "Attack 10 | Sustain -90 | Speed 4 | Release 120 | Focus 2 | Split 5000");
        PreFx("Acid line spit",   "Attack 75 | Sustain -35 | Speed 3 | Release 80 | Focus 2 | Split 900 | Clip 1 | Gain -2");
        PreFx("Slow vinyl hands", "Attack -60 | Sustain 35 | Speed 22 | Release 450 | Dry/Wet 75");
        PreFx("Tom cannon",       "Attack 45 | Sustain 70 | Speed 12 | Release 650 | Focus 1 | Split 300 | Gain -4");

        Section("Delivery Targets");
        Lv("Techno Set −8 LUFS",     -8, 1, fast: true, window: 3, maxG: 14, ceil: -0.8f);
        Lv("Lounge Set −17 LUFS",    -17, 1, window: 4, maxG: 15, ceil: -1.5f);
        Lv("Vinyl Cut −13 LUFS",     -13, 2, window: 9, maxG: 8, ceil: -3);
        Section("Mix & Bus");
        Lv("Ambient Drift −20 LUFS", -20, 2, window: 10, maxG: 9);
        Lv("Live Jam Catcher",       -12, 0, fast: true, window: 1, maxG: 10, ceil: -2);
        Lv("Sample Pack Matcher",    -10, 0, fast: true, window: 0.6f, maxG: 24, ceil: -0.3f);
        Lv("Stem Match −22 LUFS",    -22, 1, window: 8, maxG: 20);
        Lv("Loop Browser",           -14, 0, fast: true, window: 0.4f, maxG: 18);
        Lv("Slow Hand Rider",        -16, 1, window: 10, maxG: 4);
        Section("Speech & Podcast");
        Lv("Trap Vocal Rider",       -13, 0, fast: true, window: 1.6f, maxG: 8);
        Section("Utility");
        Lv("Cassette Mixtape",       -15, 1, window: 7, maxG: 18, ceil: -3, trim: -1);
        Lv("Fixed Lift +9",          -14, 1, manual: 9);
    }

    // Nota Shutter: gates and ducks in 0..1, then patterns ('0'..'8' per step).
    private void MoreGates()
    {
        On("shutter", 19);
        Section("Drums");
        PreFx("Eighties Snare Gate", "Threshold .52 | Return .2 | Attack .3 | Hold .86 | Release .33 | Floor 0 | Shape 1");
        PreFx("Break Dry Out",       "Threshold .66 | Return .125 | Attack .25 | Hold .622 | Release .5 | Floor .743 | Det HP .239");
        Section("Pattern");
        Pat("Garage Skip",        "8008008080080080", ("Pattern Smooth", .12f));
        Pat("Afro Clave Gate",    "8008008000808000", ("Pattern Smooth", .2f));
        Pat("Dembow Chop",        "8006008080060080", ("Pattern Smooth", .1f));
        Pat("Amapiano Breath",    "4680468046804688", ("Pattern Smooth", .5f), ("Pattern Rate", .75f));
        Pat("Drill Hiccup",       "8800808808008080", ("Pattern Smooth", .05f));
        Pat("Half-Time Curtain",  "0123456788888888", ("Pattern Smooth", .8f), ("Pattern Rate", .75f));
        Pat("Falling Stairs",     "8765432187654321", ("Pattern Smooth", .1f));
        Pat("Morse Ghost",        "80808000888088808880008080800000", ("Pattern Smooth", .05f), ("Pattern Rate", .75f));
        Pat("Polymeter Dust",     "80080080800800808008008080080080", ("Pattern Smooth", .15f), ("Pattern Rate", .75f));
        Pat("Swung Slices",       "8480848084808480", ("Pattern Swing", .5f), ("Pattern Smooth", .1f));
        Pat("Double Drop Stutter", "80808080888888888080808080000000", ("Pattern Rate", .75f));
        Pat("Slow Lighthouse",    "02468642", ("Pattern Rate", 1), ("Pattern Smooth", .9f));
        Pat("Jungle Cutup",       "88800880808888008880088000808808", ("Pattern Rate", .75f), ("Pattern Smooth", .05f));
        Pat("Tremble 64",         "8181818181818181", ("Pattern Rate", .25f), ("Pattern Smooth", .3f));
    }
}
