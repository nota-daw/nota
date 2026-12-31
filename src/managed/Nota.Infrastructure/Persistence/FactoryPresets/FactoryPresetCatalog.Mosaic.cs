// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Nota Mosaic: each preset names the factory multisample it plays (MosaicSources).
    // Transpose spans ±24 (.25 = −12, .646 = +7, .75 = +12); Env Amount is bipolar around .5.
    private void MoreMosaic()
    {
        On("mosaic", 17);
        const string pad = "attack .72 release .87 velamount .4 ", swell = "attack .82 release .91 velamount .3 ";
        const string pluck = "sustain 0 release .6 ", mono = "voicemode .5 glide .55 ";
        const string lp = "filtertype .333 ", hp = "filtertype .667 ", bp = "filtertype 1 ", env = "envcutoff 1 ";

        Section("Keys");
        Pre("Tack Upright",         "tack-piano",     "release .62 velamount .8");
        Pre("Saloon Dub",           "tack-piano",     lp + env + "cutoff .4 resonance .4 envamount .75 decay .62 sustain .2 release .66");
        Pre("Rave Piano 91",        "tack-piano",     hp + "cutoff .4 release .5 velamount .3 velcurve .3 transpose .5");
        Pre("Basement Tapes Piano", "tack-piano",     bp + "cutoff .62 resonance .1 detune .3 release .6 volume 1 output .95");
        Pre("Neoclassical Felt",    "felt-piano",     lp + "cutoff .55 keytrack .7 release .82 relvol .95 velcurve .4 velamount .9 transpose .5 attack .1");
        Pre("Slowed And Reverbed",  "felt-piano",     lp + "cutoff .6 transpose .25 release .9 detune .35 relon 0 attack .2");
        Pre("Amapiano Felt",        "felt-piano",     "transpose .75 decay .68 sustain .1 release .6 relon 0 " + hp + "cutoff .35 output 1");
        Pre("Prepared Upright",     "prepared-piano", "release .64 velamount .8");
        Pre("Bolt Clav",            "prepared-piano", bp + env + "cutoff .42 resonance .5 envamount .62 decay .42 " + pluck + "decay .6 output 1");
        Pre("Cassette Rhodes",      "tape-tines",     "release .62 velamount .8");
        Pre("Late Checkout",        "tape-tines",     lp + env + "cutoff .45 envamount .68 decay .7 sustain .4 release .7 detune .42");
        Pre("Future Garage Keys",   "tape-tines",     "transpose .646 " + lp + "cutoff .55 resonance .3 attack .3 release .8");
        Pre("Half Speed Tines",     "tape-tines",     "transpose .25 release .85 attack .15 velcurve .3");
        Pre("Village Harmonium",    "harmonium",      "attack .4 release .55 velamount .2");
        Pre("Drone Reeds",          "harmonium",      swell + "transpose .25 " + lp + "cutoff .5");
        Pre("Squeezebox Techno",    "harmonium",      lp + env + "cutoff .35 resonance .5 envamount .8 decay .5 " + pluck + "decay .72 output 1 cutoff .42");

        Section("Mallets & Plucks");
        Pre("Rosewood",             "marimba",        "release .7 velamount .85");
        Pre("Tropical Bars",        "marimba",        "transpose .75 decay .55 sustain 0 release .5 velcurve .3");
        Pre("Deep Forest Marimba",  "marimba",        "transpose .25 " + lp + "cutoff .6 resonance .2 release .8");
        Pre("Minimal Wood",         "marimba",        bp + "cutoff .55 resonance .7 keytrack 1 decay .4 " + pluck + "output 1 decay .55");
        Pre("Mbira Ring",           "kalimba",        "release .72 velamount .7");
        Pre("Bedroom Kalimba",      "kalimba",        lp + "cutoff .62 detune .55 release .8 velcurve .3");
        Pre("Kalimba Bass",         "kalimba",        "transpose 0 " + lp + "cutoff .55 resonance .3 release .6 output 1");
        Pre("Afro House Thumb",     "kalimba",        hp + "cutoff .5 resonance .35 decay .48 " + pluck + "decay .58 output 1");
        Pre("Bronze Pairs",         "gamelan",        "release .85 velamount .8");
        Pre("Temple Glitch",        "gamelan",        bp + env + "cutoff .7 resonance .6 envamount .3 decay .45 " + pluck + "decay .58 output 1");
        Pre("Gong Under Water",     "gamelan",        "transpose 0 " + lp + "cutoff .5 resonance .3 attack .3 release .92 output 1");
        Pre("Metallophone Arp",     "gamelan",        "transpose .75 decay .52 " + pluck + "velamount .4");
        Pre("Ice Vibes",            "glass-mallets",  hp + "cutoff .55 transpose .75 release .85");
        Pre("Dubwise Vibes",        "glass-mallets",  "transpose .25 " + lp + "cutoff .5 resonance .45 release .8 velamount .4");
        Pre("Tremor Glass",         "glass-mallets",  "decay .38 " + pluck + "transpose .646 velcurve .7 decay .56");
        Pre("Clockmaker",           "music-box",      "transpose .25 decay .6 sustain 0 release .7 velamount .3");
        Pre("Haunted Nursery",      "music-box",      "transpose 0 " + bp + "cutoff .42 resonance .1 release .88 detune .2 output 1 transpose .25");
        Pre("Hyperpop Tinkle",      "music-box",      "transpose .75 decay .42 " + pluck + "velamount 0 decay .55");
        Pre("Steel Picker",         "steel-string",   "release .68 velamount .85");
        Pre("Midwest Emo Harmonics","steel-string",   hp + "cutoff .4 resonance .1 transpose .75 release .82 output 1 velamount .3");
        Pre("Koto Trap",            "steel-string",   "transpose .646 decay .52 " + pluck + bp + "cutoff .7 resonance .2 output 1 decay .62");
        Pre("Muted Funk String",    "steel-string",   "decay .28 " + pluck + lp + "cutoff .7 decay .5 output 1 velamount .6");
        Pre("Bedouin Techno Lute",  "steel-string",   mono + "transpose .25 " + lp + env + "cutoff .45 resonance .55 envamount .75 decay .6 sustain .3 release .6");
        Pre("Bossa Nylon",          "nylon",          lp + "cutoff .7 keytrack .4 velcurve .4 release .58");
        Pre("Chopped Nylon",        "nylon",          "decay .35 " + pluck + "transpose .646 velamount .4 decay .52");
        Pre("Ambient Nylon Bloom",  "nylon",          "attack .6 release .9 " + lp + "cutoff .55");
        Pre("Ghost Harp",           "nylon",          "transpose .75 " + hp + "cutoff .25 release .85 output 1 velamount .3 transpose .646");

        Section("Strings & Winds");
        Pre("Seven Players",        "string-section", "attack .45 release .72 velamount .5");
        Pre("Cinematic Swell",      "string-section", swell + lp + env + "cutoff .5 envamount .75 decay .8");
        Pre("Trance Strings",       "string-section", "transpose .75 attack .3 release .75 " + hp + "cutoff .5 velamount .2");
        Pre("Staccato Garage",      "string-section", "decay .42 " + pluck + "release .45 velamount .8 decay .7 output 1");
        Pre("Drill Strings",        "string-section", bp + "cutoff .55 resonance .1 decay .72 sustain .2 release .5 output 1");
        Pre("Disco Unison",         "string-section", "transpose .75 attack .15 release .5 velamount .4 " + lp + "cutoff .85");
        Pre("Solo Cello",           "cello",          "attack .3 release .65 velamount .6");
        Pre("Cello Sub Drone",      "cello",          swell + "transpose .25 " + lp + "cutoff .45 resonance .3 output 1");
        Pre("Doom Bow",             "cello",          mono + "transpose .25 attack .4 release .6 " + bp + "cutoff .5 resonance .2 output 1");
        Pre("Pizzicato Machine",    "cello",          "decay .3 " + pluck + "release .4 " + lp + env + "cutoff .55 envamount .75 decay .66 output 1");
        Pre("Wooden Flute",         "flute",          "attack .2 release .55 velamount .7");
        Pre("Drill Flute Loop",     "flute",          bp + "cutoff .48 resonance 0 detune .35 decay .6 sustain .4 release .5 output 1");
        Pre("Forest Breath Pad",    "flute",          swell + "transpose .25 " + lp + "cutoff .6");
        Pre("Bamboo Pluck",         "flute",          "decay .38 " + pluck + "velamount .5 decay .56 output 1");
        Pre("Ritual Flute Lead",    "flute",          "voicemode .5 glide .7 attack .3 release .6 transpose .5 velcurve .3");
        Pre("Brass Section Stab",   "brass-pluck",    "velcurve .3 release .4 " + hp + "cutoff .4");
        Pre("Noir Horns",           "brass-pluck",    "transpose .25 attack .35 " + lp + "cutoff .5 release .7 output 1");

        Section("Voices");
        Pre("Open Vowel",           "choir",          "attack .5 release .75 velamount .4");
        Pre("Sunken Choir",         "choir",          swell + "transpose .25 " + lp + "cutoff .5 detune .4 output 1");
        Pre("Choir Of Ghosts",      "choir",          swell + "transpose .75 " + hp + "cutoff .62 resonance .3 output 1");
        Pre("Gated Hymn",           "choir",          "decay .45 " + pluck + "release .35 velamount .3 decay .74 output 1");
        Pre("Techno Monks",         "choir",          mono + "transpose .25 " + bp + env + "cutoff .33 resonance .6 envamount .62 decay .55 sustain .5 output 1");
        Pre("Vocal Chop",           "vox-chop",       "release .5 velamount .7");
        Pre("Future Bass Chop",     "vox-chop",       "transpose .75 velamount 0 velcurve .2 release .4 " + hp + "cutoff .45");
        Pre("Deep House Oh",        "vox-chop",       "velcurve .8 transpose .25 " + lp + "cutoff .6 release .6 output 1");
        Pre("UKG Pitched Vox",      "vox-chop",       mono + "transpose .646 decay .6 sustain .3 release .35");
        Pre("Formant Lead",         "vox-chop",       bp + env + "cutoff .5 resonance .3 envamount .65 decay .7 voicemode .5 output 1");

        Section("Pads");
        Pre("Polar Pad",            "warm-pad",       swell + "transpose .75 " + hp + "cutoff .35 attack .72 output 1 resonance .2");
        Pre("Tidal Pad",            "warm-pad",       "attack .85 release .92 " + bp + env + "cutoff .32 resonance .15 envamount .6 decay .9 output 1 attack .5");
        Pre("Warm Pad Stab",        "warm-pad",       "decay .4 " + pluck + lp + env + "cutoff .45 resonance .4 envamount .85 output 1 decay .82 volume 1");
        Pre("Bowed Metal Pad",      "gamelan",        "attack .72 release .9 " + lp + "cutoff .7 velamount .2 output 1");
        Pre("Ribbon Of Tines",      "tape-tines",     "attack .66 release .9 transpose .75 velamount .2");
        Pre("Harmonium Fog",        "harmonium",      swell + "transpose .75 " + lp + "cutoff .6 attack .72 keytrack .3 output 1");

        Section("Bass");
        Pre("Upright Walk",         "upright-bass",   "voicemode .5 release .5 velamount .8");
        Pre("Trip-Hop Upright",     "upright-bass",   lp + "cutoff .5 resonance .25 voicemode .5 release .6 output 1");
        Pre("Jungle Double Bass",   "upright-bass",   mono + lp + env + "cutoff .42 resonance .35 envamount .72 decay .55 sustain .5");
        Pre("Long 808",             "sub-808",        "voicemode .5 release .5 velamount .3 output .7");
        Pre("Phonk 808 Slide",      "sub-808",        "voicemode .5 glide .72 velamount 0 velcurve .1 release .45 output .68");
        Pre("Clean Trap Sub",       "sub-808",        "voicemode .5 velcurve 1 " + lp + "cutoff .33 release .6 output 1");
        Pre("Techno Rumble Hit",    "sub-808",        "attack .35 " + lp + env + "cutoff .3 resonance .3 envamount .65 decay .62 sustain 0 voicemode .5 output .85");
        Pre("Hoover Bass",          "hoover",         "voicemode .5 transpose .25 " + lp + "cutoff .55 release .4");

        Section("Leads & Stabs");
        Pre("Minor Ninth Stab",     "chord-stab",     "release .5 velamount .8");
        Pre("Dub Techno Chord",     "chord-stab",     bp + env + "cutoff .4 resonance .35 envamount .65 decay .55 sustain .2 release .72 output 1");
        Pre("Lo-Fi House Chord",    "chord-stab",     lp + "cutoff .55 detune .35 transpose .604 release .6 output 1");
        Pre("One Finger Garage",    "chord-stab",     "voicemode .5 decay .36 " + pluck + hp + "cutoff .45 transpose .646 decay .58 output 1");
        Pre("Original Hoover",      "hoover",         "voicemode .5 glide .5 release .4 velamount .2");
        Pre("Hardcore Hoover Stab", "hoover",         "decay .42 " + pluck + hp + "cutoff .4 resonance .2 transpose .75 decay .68 output 1");
        Pre("Hoover In The Fog",    "hoover",         pad + lp + "cutoff .5 resonance .3 transpose .25 output .9");
    }
}
