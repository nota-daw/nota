// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    // Nota Keys: Model Tine 0 / Suitcase .333 / Reed .667 / Clav 1.
    private void MoreKeys()
    {
        On("keys", 16);
        const string tine = "model 0 ", suit = "model .333 cab .333 ", reed = "model .667 ", clav = "model 1 ";
        const string trem = "tremon 1 ", phase = "phaseron 1 ", chor = "choruson 1 ";

        Section("Tine");
        Pre("Lo-Fi House Tine",  tine + "hard .4 bright .45 body .4 decay .25 age 1 drive .8 treble .25 bass .5 cab 1 noise .4 volume .8");
        Pre("Liquid Chords",     tine + chor + trem + "hard .3 decay .95 bright .75 body .15 bass .3 chorusmix .75 tremdepth .3 tremrate .45 sym .8 dist .75");
        Pre("Garage Two Step",   tine + "hard .65 decay .28 bright .62 dist .25 damper 1 relnoise .5 drive .4 cab 1");
        Pre("Ice Tine",          tine + chor + "hard .7 bright .9 keybright .9 body .2 dist .7 decay .75 bass .4 treble .65 chorusmix .3");
        Pre("Cloud Tine",        tine + chor + phase + "hard .2 bright .3 decay .9 dist .8 chorusmix .6 phaserrate .1 phaserdepth .5 pedal 1");
        Pre("Broken Beat Bark",  tine + "hard .85 velhard .9 sym .85 dist .08 drive .75 bright .65 decay .4 cab .667 bass .55");
        Pre("Beat Tape",         tine + "hard .35 age .9 stretch .8 bright .2 body .8 treble .25 bass .75 drive .5 noise .6 volume .9");
        Pre("Synced Sixteenth Tine", tine + trem + phase + "tremsync 1 tremrate .714 tremmode 1 tremdepth .9 hard .3 bright .75 decay .8 body .2 dist .7 phaserrate .3 phaserdepth .6");
        Pre("Glass Knuckle",     tine + "hard 1 velhard 1 bright 1 body .1 decay .35 dist .5 noise .8 sym .5 bass .45");
        Pre("Slow Phase Tine",   tine + phase + "phaserrate .08 phaserdepth 1 hard .5 decay .75 bright .55 dist .3 drive .3");

        Section("Suitcase");
        Pre("Basement Suitcase", suit + trem + "tremmode 1 tremrate .3 tremdepth .6 hard .4 drive .6 bass .75 treble .35 age .4");
        Pre("Triplet Pan",       suit + trem + "tremsync 1 tremrate .571 tremmode 1 tremdepth 1 hard .8 bright .8 decay .4 treble .65 drive .6");
        Pre("Quarter Swell",     suit + trem + "tremsync 1 tremrate .286 tremmode 0 tremdepth .85 hard .35 decay .8 bright .45");
        Pre("Deep Chord Case",   suit + phase + "phaserrate .2 phaserdepth .4 hard .3 bright .25 body .85 decay .55 bass .8 treble .3 volume .9");
        Pre("Acid Jazz Case",    suit + "hard .75 sym .75 dist .15 drive .65 bright .6 treble .55 bass .58 decay .5");
        Pre("Helicopter Case",   suit + trem + "tremrate .95 tremdepth 1 tremmode 0 hard .6 bright .5 drive .4");
        Pre("Twilight Chorus",   suit + chor + "chorusmix .8 hard .25 decay .85 bright .4 dist .7 pedal 1");
        Pre("Funk Suitcase",     suit + "hard .9 velhard .7 dist .1 sym .4 decay .3 damper 1 drive .5 bright .7 bass .5");
        Pre("Warped Suitcase",   suit + chor + trem + "age 1 stretch 1 chorusmix .5 tremrate .2 tremdepth .4 hard .45 bright .35");

        Section("Reed");
        Pre("Trip-Hop Reed",     reed + trem + "tremrate .5 tremdepth .55 tremmode 0 hard .55 drive .7 bright .35 bass .65 treble .3 cab .667 age .5");
        Pre("Spaghetti Reed",    reed + trem + "tremrate .72 tremdepth .95 tremmode 0 hard .45 bright .85 body .2 bass .35 treble .7 dist .7 cab .667 drive .2 decay .85");
        Pre("Indie Dance Reed",  reed + chor + "hard .8 dist .15 bright .7 decay .35 drive .55 chorusmix .3 cab .667");
        Pre("Broken School Bell",reed + "hard 1 bright .95 body .1 dist .05 sym .8 drive .9 decay .4 cab .667 volume .7");
        Pre("Dub Reed Stab",     reed + phase + "decay .18 damper 1 hard .6 bright .4 phaserrate .3 bass .7 drive .5 cab .667");
        Pre("Sepia Reed",        reed + "age 1 hard .3 bright .15 body .9 treble .2 noise .7 cab .333 volume .95");
        Pre("Wide Reed",         reed + chor + trem + "tremmode 1 tremrate .4 tremdepth .8 chorusmix .7 hard .45 bright .5 cab 1");
        Pre("Reed Machine",      reed + trem + "tremsync 1 tremrate .857 tremmode 0 tremdepth 1 hard .95 drive .9 bright .85 body .2 decay .25 treble .65 cab 1 volume .75");
        Pre("Velvet Reed",       reed + "hard .15 velhard .3 bright .3 body .75 decay .8 dist .8 cab .333 bass .7");
        Pre("Ragged Reed Bass",  reed + "tune .5 hard .85 dist .05 drive 1 bass .9 treble .35 bright .45 cab .667 decay .5 volume .72");

        Section("Clav");
        Pre("Electro Funk Clav", clav + phase + "pupos .5 phaserrate .55 phaserdepth .8 hard .8 drive .5 bright .7 damper 1 decay .4");
        Pre("Disco Damper",      clav + "pupos 0 damper 1 decay .15 hard .75 bright .8 drive .35 treble .6");
        Pre("Phonk Clav",        clav + "pupos 1 drive 1 hard .8 bright .5 bass .7 cab .667 age .6 decay .45 volume .72");
        Pre("Glitch Clav",       clav + trem + "tremsync 1 tremrate 1 tremmode 1 tremdepth 1 decay .5 bright .9 hard .9 pupos 0");
        Pre("Harp Clav",         clav + chor + "pupos .5 decay .9 damper .2 bright .85 hard .45 chorusmix .5 pedal 1 bass .4");
        Pre("Swamp Clav",        clav + phase + "pupos 1 phaserrate .15 phaserdepth .9 bright .3 drive .7 bass .75 treble .3 cab .667");
        Pre("Toy Harpsichord",   clav + "pupos 0 body 0 bright 1 bass .2 treble .8 decay .55 hard .6 stretch .7");
        Pre("Techno Clav Stab",  clav + "pupos .5 decay .08 damper 1 hard 1 drive .85 bright .6 bass .62 cab .667 volume .78");
        Pre("Slow Wah Clav",     clav + phase + trem + "phaserrate .05 phaserdepth 1 tremrate .25 tremdepth .5 pupos 1 decay .7 bright .55");
        Pre("Reggae Bubble",     clav + "pupos 1 decay .12 damper 1 hard .35 bright .25 bass .7 treble .35 cab .333 volume .95");

        Section("Character");
        Pre("Submerged Piano",   tine + chor + phase + "bright .05 body 1 hard .15 treble .1 bass .85 phaserrate .15 chorusmix .7 age .5 volume 1");
        Pre("Circuit Bent Keys", tine + trem + phase + "age 1 stretch 1 drive 1 tremsync 1 tremrate 1 tremdepth .8 phaserrate .8 hard .9 bright .8 volume .68");
        Pre("Answering Machine", reed + "bass 0 treble .7 body 0 drive .9 cab .667 age .9 noise 1 hard .6 volume .85");
        Pre("Frozen Pedal",      tine + chor + trem + "pedal 1 decay 1 hard .1 bright .6 dist 1 chorusmix .9 tremrate .15 tremdepth .6 tremmode 1 relnoise 0");
        Pre("Shoegaze Keys",     suit + chor + phase + "drive .95 chorusmix 1 phaserrate .2 decay 1 pedal 1 hard .6 bright .6 volume .68");
        Pre("Mechanical Heart",  tine + "noise 1 relnoise 1 body .3 decay .1 hard .7 bright .3 damper 1 volume .95");
        Pre("Dystopian Wurli",   reed + phase + trem + "drive .9 phaserrate .35 phaserdepth 1 tremsync 1 tremrate .429 tremdepth .7 tremmode 0 bright .5 age .8 volume .72");
        Pre("Nineties Rave Tine",tine + "hard .95 bright .85 dist .2 sym .9 drive .8 decay .25 treble .7 bass .4 cab 1");
        Pre("Cassette Clav",     clav + chor + "age 1 bright .3 treble .3 drive .4 chorusmix .4 noise .6 cab .333 decay .6");
        Pre("Neon Diner",        suit + phase + "phaserrate .65 phaserdepth .7 hard .6 bright .75 treble .65 decay .55 drive .25");
        Pre("Hollow Tine",       tine + "sym .5 dist .6 body .05 bass .1 bright .5 hard .4 decay .7 treble .55 volume 1");
        Pre("Ghost Of A Reed",   reed + chor + "hard 0 velhard .2 bright .8 body .1 decay 1 pedal 1 dist 1 chorusmix .8 bass .3 volume 1");

        Section("Tine");
        Pre("Juke Tine",         tine + "hard .6 decay .06 damper 1 relnoise .8 bright .7 dist .3 drive .3 volume .9");
        Pre("Amapiano Keys",     tine + chor + "hard .7 decay .2 bright .35 body .95 bass .85 treble .35 dist .2 chorusmix .2 relnoise .7 drive .55");
        Pre("Future Soul",       tine + phase + trem + "tremmode 1 tremrate .55 tremdepth .35 phaserrate .25 phaserdepth .35 hard .55 sym .68 dist .22 drive .45 decay .6");
        Section("Suitcase");
        Pre("Dotted Pulse Case", suit + trem + "tremsync 1 tremrate .143 tremmode 1 tremdepth .95 hard .5 decay .9 pedal 1 bright .5");
        Pre("Smoked Glass Case", suit + "hard .5 bright .15 body .5 dist .9 drive .15 treble .15 bass .6 decay .7 volume 1");
        Section("Reed");
        Pre("Phaser Dub Reed",   reed + phase + "phaserrate .1 phaserdepth .9 hard .4 decay .5 bright .3 bass .8 drive .35 cab .333");
        Pre("Reed Glass",        reed + "hard .5 bright 1 body 0 keybright 1 dist .6 treble .75 bass .3 cab 1 decay .7");
        Section("Clav");
        Pre("Ambient Clav",      clav + chor + trem + phase + "pedal 1 decay 1 damper 0 hard .25 bright .4 chorusmix .7 tremrate .2 tremdepth .5 phaserrate .1 pupos .5");
        Section("Character");
        Pre("Music For Lifts",    tine + chor + trem + "hard .3 bright .6 body .4 tremmode 1 tremrate .6 tremdepth .4 chorusmix .6 treble .6 bass .45 stretch .6 age .3 decay .65");
    }
}
