// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Reverbs, delays and the stereo field.
    private void MoreSpace()
    {
        On("reverb", 2);
        Section("Rooms");
        PreFx("Drum Machine Closet", "Algorithm .333 | Decay .15 | Size .15 | Diffusion .9 | HF Damp .3 | Low Cut .5 | High Cut .8 | Width .7 | Dry/Wet .28 | Mod Depth 0");
        PreFx("Concrete Basement",   "Algorithm .333 | Decay .42 | Size .5 | Diffusion .35 | HF Damp .2 | Pre-Delay .06 | High Cut .75 | Width .9 | Dry/Wet .3 | Vintage 1");
        Section("Halls");
        PreFx("Warehouse At 4 AM",   "Algorithm 0 | Decay .72 | Size .95 | Diffusion .55 | Pre-Delay .22 | HF Damp .7 | Low Cut .35 | High Cut .5 | Bass Mono .6 | Dry/Wet .32");
        PreFx("Techno Rumble Hall",  "Algorithm 0 | Decay .62 | Size .8 | Diffusion .9 | HF Damp .95 | High Cut .05 | Bass Mono 1 | Width .3 | Dry/Wet .55 | Mod Depth 0");
        Section("Plates");
        PreFx("Garage Snare Plate",  "Algorithm .667 | Decay .3 | Size .4 | Diffusion .95 | Pre-Delay .1 | Low Cut .65 | High Cut .95 | Width .85 | Dry/Wet .26");
        PreFx("Warbling Plate",      "Algorithm .667 | Decay .7 | Mod Rate .75 | Mod Depth .8 | Low Cut .5 | High Cut .8 | Width 1 | Dry/Wet .35");
        Section("Chambers");
        PreFx("Dub Echo Room",       "Algorithm 1 | Decay .6 | Size .45 | Pre-Delay .6 | HF Damp .65 | Low Cut .6 | High Cut .45 | Dry/Wet .4 | Vintage 1");
        Section("Ambient");
        PreFx("Snowfield",           "Algorithm 0 | Decay .95 | Size 1 | Diffusion 1 | HF Damp .1 | Low Cut .77 | High Cut 1 | Width 1 | Mod Depth .5 | Mod Rate .15 | Dry/Wet .45");
        PreFx("Tar Pit",             "Algorithm 1 | Decay .92 | Size .9 | HF Damp 1 | High Cut .1 | Mod Depth .4 | Mod Rate .05 | Dry/Wet .5");
        PreFx("Choir Loft",          "Algorithm 1 | Decay .82 | Size .85 | Pre-Delay .3 | Diffusion .85 | Low Cut .5 | High Cut .7 | Mod Depth .35 | Dry/Wet .38");
        Section("Creative");
        PreFx("Broken Tank",         "Algorithm .333 | Decay .75 | Size .05 | Diffusion .05 | HF Damp .1 | Low Cut .4 | Width 1 | Dry/Wet .4 | Vintage 1");
        PreFx("Grain Of Room",       "Algorithm .333 | Decay .05 | Size .02 | Diffusion 0 | Width 1 | Low Cut .6 | Dry/Wet .5 | Early Refl 1");
        PreFx("Late Arrival",        "Algorithm .667 | Decay .5 | Pre-Delay 1 | Low Cut .6 | High Cut .75 | Early Refl 0 | Dry/Wet .35");

        On("delay", 3);
        Section("Tempo-Synced");
        PreFx("Garage Skip Echo",    "Sync 1 | Div L .143 | Div R .429 | Feedback .45 | Low Cut .65 | High Cut .74 | Width .8 | Dry/Wet .25");
        PreFx("Techno Dotted Dub",   "Sync 1 | Div L .429 | Link L/R 1 | Ping-Pong 1 | Feedback .72 | Low Cut .55 | High Cut .5 | Tape Mode 1 | Wow Depth .2 | Dry/Wet .35");
        PreFx("Five Against Four",   "Sync 0 | Time L .15 | Time R .1875 | Feedback .55 | Low Cut .5 | High Cut .7 | Width .9 | Dry/Wet .3");
        PreFx("Trap Hat Scatter",    "Sync 1 | Div L 0 | Div R .143 | Feedback .3 | Low Cut .85 | Width 1 | Dry/Wet .3");
        PreFx("Drop Throw Half Note", "Sync 1 | Div L 1 | Div R .857 | Feedback .6 | Low Cut .65 | High Cut .6 | Diffuse .5 | Dry/Wet .4");
        Section("Tape & Character");
        PreFx("Dub Siren Runaway",   "Sync 1 | Div L .714 | Link L/R 1 | Feedback .84 | Tape Mode 1 | Wow Depth .45 | Wow Rate .4 | Low Cut .6 | High Cut .45 | Dry/Wet .4");
        PreFx("Cassette Portastudio", "Sync 0 | Time L .19 | Link L/R 1 | Feedback .4 | Tape Mode 1 | Wow Depth .6 | Wow Rate .55 | High Cut .5 | Low Cut .4 | Dry/Wet .3");
        PreFx("Bit Of Metal",        "Sync 0 | Time L .004 | Time R .0055 | Feedback .85 | Low Cut .4 | Width 1 | Dry/Wet .4");
        PreFx("Karplus Drum",        "Sync 0 | Time L .0023 | Link L/R 1 | Feedback .92 | High Cut .8 | Dry/Wet .45");
        Section("Ambient");
        PreFx("Glacier Echo",        "Sync 1 | Div L 1 | Div R .857 | Feedback .8 | Diffuse 1 | Low Cut .6 | High Cut .55 | Wow Depth .35 | Width 1 | Dry/Wet .45");
        PreFx("Music Box Memory",    "Sync 0 | Time L .31 | Time R .47 | Feedback .65 | Diffuse .6 | Low Cut .7 | High Cut .8 | Tape Mode 1 | Wow Depth .5 | Dry/Wet .4");
        Section("Short & Classic");
        PreFx("Vocal Double Left Right", "Sync 0 | Time L .011 | Time R .017 | Feedback 0 | Wow Depth .3 | Wow Rate .35 | Width 1 | Low Cut .5 | Dry/Wet .35");
        PreFx("Rap Ad-Lib Slap",     "Sync 0 | Time L .055 | Time R .065 | Feedback .12 | Low Cut .7 | High Cut .65 | Width .9 | Dry/Wet .3");

        On("util", 4);
        Section("Stereo Width");
        PreFx("Hyper Wide Pad",      "Width 260 | Mono Below 1 | Mono Freq 220 | Mono Slope 2 | Gain -3");
        PreFx("Reese Mono Spine",    "Width 170 | Mono Below 1 | Mono Freq 140 | Mono Slope 2 | TP Limit 1");
        PreFx("Atmos Behind Mix",    "Width 150 | Width Mode 1 | Gain 2 | Mono Below 1 | Mono Freq 400");
        PreFx("Drum Room Tuck",      "Width 60 | Gain -2 | Mono Below 1 | Mono Freq 90");
        Section("Bass Mono");
        PreFx("Warehouse Rig 150",   "Mono Below 1 | Mono Freq 150 | Mono Slope 2 | TP Limit 1 | TP Ceiling -.5");
        PreFx("Phone Check",         "Width 0 | Mono Below 1 | Mono Freq 2000 | Gain -6");
        Section("Gain & Loudness");
        PreFx("Techno −8 LUFS",      "Auto Match 1 | Match To 1 | Target -8 | Meter 0 | TP Limit 1 | TP Ceiling -.8");
        PreFx("Sample Pack −1 dB",   "Auto Match 1 | Match To 1 | Target -1 | Meter 1 | TP Limit 1 | TP Ceiling -.3");
        PreFx("Mix Into −18 RMS",    "Auto Match 1 | Match To 1 | Target -18 | Meter 2");
        PreFx("Breakdown Dip −9 dB", "Gain -9 | Width 130");
        Section("Routing");
        PreFx("Flip & Narrow",       "Channel Mode 3 | Width 70");
        PreFx("Out-Of-Phase Ghost",  "Invert R 1 | Width 150 | Gain -6");

        // Chamber: convolution + algorithmic tail (IR = index / 16).
        On("chamber", 20);
        Section("Rooms");
        PreFx("Stairwell Claps",     "IR .75 | Blend .15 | Dry/Wet .3 | IR Size .4 | EQ Low Cut .55 | Conv Predelay .1 | Algo Decay .3");
        PreFx("Tiled Afterparty",    "IR .4375 | Blend .25 | Dry/Wet .32 | Algo Mode .333 | Algo Decay .3 | EQ High Cut .85 | Width .7");
        PreFx("Rumble Car Park",     "IR .6875 | Blend .4 | Dry/Wet .5 | EQ High Cut 0 | Algo Damping .1 | Algo High Decay 0 | Bass Mono 1 | IR Size .7");
        Section("Halls");
        PreFx("Peak Time Hall",      "IR 0 | Blend .6 | Dry/Wet .3 | Algo Decay .65 | EQ Low Cut .6 | Duck Amount .4 | Duck Release .5 | Width .75");
        PreFx("Vault Of Drums",      "IR .0625 | Blend .2 | Dry/Wet .25 | IR Decay .5 | EQ Low Cut .4 | Conv Predelay .05");
        Section("Plates & Springs");
        PreFx("Dub Spring Crash",    "IR .625 | Blend 0 | Algo On 0 | Dry/Wet .45 | IR Size .65 | EQ Low Cut .5 | EQ High Cut .55");
        PreFx("Bright Plate Vox Chop", "IR .5625 | Blend .35 | Dry/Wet .3 | Algo Mode .333 | Algo Decay .5 | EQ Low Cut .65 | Duck Amount .5");
        PreFx("Industrial Tank",     "IR .9375 | Blend .3 | Dry/Wet .4 | IR Size .25 | Algo Mode .667 | Algo Size .1 | Algo Decay .45 | Algo Diffusion .2");
        Section("Ambient");
        PreFx("Quartz Garden",       "IR .8125 | Blend .7 | Dry/Wet .45 | Algo Mode .667 | Algo Decay .78 | Mod Depth .5 | EQ Low Cut .6 | Width .9");
        PreFx("Fifth Above The Clouds", "IR .125 | Blend .85 | Dry/Wet .5 | Algo Mode 1 | Shimmer Pitch .8 | Shimmer Amount .6 | Shimmer Feedback .7 | Algo Decay .8 | EQ Low Cut .65 | Width 1");
        PreFx("Backwards Cathedral", "IR .125 | IR Reverse 1 | Blend .3 | Dry/Wet .5 | IR Decay .7 | Algo Decay .7 | EQ Low Cut .5");
        PreFx("Cellar Of Tape",      "IR .25 | Blend .55 | Dry/Wet .4 | Algo Vintage 1 | Algo Damping .3 | Mod Rate .3 | Mod Depth .7 | EQ High Cut .4 | Algo Decay .6");
        PreFx("Frozen Aurora",       "IR .1875 | Blend .9 | Dry/Wet .55 | Algo Mode 1 | Shimmer Amount .35 | Algo Decay .95 | Mod Depth .6 | Mod Rate .2 | Algo High Decay .5 | EQ Low Cut .7");
        PreFx("Gated Moon Snare",    "IR .875 | Blend .1 | Dry/Wet .4 | IR Size .6 | Algo Mode .333 | Algo Decay .2 | EQ Low Cut .45");
    }

    // Everything that moves: LFO effects, pitch, and the morphing pair Fusion / Vocoder.
    private void MoreMotion()
    {
        MoreModulation();
        MorePitch();
        MoreStutters();
        MoreMorphing();
    }

    private void MoreModulation()
    {
        On("autopan", 9);
        Section("Pan");
        PreFx("Orbiting Hats",       "Rate .58 | Amount .55 | Waveform .25 | Shape .2 | Phase .5");
        PreFx("Slow Planet",         "Rate .19 | Amount .9 | Waveform 0 | Phase .5");
        Section("Tempo-Synced Pan");
        PreFx("Dembow Throw",        "Sync 1 | Division .6 | Waveform .75 | Shape .15 | Amount .8 | Phase .5");
        PreFx("Half-Note Seesaw",    "Sync 1 | Division .267 | Waveform .75 | Shape .4 | Amount .7 | Phase .5");
        PreFx("Four Bar Walkaround", "Sync 1 | Division 0 | Waveform .25 | Amount 1 | Phase .5");
        Section("Tremolo");
        PreFx("Trance Gate Saw",     "Sync 1 | Division .867 | Waveform .5 | Shape .1 | Amount 1 | Phase 0");
        PreFx("Dotted Pulse Pad",    "Sync 1 | Division .6 | Waveform 0 | Shape .5 | Amount .85 | Phase 0");
        PreFx("Ring-ish Tremolo",    "Rate 1 | Amount .9 | Waveform 0 | Shape 0 | Phase .1 | Mix .7");
        PreFx("Triplet Strobe",      "Sync 1 | Division .733 | Waveform .75 | Shape 0 | Amount 1 | Phase 0");
        Section("Random");
        PreFx("Insects In Stereo",   "Rate .9 | Amount .7 | Waveform 1 | Shape .1 | Phase .5");
        PreFx("Sixteenth Dice",      "Sync 1 | Division .867 | Waveform 1 | Shape 0 | Amount .85 | Phase .5");
        Section("Subtle");
        PreFx("Reverb Return Float", "Rate .25 | Amount .3 | Waveform 1 | Shape 1 | Phase .5");

        Section("Resonant & FX");
        Fl("Hardcore Hoover Jet",    FSaw,  1.8f, .95f,  .80f, .50f,  60, div: "1/1");
        Fl("Tuned Comb C",           FSine, 7.6f, .03f,  .92f, .60f,  40, hz: .1f);
        Fl("Reverse Zap",            FSaw,  0.6f, 1,    -.90f, .60f,   0, div: "1/8");
        Fl("Breathing Pipe",         FSine, 5,    .35f, -.85f, .45f, 120, hz: .06f);
        Section("Tempo-Synced");
        Fl("Breakdown Riser",        FSaw,  6,    1,     .75f, .50f,  90, div: "2/1");
        Fl("Techno Hat Phase",       FTri,  0.35f, .8f,  .55f, .50f, 180, div: "1/4D");
        Section("Hollow");
        Fl("Paper Tube Beat",        FTri,  1,    .55f, -.65f, .50f,  30, div: "1/2");
        Fl("Broken Phase Vocal",     FSine, 0.8f, .7f,  -.45f, .40f, 180, hz: .33f);
        Section("Vibrato & Chorus");
        Fl("Warped Dubplate",        FSine, 4.5f, .45f,  0,    1,     15, hz: .55f);
        Fl("Vaporwave Doubler",      FTri,  7,    .3f,   .1f,  .50f, 180, hz: .18f);
        Section("By Source");
        Fl("Reese Slow Burn",        FSine, 2.2f, .6f,   .5f,  .35f, 180, hz: .05f);
        Fl("Snare Roll Lift",        FTri,  1.5f, .9f,   .7f,  .45f,  90, div: "1/1");

        Section("Deep & Resonant");
        Ph("Tame Desert",            6, FSine,  650, .85f,  .55f, .50f,  70, hz: .22f);
        Ph("Black Hole Twelve",     12, FTri,   300, 1,     .85f, .50f, 180, hz: .03f);
        Ph("Vocal Tract",            4, FTri,  1100, .5f,   .85f, .60f,  20, div: "1/2");
        Section("Hollow");
        Ph("Glass Straw",            8, FSine, 2400, .45f, -.75f, .50f, 120, hz: .15f);
        Ph("Negative Funk",          4, FSine,  900, .8f,  -.6f,  .50f,   0, hz: .9f);
        Section("Tempo-Synced");
        Ph("Psytrance Spiral",      12, FSaw,  1500, .9f,   .8f,  .50f, 180, div: "4/1");
        Ph("Garage Organ Sweep",     6, FTri,   700, .7f,   .5f,  .45f,  90, div: "1/4D");
        Ph("Sixteenth Zipper",       8, FSaw,  1800, .7f,   .6f,  .50f,   0, div: "1/16");
        Section("Fast & FX");
        Ph("Ring Of Bees",           2, FSine, 3000, .6f,   .7f,  .50f, 180, hz: 8);
        Ph("Leslie In A Cave",       4, FSine,  450, .45f,  .3f,  .55f, 180, hz: 5.4f);
        Section("By Source");
        Ph("Hat Air Filter",         4, FTri,  4200, .5f,   .35f, .45f, 180, hz: .28f);
        Ph("808 Slow Turn",          2, FSine,  160, .4f,   .2f,  .30f,   0, hz: .08f);

        Section("Classic");
        Ch("Juno Button One Dream",  CClassic,  .45f, 0,     120, .50f, 180, hz: .5f, warmth: .3f);
        Ch("Vapor Mall",             CClassic,  .8f,  .15f,  160, .55f, 150, hz: .25f, warmth: .7f);
        Section("Ensemble");
        Ch("Synthwave Strings",      CEnsemble, .55f, 0,     150, .60f, 120, hz: .9f, warmth: .2f);
        Ch("Shoegaze Smear",         CEnsemble, 1,    .25f,  200, .70f, 180, hz: .4f, hpHz: 180, warmth: .4f);
        Ch("Frozen Choir Halo",      CEnsemble, .7f,  .1f,   190, .60f, 180, hz: .12f, hpHz: 350);
        Section("Vibrato");
        Ch("Cassette Belt Slip",     CVibrato,  .5f,  0,     100, 1,      0, hz: .7f, warmth: .8f);
        Ch("Nervous Lead",           CVibrato,  .3f,  0,     100, 1,     20, hz: 6.2f);
        Section("Feedback");
        Ch("Chrome Flutter",         CClassic,  .35f, -.75f, 170, .50f, 180, hz: 2.4f, hpHz: 120);
        Ch("Alien Ensemble",         CEnsemble, .6f,  .8f,   180, .50f,  90, hz: .17f, hpHz: 250);
        Section("Tempo-Synced");
        Ch("Eighth-Note Wobble",     CClassic,  .7f,  .2f,   140, .55f,  90, div: "1/8", warmth: .2f);
        Section("By Source");
        Ch("Wide Reese Top",         CEnsemble, .5f,  .1f,   200, .45f, 180, hz: .3f, hpHz: 220, warmth: .3f);
        Ch("Hyperpop Vocal Swarm",   CEnsemble, .4f,  .05f,  200, .50f, 180, hz: 1.7f, hpHz: 300);
    }

    private void MorePitch()
    {
        On("autoshift", 10);
        Section("Creative");
        PreFx("Hyperpop Plus Five", "Scale .25 | Amount 1 | Speed 0 | Shift .708 | Formant 0 | Formant Shift .6");
        PreFx("Slowed Demon",       "Scale .5 | Amount .8 | Speed .3 | Shift .292 | Formant 0 | Formant Shift .4");
        PreFx("Garage Chop Pitch",  "Scale .5 | Amount 1 | Speed .05 | Shift .792 | Formant 0 | Mix 1");
        PreFx("Minor Third Shadow", "Scale .5 | Amount 1 | Speed .2 | Shift .625 | Formant 1 | Mix .4");
        PreFx("Tiny Giant",         "Shift .25 | Formant 1 | Formant Shift .85 | Amount .9 | Speed .2 | Scale 0");
        PreFx("Doll House",         "Shift .75 | Formant 1 | Formant Shift .2 | Amount .9 | Speed .2 | Scale 0");
        Section("Scales");
        PreFx("Phrygian Drill Lock", "Custom Scale 1 | Key 0 | Note C 1 | Note C# 1 | Note D 0 | Note D# 1 | Note E 0 | Note F 1 | Note F# 0 | Note G 1 | Note G# 1 | Note A 0 | Note A# 1 | Note B 0 | Amount 1 | Speed .1 | Formant 1");
        PreFx("Root And Fifth Robot", "Custom Scale 1 | Key 0 | Note C 1 | Note C# 0 | Note D 0 | Note D# 0 | Note E 0 | Note F 0 | Note F# 0 | Note G 1 | Note G# 0 | Note A 0 | Note A# 0 | Note B 0 | Amount 1 | Speed 0 | Range 1");
        PreFx("One Note Drone",     "Custom Scale 1 | Key 0 | Note C 1 | Note D 0 | Note E 0 | Note F 0 | Note G 0 | Note A 0 | Note B 0 | Amount 1 | Speed .1 | Range 1 | Formant 1");
        Section("Vocal Tuning");
        PreFx("Trap Melody Glue",   "Key .818 | Scale .5 | Amount 1 | Speed .12 | Human .2 | Formant 1 | Skip Sibilants 1 | Det Sens .8");
        PreFx("Bedroom Pop Drift",  "Scale .25 | Amount .55 | Speed .6 | Human .7 | Formant 1 | Fine .54");
        PreFx("Reggaeton Shine",    "Scale .5 | Amount .95 | Speed .22 | Human .1 | Formant 1 | Formant Shift .54 | Skip Sibilants 1");

        // Shifter: Mode 0 pitch / .5 frequency / 1 ring; Coarse .5 + st/48.
        On("shifter", 30);
        Section("Pitch");
        PreFx("Sub shadow",         "Coarse .25 | Dry/Wet .35 | Tone .4");
        PreFx("Shimmer staircase",  "Coarse .75 | Delay 1 | Delay sync 1 | Division .5 | Feedback .72 | Tone .8 | Dry/Wet .35");
        PreFx("Downward spiral",    "Coarse .479 | Delay 1 | Delay sync 1 | Division .35 | Feedback .8 | Tone .7 | Dry/Wet .45");
        PreFx("Fifth in the fog",   "Coarse .646 | Window .8 | Delay 1 | Time .6 | Feedback .4 | Dry/Wet .35 | Tone .6");
        PreFx("Slow tape stop drag", "Coarse .5 | LFO amount .35 | Rate .25 | Window .5 | Dry/Wet 1");
        PreFx("Granular chipmunk",  "Coarse .75 | Window 0 | Dry/Wet 1");
        PreFx("Octave organ stack", "Coarse .75 | Wide 1 | Fine .51 | Window .6 | Dry/Wet .4");
        PreFx("Minor third dub",    "Coarse .5625 | Delay 1 | Delay sync 1 | Division .6 | Feedback .65 | Tone .5 | Dry/Wet .4");
        Section("Frequency");
        PreFx("Barber pole up",     "Mode .5 | Fine Hz .52 | Delay 1 | Time .5 | Feedback .8 | Dry/Wet .5");
        PreFx("Barber pole down",   "Mode .5 | Fine Hz .48 | Delay 1 | Time .5 | Feedback .8 | Dry/Wet .5");
        PreFx("Inharmonic hats",    "Mode .5 | Frequency .6 | Dry/Wet 1");
        PreFx("Detuned universe",   "Mode .5 | Fine Hz .58 | Wide 1 | Delay 1 | Time .75 | Feedback .55 | Dry/Wet .6");
        PreFx("Sinking snare",      "Mode .5 | Frequency .47 | Envelope 1 | Env Hz .4 | Attack .1 | Release .5");
        PreFx("Radio between stations", "Mode .5 | Frequency .55 | LFO Hz .03 | Rate .2 | Waveform 0 | Tone .6 | Dry/Wet .8");
        Section("Ring");
        PreFx("Techno bell drum",   "Mode 1 | Frequency .6 | Dry/Wet .5 | Tone .8");
        PreFx("Dalek handshake",    "Mode 1 | Frequency .51 | Drive 1 | Gain .3");
        PreFx("Clangorous pad",     "Mode 1 | Frequency .57 | Wide 1 | Delay 1 | Time .8 | Feedback .5 | Dry/Wet .45");
        PreFx("Triplet robot",      "Mode 1 | Frequency .54 | Sync 1 | Beat .6 | Waveform 1 | LFO Hz .05 | Dry/Wet .7");
        PreFx("Velocity metal",     "Mode 1 | Frequency .55 | Envelope 1 | Env Hz .7 | Attack 0 | Release .4 | Dry/Wet .6");
        PreFx("Rust in the bass",   "Mode 1 | Frequency .505 | Drive 1 | Gain .15 | Dry/Wet .35 | Tone .5");
    }

    private void MoreStutters()
    {
        On("beatrepeat", 11);
        Section("Stutters");
        PreFx("Footwork Reload",    "Interval .4 | Offset .125 | Grid .4 | Triplet 1 | Gate .375 | Chance .85 | Variation .333");
        PreFx("UKG Last Eighth",    "Interval .6 | Offset .875 | Grid .6 | Gate .125 | Chance .9 | Decay .2");
        PreFx("Trap Hat Machine",   "Interval .2 | Offset .125 | Grid .6 | Triplet 1 | Gate .125 | Chance .55 | Variation .5 | Mode 0 | Filter On 1 | Filter Type 1 | Filter Freq .813");
        Section("Glitch");
        PreFx("Breakcore Accident", "Interval 0 | Grid .4 | Gate .25 | Chance .45 | Variation 1 | Pitch .5 | Pitch Decay .167");
        PreFx("CD Skip",            "Interval .8 | Offset .5 | Grid .6 | Gate .5 | Chance .7 | Variation 0");
        PreFx("Loose Wire",         "Interval .2 | Grid .6 | Gate .0625 | Chance .35 | Variation .667 | Volume .417 | Mode .5");
        Section("Pitch");
        PreFx("Descending Ladder",  "Interval .8 | Offset .75 | Grid .4 | Gate .25 | Pitch Decay .333 | Decay .15");
        PreFx("Fourth Down Dub",    "Interval .6 | Offset .5 | Grid .2 | Gate .5 | Pitch .292 | Decay .5 | Mode 0 | Volume .417");
        PreFx("Slow-Mo Snare",      "Interval 1 | Offset .75 | Grid .4 | Gate .25 | Pitch 0 | Decay .25");
        Section("Filter");
        PreFx("Sub Thinning Fill",  "Interval .8 | Offset .75 | Grid .4 | Gate .25 | Filter On 1 | Filter Type 1 | Filter Freq .5 | Decay .1");
        PreFx("Muffled Neighbour",  "Interval .6 | Offset .25 | Grid .2 | Gate .75 | Filter On 1 | Filter Type 0 | Filter Freq .353 | Mode 0 | Chance .8");
        PreFx("Vocal Formant Stab", "Interval .4 | Offset .25 | Grid .6 | Gate .25 | Pitch .625 | Filter On 1 | Filter Freq .55 | Filter Width .1 | Chance .75");
        Section("Drums & Vocals");
        PreFx("Jungle Rinse",       "Interval .6 | Offset .625 | Grid .4 | Gate .375 | Chance .75 | Variation .333 | Pitch .583");
    }

    private void MoreMorphing()
    {
        void Fu(string name, int algorithm, string shape) => PreFx(name, $"Algorithm {FormattableString.Invariant($"{algorithm / 14.0:R}")} | {shape}");
        On("fusion", 29);
        Section("Fusion");
        Fu("Drum shaped choir",    2,  "Morph .55 | Detail .4 | Transient keep 1 | Transient amount .8 | Bleed .2");
        Fu("Rain through a chord", 7,  "Morph .75 | Ring .95 | Detail .8 | Gamma .6");
        Fu("Reese with a mouth",   9,  "Morph .7 | Detail .7 | Gamma .35 | Formant on 1 | Formant shift .55");
        Fu("Half guitar half engine", 0, "Morph .5 | X-fade .5 | Detail .5 | Morph low cut .2");
        Fu("Break inside a pad",   13, "Morph .7 | Detail .6 | Gamma .2 | Transient keep 1 | Transient amount .9 | Input A level .3");
        Fu("Spectral handover",    4,  "Morph .5 | X-fade 1 | Gamma .5 | Resolution .75");
        Fu("Frozen breath",        8,  "Morph .85 | Resolution .5 | Detail .1 | Gamma .8 | Morph high cut .7");
        Fu("Tiny voices",          11, "Morph .65 | Detail .9 | Gamma .5 | Formant on 1 | Formant shift .85 | Morph low cut .35");
        Fu("Kick wears the bass",  3,  "Morph .4 | Transient keep 1 | Transient mode 1 | Transient amount .95 | Morph high cut .5 | Dry/wet .8");
        Fu("Noise with manners",   5,  "Morph .85 | Crest .3 | Detail .35 | Gamma .7");
        Fu("Splintered phase",     14, "Morph .8 | Detail .6 | Gamma .7 | Resolution .25");
        Fu("Broken mirror",        10, "Morph .75 | Detail .9 | Gamma .6 | Resolution 0 | X-fade .2");
        Fu("Slow glass",           12, "Morph .9 | Detail .35 | Gamma .15 | Bleed .9 | Bleed release .8");
        Fu("Edges only",           8,  "Morph .6 | Detail 1 | Resolution .75 | Morph low cut .55 | Dry/wet .7");

        Section("Voice");
        Vo("Electro machine man",  bands: 12, q: 5, pitch: 24, attack: 1, release: 18, tilt: 4, unvoiced: .55f);
        Vo("French house talker",  bands: 20, lowHz: 150, highHz: 9000, q: 6, attack: 1, release: 25, tilt: 5, unvoiced: .3f, carrier: VTrack);
        Vo("Eight-band toy",       bands: 8, lowHz: 300, highHz: 3500, q: 9, pitch: 48, release: 60, tilt: 2, unvoiced: .1f);
        Vo("Helium android",       bands: 24, formant: 7, pitch: 48, release: 30, unvoiced: .45f);
        Vo("Ogre at the gate",     bands: 16, formant: -8, lowHz: 50, pitch: 12, release: 90, tilt: -2, unvoiced: .25f);
        Vo("Alien consonants",     bands: 32, q: 10, formant: 3, attack: .5f, release: 8, unvoiced: .9f, carrier: VNoise);
        Vo("Under the vocal",      bands: 24, pitch: 36, release: 70, unvoiced: .2f, mix: .35f);
        Section("Pads");
        Vo("Slow organ choir",     bands: 24, q: 7, attack: 60, release: 700, pitch: 36, tilt: 1, unvoiced: .1f);
        Vo("Wind that speaks",     bands: 32, q: 8, carrier: VNoise, attack: 40, release: 500, tilt: -3, unvoiced: .3f);
        Vo("Glass vowels",         bands: 32, lowHz: 400, highHz: 14000, q: 9, pitch: 60, attack: 15, release: 350, tilt: 6);
        Vo("Pad learns to sing",   bands: 28, q: 6, attack: 12, release: 220, carrier: VTrack, tilt: 3, unvoiced: .15f);
        Section("Drums & bass");
        Vo("Break through a bass", bands: 16, lowHz: 40, highHz: 6000, q: 4, attack: .5f, release: 45, pitch: 12, tilt: 0, unvoiced: .2f);
        Vo("Drum-gated synth",     bands: 20, lowHz: 60, highHz: 12000, q: 4, attack: .5f, release: 15, carrier: VTrack, tilt: 2, unvoiced: .1f);
        Vo("Hat-shaped static",    bands: 12, lowHz: 1000, highHz: 18000, q: 3, attack: .5f, release: 20, carrier: VNoise, tilt: 0, unvoiced: .5f);
        Vo("Growl translator",     bands: 32, lowHz: 60, highHz: 7000, q: 8, attack: 1, release: 28, formant: -3, pitch: 24, tilt: 5, unvoiced: .3f);
    }
}
