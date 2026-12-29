// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Nota Physical: two resonators (r1 / r2) struck by a mallet and fed by noise.
    private void MorePhysical()
    {
        On("physical", 2);
        const string beam = "r1type 0 ", mar = "r1type .2 ", str = "r1type .4 ", mem = "r1type .6 ", plate = "r1type .8 ", pipe = "r1type 1 ";
        const string blown = "malletvol 0 noisevol .6 noisea .2 noises .8 noiser .35 ";
        const string two = "r2on 1 ";

        Section("Mallets");
        Pre("Minimal Marimba",  mar + "malletstiff .3 malletnoise .25 r1decay .26 r1material .75 r1bright .4 r1hit .4 volume .85");
        Pre("Afro Deep Mallet", mar + two + "r2type .6 r2decay .2 r2material .7 r2tune .25 resmix .4 malletstiff .35 r1decay .36 r1material .65 r1bright .45");
        Pre("Rubber Vibes",     mar + "malletstiff .2 malletcolor .2 r1decay .72 r1material .3 r1bright .35 r1hit .15 tune .25");
        Pre("Hollow Totem",     mar + two + "r2type 1 r2decay .3 r2bright .3 r2tune .25 structure 0 malletstiff .4 r1decay .4 r1material .55 volume .9");
        Pre("Cracked Xylo",     mar + "malletstiff .9 malletnoise .5 r1decay .24 r1material .85 r1bright .9 r1inharm .35 r1hit .1 tune .75");
        Pre("Underwater Vibes", mar + two + "r2type .2 r2decay .75 r2material .2 r2bright .3 r2tune .503 malletstiff .15 r1decay .75 r1material .25 r1bright .3 volume .85");
        Pre("Split Bars",       mar + two + "r2type 0 r2decay .55 r2material .3 r2bright .7 r2tune .646 malletstiff .55 r1decay .4 r1material .6");

        Section("Bells");
        Pre("Frost Handbell",   beam + "malletstiff .4 r1decay .95 r1material .12 r1bright .95 r1inharm .6 r1hit .35 tune .75 volume .7 r1tune .646");
        Pre("Temple Yard",      plate + two + "r2type 0 r2decay .9 r2material .15 r2bright .4 r2tune .25 malletstiff .4 r1decay .85 r1material .2 r1bright .45 r1inharm .3 volume .75");
        Pre("Broken Clocktower",pipe + two + "r2type .8 r2decay .7 r2inharm .6 r2tune .479 r2material .25 malletstiff .7 r1decay .75 r1inharm .25 r1material .25 tune .25");
        Pre("Phonk Cowbell",    beam + two + "r2type 0 r2decay .3 r2material .35 r2bright .85 r2tune .646 malletstiff .85 r1decay .3 r1material .35 r1bright .85 r1inharm .1 r1hit .5 tune .625 volume .8");
        Pre("Ice Lattice",      beam + two + "r2type .8 r2decay .8 r2material .1 r2bright .9 r2inharm .5 r2tune .75 resmix .35 malletstiff .9 r1decay .7 r1material .15 r1bright .9 tune .75 volume .65");
        Pre("Slack Bell",       beam + "malletstiff .35 r1decay .8 r1material .3 r1bright .45 r1inharm .7 r1hit .28 tune .354");
        Pre("Coin Drop",        plate + "malletstiff 1 r1decay .38 r1material .2 r1bright 1 r1inharm .55 r1hit .12 tune .85 volume .7");
        Pre("Bell Under Glass", beam + "malletstiff .5 malletcolor .1 r1decay .88 r1material .1 r1bright .25 r1hit .45 tune .604 volume .8");
        Pre("Two Moons",        beam + two + "r2type 0 r2decay .85 r2material .15 r2bright .6 r2tune .509 malletstiff .6 r1decay .85 r1material .15 r1bright .6 r1hit .4 volume .7");

        Section("Percussion");
        Pre("Amapiano Log",     mem + two + "r2type .2 r2decay .32 r2material .7 r2bright .3 r2tune .25 resmix .55 malletstiff .55 malletnoise .3 r1decay .4 r1material .5 r1bright .35 tune .25 mono 1 volume .95");
        Pre("Gqom Tom",         mem + "malletstiff .6 malletnoise .35 r1decay .3 r1material .7 r1bright .3 r1hit .25 tune .3 volume .95");
        Pre("Oil Barrel",       plate + two + "r2type .6 r2decay .3 r2tune .25 malletstiff .45 malletnoise .4 r1decay .45 r1material .5 r1bright .4 r1inharm .45 tune .25 volume .9");
        Pre("Hardgroove Conga", mem + "malletstiff .65 malletcolor .5 r1decay .27 r1material .55 r1bright .55 r1hit .15 tune .583");
        Pre("Tabla Ghost",      mem + "malletstiff .5 r1decay .42 r1material .35 r1bright .5 r1inharm .25 r1ratio .62 r1hit .55 tune .54");
        Pre("Rim Splinter",     beam + "malletstiff 1 malletnoise .8 malletcolor .8 r1decay .08 r1material .9 r1bright .9 tune .8 volume .9");
        Pre("Pipe Hit",         pipe + "malletstiff .85 malletnoise .5 r1decay .22 r1material .4 r1bright .8 r1hit .1 tune .4 volume .85");
        Pre("Scaffold Clang",   beam + two + "r2type .8 r2decay .5 r2inharm .8 r2bright .9 r2tune .56 structure 0 malletstiff .95 r1decay .45 r1material .25 r1bright .9 r1inharm .6 volume .75");
        Pre("Footwork Tom",     mem + "malletstiff .75 r1decay .34 r1material .8 r1bright .2 r1hit .4 tune .38 volume .95");
        Pre("Bottle Tick",      pipe + "malletstiff .95 malletnoise .2 r1decay .14 r1material .3 r1bright .7 tune .75 volume .85");
        Pre("Skin And Chain",   mem + "malletstiff .5 r1decay .35 r1material .5 noisevol .35 noiseenv .7 noised .35 noisetype 1 noisefreq .75 noiser .2 tune .42 volume .85");
        Pre("Clay Udu",         pipe + two + "r2type .6 r2decay .25 r2material .7 r2tune .25 r2bright .3 malletstiff .2 malletcolor .2 r1decay .3 r1bright .25 r1material .6 tune .354 volume .95");
        Pre("Noise Snare",      mem + "malletstiff .8 r1decay .18 r1material .7 noisevol .65 noised .32 noisetype 1 noisefreq .55 noiser .2 tune .58 volume .8");
        Pre("Trash Hat",        plate + "malletstiff 1 malletnoise 1 malletcolor 1 r1decay .16 r1material .1 r1bright 1 r1inharm .9 noisevol .4 noised .15 noisetype 1 noisefreq .85 tune 1 volume .7");

        Section("Keys & Plucks");
        Pre("Prepared Piano",   str + two + "r2type 0 r2decay .3 r2inharm .5 r2bright .7 r2tune .54 resmix .35 malletstiff .7 malletnoise .3 r1decay .55 r1material .45 r1bright .6 r1hit .12");
        Pre("Felt Strings",     str + "malletstiff .2 malletcolor .15 r1decay .6 r1material .55 r1bright .35 r1hit .2 volume .9");
        Pre("Wire Guitar",      str + "malletstiff .9 r1decay .6 r1material .2 r1bright .9 r1inharm .08 r1hit .06 volume .75");
        Pre("Slackwire Bass",   str + two + "r2type .4 r2decay .5 r2tune .502 r2material .5 r2bright .5 malletstiff .55 r1decay .5 r1material .5 r1bright .5 tune .25 mono 1 volume .9");
        Pre("Tight Pizz",       str + "malletstiff .55 malletnoise .3 r1decay .26 r1material .7 r1bright .5 r1hit .25");
        Pre("Dulcimer Rain",    str + two + "r2type .4 r2decay .7 r2tune .506 r2material .25 r2bright .8 malletstiff .85 r1decay .7 r1material .25 r1bright .8 r1hit .1 volume .68");
        Pre("Oud Shadow",       str + two + "r2type .6 r2decay .18 r2material .7 r2bright .3 resmix .6 malletstiff .6 r1decay .4 r1material .6 r1bright .55 r1hit .18 tune .354");
        Pre("Harmonic Pluck",   str + "malletstiff .8 r1decay .65 r1material .2 r1bright .8 r1hit .5 r1ratio .6 tune .75 volume .75");
        Pre("Reed Tine",        beam + "malletstiff .45 r1decay .55 r1material .45 r1bright .5 r1hit .08 noteoff .6 tune .5 volume .85");
        Pre("Plastic Guitar",   str + "malletstiff .5 malletcolor .8 r1decay .33 r1material .85 r1bright .7 r1inharm .2 r1hit .35");
        Pre("Trance Harp",      str + two + "r2type .4 r2decay .55 r2tune .75 r2material .3 r2bright .75 resmix .35 malletstiff .75 r1decay .58 r1material .3 r1bright .7 r1hit .15 volume .72");

        Section("Winds & Bowed");
        Pre("Desert Duduk",     pipe + blown + "noisefreq .45 noisereso .5 r1decay .6 r1material .4 r1bright .4 noisea .45 tune .354 mono 1 volume .4 noisevol .300");
        Pre("Chiff Organ",      pipe + blown + "malletvol .098 malletstiff .8 malletnoise .6 noisea .1 noisefreq .6 r1decay .5 r1bright .6 r1material .3 volume .4 noisevol .195");
        Pre("Subway Vent",      pipe + blown + "noisetype 0 noisefreq .35 noisea .6 noiser .6 r1decay .4 r1bright .25 r1material .5 tune .25 volume .4 noisevol .345");
        Pre("Bowed Rebar",      beam + blown + "noisetype .5 noisefreq .6 noisereso .6 noisea .5 r1decay .85 r1material .2 r1bright .75 r1inharm .4 tune .354 volume .4 noisevol .270");
        Pre("Arctic Cello",     str + blown + "noisefreq .5 noisea .45 noiser .5 r1decay .75 r1material .45 r1bright .45 tune .25 volume .4 noisevol .165");
        Pre("Glass Reed",       pipe + blown + two + "r2type 0 r2decay .7 r2material .1 r2bright .7 r2tune .75 resmix .4 noisea .3 noisefreq .7 r1decay .6 volume .4 noisevol .105");
        Pre("Bowed Horizon",    plate + blown + "noisea .7 noiser .75 noisefreq .4 r1decay .9 r1material .15 r1bright .4 r1inharm .1 volume .4 noisevol .225");
        Pre("Overblown",        pipe + blown + "noisevol .158 noisetype 1 noisefreq .8 noisea .05 r1decay .55 r1material .2 r1bright .9 r1hit .5 tune .75 volume .4");
        Pre("Breath Pulse",     pipe + "malletvol 0 noisevol .700 noisea .15 noised .4 noises 0 noiser .3 noisefreq .55 r1decay .45 r1bright .5 volume .4");
        Pre("Bow And Bell",     str + blown + two + "r2type 0 r2decay .85 r2material .1 r2bright .6 r2tune .75 resmix .35 malletvol .070 noisea .5 r1decay .7 r1bright .5 volume .4 noisevol .120");

        Section("Textures & FX");
        Pre("Collapsing Bridge",beam + two + "r2type .8 r2decay .95 r2material .15 r2inharm 1 r2tune .12 malletstiff .7 malletnoise .6 r1decay .9 r1material .2 r1inharm .9 r1bright .6 tune .125 volume .75");
        Pre("Sewer Drip",       pipe + two + "r2type .8 r2decay .8 r2material .15 r2bright .3 r2tune .4 structure 0 malletstiff .95 r1decay .2 r1bright .7 tune .8 volume .85");
        Pre("Power Station Hum",str + blown + two + "r2type .4 r2decay .95 r2tune .51 r2material .2 noisetype 0 noisefreq .3 noisea .7 noiser .8 r1decay .95 r1material .2 r1bright .55 tune .125 volume .4 noisevol .105");
        Pre("Insect Choir",     beam + blown + "noisetype 1 noisefreq .9 noisereso .8 noisea .4 r1decay .7 r1material .05 r1inharm .8 r1bright 1 tune .9 volume .4 noisevol .090");
        Pre("Gravel Wind",      mem + blown + "noisetype .5 noisefreq .55 noisea .6 noiser .7 r1decay .35 r1inharm .6 r1bright .7 r1material .5 volume .4 noisevol .585");
        Pre("Hull Resonance",   plate + "malletstiff .15 malletcolor .1 r1decay .95 r1material .2 r1bright .2 r1inharm .35 tune .125 volume .95");
        Pre("Shattered Pane",   plate + "malletstiff 1 malletnoise .9 r1decay .55 r1material .05 r1bright 1 r1inharm 1 r1ratio .8 tune .85 volume .65");
        Pre("Deep Space Ping",  beam + two + "r2type 1 r2decay .95 r2material .1 r2bright .5 r2tune .75 structure 0 malletstiff .7 r1decay .6 r1material .2 r1bright .6 volume .75");
        Pre("Engine Idle",      mem + "malletvol 0 noisevol .212 noisetype 0 noisefreq .25 noisea .2 noises .9 noiser .3 r1decay .5 r1material .4 r1bright .3 tune .08 volume .4");
        Pre("Ritual Scrape",    str + two + "r2type .8 r2decay .8 r2inharm .7 r2bright .8 r2tune .479 malletvol .050 malletnoise 1 noisevol .150 noisea .4 noised .6 noises .2 noiser .5 noisefreq .7 noisereso .6 r1decay .8 r1inharm .5 volume .4");
        Pre("Tesseract",        pipe + two + "r2type .2 r2decay .8 r2ratio .85 r2inharm .4 r2bright .8 r2tune .646 malletstiff .8 r1decay .7 r1ratio .2 r1inharm .5 r1bright .8 volume .7");
        Pre("Rusted Gate",      beam + blown + "noisetype .5 noisefreq .72 noisereso .9 noisea .3 noised .6 noises .5 r1decay .6 r1inharm 1 r1material .3 r1bright .8 tune .4 volume .4 noisevol .180");
        Pre("Seabed Knock",     mem + two + "r2type 1 r2decay .85 r2bright .2 r2material .3 r2tune .125 structure 0 malletstiff .3 r1decay .3 r1bright .2 tune .25 volume 1");
        Pre("Phantom Limb",     str + "malletvol .5 malletstiff .9 r1decay .9 r1material .1 r1bright .7 r1inharm .9 r1hit .5 r1ratio .3 tune .604 volume .7");
        Pre("Static Harp",      str + two + "r2type 0 r2decay .5 r2inharm .9 r2tune .9 r2bright .9 resmix .3 malletnoise .9 malletstiff .9 r1decay .5 r1bright .9 r1material .4 volume .7");

        Section("Bells");
        Pre("Cathedral Of Ice",  plate + two + "r2type 0 r2decay .95 r2material .05 r2bright .9 r2tune .896 resmix .3 malletstiff .7 r1decay .9 r1material .08 r1bright .7 r1hit .3 tune .604 volume .62");
        Section("Mallets");
        Pre("Dub Marimba",       mar + "malletstiff .25 malletcolor .1 r1decay .48 r1material .5 r1bright .2 r1hit .45 tune .25 volume .98");
    }
}
