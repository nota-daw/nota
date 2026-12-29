// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Nota Operator: four operators. Algo n / 10: 0 A→B→C→D · .1 A·B→C→D · .2 A→B→D, C→D ·
    // .3 A→B→D + C · .4 A·B·C→D · .5 A→B + C→D · .6 A→D + B + C · .7 A→B→C + D · .8 B→D + A + C ·
    // .9 A→C + B + D · 1 all four out. Coarse: 0 ×.5, then ratio / 15.
    private void MoreOperator()
    {
        On("operator", 9);
        const string x1 = "acoarse .0667 bcoarse .0667 ccoarse .0667 dcoarse .0667 ";
        const string pad = "aatk .5 batk .5 catk .45 datk .55 asus .7 bsus .8 csus .7 dsus .9 arel .7 brel .7 crel .7 drel .75 ";
        const string perc = "asus 0 bsus 0 csus 0 dsus 0 ";
        const string held = "asus .7 bsus .8 csus .7 dsus .9 ";
        const string bass = "mono 1 dcoarse 0 ccoarse 0 drel .12 ";

        Section("Pads");
        Pre("Frozen Lake",        pad + "algo .5 acoarse .4667 alevel .15 bcoarse .1333 blevel .4 ccoarse .0667 clevel .3 dcoarse .0667 dlevel .7 cfine .52 volume .75");
        Pre("Aluminium Dawn",     pad + "algo .2 acoarse .2 alevel .35 bcoarse .1333 blevel .3 ccoarse .3333 clevel .15 dcoarse .0667 dlevel .8 aatk .7 filfreq .7 volume .78");
        Pre("Warm Circuit Pad",   pad + x1 + "algo .5 alevel .3 blevel .6 bfine .515 clevel .3 dfine .485 dlevel .7 awave .33 filfreq .55 volume .78");
        Pre("Shimmer Engine",     pad + "algo 1 acoarse .0667 alevel .6 bcoarse .1333 bfine .51 blevel .4 ccoarse .2667 cfine .49 clevel .25 dcoarse .5333 dlevel .15 volume .85");
        Pre("Sunk Cathedral",     pad + "algo .4 acoarse .2333 alevel .2 bcoarse 0 blevel .3 ccoarse .0667 clevel .25 dcoarse .0667 dlevel .9 drel .9 filfreq .45 volume .9");
        Pre("Rust Belt Strings",  pad + x1 + "algo .5 awave .67 alevel .25 blevel .7 bfine .53 cwave .67 clevel .28 dlevel .7 dfine .47 datk .35 batk .4 filfreq .6");
        Pre("Neon Fern",          pad + "algo .7 acoarse .2 alevel .3 bcoarse .0667 blevel .35 ccoarse .1333 clevel .5 dcoarse .0667 dlevel .6 cfine .507 filfreq .8 volume .75");
        Pre("Low Orbit",          pad + "algo .1 acoarse 0 alevel .3 bcoarse .1333 blevel .2 ccoarse .0667 clevel .35 dcoarse 0 dlevel .95 aatk .8 filfreq .5");
        Pre("Vapour Trail",       pad + "algo .3 acoarse .6 alevel .12 bcoarse .0667 blevel .3 ccoarse .1333 clevel .35 cfine .505 dcoarse .0667 dlevel .7 datk .7 drel .9 volume .8");
        Pre("Inharmonic Mist",    pad + "algo .5 acoarse .2 afine .7 alevel .3 bcoarse .1333 blevel .4 ccoarse .3333 cfine .3 clevel .2 dcoarse .0667 dlevel .7 volume .75");

        Section("Bass");
        Pre("UK Organ Bass",      bass + "algo .9 mono 1 acoarse .1333 alevel .4 bcoarse .0667 blevel .7 ccoarse .1333 clevel .6 dcoarse .0667 dlevel .8 adec .15 bdec .35 cdec .25 ddec .4 bsus .2 csus 0 dsus .3 brel .12 crel .1 volume .8");
        Pre("Neuro Modulator",    bass + held + "algo 0 acoarse .2 alevel .5 bcoarse .0667 blevel .55 ccoarse .0667 clevel .6 dcoarse 0 dlevel 1 aatk .4 batk .3 feedback .5 filfreq .6 volume .75");
        Pre("Psytrance Zap Bass", bass + perc + "algo .4 acoarse .0667 alevel .5 adec .15 bcoarse 0 blevel .4 bdec .2 ccoarse .1333 clevel .35 cdec .12 dcoarse .0667 dlevel 1 ddec .28 filfreq .65");
        Pre("Slab FM",            bass + "algo .4 acoarse .2 alevel .55 adec .25 bcoarse .0667 blevel .5 bdec .35 bsus .3 ccoarse 0 clevel .5 cdec .4 csus .4 dcoarse 0 dlevel 1 dsus .7 feedback .4 volume .8");
        Pre("Glass Floor",        bass + "algo .5 dcoarse 0 acoarse .4667 alevel .3 adec .2 bcoarse .1333 blevel .3 bdec .35 ccoarse 0 clevel .3 dlevel 1 dsus .7 volume .85");
        Pre("Garage Warble",      bass + held + "algo .2 acoarse 0 alevel .45 aatk .2 bcoarse .1333 blevel .4 ccoarse .0667 clevel .45 dcoarse .0667 dlevel 1 glide .3 filfreq .7");
        Pre("Tek Thump",          bass + perc + "algo 0 clevel .55 cdec .12 dlevel 1 ddec .35 dcoarse 0 ccoarse .0667 blevel .3 bdec .08 volume .95");
        Pre("Acid Operator",      bass + "algo .1 awave .67 alevel .4 blevel .3 ccoarse .0667 clevel .5 cdec .25 csus .1 dcoarse .0667 dwave .67 dlevel .8 filtype 0 filfreq .5 filreso .75 glide .35 dsus .6 volume .7");
        Pre("Industrial Piston",  bass + "algo .4 acoarse .4667 afine .62 alevel .6 adec .15 bcoarse .2 bfine .4 blevel .6 bdec .22 ccoarse 0 clevel .6 cdec .3 dcoarse 0 dlevel 1 ddec .38 dsus .15 feedback .7 volume .75");
        Pre("Velvet Sub",         bass + "algo .5 alevel 0 blevel 0 ccoarse 0 clevel .22 cdec .4 dcoarse 0 dlevel 1 dsus .9 glide .3 drel .2 volume .95");
        Pre("Trap Tube",          bass + perc + "algo .4 acoarse .0667 alevel .15 adec .5 clevel .3 cdec .2 dcoarse 0 dlevel 1 ddec .75 drel .5 glide .4 volume .95");
        Pre("Wire Bass",          "mono 1 algo .2 acoarse .3333 alevel .4 adec .18 bcoarse .0667 blevel .5 bdec .3 bsus .15 ccoarse .2 clevel .3 cdec .2 dcoarse 0 dlevel 1 ddec .5 dsus .35 drel .12 volume .85");

        Section("Leads");
        Pre("Chrome Lead",        held + x1 + "mono 1 algo .2 acoarse .1333 alevel .4 blevel .45 ccoarse .2 clevel .3 dlevel 1 glide .25 feedback .3 volume .75");
        Pre("Hyperpop Squeal",    held + "algo .1 acoarse .2 alevel .5 bcoarse .3333 blevel .4 ccoarse .1333 clevel .6 dcoarse .1333 dlevel .9 feedback .5 mono 1 glide .4 volume .65");
        Pre("Ney Machine",        held + "mono 1 algo .6 acoarse .1333 alevel .3 aatk .1 asus .2 adec .3 bcoarse .0667 blevel .1 ccoarse .1333 clevel .12 dcoarse .0667 dlevel .85 datk .18 glide .3 drel .35");
        Pre("Hollow Circuit",     held + "mono 1 algo .5 acoarse .1333 alevel .4 bcoarse .0667 blevel .6 ccoarse .1333 clevel .45 dcoarse .0667 dlevel .7 dfine .51 glide .25 volume .75");
        Pre("Feedback Preacher",  held + x1 + "mono 1 algo 0 alevel .6 blevel .5 clevel .55 dlevel 1 feedback .85 aatk .3 glide .4 filfreq .7 volume .65");
        Pre("Trance Bell Lead",   "algo .5 acoarse .4667 alevel .2 adec .3 bcoarse .1333 blevel .5 bsus .5 ccoarse .2 clevel .35 csus .3 dcoarse .0667 dlevel .9 dsus .7 drel .5 brel .5 volume .75");
        Pre("Nasal Drone Lead",   held + "mono 1 algo .4 acoarse .2 alevel .3 bcoarse .3333 blevel .25 ccoarse .4667 clevel .2 dcoarse .0667 dlevel 1 datk .06 glide .2 volume .75");
        Pre("Laser Cut",          "mono 1 algo .3 acoarse .1333 alevel .7 adec .35 bcoarse .0667 blevel .6 bdec .5 bsus .3 ccoarse .2667 clevel .2 csus .3 dcoarse .1333 dlevel .8 dsus .6 volume .7");
        Pre("Phonk Sine",         held + "mono 1 glide .45 algo .6 acoarse .0667 alevel .5 bcoarse .1333 blevel .25 ccoarse .2667 clevel .12 dcoarse .0667 dlevel 1 feedback .4 volume .8");
        Pre("Broken Theremin",    held + "mono 1 glide .75 algo .8 acoarse .0667 alevel .1 bcoarse .0667 bfine .56 blevel .3 clevel 0 dcoarse .1333 dlevel .9 datk .25 drel .45");

        Section("Keys & Plucks");
        Pre("Lo-Fi Tine",         "algo .5 acoarse .9333 alevel .18 adec .2 bcoarse .0667 bfine .54 blevel .35 bdec .5 ccoarse .0667 clevel .3 cdec .4 dcoarse .0667 dfine .46 dlevel .8 ddec .6 dsus .2 filfreq .55 veltofm .5");
        Pre("Deep House Organ",   "algo 1 acoarse .0667 alevel .7 bcoarse .1333 blevel .5 ccoarse .2 clevel .35 dcoarse .4 dlevel .12 asus .7 bsus .4 csus .1 dsus 0 adec .4 bdec .35 cdec .2 ddec .12 arel .1 brel .1 crel .1 drel .08");
        Pre("Glass Piano",        "algo .2 acoarse .4667 alevel .2 adec .15 bcoarse .0667 blevel .35 bdec .4 ccoarse .2667 clevel .18 cdec .3 dcoarse .0667 dlevel 1 ddec .62 dsus .1 drel .4 veltofm .6");
        Pre("Pluck Circuit",      perc + "algo .4 acoarse .2 alevel .35 adec .15 bcoarse .1333 blevel .35 bdec .12 ccoarse .0667 clevel .4 cdec .22 dcoarse .0667 dlevel 1 ddec .32 drel .3");
        Pre("Digital Koto",       perc + "algo .1 acoarse .3333 alevel .5 adec .08 bcoarse .2 blevel .4 bdec .15 ccoarse .0667 clevel .5 cdec .3 dcoarse .0667 dlevel 1 ddec .45 drel .4");
        Pre("Rave Piano",         "algo .5 acoarse .1333 alevel .45 adec .25 asus .1 bcoarse .0667 blevel .8 bdec .5 bsus .2 ccoarse .2 clevel .4 cdec .2 dcoarse .1333 dlevel .6 ddec .45 dsus .1 volume .75");
        Pre("Rubber Stab",        perc + "algo .2 acoarse .0667 alevel .5 adec .2 bcoarse .2 blevel .4 bdec .15 ccoarse 0 clevel .5 cdec .2 dcoarse .0667 dlevel 1 ddec .3 drel .15");
        Pre("Music Shop",         perc + "algo .7 acoarse .1333 alevel .3 bcoarse .2667 blevel .3 bdec .2 ccoarse .0667 clevel .7 cdec .5 dcoarse .2667 dlevel .2 ddec .3 crel .4 volume .9");
        Pre("Chord Stabber",      perc + x1 + "algo .5 awave .67 alevel .5 adec .25 blevel .7 bdec .35 cwave 1 clevel .4 cdec .2 dlevel .7 ddec .35 bfine .52 dfine .48 filfreq .65 filreso .25 volume .75");
        Pre("Velvet Clav",        perc + "algo .4 acoarse .2667 alevel .35 adec .25 bcoarse .4 blevel .25 bdec .15 ccoarse .1333 clevel .45 cdec .35 dcoarse .0667 dlevel .95 ddec .42 drel .08 awave .33");
        Pre("Broken Tape Keys",   "algo .5 acoarse .1333 afine .58 alevel .25 bcoarse .0667 bfine .6 blevel .5 bsus .3 ccoarse .0667 clevel .3 cfine .55 dcoarse .0667 dfine .42 dlevel .75 dsus .4 drel .4 filfreq .5 volume .85");

        Section("Bells & Mallets");
        Pre("Alien Handbell",     perc + "algo .5 acoarse .4667 afine .7 alevel .35 adec .5 bcoarse .2 blevel .4 bdec .6 ccoarse .3333 cfine .3 clevel .35 cdec .55 dcoarse .0667 dlevel .8 ddec .7 drel .65 brel .6 volume .75");
        Pre("Permafrost",         perc + "algo .3 acoarse .9333 alevel .25 adec .3 bcoarse .4667 blevel .4 bdec .5 ccoarse .2667 clevel .2 cdec .6 crel .6 dcoarse .1333 dlevel .8 ddec .7 drel .7 volume .7");
        Pre("Gong Protocol",      perc + "algo .2 acoarse .0667 afine .8 alevel .55 adec .7 bcoarse .1333 bfine .3 blevel .5 bdec .75 ccoarse .2 cfine .65 clevel .45 cdec .6 dcoarse 0 dlevel 1 ddec .85 drel .8 volume .8");
        Pre("Tropic Marimba",     perc + "algo .6 acoarse .2667 alevel .35 adec .08 bcoarse .1333 blevel .12 bdec .2 ccoarse .6 clevel .06 cdec .08 dcoarse .0667 dlevel 1 ddec .35 drel .3 volume .9");
        Pre("Phonk Cowbell FM",   perc + "algo .5 acoarse .2 afine .74 alevel .55 adec .25 bcoarse .1333 blevel .6 bdec .32 ccoarse .1333 cfine .8 clevel .5 cdec .2 dcoarse .2 dlevel .6 ddec .3 bwave 1 volume .7");
        Pre("Steel Pan Alley",    perc + "algo .7 acoarse .2 alevel .2 bcoarse .1333 blevel .3 bdec .35 ccoarse .0667 clevel .8 cdec .48 dcoarse .1333 dfine .51 dlevel .35 ddec .4 crel .35 volume .85");
        Pre("Crystal Radio",      perc + "algo 1 acoarse .0667 alevel .6 adec .6 bcoarse .3333 bfine .65 blevel .25 bdec .4 ccoarse .5333 cfine .4 clevel .18 cdec .3 dcoarse .8 dlevel .08 ddec .2 arel .6 brel .5 volume .85");
        Pre("Bell Cluster",       perc + "algo .5 acoarse .2333 alevel .45 adec .45 bcoarse .0667 blevel .6 bdec .65 bfine .53 ccoarse .3667 clevel .4 cdec .4 dcoarse .1 dlevel .7 ddec .65 drel .6 brel .6 volume .7");

        Section("Percussion");
        Pre("Amapiano Log Drum",  perc + "mono 1 algo .2 acoarse .0667 alevel .5 adec .12 bcoarse .1333 blevel .25 bdec .15 ccoarse 0 clevel .55 cdec .25 dcoarse 0 dlevel 1 ddec .48 drel .3 glide .25 volume .95");
        Pre("Rubber Snap",            perc + "algo .4 acoarse .9333 alevel .8 adec .1 bcoarse .7333 bfine .7 blevel .7 bdec .12 ccoarse .4667 clevel .7 cdec .1 dcoarse .2 dlevel 1 ddec .16 drel .1 feedback .9 volume .75");
        Pre("Tuned Tom Rack",     perc + "algo .4 acoarse 0 alevel .3 adec .1 bcoarse .1333 bfine .7 blevel .2 bdec .1 ccoarse 0 clevel .45 cdec .15 dcoarse 0 dlevel 1 ddec .38 drel .25 volume .95");
        Pre("Metal Hat",          perc + "algo .1 acoarse 1 afine .8 alevel .9 adec .3 bcoarse .7333 bfine .3 blevel .8 bdec .3 ccoarse .8 cfine .7 clevel .9 cdec .3 dcoarse .4667 dlevel .7 ddec .18 drel .12 feedback 1 filtype 1 filfreq .8 volume .8");
        Pre("Clave Code",         perc + "algo .5 acoarse .1333 alevel .2 adec .05 bcoarse .2667 blevel .5 bdec .12 ccoarse .3333 clevel .3 cdec .06 dcoarse .1333 dlevel .8 ddec .14 drel .1");
        Pre("Ringing Conduit",    perc + "algo .2 acoarse .2 afine .85 alevel .5 adec .25 bcoarse .4667 bfine .25 blevel .5 bdec .35 ccoarse .1333 cfine .75 clevel .45 cdec .3 dcoarse .0667 dlevel 1 ddec .5 drel .4 feedback .3 volume .75");
        Pre("Water Drum",         perc + "algo .3 acoarse 0 alevel .4 adec .2 bcoarse .0667 blevel .5 bdec .25 ccoarse 0 clevel .5 cdec .35 dcoarse .1333 dlevel .4 ddec .15 crel .25 volume .95");
        Pre("Laser Tom",          perc + "algo 0 acoarse 0 alevel .7 adec .2 bcoarse 0 blevel .8 bdec .2 ccoarse 0 clevel .85 cdec .22 dcoarse 0 dlevel 1 ddec .4 drel .2");

        Section("Brass");
        Pre("Synthwave Horns",    held + x1 + "algo .5 aatk .25 adec .4 alevel .45 blevel .7 bfine .52 catk .2 clevel .45 dlevel .7 dfine .48 datk .12 batk .15 brel .3 drel .3 volume .75");
        Pre("Dystopia Swell",     held + "algo .1 acoarse .0667 alevel .5 aatk .7 bcoarse .1333 blevel .35 batk .65 ccoarse .0667 clevel .5 catk .6 dcoarse 0 dlevel 1 datk .4 drel .6 volume .85");
        Pre("Tight Fanfare",      x1 + "algo .2 alevel .5 aatk .1 adec .2 asus .3 bcoarse .1333 blevel .35 bsus .3 clevel .5 catk .08 csus .4 dlevel 1 datk .05 dsus .6 drel .12 feedback .3 volume .75");
        Pre("Cinema Low Brass",   held + "algo .4 acoarse .0667 alevel .5 aatk .4 bcoarse 0 blevel .5 batk .45 ccoarse .1333 clevel .25 catk .5 dcoarse 0 dlevel 1 datk .3 drel .4 feedback .5 filfreq .6 volume .85");
        Pre("Hoover Horn",        held + "algo .2 acoarse 0 alevel .6 bcoarse .0667 bfine .56 blevel .6 ccoarse .0667 cfine .44 clevel .5 dcoarse .0667 dlevel 1 feedback .5 datk .05 mono 1 glide .45 volume .7");
        Pre("Reggae Stab Horn",   x1 + "algo .5 alevel .5 aatk .06 adec .15 asus .15 blevel .7 bdec .25 bsus .2 bcoarse .0667 ccoarse .1333 clevel .45 cdec .15 dcoarse .1333 dlevel .5 ddec .25 dsus .1 drel .1 brel .1");

        Section("Pads");
        Pre("Slow Nebula",        pad + "algo .8 acoarse .1333 afine .505 alevel .4 bcoarse .4667 blevel .15 batk .9 ccoarse .2 clevel .25 dcoarse .0667 dlevel .7 datk .8 drel .9 volume .8");
        Pre("Tritone Fog",        pad + "algo .5 acoarse .0667 alevel .35 bcoarse .0667 blevel .5 ccoarse .1333 clevel .3 dcoarse .0667 dsemi .75 dlevel .45 filfreq .5 volume .85");
        Section("Bass");
        Pre("Colour Bass FM",     held + "algo .5 acoarse .2 alevel .5 aatk .2 bcoarse 0 blevel .8 ccoarse .4667 clevel .35 catk .3 dcoarse .0667 dlevel .6 feedback .3 filfreq .8 mono 1 volume .75");
        Pre("Broken Pipe Bass",   bass + "algo .6 acoarse .1333 alevel .55 adec .3 bcoarse 0 blevel .5 bsus .6 ccoarse .2 clevel .15 cdec .2 dcoarse 0 dlevel 1 dsus .7 feedback .5 volume .8");
        Section("Leads");
        Pre("Chip Hero",          held + "mono 1 algo 1 awave 1 alevel .7 bwave 1 bcoarse .1333 blevel .25 clevel 0 dwave .33 dcoarse 0 dlevel .4 glide .15 volume .62");
        Pre("Snake Charmer",      held + "mono 1 algo .2 acoarse .2667 alevel .25 bcoarse .1333 blevel .5 ccoarse .3333 clevel .3 dcoarse .0667 dlevel .95 glide .5 datk .1 feedback .2 volume .75");
        Section("Keys & Plucks");
        Pre("Garage House Keys",  "algo .2 acoarse .1333 alevel .4 adec .18 bcoarse .0667 blevel .45 bdec .35 ccoarse .2 clevel .35 cdec .12 dcoarse .0667 dlevel 1 ddec .4 dsus .15 drel .12 volume .85");
        Pre("Sparkle Dust",       perc + "algo 1 acoarse .1333 alevel .5 adec .3 bcoarse .2667 blevel .4 bdec .4 bfine .52 ccoarse .5333 clevel .3 cdec .35 dcoarse .8 dlevel .2 ddec .3 arel .5 brel .6 crel .6 drel .6 volume .75");
        Section("Bells & Mallets");
        Pre("Wooden Teeth",       perc + "algo .4 acoarse .3333 alevel .45 adec .06 bcoarse .7333 blevel .3 bdec .05 ccoarse .2 clevel .3 cdec .1 dcoarse .1333 dlevel 1 ddec .25 drel .2 volume .9");
        Section("Percussion");
        Pre("Gabber Kick FM",     perc + "mono 1 algo .4 acoarse 0 alevel .9 adec .3 bcoarse 0 blevel .8 bdec .35 ccoarse 0 clevel .9 cdec .25 dcoarse 0 dlevel 1 ddec .42 drel .2 feedback .9 volume .85");
    }
}
