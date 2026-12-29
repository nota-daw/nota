// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Nota Pentad: oa… / ob… are oscillators A and B, wm… the wheel mod, pm… the poly mod.
    private void MorePentad()
    {
        On("pentad", 14);
        const string pad = "aattack .55 adecay .6 asustain .9 arelease .65 fattack .55 fdecay .65 fsustain .55 frelease .65 ";
        const string pluck = "aattack 0 asustain 0 arelease .35 fattack 0 fsustain 0 frelease .35 ";
        const string mono = "voicemode 1 ", uni = "voicemode .5 ";

        Section("Pads");
        Pre("Blade City",         pad + "oaoct .333 oboct .667 obfine .56 mixb .7 cutoff .42 reso .2 fenvamt .45 fattack .7 fdecay .8 fsustain .35 drift .5 spread .8 volume .75");
        Pre("Dub Techno Haze",    pad + "obsemi .625 mixb .7 mixnoise .12 cutoff .4 reso .4 fenvamt .2 lforate .3 lfoamt .3 wmfilter 1 wmfreqa 0 wmfreqb 0 volume .85");
        Pre("Shoreline Poly",     pad + "oasaw 0 oapulse 1 oapw .3 obtri 1 obsaw 0 oboct 1 mixb .4 cutoff .55 fenvamt .2 lforate .45 lfoamt .25 wmpwa 1 wmfreqa 0 wmfreqb 0 spread .9 volume .78");
        Pre("Ambient Fifths",     pad + "obsemi .792 mixb .6 cutoff .45 reso .1 fenvamt .3 aattack .75 arelease .85 drift .6 spread 1 volume .75");
        Pre("Glasshouse",         pad + "oasaw 0 oapulse 1 oapw .12 obsaw 0 obpulse 1 obpw .88 obfine .58 cutoff .65 reso .3 fenvamt .15 spread .8 volume .72");
        Pre("Slow Poly Mod",      pad + "pmoscb .15 pmfreqa 1 oblofreq 1 obfine .5 oboct .333 mixb 0 cutoff .5 fenvamt .35 spread .7 volume .85");
        Pre("Trance Bed",         pad + "obfine .6 cutoff .6 reso .15 fenvamt .2 aattack .25 arelease .5 drift .4 spread 1 mixb .8 volume .68");

        Section("Bass");
        Pre("House Bass Five",    mono + pluck + "oaoct .333 oboct .333 oasaw 0 oapulse 1 obsaw 1 mixb .5 cutoff .33 reso .25 fenvamt .55 fdecay .38 adecay .42 volume .85");
        Pre("Jungle Sub Growl",   mono + "oaoct .333 oboct 0 obfine .53 mixb .9 cutoff .35 reso .35 fenvamt .3 fdecay .5 fsustain .2 pmoscb .12 pmfilter 1 glide .3 arelease .15 volume .8");
        Pre("Acid Prophet",       mono + "oaoct .333 mixb 0 cutoff .32 reso .82 fenvamt .6 fdecay .4 fsustain 0 glide .25 arelease .12 asustain .8 volume .75");
        Pre("Unison Trunk Rattle",uni + "unidetune .5 oaoct .333 oboct 0 cutoff .38 reso .15 fenvamt .35 fdecay .45 fsustain .2 arelease .2 volume .68");
        Pre("Techno Tom Bass",    mono + pluck + "oaoct 0 oboct 0 oasaw 0 oapulse 1 oapw .5 cutoff .28 reso .5 fenvamt .65 fdecay .25 adecay .4 volume .95");
        Pre("Electro Bass Sync",  mono + "oasync 1 oaoct .333 oboct 0 pmenv .5 pmfreqa 1 cutoff .5 reso .2 fenvamt .4 fdecay .3 fsustain .1 mixb .5 arelease .12 volume .75");

        Section("Leads");
        Pre("Vapor Solo",         mono + "obfine .56 cutoff .55 reso .3 fenvamt .3 fdecay .6 fsustain .4 glide .45 lforate .6 lfoamt .08 wmfreqa 1 arelease .5 volume .78");
        Pre("Razor Hook",         mono + "oapulse 1 oapw .15 obpulse 1 obpw .8 oboct 1 mixb .4 cutoff .78 reso .1 fenvamt .15 glide .2 volume .66");
        Pre("Acid Rave Lead",     uni + "unidetune .55 obsemi .792 cutoff .6 reso .5 fenvamt .4 fdecay .35 fsustain .3 glide .3 volume .6");
        Pre("Hoover Prophet",     uni + "unidetune .75 oasaw 1 oapulse 1 oapw .3 oboct .333 obsaw 1 lforate .55 lfoamt .3 wmpwa 1 wmfreqa 0 wmfreqb 0 cutoff .72 fenvamt .1 glide .4 volume .55");
        Pre("Theremin Five",      mono + "oasaw 0 oapulse 0 obsaw 0 obtri 1 mixa 0 mixb .9 obfine .5 cutoff .6 glide .7 lforate .62 lfoamt .1 aattack .3 arelease .5 volume .95");
        Pre("Cold Sync Cry",      mono + "oasync 1 pmenv .7 pmfreqa 1 mixb 0 fattack .3 fdecay .7 fsustain .2 cutoff .7 reso .25 glide .25 volume .75");
        Pre("Minor Stack Lead",   "obsemi .625 mixb .8 cutoff .6 reso .2 fenvamt .3 fdecay .4 fsustain .4 aattack .03 arelease .3 volume .68");

        Section("Keys & Plucks");
        Pre("Deep House Chord",   pluck + "obsemi .625 mixb .7 cutoff .36 reso .25 fenvamt .45 fdecay .4 adecay .48 velfilt .8 volume .85");
        Pre("Lo-Fi Poly Keys",    "oasaw 0 oapulse 1 oapw .4 obtri 1 obsaw 0 mixb .8 cutoff .45 fenvamt .25 fdecay .5 fsustain .2 adecay .6 asustain .35 drift 1 lforate .45 lfoamt .05 velamp .7 volume .85");
        Pre("Synthwave Pluck",    pluck + "obfine .58 oboct 1 mixb .5 cutoff .4 reso .3 fenvamt .55 fdecay .42 adecay .5 arelease .5 spread .8 volume .75");
        Pre("Italo Organ",        "oasaw 0 oapulse 1 obsaw 0 obpulse 1 oboct 1 mixb .5 cutoff .6 fenvamt .2 fdecay .25 fsustain .2 adecay .3 asustain .6 arelease .1 volume .75");
        Pre("Broken Toy Poly",    pluck + "oasaw 0 obsaw 0 obtri 1 pmoscb .35 pmfreqa 1 oapulse 1 obsemi .6 drift 1 adecay .45 cutoff .6 volume .85");
        Pre("Pizz Machine",       pluck + "cutoff .5 reso .1 fenvamt .35 fdecay .25 adecay .32 arelease .2 mixnoise .1 volume .85");
        Pre("Trance Pluck Five",  uni + pluck + "unidetune .4 cutoff .38 reso .2 fenvamt .65 fdecay .4 adecay .45 volume .65");
        Pre("Muted Wah Keys",     pluck + "oapulse 1 oasaw 0 oapw .25 mixb .3 cutoff .35 reso .7 fenvamt .5 fattack .15 fdecay .35 adecay .5 volume .85");
        Pre("Glass Clav",         pluck + "oasync 1 oapulse 1 oasaw 0 oasemi .792 cutoff .7 reso .2 fenvamt .3 fdecay .3 adecay .4 arelease .12 mixb .2 volume .8");
        Pre("Rave Chord Memory",  "obsemi .792 mixb .9 oaoct .667 oboct .667 oapulse 1 cutoff .6 reso .2 fenvamt .3 fdecay .3 fsustain .1 adecay .4 asustain .2 arelease .15 volume .68");

        Section("Brass");
        Pre("Neon Horns",         "obfine .57 cutoff .38 reso .15 fenvamt .55 fattack .2 fdecay .55 fsustain .4 aattack .12 arelease .35 spread .7 volume .7");
        Pre("Funeral Brass",      "oaoct .333 oboct .333 obfine .55 cutoff .3 reso .1 fenvamt .45 fattack .45 fdecay .7 fsustain .5 aattack .35 arelease .5 drift .6 volume .82");
        Pre("Afrobeat Stabs",     "obsaw 1 oboct 1 mixb .5 cutoff .45 reso .2 fenvamt .5 fattack .05 fdecay .28 fsustain .15 adecay .35 asustain .3 arelease .12 volume .76");
        Pre("Cracked Trumpet",    mono + "pmoscb .08 pmfreqa 1 obfine .7 mixb 0 cutoff .42 reso .3 fenvamt .5 fattack .15 fdecay .45 fsustain .5 aattack .08 glide .15 volume .85");
        Pre("Swell Section",      "oboct .333 cutoff .25 fenvamt .7 fattack .7 fdecay .6 fsustain .3 aattack .45 arelease .45 reso .25 spread .8 volume .78");

        Section("Textures & FX");
        Pre("Broken Satellite",   "pmoscb .6 pmfreqa 1 pmfilter 1 obsemi .75 obtri 1 obsaw 0 mixb 0 cutoff .55 reso .4 aattack .3 arelease .7 lforate .7 lfoamt .2 volume .75");
        Pre("Acid Rain",          pluck + "lfosquare 1 lfotri 0 lforate .8 lfoamt .5 wmfilter 1 wmfreqa 0 wmfreqb 0 cutoff .45 reso .75 adecay .6 volume .72");
        Pre("Tractor Beam",       "lfosaw 1 lfotri 0 lforate .7 lfoamt .4 wmfreqa 1 wmfreqb 1 cutoff .6 reso .3 aattack .2 arelease .6 volume .72");
        Pre("Metal Choir",        pad + "pmoscb .3 pmfreqa 1 obsemi .792 oboct 1 obtri 1 obsaw 0 mixb 0 oasaw 0 oapulse 1 cutoff .55 reso .4 spread 1 volume .8");
        Pre("Noise Tide",         pad + "mixa 0 mixb 0 mixnoise 1 noisecolor 1 cutoff .4 reso .7 keytrk 1 fenvamt .4 aattack .7 arelease .8 volume .95");
        Pre("Audio Rate Filter",  "pmoscb .7 pmfilter 1 obsemi .6 mixb .2 cutoff .4 reso .5 fenvamt .3 fdecay .6 fsustain .3 volume .75");
        Pre("Rising Panic",       uni + "unidetune .9 fattack 1 fenvamt .8 cutoff .2 reso .5 aattack .5 asustain 1 pmenv .4 pmfreqa 1 lforate .75 lfoamt .1 volume .6");
        Pre("Dial Tone Garden",   "oasaw 0 obsaw 0 obtri 1 mixa 0 mixb .8 lfosquare 1 lfotri 0 lforate .75 lfoamt .35 wmfreqb 1 wmfreqa 0 cutoff .7 arelease .4 volume .85");
        Pre("Subharmonic Dread",  "oaoct 0 oboct 0 obfine .62 obsemi .25 mixb .9 cutoff .28 reso .5 fenvamt .25 fattack .6 aattack .4 asustain 1 arelease .7 drift 1 volume .9");
        Pre("Radio Chaos",        "lfosync 0 pmoscb 1 pmfreqa 1 pmpwa 1 oapulse 1 obsemi .9 obfine .8 mixb .1 cutoff .65 reso .3 mixnoise .2 adecay .5 asustain .5 volume .68");

        Section("Percussion");
        Pre("Five Voice Kit",     pluck + "mixa 0 mixb 0 mixnoise 1 cutoff .45 reso .6 keytrk 1 fenvamt .5 fdecay .22 adecay .28 arelease .15 volume 1");
        Pre("Poly Tom",           pluck + "oaoct 0 oasaw 0 obsaw 0 obtri 1 oboct 0 mixa 0 mixb 1 pmenv .6 pmfreqa 1 cutoff .3 reso .95 fenvamt .3 fdecay .25 adecay .42 volume 1");
        Pre("Ring Clank",         pluck + "pmoscb .9 pmfreqa 1 obsemi .7 oboct 1 oaoct 1 mixb 0 cutoff .75 adecay .28 arelease .25 volume .85");
        Pre("Snap Trap",          pluck + "mixnoise .8 mixa .3 mixb 0 cutoff .7 reso .15 fenvamt .3 fdecay .18 adecay .24 arelease .15 volume .85");

        Section("Bells & Mallets");
        Pre("Prophet Of Glass",   pluck + "oasaw 0 obsaw 0 obtri 1 pmoscb .25 pmfreqa 1 obsemi .792 oboct 1 oapulse 0 mixa .9 oasaw 1 cutoff .55 fenvamt .3 fdecay .5 adecay .65 arelease .65 spread 1 volume .8");
        Pre("Slow Gong",          "obtri 1 obsaw 0 pmoscb .45 pmfreqa 1 obsemi .56 oaoct .333 oboct .333 mixb .2 cutoff .5 fenvamt .3 fdecay .8 fsustain 0 aattack .02 adecay .85 asustain 0 arelease .8 volume .85");
        Pre("Mallet Factory",     pluck + "oasaw 0 obsaw 0 obtri 1 mixa 0 mixb 1 cutoff .45 reso .5 keytrk 1 fenvamt .35 fdecay .2 adecay .4 arelease .35 volume .95");

        Section("Sequences");
        Pre("Motorik Sixteenth",  pluck + "lfosync 1 lforate .846 lfosquare 1 lfotri 0 lfoamt .35 wmfilter 1 wmfreqa 0 wmfreqb 0 cutoff .4 reso .35 fenvamt .3 asustain .8 volume .75");
        Pre("Synced Triplet Wah", "lfosync 1 lforate .769 lfoamt .55 wmfilter 1 wmfreqa 0 wmfreqb 0 cutoff .42 reso .6 fenvamt .1 asustain 1 volume .75");
        Pre("Bar Long Sweep",     "lfosync 1 lforate .231 lfosaw 1 lfotri 0 lfoamt .7 wmfilter 1 wmfreqa 0 wmfreqb 0 cutoff .45 reso .45 obfine .58 fenvamt 0 asustain 1 arelease .5 volume .7");

        Section("Leads");
        Pre("Nylon Laser",        mono + "oasync 1 oapulse 1 lforate .3 lfoamt .4 wmfreqa 1 wmfreqb 0 cutoff .8 reso .1 mixb 0 glide .1 volume .75");
        Pre("Whisper Lead",       mono + "mixnoise .35 noisecolor 0 oasaw 0 oapulse 1 oapw .5 mixb .2 cutoff .5 reso .5 keytrk 1 fenvamt .15 aattack .15 arelease .4 glide .3 volume .82");
        Section("Pads");
        Pre("Tremolo Strings Five", pad + "lfosquare 0 lforate .65 lfoamt .15 wmfilter 1 wmfreqa 1 wmfreqb 1 obfine .6 oboct 1 cutoff .58 fenvamt .2 spread .9 volume .7");
        Pre("Tape Worn Pad",      pad + "drift 1 lforate .35 lfoamt .06 wmfreqa 1 wmfreqb 1 cutoff .38 reso .05 mixnoise .08 fenvamt .3 volume .82");
        Section("Bass");
        Pre("Phantom Pedal",      mono + "oaoct 0 oasaw 0 obsaw 0 obtri 1 oapulse 1 oboct 0 mixa .3 mixb 1 cutoff .3 fenvamt .15 adecay .6 asustain .8 arelease .35 glide .35 volume .98");
        Pre("Chorus Bass Five",   uni + pluck + "unidetune .25 oaoct .333 oboct .333 oapulse 1 oasaw 0 cutoff .42 reso .3 fenvamt .5 fdecay .35 adecay .45 asustain .3 spread .6 volume .68");
    }
}
