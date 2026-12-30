// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Linq;

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Nota Consort: Seq(…) adds the 16 steps, Cable(…) a patch cord (jack numbers in Consort.h).
    // seqmode 0 off / .5 sequence / 1 arp · seqrate 1/4 0 · 1/8 .2 · 1/8T .4 · 1/16 .6 · 1/16T .8 · 1/32 1.
    private void MoreConsort()
    {
        On("consort", 15);
        const string solo = "mix2 0 mix3 0 mix4 0 ", mono = "voicemode 0 unison 0 ", poly = "truepoly 1 ";
        const string pad = "aattack .6 adecay .65 asustain .85 arelease .7 fattack .6 fdecay .7 fsustain .55 frelease .7 ";
        const string pluck = "aattack 0 asustain 0 arelease .4 fattack 0 fsustain 0 frelease .4 ";
        const string echo = "dlymix .35 dlyfb .5 ";
        const string seq = "seqmode .5 seqrate .6 ", arp = "seqmode 1 seqrate .6 ";

        Section("Pads");
        Pre("Four Lane Pad",       pad + poly + "o1oct .25 o4oct .75 o2freq .515 o3freq .485 cutoff .45 reso .15 fenvamt .62 spacing .7 drift .4 volume .55");
        Pre("Dub Archipelago",     pad + echo + "o2freq .714 o3freq .5 cutoff .38 reso .4 fenvamt .55 dlytime .75 dlyfb .75 lforate .25 lfocut .4 volume .6");
        Pre("Bucket Brigade Haze", pad + "o1wave 0 o3wave 0 cutoff .55 fenvamt .5 dlymix .55 dlyfb .6 dlytime .4 drift .7 lforate .35 lfopitch .54 volume .65");
        Pre("Pulse Procession",    pad + "o1wave 1 o2wave 1 o3wave 1 o4wave 1 o3freq .52 lfopwm .6 lforate .4 cutoff .5 fenvamt .55 volume .58");
        Pre("High Passed Dawn",    pad + poly + "filtmode 1 spacing .35 cutoff .6 reso .3 fenvamt .55 o4oct .75 " + echo + "volume .7");
        Pre("Paraphonic Fog",      pad + solo + "mix1 .8 mix2 .8 mixnoise .25 noisecolor 1 cutoff .4 reso .5 fenvamt .6 kbdtrk .8 volume .75");
        Pre("Suspended Fourths",   pad + "voicemode .5 o2freq .857 o4freq .857 o3oct .25 cutoff .48 reso .2 fenvamt .58 drift .5 dlymix .25 volume .56");
        Pre("Cable Knit",          Cable(pad + "lforate .2 cutoff .48 reso .3 fenvamt .55 " + echo, 1, 1, 9, .6f, 2, 3, 11, .25f));

        Section("Bass");
        Pre("Hard Techno Ladder",  mono + "o1oct .25 o2oct .25 o3oct 0 mix4 0 mixdrive 1 cutoff .3 reso .35 fenvamt .7 fdecay .3 fsustain .05 adecay .4 asustain .3 arelease .2 spacing .5 volume .6");
        Pre("Phase Reese",         mono + "o1oct .25 o2oct .25 o3oct .25 o4oct .25 o2freq .53 o3freq .47 o4freq .55 cutoff .42 reso .25 fenvamt .5 filtmode 1 spacing .42 lforate .2 lfocut .4 volume .55");
        Pre("Rubber Consort",      mono + pluck + solo + "o1oct .25 o1wave .667 cutoff .3 reso .45 fenvamt .78 fdecay .35 adecay .45 glide .25 volume .85");
        Pre("Sub Foundry",         mono + solo + "o1oct 0 o1wave 0 mix2 .3 o2oct .25 o2wave .667 cutoff .3 fenvamt .55 asustain .9 basscomp 1 volume .85");
        Pre("Dirty Quartet",       mono + "o1oct .25 o2oct 0 o3oct .25 o4oct 0 o3freq .54 mix1 1 mix2 1 mix3 1 mix4 1 mixdrive 1 cutoff .45 reso .1 fenvamt .55 fdecay .4 fsustain .3 volume .48");
        Pre("Ring Mod Sub",        Cable(mono + solo + "o1oct 0 o1wave 0 o3oct .25 o3wave 0 o3freq .7 mix1 1 mixdrive 1 cutoff .5 fenvamt .55 fdecay .4 volume .8", 1, 6, 14, .5f));
        Pre("Cross Mod Growl",     Cable(mono + solo + "o1oct .25 mix1 1 o3oct 0 o3wave 0 mixdrive 1 cutoff .42 reso .4 fenvamt .62 fdecay .5 fsustain .3 volume .7", 1, 6, 10, .45f, 2, 6, 5, .06f));
        Pre("Acid Quartet",        mono + solo + "o1oct .25 mix1 1 cutoff .3 reso .85 fenvamt .8 fdecay .35 fsustain 0 asustain .7 arelease .15 mixdrive 1 spacing .5 filtmode .5 glide .2 volume .62");

        Section("Leads");
        Pre("Twin Peak Lead",      mono + "o2freq .51 mix3 0 mix4 0 filtmode .5 spacing .75 cutoff .5 reso .65 fenvamt .62 fdecay .5 fsustain .5 glide .35 dlymix .25 volume .65");
        Pre("Solder Smoke",        mono + "o2sync 1 o2freq .8 mix1 .2 mix2 1 mix3 0 mix4 0 mixdrive 1 cutoff .62 reso .3 fenvamt .6 glide .3 " + echo + "volume .62");
        Pre("Night Drive Lead",    mono + "o2freq .512 o3oct .25 mix4 0 cutoff .52 fenvamt .65 fdecay .55 fsustain .45 glide .4 dlymix .4 dlytime .72 dlyfb .45 lforate .58 lfopitch .53 volume .6");
        Pre("Barbed Wire",         Cable(mono + solo + "mix1 1 o3oct 1 o3wave 0 cutoff .7 reso .4 mixdrive 1 glide .2 dlymix .2 volume .6", 1, 6, 5, .12f));
        Pre("Pan Pipe Patch",      mono + solo + "o1wave 0 o1oct .75 mix1 .8 mixnoise .3 cutoff .55 reso .55 kbdtrk 1 aattack .15 arelease .4 fenvamt .55 " + echo + "volume .85");
        Pre("Detuned Militia",     "voicemode 0 unison 1 o2freq .54 o3freq .46 o4freq .57 cutoff .65 reso .15 fenvamt .55 glide .25 mixdrive 1 volume .46");
        Pre("Duophonic Lament",    "voicemode .5 o1wave 0 o2wave .333 o2freq .505 o3wave 0 o4wave .333 cutoff .5 reso .35 fenvamt .58 glide .5 aattack .1 arelease .5 lforate .56 lfopitch .535 dlymix .35 volume .66");
        Pre("Klaxon Ferry",        mono + "o2freq .857 o3freq .714 o1wave .667 o2wave .667 o3wave .667 mix4 0 cutoff .6 reso .2 fenvamt .5 lforate .3 lfopitch .58 volume .52");
        Pre("Velocity Razor",      Cable(mono + "o2oct .75 o1wave 1 o2wave 1 pw .15 mix3 0 mix4 0 cutoff .45 fenvamt .6 fdecay .4 fsustain .3 volume .62", 1, 15, 10, .6f, 2, 15, 12, .4f));

        Section("Keys & Plucks");
        Pre("Dub Stab Machine",    pluck + echo + "o2freq .714 o3freq 1 cutoff .4 reso .35 fenvamt .72 fdecay .4 adecay .45 dlytime .7 dlyfb .65 volume .62");
        Pre("House Quartet",       pluck + poly + "o3oct .75 cutoff .45 fenvamt .7 fdecay .38 adecay .45 volume .62");
        Pre("Velvet Hammer",       pluck + poly + "o1wave 0 o2wave .667 o3wave 0 o4wave 0 o4oct 1 mix4 .3 cutoff .5 fenvamt .62 fdecay .3 adecay .55 velvca 1 volume .85");
        Pre("Bucket Pluck",        pluck + poly + "dlymix .5 dlyfb .6 dlytime .35 dlyspacing .8 cutoff .42 reso .4 fenvamt .75 fdecay .3 adecay .42 volume .9");
        Pre("Hollow Harpsi",       pluck + poly + "o1wave 1 o2wave 1 o3wave 1 o4wave 1 pw .1 o3oct .75 o4oct .75 cutoff .65 fenvamt .6 fdecay .35 adecay .48 volume .62");
        Pre("Organ Transplant",    poly + "o1wave 0 o2wave 0 o3wave 0 o4wave 0 o2oct .75 o3oct 1 o4oct .75 o4freq 1 mix2 .6 mix3 .4 mix4 .4 cutoff .7 fenvamt .5 aattack 0 adecay .3 asustain .8 arelease .12 lforate .65 lfopitch .515 volume .75");
        Pre("Bandpass Marimba",    pluck + poly + solo + "o1wave 0 mix1 1 filtmode 0 spacing .6 cutoff .42 reso .35 kbdtrk 1 fenvamt .65 fdecay .3 adecay .5 volume 1");
        Pre("Trance Splinter",     pluck + "unison 1 o2freq .53 o3freq .47 o4oct .75 cutoff .42 fenvamt .82 fdecay .32 adecay .42 " + echo + "volume .8 adecay .5");

        Section("Sequences");
        Pre("Warehouse Loop",      Seq(mono + seq + pluck + "o1oct .25 cutoff .36 reso .45 fenvamt .72 fdecay .32 adecay .38 mixdrive 1 dlymix .15 volume .58", "nn.nn.nnnn.nn.nr", 0, 0, 0, 0, 3, 0, 0, 0, 0, -2, 0, 0, 0, 0, 0, 1));
        Pre("Melodic Techno Line", Seq(mono + seq + echo + "o2freq .508 mix4 0 cutoff .4 reso .3 fenvamt .7 fdecay .42 fsustain .15 adecay .48 asustain .2 volume .6", "nnnnnnnnnnnnnnnn", 0, 7, 12, 7, 3, 7, 12, 15, 0, 7, 10, 7, -2, 5, 10, 14));
        Pre("Psy Gallop",          Seq(mono + seq + pluck + solo + "o1oct .25 mix1 1 cutoff .3 reso .3 fenvamt .82 fdecay .24 adecay .28 arelease .1 volume .85", ".nnn.nnn.nnn.nnn"));
        Pre("Electro Ratchets",    Seq(mono + seq + pluck + "o1wave .667 o2wave .667 o1oct .25 o2oct .25 mix3 0 mix4 0 cutoff .42 reso .55 fenvamt .72 fdecay .25 adecay .3 volume .68", "n.rn..n.n.rnn..r", 0, 0, 12, 0, 0, 0, 3, 0, 0, 0, 10, 0, -2, 0, 0, 12));
        Pre("Broken Clock Arp",    arp + echo + "seqorder .5 arpoct .5 seqswing .6 cutoff .52 fenvamt .65 fdecay .35 adecay .4 asustain .1 volume .62");
        Pre("Trance Cathedral Arp",arp + pluck + "arpoct 1 unison 1 cutoff .55 reso .2 fenvamt .72 fdecay .35 adecay .42 dlymix .45 dlyfb .65 dlytime .68 volume .55");
        Pre("Chip Arp Consort",    arp + pluck + mono + solo + "seqrate 1 o1wave .667 mix1 1 cutoff .9 fenvamt .5 adecay .3 arpoct .5 volume .68");
        Pre("Footwork Triplets",   Seq(mono + "seqmode .5 seqrate .8 " + pluck + "o1oct .25 o2oct 0 mix3 0 mix4 0 cutoff .4 reso .3 fenvamt .68 fdecay .3 adecay .35 volume .7", "nn.nnnr.nn.nrnnn", 0, 0, 0, 7, 0, 0, 12, 0, -2, -2, 0, 5, 0, 0, 12, 10));
        Pre("Sleepwalk Sequence",  Seq(seq + pad + echo + "seqrate .2 cutoff .45 fenvamt .6 volume .56", "ntn.nttn.nt.nnt.", 0, 0, 7, 0, 3, 3, 3, 10, 0, 12, 12, 0, 5, 3, 3, 0));
        Pre("Minimal Pulse Code",  Seq(mono + seq + pluck + solo + "o1wave 0 o1oct .5 mix1 1 cutoff .4 reso .7 kbdtrk 1 fenvamt .6 fdecay .15 adecay .3 dlymix .3 volume 1", "n..n..n...n.n...", 0, 0, 0, 12, 0, 0, 0, 0, 0, 0, 19, 0, 7, 0, 0, 0));
        Pre("Berlin Ostinato",     Seq(mono + seq + echo + "o2oct .25 mix3 0 mix4 0 cutoff .42 reso .4 fenvamt .65 fdecay .35 adecay .4 asustain .1 lforate .1 lfocut .7 volume .62", "nnnnnnnnnnnnnnnn", 0, 0, 12, 0, 7, 0, 12, 10, 0, 0, 12, 0, 7, 0, 3, 5));
        Pre("Untended Patch Garden", Cable(arp + echo + poly + pluck + "seqorder 1 arpoct .5 lfowave .8 lfosync 1 lforate .846 cutoff .5 reso .5 fenvamt .6 fdecay .3 adecay .4 volume .68", 1, 1, 10, .5f, 2, 1, 18, .5f));
        Pre("Drill Slide Line",    Seq(mono + "seqmode .5 seqrate .4 " + solo + "o1oct 0 o1wave 0 mix1 1 mixdrive 1 glide .55 cutoff .5 fenvamt .55 adecay .6 asustain .6 volume .85", "nt.nn.tt.nr.nt.n", 0, 0, 0, 0, 7, 0, 12, 12, 0, -2, 0, 0, 3, 3, 0, 1));
        Pre("Jungle Bass Roll",    Seq(mono + seq + "o1oct .25 o2oct 0 o2freq .54 mix3 0 mix4 0 cutoff .38 reso .3 fenvamt .6 fdecay .45 fsustain .3 adecay .5 asustain .6 arelease .15 volume .64", "ntn..nntnr.nntt.", 0, 0, 0, 0, 0, 3, 5, 5, 0, 0, 0, -2, 7, 7, 7, 0));

        Section("Textures & FX");
        Pre("Self Patched",        Cable(poly + "reso .7 cutoff .45 fenvamt .55 lforate .4 aattack .3 arelease .7 " + echo, 1, 1, 7, .2f, 2, 5, 11, .4f, 3, 2, 18, .5f));
        Pre("Tape Echo Accident",  Cable("dlymix .65 dlyfb .85 dlytime .6 lfowave 1 lforate .45 cutoff .5 adecay .35 asustain 0 volume .85", 1, 1, 16, .5f));
        Pre("Noise Choir",         mono + "mix1 .1 mix2 0 mix3 0 mix4 0 mixnoise 1 filtmode .5 spacing .7 cutoff .5 reso .9 kbdtrk 1 fenvamt .55 aattack .5 arelease .7 " + echo + "volume .75");
        Pre("Ladder Bird",         Cable(solo + "mix1 .6 o1wave 0 o1oct .75 reso .8 cutoff .55 lfowave .4 lforate .75 " + echo + "asustain 0 adecay .55 volume 1 mix1 1 reso .6", 1, 1, 4, .15f));
        Pre("Static Field",        Cable("o1wave .667 o4oct 1 mixnoise .4 cutoff .55 reso .4 aattack .4 arelease .6 dlymix .5 dlydigital 1 dlyfb .7 volume .58", 1, 8, 4, .1f, 2, 8, 10, .4f));
        Pre("Descent Engine",      mono + "o1oct 0 o2oct 0 o2freq .57 o3oct .25 o3freq .43 cutoff .7 reso .55 fenvamt .15 fattack 0 fdecay .95 fsustain 1 asustain 1 arelease .7 lforate .1 lfopitch .4 mixdrive 1 volume .52");
        Pre("Clockwork Insects",   Cable(arp + pluck + "seqrate 1 seqorder 1 arpoct 1 o1oct 1 o3oct 1 o1wave 1 pw .1 filtmode 0 spacing .5 cutoff .6 reso .4 adecay .35 dlymix .5 dlytime .3 volume 1", 1, 1, 10, .4f));
        Pre("Broken Ferris Wheel", "o1wave 0 o2wave 0 o3wave 0 o4wave 0 o2freq .6 o3freq .42 lforate .4 lfopitch .65 cutoff .6 dlymix .5 dlyfb .6 aattack .2 arelease .6 drift 1 volume .72");
        Pre("Sample Hold Cathedral", pad + "lfowave .8 lforate .6 lfocut .75 cutoff .45 reso .55 dlymix .5 dlyfb .75 dlytime .8 volume .58");
        Pre("Submarine Patch",     Cable(mono + solo + "o1oct 0 o1wave 0 mix1 1 mixnoise .15 cutoff .35 reso .85 fenvamt .7 fdecay .5 fsustain 0 adecay .8 asustain 0 arelease .8 dlymix .55 dlyfb .75 dlytime .8 volume .88", 1, 2, 5, .1f));

        Section("Pads");
        Pre("Glass Quartet",       pad + poly + "o1wave 0 o2wave 0 o3wave 0 o4wave 1 pw .2 o2oct .75 o3oct 1 mix3 .4 mix4 .3 cutoff .7 fenvamt .52 " + echo + "volume .72");
        Pre("Trench Coat",         pad + "o1oct 0 o2oct .25 o2freq .52 mix3 .4 mix4 .3 cutoff .32 reso .2 fenvamt .6 drift .6 volume .68");
        Pre("Slow Gate Strings",   pad + poly + "lfowave .6 lfosync 1 lforate .462 lfocut .7 o2freq .53 o4freq .47 cutoff .42 fenvamt .5 dlymix .3 volume .56");
        Section("Bass");
        Pre("Garage Foursome",     mono + pluck + "o1oct .25 o1wave .667 o2oct .25 o2wave .667 o2freq .52 o3oct .5 o3freq 1 mix3 .3 mix4 0 cutoff .4 reso .3 fenvamt .68 fdecay .3 adecay .4 asustain .25 volume .7");
        Pre("Wheel Growler",       Cable(mono + "o1oct .25 o2oct .25 o2freq .525 mix3 0 mix4 0 mixdrive 1 cutoff .35 reso .55 fenvamt .55 lfosync 1 lforate .692 lfocut .75 asustain 1 volume .6", 1, 1, 9, .5f));
        Section("Leads");
        Pre("Ghost Quartet",       "voicemode 1 o1wave 0 o2wave 0 o3wave 0 o4wave 0 o2oct .75 cutoff .5 reso .6 fenvamt .55 aattack .3 arelease .7 glide .6 dlymix .5 dlyfb .65 volume .78");
        Pre("Copper Theremin",     Cable(mono + solo + "o1wave 0 mix1 1 glide .75 aattack .25 arelease .5 cutoff .7 lforate .6 dlymix .4 volume .88", 1, 1, 4, .012f));
        Section("Keys & Plucks");
        Pre("Patchbay Clav",       pluck + poly + "o1wave 1 pw .15 o3wave 1 o3oct .25 mix2 0 mix4 0 filtmode 0 spacing .7 cutoff .4 reso .25 fenvamt .65 fdecay .28 adecay .42 arelease .15 volume 1");
        Pre("Chrome Dulcimer",     Cable(pluck + poly + "o1wave 0 o3wave 0 o3oct 1 o3freq .6 mix2 0 mix3 .2 mix4 0 cutoff .75 fenvamt .55 fdecay .3 adecay .55 " + echo + "volume .82", 1, 6, 5, .04f));
        Section("Sequences");
        Pre("Pentatonic Machine",  Seq(poly + seq + pluck + echo + "o1wave 0 o2wave .667 cutoff .5 fenvamt .66 fdecay .3 adecay .4 volume .68", "nn.nn.n.nnn.nr.n", 0, 3, 0, 7, 10, 0, 12, 0, 15, 12, 10, 0, 7, 5, 0, 3));
        Pre("Dub Clock",           Seq(seq + pluck + "o2freq .714 o3freq 1 cutoff .4 reso .3 fenvamt .7 fdecay .35 adecay .4 dlymix .5 dlyfb .75 dlytime .72 volume .58", "..n......n..n..."));
        Section("Textures & FX");
        Pre("Metal Loom",          Cable(poly + pluck + arp + "o1wave .667 o3wave .667 o3freq .8 cutoff .65 adecay .35 dlymix .4 dlydigital 1 dlytime .2 dlyfb .8 volume .62", 1, 6, 14, .8f, 2, 3, 16, .3f));

        Section("Bass");
        Pre("Speed Garage Warp",   mono + solo + "o1oct .25 mix1 1 o1wave 1 pw .4 lfopwm .5 lforate .55 mixdrive 1 glide .45 cutoff .38 reso .45 fenvamt .7 fdecay .45 fsustain .2 volume .68");
        Section("Pads");
        Pre("Unstable Orbit",      pad + "drift 1 lfowave .8 lforate .3 lfopitch .515 o2oct .25 o3oct .75 o4oct 1 mix4 .25 cutoff .5 reso .3 dlymix .4 dlyfb .6 volume .6");
        Section("Leads");
        Pre("Acid Reflection",     Seq(mono + seq + solo + "mix1 1 cutoff .35 reso .8 fenvamt .78 fdecay .3 fsustain 0 adecay .4 asustain .3 glide .3 mixdrive 1 dlymix .3 dlytime .7 volume .6", "nntnn.nnt.nnrntn", 0, 0, 12, 3, 0, 0, 10, 0, 12, 0, 1, 0, 0, 7, 12, -2));
    }

    private static string Seq(string values, string types, params int[] pitches) => values + Text(ConsortSeq(types, pitches));

    // Up to three cords, each: slot, source jack, destination jack, depth −1..1.
    private static string Cable(string values, int slot1, int src1, int dst1, float depth1,
                                int slot2 = 0, int src2 = 0, int dst2 = 0, float depth2 = 0,
                                int slot3 = 0, int src3 = 0, int dst3 = 0, float depth3 = 0)
        => values + Text(Cab(slot1, src1, dst1, depth1))
           + (slot2 > 0 ? Text(Cab(slot2, src2, dst2, depth2)) : "")
           + (slot3 > 0 ? Text(Cab(slot3, src3, dst3, depth3)) : "");

    private static string Text((string Key, float Value)[] values)
        => string.Concat(values.Select(v => FormattableString.Invariant($" {v.Key} {v.Value:R}")));
}
