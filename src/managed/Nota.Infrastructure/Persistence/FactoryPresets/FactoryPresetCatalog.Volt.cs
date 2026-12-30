// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Nota Volt: two analog-style oscillators and noise into two filters, with the matrix.
    private void MoreVolt()
    {
        On("volt", 6);
        const string pluck = "attack 0 sustain 0 release .28 fattack 0 fsustain 0 ";
        const string pad = "attack .6 sustain .85 release .65 fattack .5 frelease .6 ";
        const string bass = "osc1octave .333 osc2octave .333 mono 1 attack 0 release .15 fattack 0 ";

        Section("Bass");
        Pre("Warehouse Pulse",  bass + "osc1wave .333 osc1pw .25 osc2level 0 fil1freq .26 fil1reso .35 fil1env .8 fil1slope 1 fdecay .22 fsustain 0 decay .3 sustain 0 fildrive .45 drive .3");
        Pre("Jungle Reese",     bass + "osc2detune .66 osc1octave .333 univoices .667 unison .5 unispread .6 fil1type .33 fil1freq .12 fil1tof2 0 lfo1rate .22 mtx2_1 .52 fil1env .5 sustain .9 drive .35 fil2freq .5 volume .7");
        Pre("Slap House Bass",  bass + "osc1wave .333 osc2wave 0 osc2octave .5 osc2level .5 decay .32 sustain .15 fil1freq .35 fil1reso .3 fil1env .85 fdecay .2 fsustain .1 fildrive .3 mtx1_0 .515");
        Pre("Broken Beat Moog", bass + "osc1wave .667 osc1shape .4 osc2wave .333 osc2level .5 fil1freq .3 fil1reso .25 fil1env .72 fdecay .38 fsustain .15 decay .45 sustain .5 glide .3 fildrive .5");
        Section("Leads");
        Pre("Hoover 91",        "osc1wave 0 osc2wave .333 osc2octave .333 osc2pw .3 osc2level .8 univoices 1 unison .75 unispread .8 mono 1 glide .4 mtx1_0 .45 fattack 0 fdecay .3 fsustain 0 fil1freq .72 fil1env .5 drive .3 volume .65");
        Pre("Acid Scream",      "osc1wave 0 osc2level 0 mono 1 glide .35 fil1freq .35 fil1reso .9 fil1env .88 fil1slope 1 fdecay .3 fsustain .1 fildrive .8 drive .7 sustain .9 release .12 volume .6");
        Pre("Euphoric Stack",   "osc1octave .5 osc2octave .667 osc2detune .58 osc2level .6 univoices 1 unison .45 unispread 1 attack .02 sustain .8 release .4 fil1freq .82 fil1env .55 fil2type .33 volume .62");
        Pre("Drift Duet",       "osc1wave .667 osc2wave .333 osc2semi .792 osc2level .45 mono 1 glide .4 lfo1rate .1 mtx2_1 .51 vibamt .3 vibrate .5 fil1freq .6 fil1env .6 release .4 sustain .8");
        Pre("Square Dance",     "osc1wave .333 osc1pw .35 osc2wave .333 osc2octave .667 osc2pw .65 osc2level .4 mono 1 glide .15 decay .3 sustain .5 release .12 fil1freq .7 fil1env .62 fdecay .25");
        Section("Pads");
        Pre("Dawn Service",     pad + "osc1wave 0 osc2wave .667 osc2octave .667 osc2level .5 univoices .667 unison .4 unispread .9 fil1freq .4 fil1reso .15 fil1env .68 fattack .7 fdecay .6 fsustain .5 mtx3_5 .7 lfo2rate .15");
        Pre("Dub Techno Veil",  pad + "osc1wave 0 osc2semi .625 osc2level .6 noise .12 noisecolor .2 fil1type .66 fil1freq .45 fil1reso .35 fil1env .5 lfo1rate .15 fil1lfo .72 lfo1depth .8 volume .95");
        Pre("Pulse Width Rain", pad + "osc1wave .333 osc1pw .2 osc2wave .333 osc2pw .75 osc2detune .6 osc2level .8 univoices .333 unison .5 unispread 1 fil1freq .55 fil1env .5 fil1type 0 mtx3_2 .6 lfo2rate .28");
        Pre("Sub Zero Strings", pad + "attack .4 osc1octave .5 osc2octave .667 osc2detune .57 osc2level .7 fil1type .33 fil1freq .3 fil1env .5 fil1reso .1 univoices .667 unison .55 unispread 1 vibamt .1 volume .75");
        Pre("Vaporous Fifth",   pad + "osc1wave .667 osc2wave .667 osc2semi .792 osc2level .7 noise .08 lfo1rate .33 mtx2_0 .506 fil1freq .5 fil1env .55 release .8 unison .4 univoices .333 volume .85");
        Section("Keys & Plucks");
        Pre("Minimal Blip",     pluck + "osc1wave 1 osc2level 0 decay .18 release .12 mtx1_0 .6 fdecay .08 fil1freq .7 osc1octave .667 volume .95");
        Pre("Chord Memory",     pluck + "osc1wave 0 osc2semi .625 osc2level .8 osc2detune .53 decay .38 fil1freq .3 fil1reso .3 fil1env .82 fdecay .3 fil1slope 1 fildrive .3");
        Pre("Italo Pluck",      pluck + "osc1wave .333 osc1pw .3 osc2wave 0 osc2octave .667 osc2level .5 decay .32 fil1freq .4 fil1reso .25 fil1env .8 fdecay .22 univoices .333 unispread .8 unison .3");
        Pre("Rubber Marimba",   pluck + "osc1wave .667 osc2wave 1 osc2octave .833 osc2level .35 decay .28 fdecay .1 fil1freq .5 fil1env .75 velamp .8 volume .95");
        Pre("Organ House",      "osc1wave 1 osc2wave 1 osc2octave .667 osc2semi .5 osc2level .7 osc1shape .3 attack 0 decay .3 sustain .55 release .1 mtx1_0 .53 fattack 0 fdecay .06 fsustain 0 fil1freq .75 volume .85");
        Section("Bells & Mallets");
        Pre("Aluminium Bell",   pluck + "osc1wave 1 osc2wave .667 osc2octave .833 osc2semi .77 osc2level .4 decay .62 release .6 osc1octave .667 fil1freq .8 fil1env .5 unispread .8 univoices .333 unison .15 volume .8");
        Section("Textures & FX");
        Pre("Pump Room",        "osc1octave .333 noise .3 noisecolor .5 lfo1sync .4286 lfo1shape .333 lfo1depth 1 mtx2_4 .85 mtx2_2 .75 fil1freq .4 fil1reso .3 sustain 1 release .4 drive .3");
        Pre("Broken Turbine",   "osc1wave .333 osc2wave 0 osc2semi .56 osc2level .8 lfo1shape .667 lfo1rate .72 lfo1depth 1 mtx2_0 .56 fil1type .66 fil1freq .5 fil1reso .6 fil1lfo .7 fildrive .6 sustain 1 attack .3 release .5 volume .75");
        Pre("Snowblind",        "osc1level 0 osc2level 0 noise 1 noisecolor .9 fil1type .66 fil1freq .6 fil1reso .75 fil1key 1 lfo1rate .2 fil1lfo .62 attack .6 sustain .9 release .7 volume 1");
        Pre("Random Voltage",   "osc1wave .667 osc2level 0 lfo1shape 1 lfo1sync .7143 lfo1depth 1 mtx2_0 .7 mtx2_2 .75 mtx2_5 .9 fil1freq .5 fil1reso .45 decay .4 sustain .6 release .2 volume .85");
        Pre("Dive Alarm",       "osc1wave 0 osc2wave .333 osc2semi .792 osc2level .6 lfo1shape .333 lfo1rate .38 lfo1depth 1 mtx2_0 .68 fil1freq .65 fil1reso .3 drive .5 mono 1 sustain 1 release .3 volume .65");
        Pre("Gravity Well",     "osc1octave .167 osc2octave .333 osc2detune .6 osc2level .8 univoices 1 unison .8 unispread 1 attack .85 sustain 1 release .8 fattack .9 fdecay .9 fsustain .6 fil1freq .2 fil1reso .4 fil1env .85 drive .4 volume .75");
        Pre("Steam Valve",      "osc1level .2 osc2level 0 noise .9 noisecolor 1 fil1type .33 fil1freq .4 fil1env .85 fattack 0 fdecay .5 fsustain 0 attack 0 decay .5 sustain 0 release .4 mtx1_5 .8 fil1reso .4");
    }
}
