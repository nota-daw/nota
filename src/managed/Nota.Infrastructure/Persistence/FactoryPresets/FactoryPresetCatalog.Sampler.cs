// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Nota Sampler: shapes for whatever sample is loaded. LFO: shape Sin 0 / Tri .25 / Saw .5 /
    // Sqr .75 / S&H 1, free .05·600^v Hz; pitch .5 + st/48, cutoff .5 + oct/12; pitch envelope
    // .5 + st/96.
    private void MoreSampler()
    {
        On("sampler", 1);
        const string lp = "filtertype .333 ", hp = "filtertype .667 ", bp = "filtertype 1 ";
        const string pluck = "attack 0 sustain 0 fsustain 0 envcutoff 1 ";
        const string loop = "loopmode .5 loopxfade .4 ";

        Section("Basics");
        Pre("Velocity Digs In", "velstart .32 velamount .7 release .3");
        Pre("Round Robin Fake", "randstart .025 panrandom .25 release .25");
        Pre("Mono Retrigger",   "voicemode 1 release .3 attack .02 decay .5 sustain .3");
        Pre("Fifth Down",       "transpose .354 release .3");
        Pre("Backwards",        "reverse 1 release .35 attack 0 volume 1 end .5");

        Section("Pads");
        Pre("Fog Bank",         loop + lp + "attack .8 release .85 cutoff .5 resonance .1 spread .8 detune .52 lforate .2 lfocutoff .56");
        Pre("Stolen Chord",     loop + lp + "attack .45 release .75 cutoff .6 filterdrive .35 lforate .47 lfopitch .505 transpose .354 spread .5");
        Pre("Dawn Loop",        "loopmode 1 loopxfade .6 attack .75 release .85 filtertype .667 cutoff .3 spread .9 lforate .15 lfopan .5");
        Pre("Sidechain Breath", loop + lp + "attack .2 release .6 cutoff .66 lfosync 1 lforate .429 lfoshape .5 lfovol .75 lforetrig 1 spread .6");
        Pre("Octave Halo",      loop + hp + "attack .7 release .85 transpose .75 cutoff .4 spread 1 panrandom .5");
        Pre("Submerged Choir",  loop + lp + "attack .7 release .8 transpose .25 cutoff .44 resonance .25 lforate .25 lfocutoff .55 filterslope 1");
        Pre("Slow Shutter",     loop + lp + "attack .3 release .7 cutoff .55 resonance .3 envcutoff 1 envamount .7 fattack .85 fdecay .8 fsustain .4 frelease .8");
        Pre("Frayed Edges",     loop + bp + "attack .6 release .75 cutoff .62 resonance .15 lfoshape 1 lforate .55 lfopitch .503 lfocutoff .54 spread .7");

        Section("Bass");
        Pre("Reversed Eight",   "reverse 1 voicemode .5 transpose .25 attack .1 release .15 filtertype .333 cutoff .6 end .3");
        Pre("Long Slide 808",   "voicemode .5 glide .72 decay .85 sustain 0 release .5 filterdrive .3 filtertype .333 cutoff .6 penvamt .56 penvdec .22");
        Pre("Drill Slide",      "voicemode .5 glide .62 decay .8 sustain .1 release .35 filterdrive .55 filtertype .333 cutoff .7 penvamt .625 penvdec .15");
        Pre("Warehouse Rumble", lp + "voicemode .5 transpose .25 attack .35 release .45 cutoff .34 resonance .2 filterdrive .6 filterslope 1 lfosync 1 lforate .714 lfoshape .5 lfovol .7");
        Pre("Speed Garage Warp",loop + lp + "voicemode .5 glide .55 cutoff .5 resonance .45 envcutoff 1 envamount .7 fdecay .55 fsustain .2 penvamt .54 penvdec .4 filterdrive .4");
        Pre("Reese From Anything", loop + lp + "voicemode .5 transpose .25 detune .56 spread .5 cutoff .52 resonance .2 lforate .35 lfocutoff .56 lfopitch .504 filterdrive .5");
        Pre("Offbeat Donk",     lp + pluck + "voicemode .5 decay .5 release .3 cutoff .4 resonance .55 envamount .8 fdecay .32 penvamt .625 penvdec .1");

        Section("Leads");
        Pre("Nightcore Lead",   "voicemode .5 transpose .75 glide .4 release .35 filtertype .667 cutoff .35 lforate .76 lfopitch .508");
        Pre("Pitched Vocal Chop", lp + "voicemode .5 glide .52 attack .05 release .28 cutoff .8 resonance .2 loopmode .5 loopxfade .2 lforate .73 lfopitch .506 penvamt .479 penvdec .3");
        Pre("Rave Whistle",     loop + bp + "voicemode .5 glide .55 transpose .75 cutoff .75 resonance .7 keytrack 1 lforate .75 lfopitch .515");
        Pre("Phonk Lead",       loop + lp + "voicemode .5 glide .5 filterdrive .9 cutoff .72 resonance .3 release .25 detune .53");
        Pre("Broken Siren",     loop + "voicemode .5 lfoshape .25 lforate .45 lfopitch .65 filtertype 1 cutoff .68 resonance .4 release .4");
        Pre("Tape Stop Lead",   "voicemode .5 release .4 penvatt .75 penvdec .1 penvamt .25 filtertype .333 cutoff .75");
        Pre("Talking Lead",     loop + bp + "voicemode .5 glide .45 cutoff .6 resonance .65 lfosync 1 lforate .571 lfocutoff .64 filterdrive .5");

        Section("Keys & Plucks");
        Pre("Dub Chord Hit",    lp + pluck + "decay .55 release .55 cutoff .42 resonance .45 envamount .72 fdecay .42 frelease .5 filterdrive .3 velfilter .8");
        Pre("Deep House Stab",  lp + pluck + "decay .48 release .4 cutoff .5 resonance .2 envamount .68 fdecay .4 transpose .5 spread .3");
        Pre("Classic Rave Stab","decay .5 sustain .3 release .18 filterdrive .5 filtertype .667 cutoff .3 voicemode .5 penvamt .51 penvdec .05");
        Pre("Garage Organ Stab",lp + pluck + "decay .4 release .22 cutoff .62 envamount .66 fdecay .28 velamount .8");
        Pre("Granny Piano",     lp + "decay .72 sustain .2 release .55 cutoff .6 lforate .4 lfopitch .503 filterdrive .25 velfilter .75");
        Pre("Pizzicato Chop",   hp + "decay .34 sustain 0 release .25 cutoff .35 velamount .9 panrandom .3");
        Pre("Bitten Pluck",     bp + pluck + "decay .42 release .3 cutoff .5 resonance .55 envamount .82 fdecay .3 filterdrive .6");
        Pre("Late Bloomer",     lp + "decay .75 sustain .3 release .65 cutoff .48 envcutoff 1 envamount .7 fattack .6 fdecay .6 fsustain .3 frelease .6");
        Pre("Harmonic Skip",    hp + pluck + "transpose .896 decay .45 release .5 cutoff .3 envamount .4 fdecay .4 panrandom .5");

        Section("Bells & Mallets");
        Pre("Phonk Bell",       "transpose .604 decay .5 sustain 0 release .3 filterdrive .75 filtertype 1 cutoff .72 resonance .2");
        Pre("Frozen Mallet",    hp + "transpose .75 decay .7 sustain 0 release .75 cutoff .38 spread .8 panrandom .6");
        Pre("Wobbly Chime",     "transpose .75 decay .72 sustain 0 release .7 lforate .6 lfopitch .51 lfopan .4");
        Pre("Trap Bell",        "transpose .75 decay .62 sustain 0 release .5 filtertype .333 cutoff .75 penvamt .49 penvdec .35 filterdrive .2");
        Pre("Gamelan From Junk",bp + "keytrack 1 detune .58 decay .65 sustain 0 release .6 cutoff .66 resonance .75 randstart .02 panrandom .4");

        Section("Percussion");
        Pre("Gated Snare Room", "decay .45 sustain .5 dcurve .9 release .05 filterdrive .5 filtertype .667 cutoff .2");
        Pre("Click Extractor",  hp + "decay .3 sustain 0 release .08 cutoff .55 filterdrive .5 volume 1");
        Pre("Tom From Anything","decay .5 sustain 0 release .4 penvamt .7 penvdec .22 filtertype .333 cutoff .55 filterdrive .3");
        Pre("Gqom Thud",        lp + "decay .45 sustain 0 release .3 transpose .25 cutoff .45 filterdrive .8 penvamt .75 penvdec .12 voicemode 1");
        Pre("Shaker From Noise",hp + "attack .15 decay .45 sustain 0 release .15 cutoff .55 velamount 1 panrandom .3");
        Pre("Jersey Bounce",    "voicemode 1 decay .4 sustain 0 release .12 penvamt .583 penvdec .16 filterdrive .35");
        Pre("Zap Drum",         "decay .38 sustain 0 release .2 penvamt 1 penvdec .1 filtertype .333 cutoff .8");
        Pre("Foley Tick",       bp + "decay .35 sustain 0 release .15 cutoff .6 resonance .4 randstart .15 panrandom .8 velamount .9");
        Pre("Break Slicer",     "voicemode .5 velstart .7 release .1 filterdrive .35 transpose .54 volume 1");
        Pre("Industrial Clank", bp + "decay .42 sustain 0 release .35 transpose .3 cutoff .6 resonance .6 filterdrive 1 detune .6");
        Pre("Reverse Clap",     "reverse 1 attack .3 decay .5 sustain .6 release .05 filtertype .667 cutoff .4 end .3");

        Section("Textures & FX");
        Pre("Turntable Scrub",  loop + "lfoshape .25 lforate .5 lfopitch .8 voicemode .5 release .2");
        Pre("Riser Machine",    loop + hp + "penvatt .97 penvdec .95 penvamt .75 attack .9 release .3 cutoff .35 resonance .3");
        Pre("Downlifter",       loop + lp + "penvatt 0 penvdec .95 penvamt .85 attack .05 release .8 cutoff .75 envcutoff 1 envamount .65 fdecay .92 fsustain 0");
        Pre("Data Corruption",  loop + bp + "lfoshape 1 lforate .9 lfopitch .72 lfocutoff .7 lfopan 1 cutoff .6 resonance .5");
        Pre("Numbers Station",  loop + bp + "cutoff .7 resonance .5 filterdrive .8 lfoshape .75 lforate .42 lfovol .8 lfopitch .502");
        Pre("Pressure Drop",    lp + "transpose .125 attack .2 release .8 cutoff .4 filterdrive .7 loopmode 1 lforate .2 lfocutoff .58");
        Pre("Granite Drone",    "loopmode 1 loopxfade .5 " + bp + "transpose 0 attack .7 release .85 cutoff .45 resonance .6 filterdrive .6 lforate .1 lfocutoff .62 spread .8");
        Pre("Helicopter",       loop + lp + "lfoshape .5 lforate .85 lfovol 1 cutoff .55 transpose .25 lfopan .4");
        Pre("Memory Leak",      "reverse 1 loopmode .5 loopxfade .6 attack .65 release .8 filtertype 1 cutoff .58 resonance .3 lforate .3 lfopitch .51 randstart .4 spread .7");
        Pre("Stutter Gate",     loop + "lfosync 1 lforate .857 lfoshape .75 lfovol 1 release .1 filtertype .667 cutoff .25");
        Pre("Glass Elevator",   loop + hp + "transpose .5 attack .5 release .75 cutoff .45 resonance .5 penvatt .9 penvdec .9 penvamt .625 spread .9");
        Pre("Random Access",    "randstart .4 decay .5 sustain .4 release .3 panrandom 1 filtertype 1 cutoff .5 resonance .25");
        Pre("Overdriven PA",    bp + "loopmode .5 cutoff .62 resonance .15 filterdrive 1 release .3 lforate .3 lfocutoff .52");

        Section("Bass");
        Pre("Baile Funk Tamborzao", lp + "voicemode .5 transpose .25 decay .55 sustain 0 release .2 cutoff .62 filterdrive .9 penvamt .6 penvdec .18 envcutoff 1 envamount .6 fdecay .3 fsustain 0");
        Pre("Ghost Sub",        lp + "transpose .25 voicemode .5 loopmode .5 loopxfade .5 cutoff .3 filterslope 1 attack .1 release .4 glide .5");
        Section("Pads");
        Pre("Tape Choir Slowed",loop + lp + "transpose .354 attack .55 release .8 cutoff .52 lforate .35 lfopitch .508 filterdrive .4 spread .7");
        Section("Keys & Plucks");
        Pre("Footwork Chop",    "voicemode .5 transpose .646 decay .55 sustain .2 release .06 velstart .6 filterdrive .3 lfosync 1 lforate .714 lfoshape .75 lfovol .6 lforetrig 1 volume 1");
        Pre("Bitwise Harp",     hp + pluck + "decay .55 release .55 transpose .75 cutoff .5 resonance .4 envamount .3 fdecay .5 spread .8 lforate .55 lfopan .6");
    }
}
