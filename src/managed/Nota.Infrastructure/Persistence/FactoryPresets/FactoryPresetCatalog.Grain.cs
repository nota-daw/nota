// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Nota Grain: each preset names the factory source it plays (GrainSources).
    private void MoreGrain()
    {
        On("grain", 10);
        const string frz = "scanmode .5 ", key = "scanmode 1 ", scan = "scanmode 0 ";
        const string pad = "attack .6 release .78 ";
        const string pluck = "attack .02 sustain 0 release .5 ";

        Section("Pads");
        Pre("Organ Dust",       "organ",        frz + pad + "position .5 grainsize .5 density .7 spray .3 posrand .3 pitchrand .03 spread .9 filfreq .6 volume .8");
        Pre("Velvet Curtain",   "strings",      frz + pad + "position .3 grainsize .85 density 1 coarse .25 filfreq .45 spread .6 posrand .2 attack .8 volume .9");
        Pre("Flute Weather",    "flute",        frz + pad + "position .5 grainsize .75 density .9 coarse .354 posrand .3 spread 1 panrand .7 filfreq .65 volume .9");
        Pre("Epic Blur",        "brass",        scan + pad + "scan .54 position .2 grainsize .8 density 1 coarse .646 filfreq .55 spread .9 posrand .3 volume .8");
        Pre("Melted Keys",      "epiano",       frz + pad + "position .1 grainsize .7 density .9 posrand .3 spray .3 spread .8 pitchrand .015 filfreq .6 volume 1");
        Pre("Fifth Dimension",  "glass-pad",    frz + pad + "position .6 coarse .646 grainsize .85 density .9 grainshape .333 spread 1 posrand .4 filfreq .8 volume .9");

        Section("Voices & Choirs");
        Pre("Cathedral Static", "choir",        frz + pad + "position .3 grainsize .25 density .9 grainshape 1 posrand .5 panrand 1 spread 1 filtype 1 filfreq .7 filreso .3 volume 1");
        Pre("Robot Monks",      "vowels",       frz + "position .7 coarse .25 grainsize .3 density .2 grainshape .667 posrand 0 spray 0 attack .1 release .4 filreso .4 filfreq .7 volume .95");
        Pre("Hyperpop Choir",   "choir",        frz + "position .5 coarse .75 fine .52 grainsize .35 density .8 posrand .05 attack .05 release .4 filtype .5 filfreq .4 spread .7 volume .95");
        Pre("Vowel Keys",       "vowels",       key + "position .5 grainsize .5 density .7 posrand .02 spray .02 attack .04 decay .7 sustain .4 release .5 volume .9");
        Pre("Breath Between",   "whisper",      scan + pad + "scan .54 grainsize .85 density .8 filtype 1 filfreq .72 filreso .6 spread 1 panrand .5 volume 1");

        Section("Bass");
        Pre("Talking Growl",    "fm-growl",     scan + "scan .7 grainsize .35 density .5 grainshape .667 posrand 0 spray 0 attack .02 release .2 filfreq .7 filreso .4 spread .2 volume .6");
        Pre("Growl Freeze",     "fm-growl",     key + "position .4 grainsize .55 density .7 posrand .01 spray .02 spread .2 attack .02 release .2 filfreq .6 volume .85");
        Pre("Reese Pulveriser",    "saw-ensemble", frz + "position .5 coarse 0 grainsize .8 density .7 fine .51 posrand .15 spray .1 spread .5 attack .03 release .25 filfreq .42 filreso .3 volume 1");
        Pre("Rumble Particles", "sub",          frz + "position .4 grainsize .6 density .1 grainshape .333 spray .3 posrand .3 pitchrand .04 attack .1 release .4 filfreq .3 volume 1");
        Pre("Dub Plate Bass",   "organ",        frz + "position .3 coarse 0 grainsize .7 density .8 posrand .02 spray .02 spread .1 attack .02 decay .6 sustain .5 release .25 filfreq .35 filreso .2 volume 1");

        Section("Keys & Plucks");
        Pre("Shattered Harp",   "harp-run",     key + pluck + "position .5 decay .65 grainsize .45 density .5 posrand .1 panrand .8 spread 1 volume 1");
        Pre("Pixel Pluck",      "bits",         frz + pluck + "position .1 decay .45 grainsize .2 density .4 grainshape .667 posrand .02 filfreq .75 filreso .4 volume .85");
        Pre("Koto Vapour",      "nylon",        frz + pluck + "position .02 coarse .75 decay .7 grainsize .35 density .8 pitchrand .02 drywet .6 spread .9 panrand .6 filtype .5 filfreq .35 volume 1");
        Pre("Warped Rhodes",    "epiano",       scan + "scan .4 position .5 grainsize .55 density .7 pitchrand .02 attack .03 decay .7 sustain .3 release .5 filfreq .55 volume 1");
        Pre("Garage Stab Grain","organ",        frz + pluck + "position .1 coarse .5 decay .6 grainsize .5 density .7 posrand .01 filfreq .65 filreso .2 drywet .7 release .3 volume 1");
        Pre("Breath Pluck",     "flute",        frz + pluck + "position .02 decay .5 grainsize .4 density .7 posrand .03 drywet .6 spread .6 volume 1");

        Section("Bells & Mallets");
        Pre("Bell Shards",      "bell",         frz + "position .02 coarse .75 grainsize .15 density .3 posrand .25 pitchrand .02 panrand 1 spread 1 attack .01 decay .8 sustain .3 release .7 volume 1");
        Pre("Marimba Rain",     "marimba",      frz + "position 0 grainsize .45 density 0 spray .02 posrand .05 pitchrand .1 panrand 1 spread 1 attack .02 release .6 volume 1");
        Pre("Kalimba Reverse",  "kalimba",      scan + "scan .375 position .4 grainsize .6 density .8 attack .4 release .5 spread .7 volume 1");
        Pre("Frozen Carillon",  "bell",         frz + pad + "position .3 coarse .646 grainsize .9 density 1 posrand .4 spread .9 filfreq .8 volume 1");
        Pre("Ice Chimes",       "chimes",       key + "position .5 coarse .75 grainsize .5 density .6 posrand .1 attack .02 decay .75 sustain .4 release .7 panrand .8 filtype .5 filfreq .55 volume 1");
        Pre("Broken Music Box", "music-box",    scan + "scan .55 grainsize .6 density 1 pitchrand .05 posrand .1 grainshape 1 attack .02 release .5 filtype 1 filfreq .72 volume 1 spray .1");

        Section("Drones & Atmospheres");
        Pre("Ice Shelf Calving",  "ocean",        frz + pad + "position .3 coarse 0 grainsize 1 density .8 posrand .8 spread 1 filfreq .4 filreso .3 attack .85 release .9 volume 1");
        Pre("Deep Field",       "metal",        scan + pad + "scan .52 coarse .125 grainsize .9 density .9 posrand .3 filfreq .45 spread .8 attack .85 release .9 volume .9");
        Pre("Bowed Cloud",      "strings",      scan + pad + "scan .52 coarse .354 grainsize .65 density 1 posrand .5 pitchrand .01 panrand .8 filtype 1 filfreq .55 filreso .15 volume .9");
        Pre("Subterranean",     "drone",        frz + pad + "position .6 coarse .354 grainsize .9 density .9 posrand .5 filfreq .32 filreso .5 spread .6 volume 1");
        Pre("Heat Shimmer",     "saw-ensemble", frz + pad + "position .7 coarse .75 grainsize .4 density .9 grainshape .333 posrand .8 pitchrand .02 panrand 1 spread 1 filtype .5 filfreq .6 volume 1");
        Pre("Monsoon",          "rain",         scan + pad + "scan .6 grainsize .8 density .9 coarse .25 spread 1 panrand .8 filfreq .6 volume 1");
        Pre("Radio Aurora",     "radio",        frz + pad + "position .5 grainsize .9 density .9 posrand 1 spread 1 filtype 1 filfreq .6 filreso .4 volume 1");

        Section("Loops & Sequences");
        Pre("Jungle Shredder",  "drums",        scan + "scan .69 position 0 grainsize .4 density .3 grainshape .667 posrand .02 spray 0 spread .4 attack .01 release .2 volume .9");
        Pre("Half Time Break",  "drums",        scan + "scan .5625 position 0 grainsize .6 density .6 grainshape .667 coarse .354 posrand 0 spray 0 spread .3 attack .01 release .3 filfreq .75 volume 1");
        Pre("Break Keymap",     "drums",        key + "position .5 grainsize .75 density 0 grainshape .667 posrand 0 spray 0 attack .01 release .15 volume .95");
        Pre("Trance Residue",   "arp",          frz + "position .4 grainsize .75 density 0 grainshape .667 posrand .4 spray .2 spread .8 panrand .6 attack .05 release .5 volume .9");
        Pre("Backmasked Arp",   "arp",          scan + "scan .375 position 1 grainsize .45 density .7 posrand 0 spray 0 filfreq .7 attack .05 release .5 volume .9");
        Pre("Percussive Dust",  "drums",        frz + "position .3 grainsize .1 density 0 grainshape 1 posrand 1 spray 1 pitchrand .3 panrand 1 spread 1 filtype .5 filfreq .45 attack .01 release .4 volume 1");
        Pre("Data Loop",        "bits",         scan + "scan .625 position 0 grainsize .5 density .3 grainshape .667 posrand 0 spray 0 filfreq .8 attack .01 release .2 volume .85");

        Section("Textures & FX");
        Pre("Granular Riser",   "saw-ensemble", scan + "scan .6 grainsize .3 density .9 pitchrand .15 attack .5 release .3 filtype .5 filfreq .55 filreso .4 spread 1 panrand 1 volume 1");
        Pre("Alien Broadcast",  "vowels",       scan + "scan .9 coarse .75 grainsize .2 density .4 pitchrand .2 grainshape 1 filtype 1 filfreq .7 filreso .6 spread .9 attack .05 release .4 volume 1");
        Pre("Choir Collapse",   "choir",        scan + "scan .7 coarse .25 grainsize .6 density .5 pitchrand .4 posrand .4 spread 1 panrand 1 attack .3 release .8 volume .95");
        Pre("Metal Fatigue",    "metal",        frz + "position .5 coarse .354 grainsize .2 density .3 grainshape .667 posrand .6 pitchrand .3 panrand 1 filreso .5 filfreq .7 attack .05 release .6 volume .95");
        Pre("Geiger Field",     "rain",         frz + "position .6 grainsize 0 density 0 posrand 1 spray 1 panrand 1 spread 1 pitchrand .5 grainshape 1 filtype 1 filfreq .8 filreso .5 attack .02 release .5 volume 1");
        Pre("Tape Vortex",      "tape-chord",   scan + "scan .3 position .9 grainsize .5 density .7 pitchrand .06 posrand .2 fine .45 attack .2 release .7 filreso .4 filfreq .55 spread .8 volume .85");
        Pre("Swarm Intelligence","kalimba",     frz + "position .02 grainsize .12 density .9 posrand .3 pitchrand .5 panrand 1 spread 1 attack .2 release .6 filtype .5 filfreq .4 volume 1");
        Pre("Black Ice",        "glass-pad",    scan + "scan .47 position .8 coarse 0 grainsize 1 density 1 posrand .6 filfreq .5 filreso .6 attack .8 release .95 spread 1 volume 1");
        Pre("Collapsing Star",  "chimes",       scan + "scan .8 coarse .125 grainsize .7 density .6 pitchrand .2 posrand .3 attack .15 release .9 filfreq .6 spread 1 panrand 1 volume 1");
    }
}
