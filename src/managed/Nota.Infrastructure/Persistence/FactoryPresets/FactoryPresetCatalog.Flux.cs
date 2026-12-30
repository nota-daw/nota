// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Nota Flux: vector pad (vecx, vecy) between WARM 0,0 · GLASS 1,0 · MOOG 0,1 · GRAIN 1,1.
    // Motion rate 1/1 0 · 1/2 .2 · 1/4 .4 · 1/8 .6 · 1/8T .8 · 1/16 1; Env 0 pad → 1 pluck.
    private void MoreFlux()
    {
        On("flux", 11);
        const string toFilter = "target 0 ", toPitch = "target .333 ", toSpace = "target .667 ", toVector = "target 1 ";

        Section("Pads");
        Pre("Liquid Ceiling",    toVector + "vecx .55 vecy .1 age .2 motion .6 motrate 0 filter .58 env .05 space .85 listen .3 gain .7");
        Pre("Mono No Aware",     toSpace + "vecx .25 vecy .15 age .65 motion .25 motrate 0 filter .42 env .02 space .75 listen .4 gain .85");
        Pre("Dub Ember",         toFilter + "vecx .05 vecy .45 age .5 motion .4 motrate .2 filter .32 env .15 space .9 listen .5 gain .9");
        Pre("Halogen",           toVector + "vecx .95 vecy .05 age .1 motion .3 motrate 0 filter .8 env 0 space .7 listen .3 gain .7");
        Pre("Dust Cathedral",    toVector + "vecx .7 vecy .6 age .85 motion .4 motrate 0 filter .38 env .02 space 1 listen .4 gain .85");
        Pre("Weightless Low",    toFilter + "vecx .1 vecy .7 age .3 motion .5 motrate 0 filter .25 env .02 space .6 listen .4 tune .5 gain .95");
        Pre("Prism Tide",        toVector + "vecx .5 vecy .8 age 0 motion 1 motrate .4 filter .85 env .05 space .45 listen .4 gain .7");
        Pre("Shoreline",         toSpace + "vecx .95 vecy .75 age .8 motion .7 motrate .2 filter .42 env .1 space .9 listen .5 gain .85");
        Pre("Faded Polaroid",    toVector + "vecx .45 vecy .45 age 1 motion .3 motrate .2 filter .3 env .3 space .3 listen .3 tune .45 gain .95");
        Pre("Trance Fog",        toFilter + "vecx .3 vecy .05 age .15 motion .8 motrate .4 filter .6 env .08 space .75 listen .6 gain .75");
        Pre("Aluminium Sky",     toVector + "vecx 1 vecy .3 age .25 motion .45 motrate 0 filter .7 env 0 space .95 listen .3 gain .7");
        Pre("Sleeping Machine",  toFilter + "vecx .4 vecy .95 age .7 motion .6 motrate 0 filter .35 env .05 space .65 listen .3 gain .85");
        Pre("Violet Hour",       toVector + "vecx .35 vecy 0 age .4 motion .5 motrate .2 filter .5 env .12 space .7 listen .3 glide .2 gain .8");

        Section("Bass");
        Pre("Rolling Liquid Bass",toFilter + "vecx .3 vecy .7 age 0 motion .5 motrate .6 filter .48 env .55 space .2 glide .15 listen .4 gain .85");
        Pre("Halftime Slab",     toFilter + "vecx .1 vecy 1 age .3 motion .7 motrate .4 filter .42 env .3 space .1 glide .35 listen .6 gain .85");
        Pre("Garage Hollow",     toVector + "vecx .5 vecy .7 age .15 motion .2 motrate .6 filter .45 env .7 space .1 glide .15 listen .3 gain .85");
        Pre("Dust Sub",          toFilter + "vecx .2 vecy .6 age .9 motion .1 motrate 0 filter .22 env .4 space 0 listen .3 gain 1");
        Pre("Acid Memory",       toFilter + "vecx 0 vecy 1 age .1 motion .9 motrate .6 filter .5 env .75 space .1 glide .4 listen .7 gain .8");
        Pre("Grainy Reese",      toVector + "vecx .5 vecy .9 age .6 motion .55 motrate .2 filter .4 env .1 space .15 glide .3 listen .4 gain .85");
        Pre("Techno Piston",     toFilter + "vecx .05 vecy .9 age .2 motion .3 motrate 1 filter .3 env .9 space .05 listen .5 gain .95");
        Pre("Submerged Pluck",   toFilter + "vecx .3 vecy .75 age .25 motion .1 motrate .4 filter .3 env .8 space .35 listen .3 gain .95");
        Pre("Wobble Vector",     toVector + "vecx .5 vecy .85 age .15 motion 1 motrate .6 filter .45 env .2 space .1 glide .25 listen .5 gain .8");
        Pre("Broken Sub Triplet",toFilter + "vecx .1 vecy .85 age .4 motion .95 motrate .8 filter .38 env .25 space .1 listen .5 gain .85");

        Section("Leads");
        Pre("Glass Cutter",      toPitch + "vecx .9 vecy .5 age .05 motion .2 motrate .6 filter .85 env .35 space .4 glide .3 listen .3 gain .7");
        Pre("Warm Cry",          toFilter + "vecx .05 vecy .35 age .3 motion .35 motrate .4 filter .62 env .25 space .45 glide .5 listen .4 gain .75");
        Pre("Nocturnal Ferry",   toFilter + "vecx .25 vecy .8 age .45 motion .3 motrate .2 filter .55 env .2 space .6 glide .65 listen .3 gain .78");
        Pre("Dirty Whistle",     toPitch + "vecx .8 vecy .9 age .75 motion .3 motrate .6 filter .75 env .2 space .35 glide .45 listen .3 gain .75");
        Pre("Trance Vector",     toVector + "vecx .45 vecy .2 age .1 motion .5 motrate 1 filter .9 env .3 space .55 glide .1 listen .3 gain .7");
        Pre("Seasick Lead",      toPitch + "vecx .3 vecy .6 age .6 motion .9 motrate .2 filter .6 env .2 space .4 glide .55 listen .4 gain .75");
        Pre("Needle",            toVector + "vecx 1 vecy .7 age 0 motion .1 motrate .4 filter 1 env .45 space .25 glide .2 listen .2 gain .65");
        Pre("Phantom Oboe",      toFilter + "vecx .6 vecy .35 age .35 motion .2 motrate .4 filter .5 env .15 space .5 glide .35 listen .3 gain .8");
        Pre("Halo Lead",         toSpace + "vecx .5 vecy 0 age .15 motion .2 motrate .4 filter .55 env .3 space 1 glide .5 listen .4 gain .75");

        Section("Keys & Plucks");
        Pre("Progressive Glass", toFilter + "vecx .55 vecy .35 age .1 motion .6 motrate .6 filter .38 env .9 space .7 listen .4 gain .88");
        Pre("Dub Techno Hit",    toFilter + "vecx .15 vecy .5 age .55 motion .15 motrate .4 filter .35 env .78 space 1 listen .5 gain .9");
        Pre("Minimal Click Keys",toFilter + "vecx .9 vecy .85 age .3 motion .05 motrate .4 filter .55 env 1 space .15 listen .3 gain .9");
        Pre("Balearic Pluck",    toVector + "vecx .6 vecy .05 age .35 motion .35 motrate .4 filter .65 env .75 space .7 listen .3 gain .8");
        Pre("Dusty Upright",     toFilter + "vecx .3 vecy .3 age 1 motion .05 motrate .4 filter .48 env .65 space .3 listen .2 gain .9");
        Pre("Rave Memory Stab",  toFilter + "vecx .4 vecy .7 age .25 motion .2 motrate 1 filter .7 env .7 space .5 listen .5 gain .75");
        Pre("Frost Keys",        toSpace + "vecx 1 vecy 0 age .2 motion .25 motrate .2 filter .6 env .6 space .85 listen .3 gain .78");
        Pre("Mallet Vector",     toVector + "vecx .55 vecy .3 age 0 motion 0 motrate .4 filter .42 env .95 space .4 listen .2 gain .95");
        Pre("Garage Chord",      toFilter + "vecx .35 vecy .45 age .2 motion .1 motrate .6 filter .58 env .8 space .25 listen .4 gain .85");
        Pre("Neon Sticks",       toVector + "vecx .75 vecy .4 age .1 motion .8 motrate 1 filter .72 env .9 space .45 listen .3 gain .8");
        Pre("Slow Strum",        toFilter + "vecx .5 vecy .15 age .4 motion .2 motrate 0 filter .52 env .5 space .5 listen .3 gain .82");
        Pre("Afterparty Keys",   toSpace + "vecx .2 vecy .2 age .5 motion .3 motrate .4 filter .55 env .55 space .55 listen .4 gain .82");

        Section("Reactive");
        // Reactive — give them a drum or bass track as the source.
        Pre("Kick Eats Pad",     toFilter + "vecx .2 vecy .1 age .2 motion .1 motrate 0 filter .7 env 0 space .6 listen 1 gain .8");
        Pre("Snare Throws Space",toSpace + "vecx .6 vecy .4 age .3 motion .2 motrate .2 filter .5 env .3 space .2 listen 1 gain .8");
        Pre("Break Drives Vector",toVector + "vecx .1 vecy .9 age .3 motion .15 motrate .4 filter .5 env .2 space .3 listen 1 gain .8");
        Pre("Ghost Of The Loop", toSpace + "vecx .85 vecy .85 age .7 motion .3 motrate .2 filter .4 env .1 space .5 listen .95 gain .85");
        Pre("Hats Pull Pitch",   toPitch + "vecx .7 vecy .2 age .2 motion .1 motrate .6 filter .65 env .4 space .4 listen .6 gain .78");
        Pre("Bass Talks Back",   toFilter + "vecx .5 vecy 1 age .5 motion .2 motrate .4 filter .3 env .5 space .25 listen .9 glide .2 gain .9");
        Pre("Industrial Listener",toVector + "vecx 1 vecy 1 age .8 motion .4 motrate 1 filter .6 env .3 space .3 listen 1 gain .75");

        Section("Textures & FX");
        Pre("Mercury Rain",      toPitch + "vecx 1 vecy .6 age .4 motion 1 motrate 1 filter .8 env .6 space .9 listen .6 gain .65");
        Pre("Abandoned Mall",    toPitch + "vecx .3 vecy .2 age 1 motion .6 motrate 0 filter .3 env .05 space 1 listen .5 tune .4 gain .9");
        Pre("Circuit Swamp",     toVector + "vecx .6 vecy 1 age 1 motion .9 motrate .8 filter .35 env .3 space .5 listen .6 gain .85");
        Pre("Signal Flare",      toFilter + "vecx .5 vecy 1 age .1 motion 1 motrate .4 filter .9 env .1 space .8 listen .8 glide .8 gain .65");
        Pre("Iron Lung",         toFilter + "vecx 0 vecy .6 age .8 motion 1 motrate .2 filter .28 env 0 space .4 listen .7 gain .95");
        Pre("Polar Interference",toVector + "vecx .9 vecy 1 age .5 motion .7 motrate .6 filter 1 env .15 space .85 listen .5 gain .65");
        Pre("Wax Cylinder",      toPitch + "vecx .45 vecy .1 age 1 motion .5 motrate .4 filter .4 env .35 space .15 listen .4 gain .9");
        Pre("Trapped Light",     toSpace + "vecx 1 vecy .15 age 0 motion .9 motrate .8 filter .95 env .5 space 1 listen .5 gain .65");
        Pre("Conveyor",          toVector + "vecx .7 vecy .75 age .45 motion 1 motrate .4 filter .5 env .85 space .2 listen .5 gain .85");
        Pre("Black Lake",        toFilter + "vecx .15 vecy .85 age .55 motion .45 motrate 0 filter .18 env 0 space 1 listen .4 gain 1");
        Pre("Moth Wings",        toVector + "vecx .85 vecy .7 age .35 motion .95 motrate 1 filter .45 env .05 space .7 listen .3 gain .8");

        Section("Pads");
        Pre("Copper Choir",      toVector + "vecx .15 vecy .9 age .15 motion .35 motrate .4 filter .72 env .1 space .55 listen .4 gain .75");
        Pre("Second Sunrise",    toVector + "vecx .1 vecy .1 age .05 motion .7 motrate .2 filter .95 env 0 space .6 listen .3 gain .62");
        Pre("Grey Static Pad",   toSpace + "vecx .95 vecy .95 age 1 motion .25 motrate 0 filter .3 env 0 space .8 listen .3 gain .9");
        Section("Bass");
        Pre("Felt Bass",         toFilter + "vecx .35 vecy .35 age .4 motion .05 motrate .4 filter .28 env .65 space .1 listen .2 gain 1");
        Pre("Chrome Bass",       toFilter + "vecx .75 vecy .55 age .05 motion .25 motrate .6 filter .6 env .55 space .05 glide .25 listen .4 gain .8");
        Section("Leads");
        Pre("Synth Violin",      toPitch + "vecx .15 vecy .15 age .45 motion .15 motrate .6 filter .7 env .08 space .5 glide .3 listen .1 gain .78");
        Pre("Tape Trumpet",      toFilter + "vecx .1 vecy .65 age .85 motion .15 motrate .4 filter .6 env .3 space .3 glide .2 listen .3 gain .8");
        Pre("Ozone",             toVector + "vecx .7 vecy .3 age .1 motion .65 motrate .8 filter .85 env .15 space .65 glide .35 listen .3 gain .7");
        Section("Keys & Plucks");
        Pre("Rain Dance Pluck",  toPitch + "vecx .65 vecy .65 age .3 motion .4 motrate .8 filter .6 env .95 space .65 listen .2 gain .85");
        Pre("Cloud Rap Bells",   toSpace + "vecx .85 vecy 0 age .7 motion .3 motrate 0 filter .45 env .7 space .95 listen .3 tune .45 gain .85");
        Pre("Harpsichord Ghost", toVector + "vecx .95 vecy .25 age .55 motion .15 motrate .4 filter .9 env .8 space .35 listen .2 gain .75");
        Pre("Toy Factory",       toPitch + "vecx .9 vecy .4 age .6 motion .55 motrate .6 filter .8 env 1 space .1 listen .2 tune .55 gain .85");
        Section("Textures & FX");
        Pre("Nerve Ending",      toPitch + "vecx .55 vecy .55 age .2 motion .8 motrate 1 filter .7 env .25 space .3 listen .9 gain .75");
    }
}
