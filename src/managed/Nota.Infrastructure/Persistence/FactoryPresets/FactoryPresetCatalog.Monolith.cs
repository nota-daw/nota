// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Nota Monolith: ranges LO..2' 0/.2/.4/.6/.8/1 · waves tri/shark/saw/square/wide/narrow in
    // the same steps · tunes ±7 st around .5 (fifth up = 1). Oscillator 3 as an LFO: osc3kbd 0.
    private void MoreMonolith()
    {
        On("monolith", 13);
        const string o2 = "mix2on 1 ", o3 = "mix3on 1 ";
        const string pluck = "asustain 0 fsustain 0 decayon 1 aattack 0 fattack 0 ";
        const string low = "o1range .4 o2range .4 o3range .4 ";
        const string lfo = "osc3kbd 0 o3range 0 modwheel 1 modmix 0 ";

        Section("Pads");
        Pre("Mono Cloud",        o2 + o3 + "o1wave .4 o2wave .4 o2tune .515 o3wave 0 o3range .4 mix2lvl .7 mix3lvl .6 cutoff .42 emph .2 contour .5 fattack .7 fdecay .7 fsustain .6 aattack .7 asustain 1 adecay .8 decayon 1 volume .8");
        Pre("Unison Fog",        "unison 1 unidetune .7 o1wave .4 cutoff .45 contour .4 fattack .5 aattack .6 asustain .9 adecay .75 decayon 1 volume .7");
        Pre("Drifting Fifth",    o2 + "drift .8 o1wave 0 o2wave .2 o2tune 1 mix2lvl .6 cutoff .5 contour .45 fattack .6 fsustain .7 aattack .6 adecay .7 decayon 1 volume .85");
        Pre("Slow Shutter Pad",  o2 + lfo + "filtmodon 1 o3wave 0 o3tune .3 o1wave .4 o2wave .6 o2tune .52 cutoff .45 contour .3 aattack .5 asustain 1 adecay .7 decayon 1 modwheel .6 volume .75");
        Pre("Noise Horizon",     "noiseon 1 noiselvl .5 noisetype 1 o1wave 0 cutoff .4 emph .5 contour .55 fattack .8 fdecay .8 fsustain .5 aattack .7 adecay .8 decayon 1 volume .85");

        Section("Bass");
        Pre("Techno Rumble Bass",low + o2 + "o1wave .4 o2range .2 o2wave 0 mix2lvl 1 cutoff .28 emph .3 contour .35 fdecay .3 fsustain .1 adecay .4 asustain .4 feedback .5 volume .85");
        Pre("Offbeat Bass",      low + pluck + "o1wave .6 cutoff .32 emph .25 contour .62 fdecay .3 adecay .35 volume .9");
        Pre("Slap House Mono",   low + pluck + o2 + "o1wave .6 o2wave .4 o2range .6 mix2lvl .4 cutoff .38 emph .35 contour .72 fdecay .24 adecay .34 volume .85");
        Pre("Speed Garage",      low + o2 + "o1wave .4 o2wave .4 o2tune .56 mix2lvl .9 glideon 1 glide .35 cutoff .4 emph .45 contour .65 fattack .25 fdecay .4 fsustain .3 volume .75");
        Pre("Acid Ladder",       low + "o1wave .4 cutoff .3 emph .82 contour .75 fdecay .3 fsustain .05 asustain .7 adecay .3 glideon 1 glide .2 kbd1 1 feedback .3 volume .75");
        Pre("Square Acid",       low + "o1wave .6 cutoff .35 emph .75 contour .6 fdecay .38 fsustain 0 asustain .6 glideon 1 glide .28 legato 1 volume .78");
        Pre("Dub Siren Bass",    "o1range .2 o1wave 0 " + o2 + "o2range .4 o2wave 0 mix2lvl .3 cutoff .3 emph .1 contour .2 asustain 1 adecay .5 decayon 1 volume 1");
        Pre("Neuro Overload",    low + o2 + o3 + "o1wave .4 o2wave 1 o2tune .57 o3wave .6 o3tune .44 mix1lvl 1 mix2lvl 1 mix3lvl 1 feedback 1 cutoff .45 emph .5 contour .5 fdecay .4 fsustain .4 volume .6");
        Pre("Funk Quack",        low + pluck + "o1wave .4 cutoff .3 emph .7 contour .85 fattack .08 fdecay .28 adecay .4 volume .8");
        Pre("Deep House Round",  low + pluck + "o1wave 0 " + o2 + "o2wave .2 o2range .6 mix2lvl .25 cutoff .42 contour .4 fdecay .3 adecay .45 asustain .3 volume 1");
        Pre("Broken Amp Bass",   low + o2 + "o1wave 1 o2wave .4 o2range .2 mix1lvl 1 mix2lvl 1 feedback .8 cutoff .5 emph .1 contour .4 fdecay .25 fsustain .2 noiseon 1 noiselvl .12 volume .65");
        Pre("Italo Octaves",     low + pluck + o2 + "o1wave .4 o2wave .6 o2range .6 mix2lvl .8 cutoff .42 emph .2 contour .6 fdecay .28 adecay .3 volume .82");
        Pre("Drone Bass",        "o1range .2 " + o2 + o3 + "o2range .2 o3range .2 o1wave .4 o2wave .4 o3wave .4 o2tune .515 o3tune .485 mix2lvl .9 mix3lvl .9 cutoff .34 emph .2 contour .2 aattack .2 asustain 1 decayon 1 adecay .6 volume .78");
        Pre("Wide Pulse Bass",   low + o2 + "o1wave .8 o2wave 1 o2tune .53 mix2lvl .8 cutoff .4 emph .3 contour .5 fdecay .35 fsustain .3 unison 1 unidetune .25 volume .7");
        Pre("Halftime Fifth",    low + o2 + "o1wave .4 o2wave .6 o2tune 1 mix2lvl .7 cutoff .38 emph .4 contour .55 fattack .15 fdecay .45 fsustain .35 feedback .4 glideon 1 glide .3 volume .72");
        Pre("Ghostly 808",       "o1range .2 o1wave 0 noiseon 1 noiselvl .06 cutoff .4 contour .6 fdecay .12 fsustain 0 asustain 0 adecay .72 decayon 1 glideon 1 glide .4 volume 1");

        Section("Leads");
        Pre("G Whistle",         "o1range .8 o1wave 0 glideon 1 glide .42 cutoff .7 asustain 1 aattack .03 volume .85");
        Pre("Hoover Mono",       o2 + o3 + "o1wave .4 o2wave 1 o2range .4 o3wave .4 o3range .8 o3tune .52 mix2lvl .9 mix3lvl .7 unison 1 unidetune .6 glideon 1 glide .4 cutoff .72 emph .2 contour .3 volume .55");
        Pre("Solar Solo",        o2 + "o1wave .4 o2wave .4 o2tune .512 mix2lvl .9 cutoff .55 emph .35 contour .65 fattack .1 fdecay .6 fsustain .5 glideon 1 glide .35 decayon 1 adecay .5 volume .75");
        Pre("Liquid Funk Lead",  o2 + "o1wave .6 o2wave 0 o2range .8 mix2lvl .5 cutoff .55 emph .3 contour .5 fdecay .45 fsustain .4 glideon 1 glide .3 kbd1 1 volume .8");
        Pre("Electro Bite",      o2 + "o1wave 1 o2wave 1 o2tune .52 mix2lvl .8 cutoff .5 emph .65 contour .7 fdecay .25 fsustain .15 volume .72");
        Pre("Feedback Fuzz Lead",o2 + "o1wave .4 o2wave .6 o2range .4 mix1lvl 1 mix2lvl 1 feedback 1 cutoff .65 emph .4 contour .4 glideon 1 glide .3 volume .55");
        Pre("Vibrato Violin",    lfo + "oscmodon 1 o3wave 0 o3tune .75 modwheel .12 o1wave .4 cutoff .58 emph .15 aattack .25 asustain 1 decayon 1 adecay .45 glideon 1 glide .25 kbd1 1 volume .78");
        Pre("Synced Heart",      o2 + "o1wave .8 o2wave .2 o2range .8 o2tune .3 mix2lvl .6 cutoff .6 emph .5 contour .6 fattack .2 fdecay .5 fsustain .4 volume .72");
        Pre("Trap Flute",        "o1range .8 o1wave .2 noiseon 1 noiselvl .1 cutoff .5 emph .2 contour .45 fdecay .3 fsustain .5 aattack .08 asustain .8 glideon 1 glide .2 volume .85");
        Pre("Buzz Pilot",        o2 + o3 + "o1wave 1 o2wave 1 o3wave 1 o2range .8 o3range .4 o2tune .51 o3tune .49 mix2lvl .6 mix3lvl .6 cutoff .85 contour .2 glideon 1 glide .22 volume .6");
        Pre("Cold Wave Lead",    o2 + "o1wave .6 o2wave .6 o2tune .53 mix2lvl .9 cutoff .62 emph .1 contour .35 adecay .4 asustain .6 decayon 1 volume .72");
        Pre("Psy Scream",        "o1wave .4 cutoff .4 emph .95 contour .85 fattack .25 fdecay .5 fsustain .2 feedback .6 glideon 1 glide .3 kbd1 1 kbd2 1 volume .6");
        Pre("Minor Third Stack", o2 + o3 + "o1wave .4 o2wave .4 o2tune .714 o3wave .4 o3tune 1 mix2lvl .8 mix3lvl .8 cutoff .55 emph .25 contour .55 fdecay .45 fsustain .3 volume .62");
        Pre("Lonely Satellite",  "o1range .8 o1wave 0 " + o2 + "o2range 1 o2wave 0 o2tune .505 mix2lvl .3 aattack .15 asustain 1 adecay .7 decayon 1 cutoff .8 glideon 1 glide .55 volume .8");

        Section("Keys & Plucks");
        Pre("Mono Pluck",        pluck + "o1wave .4 cutoff .4 emph .3 contour .75 fdecay .3 adecay .4 volume .85");
        Pre("Wood Pluck",        pluck + "o1wave 0 o1range .6 cutoff .45 emph .4 contour .6 fdecay .15 adecay .3 noiseon 1 noiselvl .1 volume 1");
        Pre("Techno Stab Mono",  pluck + o2 + o3 + "o1wave .4 o2wave .4 o2tune .714 o3wave .6 o3tune 1 mix2lvl .9 mix3lvl .8 cutoff .38 emph .4 contour .72 fdecay .28 adecay .38 volume .7");
        Pre("Bubble Ladder",     pluck + "o1wave .2 cutoff .25 emph .88 contour .8 fdecay .2 adecay .35 kbd1 1 volume .85");
        Pre("Clav Mono",         pluck + "o1wave 1 o1range .6 cutoff .6 emph .35 contour .6 fdecay .22 adecay .35 volume .85");
        Pre("Trance Pluck Mono", pluck + o2 + "o1wave .4 o2wave .4 o2range .8 o2tune .51 mix2lvl .6 unison 1 unidetune .4 cutoff .42 emph .2 contour .8 fdecay .32 adecay .42 volume .68");
        Pre("Blip Lead",         pluck + "o1range .8 o1wave .6 cutoff .6 contour .5 fdecay .12 adecay .2 volume .85");
        Pre("Thumb Piano Ladder",pluck + o2 + "o1wave 0 o2wave 0 o2range 1 o2tune .8 mix2lvl .35 cutoff .7 contour .4 fdecay .1 adecay .42 volume .95");

        Section("Brass");
        Pre("Mono Fanfare",      o2 + o3 + "o1wave .4 o2wave .4 o2tune .508 o3wave .4 o3range .4 mix2lvl .9 mix3lvl .7 cutoff .38 emph .15 contour .72 fattack .25 fdecay .5 fsustain .5 aattack .1 decayon 1 adecay .3 volume .68");
        Pre("Dark Tuba",         low + o2 + "o1wave .4 o2wave .2 o2range .2 mix2lvl .8 cutoff .3 contour .6 fattack .35 fdecay .55 fsustain .5 aattack .2 adecay .4 decayon 1 volume .88");
        Pre("Synth Sax",         o2 + "o1wave .8 o2wave .4 o2tune .51 mix2lvl .4 cutoff .48 emph .55 contour .5 fattack .2 fdecay .4 fsustain .6 aattack .08 noiseon 1 noiselvl .07 glideon 1 glide .15 volume .78");
        Pre("Stadium Horns",     o2 + o3 + "unison 1 unidetune .35 o1wave .4 o2wave .4 o2range .8 o3wave .6 o3range .4 mix2lvl .6 mix3lvl .8 cutoff .45 contour .65 fattack .2 fsustain .6 aattack .12 volume .58");
        Pre("Muted Trumpet",     "o1wave 1 cutoff .45 emph .6 contour .42 fattack .15 fdecay .35 fsustain .6 aattack .06 kbd1 1 glideon 1 glide .1 volume .85");

        Section("Percussion");
        Pre("Ladder Kick",       pluck + "o1range .2 o1wave 0 cutoff .22 emph 1 contour .8 fdecay .14 adecay .42 volume 1");
        Pre("Zap Tom",           pluck + "mix1on 0 noiseon 1 noiselvl .6 cutoff .4 emph 1 contour .9 fdecay .28 adecay .38 volume 1");
        Pre("Noise Clap",        pluck + "mix1on 0 noiseon 1 noiselvl 1 noisetype 0 cutoff .6 emph .45 contour .5 fdecay .18 adecay .25 volume .95");
        Pre("Analog Hat",        pluck + "mix1on 0 noiseon 1 noiselvl 1 cutoff .95 emph .7 contour .3 adecay .1 volume 1");
        Pre("Conga Ladder",      pluck + "o1range .6 o1wave 0 cutoff .35 emph .92 contour .55 fdecay .12 adecay .3 kbd1 1 kbd2 1 volume .95");
        Pre("Metal Perc FM",     pluck + "oscmodon 1 osc3kbd 1 o3range 1 o3wave 0 o3tune .8 modwheel .7 o1wave 0 cutoff .75 contour .5 fdecay .2 adecay .3 volume .9");

        Section("Textures & FX");
        Pre("Laser Harbour",     lfo + "oscmodon 1 o3wave .4 o3tune .6 modwheel .6 o1wave .6 cutoff .7 emph .5 adecay .6 decayon 1 volume .7");
        Pre("Ladder Wind",       "mix1on 0 noiseon 1 noiselvl .9 noisetype 1 cutoff .35 emph .9 contour .4 fattack .8 fdecay .8 fsustain .5 aattack .7 adecay .8 decayon 1 kbd1 1 volume .95");
        Pre("Submarine Sonar",   pluck + "o1range .8 o1wave 0 cutoff .5 emph .97 contour .5 fdecay .6 adecay .8 volume .8");
        Pre("Alarm Mono",        lfo + "oscmodon 1 o3wave .6 o3tune .7 modwheel .35 o1wave .6 o1range .8 cutoff .75 asustain 1 volume .65");
        Pre("Broken Compressor", lfo + "filtmodon 1 o3wave .4 o3tune .9 modwheel .9 noiseon 1 noiselvl .4 o1wave .4 o1range .2 cutoff .4 emph .5 feedback .7 volume .7");
        Pre("Ring Mod Growl",    low + "oscmodon 1 osc3kbd 1 o3range .6 o3wave 0 o3tune .3 modwheel .5 o1wave .4 cutoff .5 emph .3 contour .5 feedback .5 volume .7");
        Pre("Deep Dive",         "o1range .2 o1wave .4 " + o2 + "o2range .2 o2wave .4 o2tune .56 mix2lvl 1 cutoff .7 emph .5 contour .9 fattack 0 fdecay .9 fsustain 0 asustain 1 adecay .9 decayon 1 volume .7");
        Pre("Insect Radio",      lfo + "oscmodon 1 filtmodon 1 o3wave .6 o3range .4 o3tune .7 modwheel .8 noiseon 1 noiselvl .2 o1range 1 o1wave 1 cutoff .7 emph .7 volume .6");
        Pre("Tidal Engine",      lfo + "filtmodon 1 o3wave 0 o3tune .1 modwheel 1 noiseon 1 noiselvl .8 noisetype 1 o1range .2 o1wave .4 mix1lvl .4 cutoff .38 emph .6 aattack .6 adecay .8 decayon 1 volume .85");
        Pre("Riser Ladder",      "unison 1 unidetune .9 o1wave .4 noiseon 1 noiselvl .4 cutoff .3 emph .6 contour 1 fattack .8 aattack .5 asustain 1 decayon 1 volume 1");

        Section("Bass");
        Pre("Pluggnb Bass",      "o1range .2 o1wave .2 cutoff .38 contour .45 fdecay .2 fsustain .2 asustain .4 adecay .65 decayon 1 glideon 1 glide .45 feedback .2 volume 1");
        Pre("EBM Sequencer Bass",low + pluck + o2 + "o1wave .4 o2wave .4 o2tune .51 mix2lvl .7 cutoff .35 emph .5 contour .65 fdecay .28 adecay .42 feedback .3 volume .8 asustain .15");
        Pre("Narrow Rave Bass",  low + "o1wave 1 cutoff .5 emph .55 contour .6 fdecay .22 fsustain .25 asustain .7 glideon 1 glide .18 volume .8");
        Pre("Dread Bass",        low + "unison 1 unidetune .45 o1wave .2 cutoff .36 emph .15 contour .3 asustain 1 glideon 1 glide .5 feedback .4 volume .78");
        Section("Leads");
        Pre("Whale Song Lead",   lfo + "oscmodon 1 o3wave 0 o3tune .3 modwheel .25 o1wave 0 glideon 1 glide .85 aattack .3 asustain 1 decayon 1 adecay .7 cutoff .6 volume .9");
        Pre("Bitter Square",     "o1wave .6 " + o2 + "o2wave .6 o2range .4 o2tune .7 mix2lvl .5 cutoff .7 emph .3 contour .3 glideon 1 glide .12 feedback .5 volume .68");
        Pre("Paper Kazoo",       "o1wave 1 noiseon 1 noiselvl .15 cutoff .55 emph .8 contour .3 fattack .1 fsustain .7 glideon 1 glide .2 volume .75");
        Section("Pads");
        Pre("Monk Drone",        "o1range .2 " + o2 + o3 + "o1wave 1 o2wave 1 o2range .2 o2tune .507 o3range .4 o3wave .8 o3tune .495 mix2lvl .8 mix3lvl .5 cutoff .42 emph .7 contour .3 fattack .9 fdecay .9 aattack .5 asustain 1 adecay .8 decayon 1 volume .72");
        Pre("Ember Swell",       o2 + "o1wave .2 o2wave .4 o2range .8 o2tune .515 mix2lvl .4 cutoff .3 emph .3 contour .8 fattack .9 fdecay .85 fsustain .3 aattack .8 asustain 1 adecay .85 decayon 1 volume .82");
        Section("Keys & Plucks");
        Pre("Koto Ladder",       pluck + "o1wave .8 o1range .8 cutoff .55 emph .5 contour .7 fdecay .16 adecay .48 fdcurve .7 volume .82");
        Pre("Dub Organ Mono",    o2 + "o1wave 0 o2wave .6 o2range .8 mix2lvl .3 cutoff .5 contour .2 adecay .2 asustain .7 volume .9");
        Section("Textures & FX");
        Pre("Transformer Hum",   "o1range 0 osc3kbd 0 " + o2 + "o1wave .4 o2wave 1 o2range .2 o2tune .53 mix2lvl .7 noiseon 1 noiselvl .15 feedback .9 cutoff .45 emph .6 contour .2 asustain 1 aattack .4 decayon 1 adecay .7 volume .75");
        Pre("Glass Elevator Ladder", "o1wave 0 o1range 1 cutoff .3 emph .98 contour .95 fattack .7 fdecay .8 fsustain .1 asustain 1 aattack .3 decayon 1 adecay .8 volume .7");
        Section("Percussion");
        Pre("Wood Knock Ladder", pluck + "o1range .8 o1wave 0 cutoff .4 emph .8 contour .4 fdecay .06 adecay .16 volume 1");
        Section("Bass");
        Pre("Amapiano Log Ladder", pluck + "o1range .2 o1wave .2 cutoff .35 emph .55 contour .75 fdecay .18 adecay .52 feedback .4 glideon 1 glide .2 volume .95");
        Section("Leads");
        Pre("Dub Melodica",      "o1wave 1 " + o2 + "o2wave .2 o2range .8 mix2lvl .4 cutoff .52 emph .25 contour .25 aattack .1 asustain .9 decayon 1 adecay .35 noiseon 1 noiselvl .08 volume .82");
    }
}
