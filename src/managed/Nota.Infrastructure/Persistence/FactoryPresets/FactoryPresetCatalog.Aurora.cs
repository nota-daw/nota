// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Nota Aurora: two wavetables, two filters, the matrix and its own drive / chorus / reverb.
    private void MoreAurora()
    {
        On("aurora", 5);
        const string pad = "attack .55 decay .5 sustain .85 release .65 gain .72 ";
        const string pluck = "attack 0 decay .32 sustain 0 release .3 env2attack 0 env2sustain 0 ";
        const string bass = "osc1oct .333 mono 1 attack 0 release .15 unison 0 ";
        const string lead = "mono 1 attack .02 decay .4 sustain .8 release .28 ";
        const string two = "osc2on 1 ";
        const string wide = "unison .667 unidetune .3 unispread .9 ";
        const string wob = "lfo1depth 1 ";

        Section("Pads");
        Pre("Liquid Roller Pad",  pad + wide + "table 0 position .22 cutoff .48 fil1slope 1 lfo2rate .2 mtx3_3 .58 fxchorus .5 fxreverb .4 fxreverbmode .5");
        Pre("Neon Rain",          pad + two + "table 1 position .3 osc2table .333 osc2position .6 osc2level .5 osc2oct .667 cutoff .62 mtx3_2 .7 lfo2sync .143 fxreverb .55 fxreverbmode 1 unison .333");
        Pre("Melodic Afterhours", pad + wide + "table 0 position .5 cutoff .42 resonance .25 fil1slope 1 env2attack .7 env2decay .7 env2sustain .5 fil1env .72 fxreverb .45 fxreverbmode .5");
        Pre("Vowel Tide",         pad + "table .667 position .1 mtx3_2 .85 lfo2sync .143 lfo2depth .8 cutoff .7 unison .333 unispread .8 fxchorus .6 fxreverb .35");
        Pre("Frosted Window",     pad + two + "table 1 position .7 osc2table 1 osc2position .2 osc2level .6 osc2detune .6 fil1type .25 cutoff .4 attack .7 fxreverb .7 fxreverbsize .85 fxreverbmode 1");
        Pre("Tape Sunset",        pad + "table 0 position .4 cutoff .46 lfo1rate .3 mtx2_0 .506 fxdrive .35 fxdrivemode .5 fxchorus .55 unison .333 unidetune .45 fxtone .4");
        Pre("Blade Horizon",      pad + wide + "table 0 position .62 cutoff .38 resonance .2 env2attack .55 env2decay .65 env2sustain .4 fil1env .82 mtx4_3 .65 fxchorus .4 fxreverb .5 fxreverbmode .5 fxreverbsize .8");
        Pre("Pulse Cathedral",    pad + two + "table .333 position .3 osc1warpmode .75 warp .35 mtx3_1 .505 osc2table .333 osc2oct .333 osc2level .6 osc2position .7 cutoff .55 fxreverb .75 fxreverbmode .5 fxreverbsize 1 gain .6");
        Pre("Sidechained Bloom",  pad + wide + "table 0 position .55 cutoff .6 lfo1shape .333 lfo1sync .4286 lfo1depth 1 mtx2_5 .8 mtx2_3 .62 attack .3 fxreverb .35");
        Pre("Interstellar Dust",  pad + "table 1 position .5 osc1warpmode .5 warp .7 lfo1shape 1 lfo1rate .5 mtx2_2 .7 mtx7_6 .8 unison .5 unispread 1 cutoff .66 fxreverb .65 fxreverbsize .9");
        Pre("Hollow Moon",        pad + "table .333 position 0 fil1type .75 cutoff .5 resonance .5 fil1lfo .7 lfo1rate .12 lfo1depth .9 sublevel .4 subwave 1 fxchorus .5 fxreverb .4");
        Pre("Shoegaze Wall",      pad + wide + two + "table 0 position .75 osc2table 0 osc2position .8 osc2level .7 osc2semi .792 unidetune .55 cutoff .72 fxdrive .6 fxdrivemode .5 fxchorus .8 fxreverb .6 fxreverbmode .5 gain .5");
        Pre("Breathing Machine",  pad + "table .667 position .6 fil1type .5 cutoff .52 resonance .45 lfo1sync .143 lfo1depth 1 fil1lfo .78 mtx2_6 .75 unison .333 fxreverb .4 gain .85");

        Section("Bass");
        Pre("Neuro Teeth",        bass + two + "table .667 position .45 osc1warpmode 1 warp .7 osc2table .667 osc2position .7 osc2oct .333 osc2detune .58 osc2level .8 lfo1sync .5714 mtx2_2 .85 " + wob + "fil1type .5 cutoff .52 resonance .35 fil1lfo .7 fxdrive .7 fxdrivemode 1 sublevel .5 suboct .333 gain .6");
        Pre("Talking Robot",      bass + "table .667 position 0 lfo1sync .4286 mtx2_2 1 " + wob + "lfo1shape .333 cutoff .6 resonance .4 fil1type .5 fil1lfo .65 fxdrive .6 sublevel .6 suboct .333 gain .65");
        Pre("Riddim Stab",        bass + "table .333 position .8 osc1warpmode .25 warp .75 decay .22 sustain 0 env2decay .22 env2sustain 0 mtx1_2 .9 fil1env .75 cutoff .4 resonance .3 fxdrive .8 fxdrivemode 1 sublevel .7 suboct .333 gain .55");
        Pre("Colour Bass Chord",  "osc1oct .333 attack 0 release .3 unison .667 unidetune .4 unispread .9 table 1 position .4 mtx2_2 .8 lfo1sync .5714 " + wob + "cutoff .75 fil1type .25 fil2freq .8 fxdrive .5 fxchorus .5 fxreverb .3 sublevel .5 suboct .333 gain 1 resonance .3");
        Pre("Halftime Growl",     bass + two + "table .667 position .8 osc2table .333 osc2position .5 osc2level .7 osc2oct .333 osc1warpmode .5 warp .2 lfo1sync .2857 lfo1shape 0 mtx2_2 .1 fil1lfo .8 " + wob + "cutoff .45 resonance .5 fil1slope 1 fxdrive .65 gain .6");
        Pre("Pressure Sub",       bass + "table 0 position 0 osc1level .4 sublevel 1 suboct .333 subwave 0 cutoff .3 decay .6 sustain .9 fxdrive .25 gain .9");
        Pre("Foghorn 140",        bass + "table 0 position .8 unison .333 unidetune .15 cutoff .28 resonance .3 env2attack .3 env2decay .6 env2sustain .2 fil1env .85 fil1slope 1 attack .08 fxdrive .55 sublevel .6 suboct .333 gain .7");
        Pre("Bassline Warp",      bass + "table .333 position .5 osc1warpmode .75 warp .3 mtx1_0 .56 env2decay .25 env2sustain 0 fil1env .7 cutoff .5 resonance .35 decay .3 sustain .4 fxdrive .45 sublevel .5 suboct .333");
        Pre("Psy Roller",         bass + "table 0 position .66 decay .4 sustain 0 release .08 env2attack 0 env2decay .17 env2sustain 0 fil1env .92 cutoff .2 resonance .2 fil1slope 1 fil1key .5 gain 1");
        Pre("Hoover Undertow",    bass + two + "unison .667 unidetune .6 unispread .5 table 0 position .8 osc2table .333 osc2position .5 osc2level .7 osc2oct .167 mtx1_0 .44 env2decay .35 env2sustain 0 cutoff .6 fxdrive .5 fxchorus .6 gain .55");
        Pre("Metal Slab",         bass + "table 1 position .9 osc1warpmode .25 warp .9 decay .35 sustain .3 fil1type .5 cutoff .6 resonance .5 mtx1_2 .2 env2decay .3 env2sustain 0 fxdrive .8 fxdrivemode 1 sublevel .6 suboct .333 gain .55");
        Pre("Donk Table",         bass + "table 1 position .2 decay .5 sustain .2 env2decay .15 env2sustain 0 mtx1_0 .7 mtx1_2 .8 cutoff .5 resonance .5 fil1env .7 gain 1");

        Section("Leads");
        Pre("Hyper Saw",          lead + "table 0 position .72 unison 1 unidetune .5 unispread 1 mono 0 cutoff .92 fil1type .25 fil1slope 0 cutoff .2 fxreverb .3 fxdrive .2 gain .6");
        Pre("Plasma Lead",        lead + "table .333 position .7 osc1warpmode .25 warp .65 mtx6_2 .9 unison .333 cutoff .8 fxdrive .5 fxdrivemode 1 fxreverb .25 lfo1rate .6 mtx2_0 .504 gain .65");
        Pre("Future Chords",      "table 0 position .6 unison 1 unidetune .38 unispread .9 attack .04 decay .45 sustain .7 release .35 cutoff .62 fil1env .68 env2attack .15 env2decay .5 env2sustain .4 lfo1sync .5714 lfo1shape .333 lfo1depth .9 mtx2_5 .7 mtx2_3 .62 fxreverb .3 gain .62");
        Pre("Hardstyle Screech",  lead + "table .667 position .9 osc1warpmode 1 warp .85 fil1type .5 cutoff .72 resonance .7 lfo1rate .68 fil1lfo .62 fxdrive .95 fxdrivemode 1 gain .5");
        Pre("Rage Synth",         "table 0 position .8 osc1warpmode .25 warp .6 unison .667 unidetune .25 unispread .8 attack 0 decay .4 sustain .6 release .25 fil1type .25 cutoff .25 fxdrive .65 fxdrivemode .5 fxchorus .4 fxreverb .2 gain .55");
        Pre("Digital Shakuhachi", lead + "table .667 position .3 attack .15 cutoff .6 resonance .3 fil1type .5 fil1env .62 env2attack .1 env2decay .3 env2sustain .4 lfo1rate .58 mtx2_0 .507 mtx2_5 .6 fxreverb .45 gain .9");
        Pre("Glass Whistle",      lead + "table 1 position 0 osc1oct .667 lfo1rate .6 mtx2_0 .505 cutoff .7 fxreverb .5 fxreverbmode 1 attack .06 gain .75");
        Pre("Trance Pilot",       lead + "table 0 position .66 unison .667 unidetune .33 unispread .8 cutoff .7 resonance .2 fil1env .65 env2decay .5 env2sustain .4 fxreverb .4 fxreverbmode .5 gain .62");
        Pre("Bent Circuit",       lead + "table 1 position .6 osc1warpmode .5 warp .9 lfo1shape 1 lfo1sync .7143 lfo1depth 1 mtx2_2 .8 cutoff .75 fxdrive .4 gain .7");
        Pre("Ghost Formant",      lead + "table .667 position .2 lfo1rate .2 mtx2_2 .75 unison .333 unispread .9 cutoff .55 fxchorus .7 fxreverb .6 attack .1 release .5");
        Pre("Laser Harp",         "table 0 position .9 osc1warpmode .25 warp .8 attack 0 decay .55 sustain .3 release .45 fil1env .6 cutoff .85 fil1type 0 osc1oct .667 fxreverb .4 gain .6");
        Pre("Ravecore Fifths",    lead + two + "table 0 position .8 osc2table 0 osc2position .8 osc2semi .792 osc2level .8 unison .667 unidetune .5 mono 0 cutoff .75 mtx1_0 .47 env2decay .2 env2sustain 0 fxdrive .5 gain .5");
        Pre("Slow Motion Solo",   lead + "table 0 position .35 osc1warpmode .5 warp .3 attack .12 cutoff .5 resonance .3 mtx6_3 .8 lfo1rate .55 mtx2_0 .506 fxdrive .4 fxchorus .3 fxreverb .5 release .5");

        Section("Keys & Plucks");
        Pre("Progressive Pluck",  pluck + "table 0 position .6 unison .667 unidetune .2 unispread .8 cutoff .35 fil1env .82 env2decay .3 resonance .2 fxreverb .4 fxreverbmode .5 gain .8");
        Pre("Bubble Pop",         pluck + "table 0 position 0 decay .2 mtx1_0 .62 env2decay .12 osc1oct .667 cutoff .8 fxreverb .2 gain .95");
        Pre("Marble Run",         pluck + "table 1 position .4 osc1oct .667 decay .5 cutoff .7 mtx7_2 .8 mtx7_6 .9 fxreverb .35 gain 1");
        Pre("Trance Gate Pluck",  pluck + "table 0 position .7 unison .667 unidetune .3 decay .4 cutoff .4 fil1env .75 env2decay .25 lfo1sync .7143 lfo1shape .667 lfo1depth 1 mtx2_5 .8 fxreverb .35 gain .8");
        Pre("Deep Tech Stab",     pluck + "table 0 position .55 osc2on 1 osc2table 0 osc2position .5 osc2semi .625 osc2level .7 decay .3 cutoff .38 resonance .3 fil1env .72 env2decay .2 fil1slope 1 fxreverb .3 gain .8");
        Pre("Dub Echo Chord",     pluck + "table 0 position .75 osc2on 1 osc2table .333 osc2semi .792 osc2level .6 osc2position .5 decay .38 release .5 cutoff .34 resonance .45 fil1env .7 env2decay .3 fxdrive .3 fxreverb .7 fxreverbsize .8 gain .8");
        Pre("Neon Koto",          pluck + "table 1 position .8 decay .4 mtx1_0 .515 env2decay .08 cutoff .75 fil1env .6 osc1warpmode .5 warp .6 fxreverb .3");
        Pre("Synthwave Keys",     "table .333 position .45 unison .333 unidetune .35 attack .01 decay .5 sustain .45 release .35 cutoff .52 fil1env .7 env2decay .4 env2sustain .25 fxchorus .7 fxreverb .3 gain .75");
        Pre("Chip Dreams",        pluck + "table .333 position 0 decay .4 sustain .25 lfo1sync .8571 lfo1shape .667 lfo1depth 1 mtx2_0 .55 cutoff .95 fxchorus .3 fxreverb .25 gain .65");
        Pre("Garage Skank",       pluck + "table .333 position .3 osc2on 1 osc2table .333 osc2position .3 osc2semi .792 osc2level .8 decay .22 cutoff .5 resonance .2 fil1env .66 env2decay .16 fxchorus .3 gain .85");
        Pre("Broken Harpsichord", pluck + "table .333 position .9 decay .4 osc1warpmode .75 warp .85 mtx7_0 .503 fil1type .25 cutoff .35 fxdrive .3 fxreverb .25 gain .75");
        Pre("Tidal Keys",         "table .667 position .15 attack .02 decay .7 sustain .3 release .5 mtx1_2 .7 env2decay .6 env2sustain 0 cutoff .6 fxchorus .45 fxreverb .45 unison .333 gain 1");

        Section("Bells & Mallets");
        Pre("Permafrost Bell",    pluck + "table 1 position .55 osc1oct .667 decay .65 release .65 osc2on 1 osc2table 1 osc2position .9 osc2semi .792 osc2oct .667 osc2level .35 cutoff .85 fxreverb .7 fxreverbsize .9 fxreverbmode 1 gain .75");
        Pre("Jungle Kalimba",     pluck + "table 1 position .15 decay .42 mtx1_2 .85 env2decay .1 cutoff .65 fxreverb .25 gain .95");
        Pre("Data Bell",          pluck + "table 1 position 1 osc1warpmode .25 warp .85 decay .55 release .5 mtx1_2 .3 env2decay .35 cutoff .8 fxreverb .45 gain .7");
        Pre("Toy Satellite",      pluck + "table .333 position .2 osc1oct .833 decay .5 release .5 lfo1rate .7 mtx2_0 .51 cutoff .75 fxchorus .5 fxreverb .5 gain .75");
        Pre("Rusty Gamelan",      pluck + "table 1 position .7 osc2on 1 osc2table 1 osc2position .5 osc2semi .56 osc2detune .8 osc2level .7 decay .55 release .55 cutoff .7 fil1type .5 resonance .2 fxdrive .3 fxreverb .4");
        Pre("Drill Bell",         pluck + "table 1 position .35 osc1oct .667 decay .5 release .45 cutoff .55 mtx3_0 .505 lfo2rate .55 fxdrive .3 fxdrivemode .5 fxreverb .55 fxreverbmode .5 gain .85");

        Section("Textures & FX");
        Pre("Event Horizon",      pad + wide + "table .667 position .5 osc1oct .167 attack .85 cutoff .25 resonance .4 fil1slope 1 lfo1rate .08 fil1lfo .85 " + wob + "fxdrive .5 fxreverb .8 fxreverbsize 1 fxreverbmode .5 gain .8");
        Pre("Uplifter",           "table 0 position .8 unison 1 unidetune .8 unispread 1 attack .95 decay .9 sustain 1 release .3 env2attack .97 env2sustain 1 mtx1_0 .7 fil1env .85 cutoff .3 resonance .4 fxreverb .5 gain .7");
        Pre("Falling Satellite",  "table 1 position .8 attack 0 decay .9 sustain 0 release .7 env2attack 0 env2decay .9 env2sustain 0 mtx1_0 .85 mtx1_2 .9 lfo1rate .75 mtx2_0 .53 cutoff .8 fxreverb .6 gain .65");
        Pre("Modem Prayer",       pad + "table .333 position .5 lfo1shape 1 lfo1sync .8571 lfo1depth 1 mtx2_0 .75 mtx2_2 .9 attack .1 cutoff .7 fxreverb .55 fxreverbmode 1 gain .6");
        Pre("Glass Weather",      pad + "table 1 position .9 osc1oct .833 lfo1shape 1 lfo1rate .65 lfo1depth 1 mtx2_5 .75 mtx2_6 1 mtx7_2 1 fil1type .25 cutoff .5 fxreverb .8 fxreverbsize .9 gain .7");
        Pre("Engine Room",        "table .667 position .9 osc1oct .167 osc1warpmode 1 warp .9 attack .3 sustain 1 release .5 lfo1rate .78 " + wob + "fil1lfo .6 mtx2_5 .7 cutoff .4 fil1type .5 resonance .3 fxdrive .8 fxreverb .3 gain .7");
        Pre("Orbiting Choir",     pad + "table .667 position .35 lfo1rate .3 lfo1depth 1 mtx2_6 1 mtx3_2 .7 lfo2rate .4 cutoff .6 osc2on 1 osc2table .667 osc2oct .667 osc2position .6 osc2level .4 fxreverb .7 fxreverbmode .5");
        Pre("Glitch Lattice",     "table 1 position .5 osc1warpmode .75 warp .2 attack 0 decay .5 sustain .6 release .2 lfo1shape 1 lfo1sync .8571 lfo1depth 1 mtx2_2 1 mtx2_3 .8 mtx2_6 .9 lfo2shape .667 lfo2sync .7143 lfo2depth 1 mtx3_5 .85 cutoff .6 resonance .5 fxreverb .2");
        Pre("Sunken Radio",       pad + "table .333 position .6 fil1type .5 cutoff .55 resonance .5 lfo1shape 1 lfo1rate .55 mtx2_3 .6 mtx2_0 .505 fxdrive .7 fxdrivemode .5 fxtone .3 fxreverb .4 gain .75");
        Pre("Heat Death",         pad + two + "table 0 position .3 osc1oct 0 osc2table .667 osc2oct .333 osc2position .5 osc2level .5 attack .8 release .85 cutoff .32 lfo1rate .1 mtx2_1 .53 fil1lfo .65 fxdrive .4 fxreverb .9 fxreverbsize 1 fxreverbmode .5 gain .55");
        Pre("Zipper Storm",       "table 0 position 1 osc1warpmode .25 warp 1 lfo1shape .667 lfo1rate .85 lfo1depth 1 mtx2_1 .7 mtx2_0 .6 attack .2 sustain .9 release .4 cutoff .7 fil1type .5 fxdrive .6 fxdrivemode 1 fxreverb .4 gain .5");
        Pre("Northern Static",    pad + "table 1 position .95 osc1oct .833 unison 1 unidetune 1 unispread 1 cutoff .35 fil1type .25 fil1lfo .7 lfo1rate .15 " + wob + "fxchorus .8 fxreverb .85 fxreverbsize .9 fxreverbmode 1 gain .55");

        Section("Pads");
        Pre("Prog House Sunrise", pad + wide + two + "table 0 position .45 osc2table 0 osc2position .6 osc2oct .667 osc2level .35 cutoff .35 fil1slope 1 env2attack .9 env2decay .8 env2sustain .6 fil1env .8 fxreverb .5 gain .7");
        Section("Bass");
        Pre("Tearout Lash",       bass + two + "table .667 position 1 osc1warpmode .25 warp .8 osc2table 1 osc2position .7 osc2oct .333 osc2level .7 lfo1shape .333 lfo1sync .7143 " + wob + "mtx2_2 1 fil1type .5 fil1lfo .75 cutoff .55 resonance .45 fxdrive .9 fxdrivemode 1 sublevel .5 suboct .333 gain .5");
        Pre("Soft Clip Log",      bass + "table 0 position .1 decay .45 sustain 0 release .3 env2attack 0 env2decay .15 env2sustain 0 mtx1_0 .6 fxdrive .6 fxdrivemode .5 cutoff .45 fil1env .6 gain .95");
        Section("Leads");
        Pre("Broken Vocoder",     "table .667 position .5 osc1warpmode .75 warp .3 lfo1shape 1 lfo1sync .5714 lfo1depth 1 mtx2_2 1 attack .02 decay .5 sustain .8 release .2 fil1type .5 cutoff .6 resonance .4 unison .333 fxdrive .4 fxchorus .5 gain .85");
        Pre("Kawaii Square",      lead + "table .333 position .05 osc1oct .667 mono 0 mtx1_0 .47 env2attack 0 env2decay .08 env2sustain 0 lfo1rate .65 mtx2_0 .506 cutoff .85 fxchorus .3 fxreverb .2 gain .62");
        Section("Keys & Plucks");
        Pre("Plugg Keys",         pluck + "table 1 position .25 decay .55 release .6 osc1oct .667 lfo1rate .5 mtx2_0 .508 cutoff .7 fxchorus .6 fxreverb .6 fxreverbmode .5 gain 1");
        Section("Textures & FX");
        Pre("Reverse Cymbal Sky", "table 1 position 1 unison 1 unidetune 1 unispread 1 osc1oct 1 attack .85 decay .2 sustain 0 release .1 env2attack .85 env2sustain 0 fil1type .25 cutoff .6 fil1env .3 fxreverb .6 gain .7");
        Section("Bells & Mallets");
        Pre("Ghost Vibraphone",   pluck + "table 1 position .1 decay .68 release .6 lfo1rate .6 lfo1depth .8 mtx2_5 .7 cutoff .55 fxchorus .2 fxreverb .5 fxreverbmode 1 gain .95");
    }
}
