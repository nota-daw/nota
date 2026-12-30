// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Nota Pendulum: hold a chord and its balls play it.
    private void MorePendulum()
    {
        On("pendulum", 8);
        const string sync = "sync 1 ", free = "sync 0 quantize 0 ";
        const string glass = "wave .25 ", saw = "wave .5 ", sqr = "wave .75 ", bell = "wave 1 ", keys = "wave 0 ";
        const string mach = "sync 1 quantize .5 humanize 0 motion 0 attack .01 ";

        Section("Pads");
        Pre("Tide Tables",        free + saw + "balls .75 rate .58 freerate .85 motion .67 notelen .85 tone .3 attack .55 decay .8 release .85 detune .6 bright .25 panspread .8 volume .72");
        Pre("Dub Fog",            sync + saw + "balls .25 rate .62 division 0 motion .67 quantize .5 notelen .7 tone .2 attack .4 decay .7 release .8 detune .7 bright .4 panspread .6 spread .5 volume .9");
        Pre("Cirrus",             free + glass + "balls 1 rate .56 freerate .75 motion .33 notelen .8 tone .7 attack .5 decay .7 release .9 bright .7 panspread 1 spread .8 humanize .5 volume .65");
        Pre("Minor Vigil",        free + keys + "balls .5 rate .57 freerate .9 motion .67 notelen .9 tone .28 attack .45 decay .8 release .9 detune .5 scalemode .4 root 0 volume .85");
        Pre("Breathing Lattice",  sync + glass + "balls .75 rate .625 division 0 motion .67 quantize 0 notelen .75 tone .45 attack .5 decay .7 release .75 detune .55 bright .3 fm .15 spread .6 panspread .8 volume .75");
        Pre("Slow Exposure",      free + bell + "balls .5 rate .55 freerate 1 motion .67 notelen 1 tone .35 attack .6 decay .9 release 1 bright .2 detune .4 panspread .7 humanize .6 volume .8");
        Pre("Undertow Choir",     sync + sqr + "balls .5 rate .6 division 0 motion .33 quantize 0 notelen .8 tone .18 attack .5 decay .75 release .8 detune .8 bright .2 panspread .5 volume .9");
        Pre("Amber Reservoir",    free + saw + "balls 1 rate .42 freerate .8 motion .67 notelen .75 tone .38 attack .35 decay .7 release .85 detune .9 bright .15 spread 1 panspread 1 volume .68");

        Section("Keys & Plucks");
        Pre("Phase Music",        sync + keys + "balls .75 rate .755 division .25 motion 0 quantize 0 notelen .25 tone .5 attack .03 decay .4 release .35 spread .15 humanize 0 panspread .7 volume .8");
        Pre("Typewriter Rhodes",  sync + keys + "balls .5 rate .75 division .75 motion 1 quantize .5 notelen .15 tone .4 attack .02 decay .3 release .25 bright .5 humanize .1 volume .85");
        Pre("Broken Player Piano",free + keys + "balls 1 rate .8 freerate .35 motion 1 notelen .2 tone .7 attack .01 decay .35 release .3 detune .8 bright .8 humanize .9 spread .7 volume .7");
        Pre("Rain On Tin Keys",   free + keys + "balls 1 rate .7 freerate .45 motion .33 notelen .2 tone .65 attack .02 decay .3 release .4 bright .7 fm .2 humanize .8 panspread .9 volume .75");
        Pre("Garage Skips",       sync + keys + "balls .25 rate .875 division .5 motion 1 quantize .5 notelen .12 tone .55 attack .01 decay .25 release .15 bright .5 spread .33 volume .85");
        Pre("House Vamp",         sync + keys + "balls .5 rate .75 division .5 motion 0 quantize .5 notelen .22 tone .5 attack .01 decay .35 release .2 spread .4 bright .6 fm .1 volume .85");
        Pre("Pluck Orbit",        sync + glass + "balls .75 rate .69 division .5 motion .33 quantize .5 notelen .14 tone .7 attack .01 decay .28 release .4 panspread 1 volume .8");
        Pre("Nocturne Engine",    sync + keys + "balls .75 rate .62 division .25 motion .67 quantize .5 chordsort 1 notelen .45 tone .35 attack .06 decay .6 release .6 scalemode .4 volume .85");
        Pre("Folded Harp",        free + glass + "balls 1 rate .3 freerate .4 motion .67 notelen .25 tone .6 attack .02 decay .45 release .55 chordsort 1 spread .9 panspread .8 volume .75");
        Pre("Koto Clockwork",     sync + sqr + "balls .5 rate .8 division .5 motion 1 quantize .5 notelen .1 tone .6 attack .005 decay .28 release .35 bright .7 scalemode 1 volume .7");

        Section("Bells & Mallets");
        Pre("Gamelan Orrery",     sync + bell + "balls 1 rate .75 division .25 motion 0 quantize .5 notelen .35 tone .55 attack .01 decay .6 release .6 detune .9 fm .5 bright .6 spread .5 volume .68");
        Pre("Icicle Counter",     sync + glass + "balls .75 rate .875 division .5 motion 1 quantize .5 notelen .1 tone .95 attack .005 decay .35 release .5 bright 1 panspread 1 volume .65");
        Pre("Temple Mechanism",   sync + bell + "balls .25 rate .625 division 0 motion .33 quantize 1 notelen .7 tone .4 attack .01 decay .85 release .9 fm .7 detune .5 firstnote 1 volume .75");
        Pre("Kalimba Drift",      free + glass + "balls .5 rate .66 freerate .5 motion .33 notelen .2 tone .42 attack .01 decay .35 release .4 bright .35 scalemode 1 humanize .4 volume .9");
        Pre("Glockenspiel Swarm", free + bell + "balls 1 rate .9 freerate .3 motion 0 notelen .1 tone 1 attack .005 decay .12 release .2 bright 1 fm .7 detune .4 humanize .6 spread .8 panspread 1 volume .6");
        Pre("Toy Planetarium",    sync + bell + "balls .75 rate .69 division .5 motion .67 quantize .5 notelen .2 tone .7 attack .01 decay .4 release .5 scalemode .2 root 0 detune .7 volume .7");
        Pre("Submarine Bells",    free + bell + "balls .25 rate .6 freerate .7 motion .67 notelen .6 tone .22 attack .05 decay .8 release .85 fm .35 bright .3 volume .95");
        Pre("Vibes After Dark",   sync + glass + "balls .5 rate .62 division .25 motion .33 quantize 1 notelen .5 tone .38 attack .02 decay .7 release .65 bright .3 detune .6 scalemode .6 volume .88");
        Pre("Metal Snow",         free + bell + "balls 1 rate .64 freerate .6 motion .33 notelen .15 tone 1 attack .01 decay .5 release .7 fm 1 bright .8 humanize 1 panspread 1 volume .55");

        Section("Sequences");
        Pre("Peak Time Arp",      mach + saw + "balls .5 rate .75 division .75 notelen .15 tone .5 decay .28 release .2 detune .6 bright .7 panspread .3 volume .7");
        Pre("Trance Pendant",     mach + saw + "balls .75 rate .75 division .5 notelen .18 tone .75 decay .35 release .35 detune .9 bright .9 spread .34 panspread .8 volume .62");
        Pre("Electro Relay",      mach + sqr + "balls 0 rate 1 division .5 notelen .08 tone .45 decay .2 release .1 bright .8 panspread 0 volume .72");
        Pre("Berlin School",      mach + saw + "balls .5 rate .875 division .75 notelen .12 tone .32 decay .3 release .15 detune .2 bright .4 spread .2 chordsort 1 volume .85");
        Pre("Acid Pendulum",      mach + saw + "balls .25 rate 1 division .5 motion .33 notelen .1 tone .4 decay .18 release .1 fm .4 bright 1 volume .75");
        Pre("Chip Orbit",         mach + sqr + "balls .25 rate 1 division .75 notelen .2 tone .25 decay .3 release .08 bright 1 spread 0 detune 0 volume .55");
        Pre("Footwork Clock",     mach + sqr + "balls .75 rate .875 division .5 motion 1 notelen .08 tone .55 decay .18 release .1 spread .25 panspread .6 volume .7");
        Pre("Polymeter Five",     mach + glass + "balls .75 rate .75 division .5 quantize .5 spread .8 notelen .15 tone .6 decay .3 release .3 panspread .9 volume .78");
        Pre("Reverse Motor",      mach + saw + "balls .5 rate .125 division .5 notelen .12 tone .42 decay .25 release .15 detune .4 volume .8");
        Pre("Minimal Trigger",    mach + keys + "balls 0 rate .625 division .5 notelen .05 tone .35 decay .15 release .12 bright .6 fm .3 volume .95");
        Pre("Mallet Techno",      mach + glass + "balls .25 rate .875 division .5 notelen .09 tone .4 decay .22 release .15 fm .5 bright .4 chordsort 1 volume .9");
        Pre("Staircase Machine",  mach + bell + "balls 1 rate .75 division .25 motion 0 notelen .15 tone .55 decay .3 release .25 chordsort 1 spread .5 volume .72");
        Pre("Quarter Pulse",      mach + saw + "balls 0 rate .75 division .25 quantize 1 notelen .3 tone .25 decay .4 release .3 detune .7 bright .2 volume .95");
        Pre("Hocket Trio",        mach + sqr + "balls .25 rate .75 division .5 quantize .5 spread .5 notelen .14 tone .5 decay .25 release .2 panspread 1 bright .5 volume .75");
        Pre("Ravine Echo",        sync + saw + "balls 1 rate .81 division .25 motion 1 quantize .5 notelen .1 tone .5 attack .01 decay .25 release .5 humanize .15 panspread .8 volume .72");

        Section("Pads");
        Pre("Solar Array",        sync + glass + "balls 1 rate .59 division 0 motion .67 quantize 0 notelen .9 tone .6 attack .4 decay .8 release .85 detune 1 bright .5 spread .4 scalemode .8 volume .66");
        Pre("Grain Elevator",     free + sqr + "balls 1 rate .61 freerate .7 motion .33 notelen .5 tone .3 attack .3 decay .6 release .7 detune 1 fm .2 panspread .9 humanize .7 volume .75");
        Pre("Held Breath",        sync + saw + "hold 1 balls .25 rate .56 division 0 motion .67 quantize 0 notelen .95 tone .24 attack .65 decay .8 release .9 detune .5 bright .1 volume .95");

        Section("Keys & Plucks");
        Pre("Dorian Machine",     sync + keys + "balls .75 rate .81 division .5 motion .33 quantize .5 notelen .18 tone .52 attack .02 decay .32 release .3 scalemode .6 root 0 bright .6 volume .8");
        Pre("Prepared Clavier",   sync + sqr + "balls .5 rate .69 division .5 motion 1 quantize .5 notelen .07 tone .38 attack .005 decay .2 release .2 fm .8 detune .3 volume .85");
        Pre("Latched Lounge",     sync + keys + "hold 1 balls .5 rate .65 division .25 motion .33 quantize .5 notelen .4 tone .4 attack .04 decay .55 release .5 humanize .35 spread .3 volume .88");
        Pre("Elastic Strings",    free + saw + "balls .75 rate .75 freerate .25 motion 1 notelen .1 tone .45 attack .02 decay .25 release .3 detune .5 bright .5 panspread .6 volume .8");
        Pre("Cassette Etude",     free + keys + "balls .5 rate .64 freerate .55 motion .67 notelen .4 tone .25 attack .08 decay .5 release .5 detune 1 humanize .8 bright .2 volume .95");

        Section("Bells & Mallets");
        Pre("Phonk Carousel",     sync + bell + "balls .25 rate .875 division .5 motion 0 quantize .5 notelen .1 tone .5 attack .005 decay .25 release .2 fm .8 bright .9 scalemode .4 volume .75");
        Pre("Crystal Ladder",     sync + glass + "balls 1 rate .875 division .25 motion 0 quantize .5 notelen .22 tone .85 attack .01 decay .5 release .7 scalemode .2 bright .8 volume .62");
        Pre("Wind Up Bird",       free + glass + "balls .75 rate .85 freerate .5 motion 1 notelen .08 tone .9 attack .01 decay .2 release .25 fm .6 humanize .6 panspread .7 volume .7");
        Pre("Low Gong Cycle",     sync + bell + "balls 0 rate .56 division 0 motion .33 quantize 1 notelen 1 tone .2 attack .02 decay 1 release 1 fm .9 bright .5 volume .95");
        Pre("Pentatonic Marbles", free + bell + "balls .75 rate .72 freerate .4 motion 1 notelen .12 tone .6 attack .005 decay .35 release .4 scalemode 1 humanize .5 bright .4 volume .78");

        Section("Sequences");
        Pre("Strobe Chords",      mach + saw + "balls 0 rate 1 division .75 spread 0 notelen .04 tone .7 decay .12 release .08 detune .8 bright .8 volume .72");
        Pre("Melodic Techno Run", mach + saw + "balls .75 rate .875 division .5 notelen .16 tone .36 decay .3 release .35 detune .5 bright .5 scalemode .4 panspread .5 volume .8");
        Pre("Hyper Glitter",      mach + glass + "balls 1 rate 1 division .75 notelen .05 tone 1 decay .2 release .3 bright 1 spread .2 panspread 1 volume .55");
        Pre("Drunken Clock",      sync + sqr + "balls .5 rate .7 division .5 motion 1 quantize 0 humanize 1 notelen .15 tone .4 attack .01 decay .25 release .2 detune .6 volume .8");
        Pre("Three Machines",     mach + bell + "balls .25 rate .69 division .25 spread 1 notelen .2 tone .45 decay .35 release .3 fm .25 panspread 1 volume .8");
        Pre("Broken Escalator",   mach + sqr + "balls 1 rate .19 division .75 quantize .5 notelen .09 tone .6 decay .2 release .15 spread .7 chordsort 1 volume .65");
        Pre("Deep Sequence",      mach + sqr + "balls .5 rate .75 division .5 notelen .18 tone .15 decay .3 release .2 detune .4 bright .3 volume 1");
        Pre("Kinetic Stab",       mach + saw + "balls .25 rate .75 division .5 motion 1 quantize 1 notelen .12 tone .62 decay .25 release .12 fm .15 detune .7 volume .74");
        Pre("Mirror Arp",         sync + saw + "balls .5 rate .81 division .25 motion .33 quantize .5 notelen .14 tone .55 attack .01 decay .25 release .3 spread .6 panspread 1 humanize 0 volume .74");
        Pre("Night Bus",          sync + keys + "balls .25 rate .69 division .25 motion .33 quantize 1 notelen .28 tone .3 attack .02 decay .4 release .35 fm .15 bright .3 volume .95");
        Pre("Data Stream",        mach + bell + "balls .75 rate 1 division .75 notelen .05 tone .8 decay .15 release .12 fm 1 bright .7 panspread .8 volume .62");

        Section("Pads");
        Pre("Long Now",           free + bell + "balls .25 rate .53 freerate 1 motion .67 notelen 1 tone .5 attack .7 decay 1 release 1 detune .7 spread 1 bright .15 volume .85");
        Pre("Ghost Harmonium",    free + sqr + "balls .75 rate .57 freerate .9 motion .67 notelen .9 tone .22 attack .55 decay .9 release .8 detune .35 bright .35 fm .1 volume .85");
        Pre("Chlorophyll",        sync + saw + "balls 1 rate .65 division .25 motion .67 quantize 0 notelen .6 tone .42 attack .25 decay .6 release .7 detune .65 scalemode .8 bright .3 panspread .8 volume .72");
        Pre("Penumbra",           free + glass + "balls .5 rate .45 freerate .85 motion .33 notelen .85 tone .25 attack .5 decay .8 release .9 detune .8 bright .2 fm .3 volume .9");
        Pre("Ferment",            free + sqr + "balls 1 rate .54 freerate .5 motion 1 notelen .6 tone .33 attack .3 decay .5 release .8 detune 1 fm .6 spread 1 bright .2 humanize 1 volume .75");
        Section("Bells & Mallets");
        Pre("Harbour Buoy",       sync + bell + "balls .25 rate .56 division .25 motion 1 quantize 1 notelen .5 tone .32 attack .01 decay .7 release .8 fm .55 detune .2 spread .7 volume .9");
    }
}
