// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The shipped (read-only) factory preset library for Nota's built-in instruments
// and effects. Presets are defined in code as PresetDocuments (kind + named param
// values) so they always track the engine and need no on-disk files. Instrument
// values are normalized 0..1 (plugin-param ids); effect values are in real units
// (param names). Apply reuses PresetService.Apply — the same path as user presets.

using System.Collections.Generic;
using System.Linq;
using Nota.Application;
using Nota.Application.Samples;
using Nota.Engine;

namespace Nota.Infrastructure;

public sealed class FactoryPresetCatalog : IFactoryPresets
{
    // Built-in instrument kinds: Synth 0, Physical 2, Aurora 5, Volt 6, Bass 7.
    // Built-in effect kinds: EQ 0, Compressor 1, Reverb 2, Delay 3, Utility 4.
    private readonly List<(FactoryPresetInfo Info, PresetDocument Doc)> _all = new();
    private readonly Dictionary<string, PresetDocument> _byId = new();
    private readonly Dictionary<string, FactoryPresetInfo> _infoById = new();

    // The browser folder the following presets go into (see Section). Starts empty for
    // each device, so a device's Init sits loose above its folders.
    private string _section = "", _sectionGroup = "";
    private bool _sectionPending;

    public FactoryPresetCatalog()
    {
        // ---- Nota Synth (kind 0) — 25 patches across pads, basses, leads, keys and motion.
        //      wave: Saw 0 / Square .333 / Triangle .667 / Sine 1 · filtype: Off 0 / LP .333 /
        //      HP .667 / BP 1 · unison: 1 / 2 / 4 / 7 · voicemode: Poly 0 / Mono .5 / Legato 1.
        //      Bipolar params (detune, octave, pan, filenv) are neutral at 0.5; anything a
        //      preset does not name goes back to the instrument's default.
        Inst("synth", 0, "Init Saw",       ("wave", 0f));
        Section("Pads");
        Inst("synth", 0, "Warm Pad",       ("wave", 0f),     ("attack", 0.55f), ("decay", 0.55f), ("sustain", 0.85f), ("release", 0.78f), ("cutoff", 0.46f), ("resonance", 0.10f), ("filenv", 0.60f), ("unison", 0.667f), ("detune", 0.60f), ("spread", 0.60f), ("velamp", 0.50f), ("gain", 0.78f));
        Inst("synth", 0, "Glass Pad",      ("wave", 0.667f), ("attack", 0.45f), ("decay", 0.60f), ("sustain", 0.70f), ("release", 0.82f), ("cutoff", 0.84f), ("resonance", 0.08f), ("unison", 0.667f), ("detune", 0.58f), ("spread", 0.70f), ("gain", 0.76f));
        Inst("synth", 0, "String Ensemble",("wave", 0f),     ("attack", 0.42f), ("decay", 0.50f), ("sustain", 0.88f), ("release", 0.70f), ("cutoff", 0.62f), ("resonance", 0.12f), ("unison", 1f),     ("detune", 0.62f), ("spread", 0.80f), ("gain", 0.72f));
        Inst("synth", 0, "Choir Pad",      ("wave", 0.667f), ("attack", 0.58f), ("decay", 0.55f), ("sustain", 0.90f), ("release", 0.85f), ("cutoff", 0.55f), ("resonance", 0.10f), ("unison", 0.667f), ("detune", 0.56f), ("spread", 0.75f), ("gain", 0.75f));
        Section("Bass");
        Inst("synth", 0, "Rubber Bass",    ("wave", 0f),     ("attack", 0f),    ("decay", 0.50f), ("sustain", 0.45f), ("release", 0.37f), ("cutoff", 0.40f), ("resonance", 0.28f), ("filenv", 0.70f), ("octave", 0.25f), ("voicemode", 0.5f), ("gain", 0.85f));
        Inst("synth", 0, "Sub Bass",       ("wave", 1f),     ("attack", 0f),    ("decay", 0.60f), ("sustain", 0.70f), ("release", 0.37f), ("cutoff", 0.34f), ("resonance", 0.05f), ("octave", 0.25f), ("voicemode", 0.5f), ("gain", 0.88f));
        Inst("synth", 0, "Acid Bass",      ("wave", 0f),     ("attack", 0f),    ("decay", 0.42f), ("sustain", 0.15f), ("release", 0.37f), ("cutoff", 0.35f), ("resonance", 0.78f), ("filenv", 0.85f), ("octave", 0.25f), ("voicemode", 0.5f), ("glide", 0.18f), ("gain", 0.82f));
        Inst("synth", 0, "Square Bass",    ("wave", 0.333f), ("attack", 0f),    ("decay", 0.55f), ("sustain", 0.55f), ("release", 0.37f), ("cutoff", 0.44f), ("resonance", 0.20f), ("filenv", 0.62f), ("octave", 0.25f), ("voicemode", 0.5f), ("gain", 0.85f));
        Inst("synth", 0, "Growl Bass",     ("wave", 0f),     ("attack", 0f),    ("decay", 0.50f), ("sustain", 0.50f), ("release", 0.40f), ("cutoff", 0.38f), ("resonance", 0.55f), ("filenv", 0.72f), ("unison", 0.333f), ("detune", 0.58f), ("octave", 0.25f), ("voicemode", 0.5f), ("gain", 0.82f));
        Section("Leads");
        Inst("synth", 0, "Bright Lead",    ("wave", 0f),     ("attack", 0.06f), ("decay", 0.55f), ("sustain", 0.75f), ("release", 0.45f), ("cutoff", 0.82f), ("resonance", 0.28f), ("filenv", 0.58f), ("unison", 0.333f), ("detune", 0.55f), ("voicemode", 0.5f), ("gain", 0.78f));
        Inst("synth", 0, "Super Saw",      ("wave", 0f),     ("attack", 0.10f), ("decay", 0.60f), ("sustain", 0.85f), ("release", 0.60f), ("cutoff", 0.80f), ("resonance", 0.14f), ("unison", 1f),     ("detune", 0.68f), ("spread", 0.90f), ("gain", 0.70f));
        Inst("synth", 0, "Solo Lead",      ("wave", 0f),     ("attack", 0.02f), ("decay", 0.50f), ("sustain", 0.80f), ("release", 0.40f), ("cutoff", 0.72f), ("resonance", 0.30f), ("voicemode", 0.5f), ("glide", 0.16f), ("gain", 0.78f));
        Inst("synth", 0, "Slide Lead",     ("wave", 0.333f), ("pulsewidth", 0.35f), ("attack", 0.05f), ("decay", 0.55f), ("sustain", 0.80f), ("release", 0.45f), ("cutoff", 0.70f), ("resonance", 0.25f), ("voicemode", 1f), ("glide", 0.30f), ("gain", 0.78f));
        Inst("synth", 0, "Whistle",        ("wave", 1f),     ("attack", 0.30f), ("decay", 0.50f), ("sustain", 0.85f), ("release", 0.50f), ("cutoff", 0.90f), ("resonance", 0.05f), ("octave", 0.75f), ("voicemode", 0.5f), ("glide", 0.12f), ("gain", 0.74f));
        Section("Keys & Plucks");
        Inst("synth", 0, "Soft Pluck",     ("wave", 0.667f), ("attack", 0f),    ("decay", 0.60f), ("sustain", 0f),    ("release", 0.45f), ("cutoff", 0.66f), ("resonance", 0.18f), ("filenv", 0.55f), ("gain", 0.80f));
        Inst("synth", 0, "Electric Piano", ("wave", 1f),     ("attack", 0f),    ("decay", 0.70f), ("sustain", 0.25f), ("release", 0.55f), ("cutoff", 0.74f), ("resonance", 0.10f), ("filenv", 0.45f), ("gain", 0.80f));
        Inst("synth", 0, "Hollow Keys",    ("wave", 0.333f), ("pulsewidth", 0.22f), ("attack", 0.02f), ("decay", 0.58f), ("sustain", 0.45f), ("release", 0.48f), ("cutoff", 0.64f), ("resonance", 0.18f), ("gain", 0.78f));
        Inst("synth", 0, "Organ Tone",     ("wave", 0.333f), ("attack", 0f),    ("decay", 0f),    ("sustain", 1f),    ("release", 0.30f), ("filtype", 0f),   ("velamp", 0.20f), ("gain", 0.76f));
        Section("Bells & Mallets");
        Inst("synth", 0, "Glass Bell",     ("wave", 1f),     ("attack", 0f),    ("decay", 0.78f), ("sustain", 0f),    ("release", 0.70f), ("cutoff", 0.90f), ("resonance", 0.10f), ("octave", 0.75f), ("gain", 0.76f));
        Inst("synth", 0, "Music Box",      ("wave", 1f),     ("attack", 0f),    ("decay", 0.62f), ("sustain", 0f),    ("release", 0.50f), ("cutoff", 0.88f), ("resonance", 0.06f), ("octave", 0.75f), ("gain", 0.74f));
        Section("Textures & FX");
        Inst("synth", 0, "Drone",          ("wave", 0f),     ("attack", 0.70f), ("decay", 0.80f), ("sustain", 1f),    ("release", 0.88f), ("cutoff", 0.50f), ("resonance", 0.20f), ("unison", 1f),     ("detune", 0.72f), ("spread", 1f),    ("octave", 0.25f), ("gain", 0.68f));
        Inst("synth", 0, "Air Sweep",      ("wave", 0f),     ("attack", 0.62f), ("decay", 0.65f), ("sustain", 0.80f), ("release", 0.80f), ("filtype", 0.667f), ("cutoff", 0.55f), ("resonance", 0.30f), ("filenv", 0.78f), ("unison", 0.667f), ("detune", 0.58f), ("spread", 0.80f), ("gain", 0.70f));
        Inst("synth", 0, "Filter Sweep",   ("wave", 0f),     ("attack", 0.35f), ("decay", 0.70f), ("sustain", 0.75f), ("release", 0.70f), ("cutoff", 0.30f), ("resonance", 0.45f), ("filenv", 0.92f), ("unison", 0.333f), ("detune", 0.57f), ("gain", 0.74f));
        Inst("synth", 0, "Band Motion",    ("wave", 0.333f), ("pulsewidth", 0.44f), ("attack", 0.28f), ("decay", 0.62f), ("sustain", 0.70f), ("release", 0.62f), ("filtype", 1f), ("cutoff", 0.58f), ("resonance", 0.50f), ("filenv", 0.74f), ("unison", 0.333f), ("detune", 0.60f), ("spread", 0.65f), ("gain", 0.74f));

        // ---- Nota Sampler (kind 1) — 30 sounds for whatever sample is loaded (a preset shapes the
        //      sound; Start / End and the loop points stay with the sample unless it names them).
        //      loopmode: Off 0 / Fwd .5 / Ping 1 (+ reverse 1 = Rev) · filtertype: Off 0 / LP .333 /
        //      HP .667 / BP 1 · voicemode: Poly 0 / Mono .5 / Choke 1. attack .5 ms·8000^v; decay /
        //      release 2 ms·3000^v (.3 ≈ 22 ms, .6 ≈ 240 ms, .8 ≈ 1.2 s); cutoff 20 Hz·1000^v
        //      (.6 ≈ 1.3 k, .8 ≈ 5 k); transpose ±24 st at .5 (.25 = −12, .75 = +12); gain ±24 dB
        //      at .5; glide 1 ms·2000^v (.6 ≈ 95 ms); envamount ±6 oct at .5 (.75 = +3 oct).
        Inst("sampler", 1, "Init");
        Section("Basics");
        Inst("sampler", 1, "One-Shot",        ("release", 0.20f));
        Inst("sampler", 1, "Gated Hold",      ("loopmode", 0.5f), ("loopxfade", 0.25f), ("release", 0.02f), ("voicemode", 0.5f));
        Inst("sampler", 1, "Soft Velocity",   ("velamount", 0.4f), ("attack", 0.10f), ("release", 0.30f));
        Inst("sampler", 1, "Octave Up",       ("transpose", 0.75f));
        Inst("sampler", 1, "Half Speed",      ("transpose", 0.25f), ("filtertype", 0.333f), ("cutoff", 0.80f));
        Section("Pads");
        Inst("sampler", 1, "Warm Pad",        ("loopmode", 0.5f), ("loopxfade", 0.50f), ("attack", 0.70f), ("decay", 0.70f), ("sustain", 0.85f), ("release", 0.78f), ("filtertype", 0.333f), ("cutoff", 0.60f));
        Inst("sampler", 1, "Glass Pad",       ("loopmode", 0.5f), ("loopxfade", 0.60f), ("transpose", 0.75f), ("attack", 0.65f), ("sustain", 0.90f), ("release", 0.80f), ("filtertype", 0.667f), ("cutoff", 0.45f));
        Inst("sampler", 1, "Tape Sustain",    ("loopmode", 0.5f), ("loopxfade", 0.80f), ("attack", 0.30f), ("release", 0.60f), ("filtertype", 0.333f), ("cutoff", 0.66f), ("detune", 0.47f), ("gain", 0.55f));
        Section("Bass");
        Inst("sampler", 1, "Mono Bass",       ("voicemode", 0.5f), ("transpose", 0.25f), ("decay", 0.60f), ("sustain", 0.60f), ("release", 0.25f), ("fdecay", 0.60f), ("fsustain", 0.60f), ("frelease", 0.25f), ("filtertype", 0.333f), ("cutoff", 0.55f), ("resonance", 0.25f), ("envcutoff", 1f), ("envamount", 0.70f));
        Inst("sampler", 1, "Slide Bass",      ("voicemode", 0.5f), ("glide", 0.60f), ("transpose", 0.25f), ("sustain", 0.70f), ("release", 0.30f), ("fsustain", 0.70f), ("frelease", 0.30f), ("filtertype", 0.333f), ("cutoff", 0.50f), ("resonance", 0.40f), ("envcutoff", 1f), ("envamount", 0.75f));
        Inst("sampler", 1, "Sub Drop",        ("voicemode", 0.5f), ("glide", 0.70f), ("transpose", 0.25f), ("release", 0.45f), ("filtertype", 0.333f), ("cutoff", 0.42f));
        Inst("sampler", 1, "Acid Slice",      ("voicemode", 0.5f), ("glide", 0.50f), ("decay", 0.50f), ("sustain", 0.20f), ("release", 0.30f), ("fdecay", 0.50f), ("fsustain", 0.20f), ("frelease", 0.30f), ("filtertype", 0.333f), ("cutoff", 0.38f), ("resonance", 0.70f), ("envcutoff", 1f), ("envamount", 0.85f));
        Section("Leads");
        Inst("sampler", 1, "Legato Lead",     ("voicemode", 0.5f), ("glide", 0.55f), ("attack", 0.30f), ("sustain", 0.90f), ("release", 0.50f), ("filtertype", 0.333f), ("cutoff", 0.75f), ("keytrack", 0.5f));
        Section("Keys & Plucks");
        Inst("sampler", 1, "Brass Pluck",     ("decay", 0.55f), ("sustain", 0f),    ("release", 0.45f), ("fdecay", 0.55f), ("fsustain", 0f),    ("frelease", 0.45f), ("filtertype", 0.333f), ("cutoff", 0.72f), ("resonance", 0.18f), ("envcutoff", 1f), ("envamount", 0.75f));
        Inst("sampler", 1, "Soft Keys",       ("attack", 0.15f), ("decay", 0.70f), ("sustain", 0.45f), ("release", 0.60f), ("filtertype", 0.333f), ("cutoff", 0.70f), ("keytrack", 0.5f), ("velamount", 0.8f));
        Inst("sampler", 1, "Harp Pluck",      ("decay", 0.68f), ("sustain", 0f),    ("release", 0.60f), ("filtertype", 0.333f), ("cutoff", 0.78f), ("keytrack", 0.6f));
        Inst("sampler", 1, "Lo-Fi Keys",      ("detune", 0.45f), ("attack", 0.20f), ("decay", 0.60f), ("sustain", 0.60f), ("release", 0.50f), ("filtertype", 0.333f), ("cutoff", 0.60f), ("resonance", 0.15f), ("gain", 0.55f), ("velamount", 0.6f));
        Inst("sampler", 1, "Filter Keys",     ("loopmode", 0.5f), ("loopxfade", 0.50f), ("pitchtrack", 0f), ("filtertype", 0.333f), ("cutoff", 0.45f), ("resonance", 0.60f), ("keytrack", 1f), ("attack", 0.30f), ("release", 0.55f));
        Section("Bells & Mallets");
        Inst("sampler", 1, "Music Box",       ("transpose", 0.75f), ("decay", 0.72f), ("sustain", 0f), ("release", 0.55f), ("filtertype", 0.333f), ("cutoff", 0.85f));
        Inst("sampler", 1, "Mallet",          ("decay", 0.60f), ("sustain", 0f),    ("release", 0.50f), ("fdecay", 0.60f), ("fsustain", 0f),    ("frelease", 0.50f), ("filtertype", 0.333f), ("cutoff", 0.62f), ("resonance", 0.25f), ("envcutoff", 1f), ("envamount", 0.80f));
        Section("Percussion");
        Inst("sampler", 1, "Drum Hit",        ("voicemode", 1f),  ("pitchtrack", 0f), ("release", 0.20f));
        Inst("sampler", 1, "Choke Hat",       ("voicemode", 1f),  ("pitchtrack", 0f), ("decay", 0.45f), ("sustain", 0f), ("release", 0.15f), ("filtertype", 0.667f), ("cutoff", 0.70f));
        Inst("sampler", 1, "Tuned Perc",      ("decay", 0.55f), ("sustain", 0f),    ("release", 0.40f), ("filtertype", 1f), ("cutoff", 0.70f), ("resonance", 0.30f), ("keytrack", 1f));
        Inst("sampler", 1, "Chop",            ("voicemode", 1f),  ("attack", 0.10f), ("release", 0.12f), ("velamount", 0.7f));
        Section("Textures & FX");
        Inst("sampler", 1, "Ping-Pong Drone", ("loopmode", 1f),   ("attack", 0.75f), ("sustain", 1f),    ("release", 0.85f), ("filtertype", 0.333f), ("cutoff", 0.55f), ("resonance", 0.20f), ("detune", 0.56f));
        Inst("sampler", 1, "Reverse Swell",   ("loopmode", 0.5f), ("reverse", 1f),   ("loopxfade", 0.40f), ("attack", 0.80f), ("sustain", 0.90f), ("release", 0.70f));
        Inst("sampler", 1, "Telephone",       ("filtertype", 1f),  ("cutoff", 0.66f), ("resonance", 0.35f), ("gain", 0.60f));
        Inst("sampler", 1, "Dark Room",       ("filtertype", 0.333f), ("cutoff", 0.50f), ("resonance", 0.05f), ("keytrack", 0.3f), ("sustain", 0.80f), ("release", 0.70f));
        Inst("sampler", 1, "Envelope Sweep",  ("attack", 0.75f), ("decay", 0.70f), ("sustain", 0.50f), ("release", 0.60f), ("fattack", 0.75f), ("fdecay", 0.70f), ("fsustain", 0.50f), ("frelease", 0.60f), ("filtertype", 0.333f), ("cutoff", 0.35f), ("resonance", 0.45f), ("envcutoff", 1f), ("envamount", 1f));

        // ---- Nota Physical (kind 2) — 32 modal patches: mallets, bells, percussion, plucked
        //      and blown, textures. Type (r1type / r2type): Beam 0 / Marimba .2 / String .4 /
        //      Membrane .6 / Plate .8 / Pipe 1 · noisetype LP 0 / BP .5 / HP 1 · structure
        //      1→2 serial 0 / 1+2 parallel 1 · mono Poly 0 / Mono 1. Tune, bank tune, ratio,
        //      noise env, pan and resmix are neutral at .5; tune and bank tune span ±24 st
        //      (.75 = +12, .25 = −12, n st = .5 + n/48). Decay: .5 ≈ 0.85 s, .7 ≈ 2.9 s,
        //      .9 ≈ 10 s. A struck body rings on noise (mallet 0 + sustained noise) = bowed / blown.
        Section("Mallets");
        Inst("physical", 2, "Marimba",       ("malletvol", 0.85f), ("malletstiff", 0.45f), ("r1type", 0.2f), ("r1decay", 0.38f), ("r1material", 0.62f), ("r1bright", 0.55f), ("r1hit", 0.25f), ("volume", 0.8f));
        Inst("physical", 2, "Vibraphone",    ("malletvol", 0.8f),  ("malletstiff", 0.5f),  ("r1type", 0.2f), ("r1decay", 0.78f), ("r1material", 0.22f), ("r1bright", 0.6f),  ("r1hit", 0.3f),  ("volume", 0.78f));
        Inst("physical", 2, "Xylophone",     ("malletvol", 0.85f), ("malletstiff", 0.78f), ("malletcolor", 0.6f), ("r1type", 0.2f), ("r1decay", 0.3f), ("r1material", 0.7f), ("r1bright", 0.72f), ("r1hit", 0.22f), ("tune", 0.75f), ("volume", 0.78f));
        Inst("physical", 2, "Glockenspiel",  ("malletvol", 0.8f),  ("malletstiff", 0.88f), ("malletnoise", 0.05f), ("malletcolor", 0.7f), ("r1type", 0f), ("r1decay", 0.72f), ("r1material", 0.18f), ("r1bright", 0.78f), ("r1hit", 0.3f), ("tune", 0.75f), ("volume", 0.7f));
        Inst("physical", 2, "Bass Marimba",  ("malletvol", 0.9f),  ("malletstiff", 0.25f), ("malletcolor", 0.2f), ("r1type", 0.2f), ("r1decay", 0.52f), ("r1material", 0.6f), ("r1bright", 0.42f), ("r1hit", 0.2f), ("tune", 0.25f), ("volume", 0.85f));
        Inst("physical", 2, "Soft Vibes",    ("malletvol", 0.8f),  ("malletstiff", 0.2f),  ("malletcolor", 0.25f), ("r1type", 0.2f), ("r1decay", 0.7f), ("r1material", 0.28f), ("r1bright", 0.45f), ("r1hit", 0.3f),
                                             ("r2on", 1f), ("r2type", 0.2f), ("r2decay", 0.72f), ("r2material", 0.28f), ("r2bright", 0.45f), ("r2hit", 0.3f), ("r2tune", 0.50208f), ("volume", 0.72f));
        Inst("physical", 2, "Balafon",       ("malletvol", 0.85f), ("malletstiff", 0.6f),  ("malletnoise", 0.3f), ("malletcolor", 0.55f), ("r1type", 0.2f), ("r1decay", 0.26f), ("r1material", 0.78f), ("r1bright", 0.55f), ("r1inharm", 0.06f), ("r1hit", 0.35f),
                                             ("noisevol", 0.25f), ("noisetype", 0.5f), ("noisefreq", 0.55f), ("noised", 0.15f), ("noises", 0f), ("noiser", 0.1f), ("volume", 0.8f));
        Section("Bells");
        Inst("physical", 2, "Glass Bell",    ("malletvol", 0.8f),  ("malletstiff", 0.62f), ("r1type", 0.0f), ("r1decay", 0.82f), ("r1material", 0.2f),  ("r1bright", 0.72f), ("r1inharm", 0.22f), ("r1hit", 0.5f), ("volume", 0.75f));
        Inst("physical", 2, "Tubular",       ("malletvol", 0.8f),  ("malletstiff", 0.55f), ("r1type", 1.0f), ("r1decay", 0.8f),  ("r1material", 0.3f),  ("r1bright", 0.55f), ("r1hit", 0.2f),  ("volume", 0.72f));
        Inst("physical", 2, "Church Bell",   ("malletvol", 0.85f), ("malletstiff", 0.7f),  ("r1type", 0.8f), ("r1decay", 0.9f), ("r1material", 0.22f), ("r1bright", 0.62f), ("r1inharm", 0.35f), ("r1hit", 0.4f),
                                             ("r2on", 1f), ("r2type", 0f), ("r2decay", 0.85f), ("r2material", 0.25f), ("r2inharm", 0.2f), ("r2tune", 0.25f), ("resmix", 0.4f), ("noteoff", 0.05f), ("volume", 0.7f));
        Inst("physical", 2, "Music Box",     ("malletvol", 0.8f),  ("malletstiff", 0.85f), ("malletcolor", 0.7f), ("r1type", 0f), ("r1decay", 0.62f), ("r1material", 0.35f), ("r1bright", 0.7f), ("r1hit", 0.15f), ("tune", 0.75f), ("noteoff", 0.1f), ("volume", 0.72f));
        Inst("physical", 2, "Crystal Chime", ("malletvol", 0.8f),  ("malletstiff", 0.9f),  ("r1type", 0f), ("r1decay", 0.85f), ("r1material", 0.15f), ("r1bright", 0.85f), ("r1inharm", 0.12f), ("r1ratio", 0.55f), ("r1hit", 0.45f),
                                             ("r2on", 1f), ("r2type", 0f), ("r2decay", 0.8f), ("r2material", 0.15f), ("r2bright", 0.8f), ("r2tune", 0.8958f), ("resmix", 0.35f), ("tune", 0.75f), ("volume", 0.66f));
        Inst("physical", 2, "Gamelan",       ("malletvol", 0.85f), ("malletstiff", 0.6f),  ("r1type", 0f), ("r1decay", 0.78f), ("r1material", 0.3f), ("r1bright", 0.55f), ("r1inharm", 0.25f), ("r1ratio", 0.45f), ("r1hit", 0.3f),
                                             ("r2on", 1f), ("r2type", 0f), ("r2decay", 0.78f), ("r2material", 0.3f), ("r2bright", 0.55f), ("r2inharm", 0.25f), ("r2ratio", 0.45f), ("r2hit", 0.3f), ("r2tune", 0.50417f),
                                             ("noteoff", 0.1f), ("volume", 0.72f));
        Inst("physical", 2, "Singing Bowl",  ("malletvol", 0.6f),  ("malletstiff", 0.3f),  ("malletcolor", 0.3f), ("r1type", 0f), ("r1decay", 0.95f), ("r1material", 0.1f), ("r1bright", 0.5f), ("r1inharm", 0.15f), ("r1ratio", 0.42f), ("r1hit", 0.5f),
                                             ("noisevol", 0.15f), ("noisetype", 0.5f), ("noisefreq", 0.45f), ("noisea", 0.5f), ("noises", 0.5f), ("noiser", 0.5f), ("noteoff", 0.02f), ("tune", 0.25f), ("volume", 0.7f));
        Inst("physical", 2, "Wind Chimes",   ("malletvol", 0.8f),  ("malletstiff", 0.85f), ("r1type", 0.8f), ("r1decay", 0.8f), ("r1material", 0.2f), ("r1bright", 0.8f), ("r1inharm", 0.4f), ("r1hit", 0.5f), ("tune", 0.75f), ("noteoff", 0.05f), ("volume", 0.66f));
        Section("Percussion");
        Inst("physical", 2, "Wood Block",    ("malletvol", 0.9f),  ("malletstiff", 0.7f),  ("r1type", 0.0f), ("r1decay", 0.14f), ("r1material", 0.82f), ("r1bright", 0.5f),  ("r1hit", 0.3f),  ("volume", 0.82f));
        Inst("physical", 2, "Membrane",      ("malletvol", 0.85f), ("malletstiff", 0.5f),  ("r1type", 0.6f), ("r1decay", 0.32f), ("r1material", 0.62f), ("r1bright", 0.5f),  ("r1inharm", 0.1f), ("r1hit", 0.4f), ("volume", 0.8f));
        Inst("physical", 2, "Hand Drum",     ("malletvol", 0.85f), ("malletstiff", 0.35f), ("malletnoise", 0.35f), ("malletcolor", 0.35f), ("r1type", 0.6f), ("r1decay", 0.28f), ("r1material", 0.7f), ("r1bright", 0.45f), ("r1inharm", 0.05f), ("r1hit", 0.15f),
                                             ("noisevol", 0.3f), ("noisefreq", 0.45f), ("noised", 0.12f), ("noises", 0f), ("noiser", 0.1f), ("tune", 0.25f), ("volume", 0.85f));
        Inst("physical", 2, "Steel Drum",    ("malletvol", 0.85f), ("malletstiff", 0.5f),  ("r1type", 0.4f), ("r1decay", 0.55f), ("r1material", 0.45f), ("r1bright", 0.6f), ("r1hit", 0.3f),
                                             ("r2on", 1f), ("r2type", 0.6f), ("r2decay", 0.45f), ("r2material", 0.5f), ("r2tune", 0.75f), ("resmix", 0.35f), ("volume", 0.76f));
        Inst("physical", 2, "Log Drum",      ("malletvol", 0.9f),  ("malletstiff", 0.35f), ("malletcolor", 0.3f), ("r1type", 0f), ("r1decay", 0.3f), ("r1material", 0.75f), ("r1bright", 0.4f), ("r1ratio", 0.45f), ("r1hit", 0.2f), ("tune", 0.25f), ("volume", 0.85f));
        Inst("physical", 2, "Cowbell",       ("malletvol", 0.85f), ("malletstiff", 0.8f),  ("malletnoise", 0.2f), ("r1type", 0.8f), ("r1decay", 0.28f), ("r1material", 0.55f), ("r1bright", 0.65f), ("r1inharm", 0.3f), ("r1ratio", 0.6f), ("r1hit", 0.35f), ("tune", 0.75f), ("volume", 0.72f));
        Inst("physical", 2, "Clave",         ("malletvol", 0.9f),  ("malletstiff", 0.9f),  ("r1type", 0f), ("r1decay", 0.18f), ("r1material", 0.7f), ("r1bright", 0.6f), ("r1hit", 0.4f), ("tune", 0.75f), ("volume", 0.8f));
        Inst("physical", 2, "Sub Thump",     ("mono", 1f), ("malletvol", 0.9f), ("malletstiff", 0.2f), ("malletcolor", 0.15f), ("r1type", 0.6f), ("r1decay", 0.3f), ("r1material", 0.8f), ("r1bright", 0.3f), ("r1hit", 0.1f),
                                             ("noisevol", 0.2f), ("noisefreq", 0.2f), ("noised", 0.1f), ("noises", 0f), ("tune", 0.25f), ("volume", 0.9f));
        Section("Keys & Plucks");
        Inst("physical", 2, "Kalimba",       ("malletvol", 0.85f), ("malletstiff", 0.62f), ("malletcolor", 0.5f), ("r1type", 0f), ("r1decay", 0.5f), ("r1material", 0.45f), ("r1bright", 0.55f), ("r1hit", 0.1f),
                                             ("r2on", 1f), ("r2type", 0.6f), ("r2decay", 0.2f), ("r2material", 0.6f), ("structure", 0f), ("volume", 0.8f));
        Inst("physical", 2, "Harp Pluck",    ("malletvol", 0.9f),  ("malletstiff", 0.55f), ("malletcolor", 0.5f), ("r1type", 0.4f), ("r1decay", 0.62f), ("r1material", 0.55f), ("r1bright", 0.6f), ("r1hit", 0.12f), ("noteoff", 0.2f), ("volume", 0.78f));
        Inst("physical", 2, "Koto",          ("malletvol", 0.85f), ("malletstiff", 0.75f), ("malletnoise", 0.2f), ("r1type", 0.4f), ("r1decay", 0.55f), ("r1material", 0.6f), ("r1bright", 0.7f), ("r1inharm", 0.04f), ("r1hit", 0.08f), ("volume", 0.76f));
        Inst("physical", 2, "Tine Keys",     ("malletvol", 0.85f), ("malletstiff", 0.55f), ("r1type", 0f), ("r1decay", 0.7f), ("r1material", 0.5f), ("r1bright", 0.5f), ("r1hit", 0.12f),
                                             ("r2on", 1f), ("structure", 0f), ("r2type", 0.4f), ("r2decay", 0.45f), ("r2bright", 0.5f), ("r2hit", 0.2f), ("noteoff", 0.45f), ("volume", 0.8f));
        Inst("physical", 2, "Mono Kalimba",  ("mono", 1f), ("malletvol", 0.85f), ("malletstiff", 0.62f), ("r1type", 0f), ("r1decay", 0.5f), ("r1material", 0.45f), ("r1bright", 0.6f), ("r1hit", 0.1f),
                                             ("r2on", 1f), ("r2type", 0.6f), ("r2decay", 0.2f), ("r2material", 0.6f), ("structure", 0f), ("tune", 0.75f), ("volume", 0.8f));
        Section("Winds & Bowed");
        Inst("physical", 2, "Pan Flute",     ("malletvol", 0f), ("noisevol", 0.3f), ("noisetype", 0.5f), ("noisefreq", 0.62f), ("noisereso", 0.3f), ("noisea", 0.35f), ("noised", 0.4f), ("noises", 0.8f), ("noiser", 0.35f),
                                             ("r1type", 1f), ("r1decay", 0.32f), ("r1material", 0.6f), ("r1bright", 0.5f), ("r1hit", 0.5f), ("noteoff", 0.6f), ("volume", 0.8f));
        Inst("physical", 2, "Blown Bottle",  ("malletvol", 0f), ("noisevol", 0.2f), ("noisetype", 0.5f), ("noisefreq", 0.5f), ("noisereso", 0.4f), ("noisea", 0.3f), ("noises", 0.7f), ("noiser", 0.3f),
                                             ("r1type", 1f), ("r1decay", 0.6f), ("r1material", 0.75f), ("r1bright", 0.35f), ("r1hit", 0.5f), ("volume", 0.55f));
        Inst("physical", 2, "Bowed Glass",   ("malletvol", 0f), ("noisevol", 0.14f), ("noisetype", 0.5f), ("noisefreq", 0.7f), ("noisereso", 0.5f), ("noisea", 0.55f), ("noised", 0.5f), ("noises", 0.85f), ("noiser", 0.5f),
                                             ("r1type", 0f), ("r1decay", 0.85f), ("r1material", 0.2f), ("r1bright", 0.7f), ("r1inharm", 0.12f), ("r1hit", 0.45f), ("noteoff", 0.35f), ("volume", 0.55f));
        Section("Textures & FX");
        Inst("physical", 2, "Metal Plate",   ("malletvol", 0.85f), ("malletstiff", 0.7f),  ("malletnoise", 0.25f), ("r1type", 0.8f), ("r1decay", 0.82f), ("r1material", 0.25f), ("r1bright", 0.7f), ("r1inharm", 0.2f), ("r1hit", 0.6f),
                                             ("r2on", 1f), ("r2type", 0.8f), ("r2decay", 0.75f), ("r2material", 0.25f), ("r2inharm", 0.35f), ("r2tune", 0.6458f), ("noteoff", 0.1f), ("volume", 0.66f));

        // ---- Nota Aurora (kind 5) — 25 patches: pads, keys, leads, basses, plucks and
        //      motion. Table: Analog 0 / Pulse .333 / Formant .667 / Chroma 1 · warp mode
        //      Off 0 / Sync .25 / Bend .5 / PWM .75 / Fold 1 · filter type LP 0 / HP .25 /
        //      BP .5 / Notch .75 / Morph 1 · slope 12 dB 0 / 24 dB 1 · route F1 0 / F2
        //      .333 / Both .667 / Dry 1 · sub wave sin 0 / sqr .5 / tri 1 · LFO shape sin
        //      0 / tri .333 / sqr .667 / S&H 1 · LFO sync free 0 then 1 bar … 1/64 at n/7
        //      (1/4 = .4286, 1/8 = .5714, 1/16 = .7143) · drive Tube 0 / Tape .5 / Fold 1 ·
        //      chorus 1× 0 / 2× .5 / 4× 1 · reverb Room 0 / Hall .5 / Plate 1.
        //      Bipolar knobs (oct/semi/fine/env/lfo/pan/tone/macro amount) are neutral at
        //      .5; octave spans ±3 (.333 = −1 oct), semi ±12 (.5 + n/24), fine ±50 cents.
        //      unison = voices (1 + n×6, so .333 = 3), unidetune = cents / 50.
        //      Matrix cells are mtx{src}_{dst}: src 0 env 1 · 1 env 2 · 2 LFO 1 · 3 LFO 2 ·
        //      4 velocity · 5 key · 6 mod wheel · 7 random; dst 0 pitch · 1 osc 2 pitch ·
        //      2 position · 3 cutoff · 4 reso · 5 level · 6 pan. A macro's dest is n/11 over
        //      the twelve targets (1 warp, 4 position, 6 cutoff, 8 unison, 11 pan).
        Section("Pads");
        Inst("aurora", 5, "Warm Pad",     ("table", 0f), ("position", 0.30f), ("warp", 0.50f),
                                          ("unison", 0.333f), ("unidetune", 0.26f), ("unispread", 0.55f),
                                          ("attack", 0.50f), ("decay", 0.40f), ("sustain", 0.85f), ("release", 0.60f),
                                          ("cutoff", 0.50f), ("resonance", 0.10f), ("fil1env", 0.60f), ("gain", 0.80f));
        Inst("aurora", 5, "Glacier Pad",  ("table", 0.667f), ("position", 0.18f), ("warp", 0.5f),
                                          ("osc2on", 1f), ("osc2table", 0f), ("osc2position", 0.34f), ("osc2level", 0.58f), ("osc2detune", 0.57f),
                                          ("unison", 0.333f), ("unidetune", 0.30f), ("unispread", 0.60f),
                                          ("attack", 0.42f), ("decay", 0.5f), ("sustain", 0.8f), ("release", 0.66f),
                                          ("env2attack", 0.35f), ("env2decay", 0.5f), ("env2sustain", 0.55f),
                                          ("cutoff", 0.62f), ("resonance", 0.10f), ("fil1env", 0.60f),
                                          ("mtx1_2", 0.74f), ("lfo2sync", 0.5714f), ("lfo2depth", 0.35f), ("mtx3_2", 0.60f),
                                          ("fxchorus", 0.44f), ("fxchorusvoices", 0.5f), ("fxreverb", 0.42f), ("fxreverbmode", 0.5f), ("fxreverbsize", 0.7f),
                                          ("mac0val", 0.58f), ("mac0dest", 4f / 11f), ("mac0amt", 0.78f),
                                          ("mac2val", 0.72f), ("mac2dest", 6f / 11f), ("mac2amt", 0.68f), ("gain", 0.78f));
        Inst("aurora", 5, "Glass Choir",  ("table", 0.667f), ("position", 0.55f),
                                          ("osc2on", 1f), ("osc2table", 0f), ("osc2level", 0.55f), ("osc2oct", 0.667f), ("osc2detune", 0.56f),
                                          ("unison", 0.333f), ("unidetune", 0.34f), ("unispread", 0.7f),
                                          ("cutoff", 0.72f), ("resonance", 0.12f), ("fil1env", 0.62f),
                                          ("attack", 0.35f), ("decay", 0.5f), ("sustain", 0.8f), ("release", 0.6f),
                                          ("env2attack", 0.4f), ("env2sustain", 0.6f), ("mtx1_2", 0.78f),
                                          ("fxchorus", 0.4f), ("fxchorusvoices", 1f), ("fxreverb", 0.4f), ("fxreverbmode", 0.5f), ("gain", 0.78f));
        Inst("aurora", 5, "Formant Pad",  ("table", 0.667f), ("position", 0.42f), ("osc1warpmode", 0.5f), ("warp", 0.62f),
                                          ("unison", 0.667f), ("unidetune", 0.22f), ("unispread", 0.8f),
                                          ("attack", 0.46f), ("decay", 0.5f), ("sustain", 0.82f), ("release", 0.7f),
                                          ("cutoff", 0.58f), ("resonance", 0.24f), ("fil1type", 1f), ("fil1env", 0.56f),
                                          ("lfo1rate", 0.16f), ("lfo1depth", 0.5f), ("mtx2_2", 0.70f),
                                          ("fxreverb", 0.46f), ("fxreverbmode", 0.5f), ("fxreverbsize", 0.8f), ("gain", 0.76f));
        Inst("aurora", 5, "Air Strings",  ("table", 0.667f), ("position", 0.3f), ("warp", 0.5f),
                                          ("osc2on", 1f), ("osc2table", 0.667f), ("osc2position", 0.38f), ("osc2level", 0.52f), ("osc2oct", 0.667f), ("osc2detune", 0.56f),
                                          ("unison", 0.667f), ("unidetune", 0.2f), ("unispread", 0.95f),
                                          ("attack", 0.34f), ("decay", 0.5f), ("sustain", 0.88f), ("release", 0.58f),
                                          ("cutoff", 0.66f), ("resonance", 0.1f), ("fil1env", 0.56f),
                                          ("lfo1rate", 0.3f), ("lfo1depth", 0.22f), ("mtx2_0", 0.53f),
                                          ("fxreverb", 0.44f), ("fxreverbmode", 0.5f), ("fxreverbsize", 0.8f),
                                          ("mac0val", 0.34f), ("mac0dest", 8f / 11f), ("mac0amt", 0.68f), ("gain", 0.74f));
        Section("Bass");
        Inst("aurora", 5, "Sub Bass",     ("table", 0f), ("position", 0.6f), ("osc1oct", 0.333f),
                                          ("sublevel", 0.85f), ("suboct", 0.5f),
                                          ("cutoff", 0.42f), ("resonance", 0.2f), ("fil1env", 0.72f), ("fil1slope", 1f),
                                          ("attack", 0f), ("decay", 0.3f), ("sustain", 0.6f), ("release", 0.18f),
                                          ("mono", 1f), ("unison", 0f), ("gain", 0.85f));
        Inst("aurora", 5, "Reese Bass",   ("table", 0f), ("position", 0.8f), ("osc1oct", 0.333f),
                                          ("osc2on", 1f), ("osc2table", 0f), ("osc2position", 0.8f), ("osc2level", 0.85f), ("osc2oct", 0.333f), ("osc2detune", 0.62f),
                                          ("unison", 0.333f), ("unidetune", 0.22f), ("unispread", 0.4f),
                                          ("cutoff", 0.34f), ("resonance", 0.26f), ("fil1slope", 1f), ("fil1env", 0.64f),
                                          ("attack", 0f), ("decay", 0.32f), ("sustain", 0.7f), ("release", 0.16f),
                                          ("mono", 1f), ("fxdrive", 0.24f), ("fxdrivemode", 0.5f), ("gain", 0.82f));
        Inst("aurora", 5, "Acid Table",   ("table", 0.333f), ("position", 0.46f), ("osc1oct", 0.333f), ("osc1warpmode", 0.75f), ("warp", 0.4f),
                                          ("cutoff", 0.30f), ("resonance", 0.72f), ("fil1slope", 1f), ("fil1env", 0.9f),
                                          ("env2attack", 0f), ("env2decay", 0.26f), ("env2sustain", 0.04f), ("env2release", 0.16f),
                                          ("attack", 0f), ("decay", 0.3f), ("sustain", 0.45f), ("release", 0.14f),
                                          ("mono", 1f), ("mtx4_3", 0.7f), ("fxdrive", 0.32f), ("gain", 0.84f));
        Inst("aurora", 5, "Wobble Wave",  ("table", 0.333f), ("position", 0.55f), ("osc1oct", 0.333f),
                                          ("sublevel", 0.5f), ("suboct", 0.5f),
                                          ("cutoff", 0.34f), ("resonance", 0.44f), ("fil1slope", 1f),
                                          ("lfo1sync", 0.5714f), ("lfo1shape", 0f), ("lfo1depth", 0.85f), ("mtx2_3", 0.92f),
                                          ("attack", 0f), ("decay", 0.3f), ("sustain", 0.62f), ("release", 0.16f),
                                          ("mono", 1f), ("fxdrive", 0.3f), ("gain", 0.84f));
        Inst("aurora", 5, "Rubber Bass",  ("table", 0f), ("position", 0.36f), ("osc1oct", 0.333f), ("osc1warpmode", 0.5f), ("warp", 0.62f),
                                          ("sublevel", 0.42f), ("suboct", 0.5f), ("routesub", 1f),
                                          ("cutoff", 0.38f), ("resonance", 0.36f), ("fil1env", 0.82f), ("fil1key", 0.55f),
                                          ("env2attack", 0f), ("env2decay", 0.3f), ("env2sustain", 0.1f),
                                          ("attack", 0f), ("decay", 0.3f), ("sustain", 0.55f), ("release", 0.18f),
                                          ("mono", 1f), ("fxdrive", 0.2f), ("fxdrivemode", 0.5f), ("gain", 0.84f));
        Section("Leads");
        Inst("aurora", 5, "Detuned Lead", ("table", 0.333f), ("position", 0.40f), ("warp", 0.60f),
                                          ("unison", 0.667f), ("unidetune", 0.3f), ("unispread", 0.5f),
                                          ("attack", 0.02f), ("decay", 0.30f), ("sustain", 0.75f), ("release", 0.25f),
                                          ("cutoff", 0.76f), ("resonance", 0.20f), ("fil1env", 0.6f),
                                          ("bendrange", 4f / 11f), ("gain", 0.78f));
        Inst("aurora", 5, "Super Saw",    ("table", 0f), ("position", 0.9f),
                                          ("osc2on", 1f), ("osc2table", 0f), ("osc2position", 0.9f), ("osc2level", 0.8f), ("osc2detune", 0.62f),
                                          ("unison", 1f), ("unidetune", 0.4f), ("unispread", 0.9f),
                                          ("cutoff", 0.8f), ("resonance", 0.14f), ("fil1env", 0.55f),
                                          ("attack", 0f), ("decay", 0.4f), ("sustain", 0.85f), ("release", 0.28f),
                                          ("fxdrive", 0.2f), ("fxchorus", 0.26f), ("fxreverb", 0.24f), ("gain", 0.72f));
        Inst("aurora", 5, "Fold Lead",    ("table", 0.333f), ("position", 0.5f), ("osc1warpmode", 1f), ("warp", 0.6f),
                                          ("cutoff", 0.82f), ("resonance", 0.22f), ("fil1env", 0.6f),
                                          ("attack", 0.01f), ("decay", 0.3f), ("sustain", 0.7f), ("release", 0.22f),
                                          ("lfo1depth", 0.6f), ("mtx2_3", 0.68f), ("mtx6_0", 0.54f),
                                          ("fxdrive", 0.3f), ("fxdrivemode", 1f), ("bendrange", 4f / 11f), ("gain", 0.72f));
        Inst("aurora", 5, "Hollow Lead",  ("table", 0.333f), ("position", 0.28f), ("osc1warpmode", 0.75f), ("warp", 0.72f),
                                          ("mono", 1f), ("unison", 0.333f), ("unidetune", 0.16f),
                                          ("attack", 0.03f), ("decay", 0.3f), ("sustain", 0.78f), ("release", 0.2f),
                                          ("cutoff", 0.64f), ("resonance", 0.34f), ("fil1slope", 1f), ("fil1env", 0.64f),
                                          ("lfo1rate", 0.4f), ("lfo1depth", 0.3f), ("mtx6_0", 0.56f),
                                          ("fxdrive", 0.22f), ("bendrange", 1f), ("gain", 0.76f));
        Inst("aurora", 5, "Shimmer Arp",  ("table", 1f), ("position", 0.44f), ("warp", 0.58f),
                                          ("attack", 0f), ("decay", 0.26f), ("sustain", 0.2f), ("release", 0.22f),
                                          ("cutoff", 0.7f), ("resonance", 0.24f), ("fil1env", 0.74f),
                                          ("lfo1shape", 0.333f), ("lfo1sync", 0.7143f), ("lfo1depth", 0.8f), ("mtx2_2", 0.84f),
                                          ("fxchorus", 0.3f), ("fxchorusvoices", 1f), ("fxreverb", 0.4f), ("fxreverbmode", 1f),
                                          ("mac0val", 0.5f), ("mac0dest", 1f / 11f), ("mac0amt", 0.74f), ("gain", 0.74f));
        Section("Keys & Plucks");
        Inst("aurora", 5, "Motion Keys",  ("table", 1f), ("position", 0.50f), ("warp", 0.70f),
                                          ("unison", 0.333f), ("unidetune", 0.24f), ("unispread", 0.5f),
                                          ("attack", 0.05f), ("decay", 0.42f), ("sustain", 0.60f), ("release", 0.40f),
                                          ("cutoff", 0.66f), ("resonance", 0.20f), ("fil1env", 0.62f),
                                          ("lfo2rate", 0.22f), ("lfo2depth", 0.6f), ("mtx3_2", 0.66f),
                                          ("fxchorus", 0.3f), ("gain", 0.80f));
        Inst("aurora", 5, "Bright Pluck", ("table", 0.333f), ("position", 0.6f), ("osc1warpmode", 0.75f), ("warp", 0.4f),
                                          ("unison", 0.333f), ("unidetune", 0.2f), ("unispread", 0.4f),
                                          ("attack", 0f), ("decay", 0.34f), ("sustain", 0f), ("release", 0.24f),
                                          ("env2attack", 0f), ("env2decay", 0.26f), ("env2sustain", 0f), ("env2release", 0.2f),
                                          ("cutoff", 0.52f), ("resonance", 0.3f), ("fil1env", 0.86f),
                                          ("fxdrive", 0.16f), ("fxreverb", 0.24f), ("gain", 0.8f));
        Inst("aurora", 5, "Nylon Keys",   ("table", 0f), ("position", 0.34f), ("warp", 0.5f),
                                          ("sublevel", 0.3f), ("suboct", 0.5f),
                                          ("attack", 0f), ("decay", 0.42f), ("sustain", 0.18f), ("release", 0.32f),
                                          ("cutoff", 0.56f), ("resonance", 0.12f), ("fil1env", 0.7f), ("fil1key", 0.5f),
                                          ("mtx4_3", 0.66f), ("fxdrive", 0.1f), ("fxdrivemode", 0.5f), ("fxreverb", 0.22f), ("gain", 0.82f));
        Inst("aurora", 5, "Tape Keys",    ("table", 0.333f), ("position", 0.4f), ("warp", 0.5f),
                                          ("osc2on", 1f), ("osc2table", 0f), ("osc2level", 0.42f), ("osc2detune", 0.545f),
                                          ("attack", 0.04f), ("decay", 0.44f), ("sustain", 0.5f), ("release", 0.38f),
                                          ("cutoff", 0.54f), ("resonance", 0.14f), ("fil1env", 0.6f),
                                          ("fxdrive", 0.3f), ("fxdrivemode", 0.5f), ("fxtone", 0.38f),
                                          ("fxchorus", 0.34f), ("fxchorusrate", 0.2f), ("fxreverb", 0.2f), ("gain", 0.78f));
        Section("Bells & Mallets");
        Inst("aurora", 5, "Glass Bells",  ("table", 0.667f), ("position", 0.70f), ("warp", 0.55f),
                                          ("unison", 0f), ("attack", 0.02f), ("decay", 0.50f), ("sustain", 0.20f), ("release", 0.42f),
                                          ("cutoff", 0.80f), ("resonance", 0.16f), ("fil1env", 0.66f),
                                          ("fxreverb", 0.34f), ("fxreverbmode", 1f), ("gain", 0.80f));
        Inst("aurora", 5, "Digital Bell", ("table", 1f), ("position", 0.82f), ("osc1warpmode", 0.25f), ("warp", 0.66f),
                                          ("osc2on", 1f), ("osc2table", 1f), ("osc2position", 0.6f), ("osc2level", 0.42f), ("osc2semi", 0.7917f),
                                          ("attack", 0f), ("decay", 0.46f), ("sustain", 0.08f), ("release", 0.4f),
                                          ("cutoff", 0.86f), ("resonance", 0.1f), ("fil1env", 0.72f),
                                          ("mtx4_3", 0.7f), ("fxreverb", 0.4f), ("fxreverbmode", 1f), ("gain", 0.74f));
        Inst("aurora", 5, "Chime Sequence",("table", 0.667f), ("position", 0.5f),
                                          ("attack", 0f), ("decay", 0.3f), ("sustain", 0.05f), ("release", 0.3f),
                                          ("cutoff", 0.82f), ("resonance", 0.18f), ("fil1env", 0.6f),
                                          ("lfo2shape", 1f), ("lfo2sync", 0.7143f), ("lfo2depth", 0.7f), ("mtx3_2", 0.78f),
                                          ("fxreverb", 0.44f), ("fxreverbmode", 1f), ("fxreverbsize", 0.7f), ("gain", 0.74f));
        Section("Textures & FX");
        Inst("aurora", 5, "Deep Drone",   ("table", 0f), ("position", 0.24f), ("osc1oct", 0.333f),
                                          ("sublevel", 0.6f), ("suboct", 0.5f), ("routesub", 1f),
                                          ("unison", 0.667f), ("unidetune", 0.18f), ("unispread", 0.9f),
                                          ("attack", 0.62f), ("decay", 0.6f), ("sustain", 0.9f), ("release", 0.78f),
                                          ("cutoff", 0.36f), ("resonance", 0.16f), ("fil1slope", 1f), ("fil1env", 0.56f),
                                          ("lfo1rate", 0.08f), ("lfo1depth", 0.6f), ("mtx2_3", 0.66f),
                                          ("fxreverb", 0.5f), ("fxreverbmode", 0.5f), ("fxreverbsize", 0.9f), ("gain", 0.74f));
        Inst("aurora", 5, "Aurora Sweep", ("table", 1f), ("position", 0.1f), ("osc1warpmode", 0.25f), ("warp", 0.55f),
                                          ("unison", 0.5f), ("unidetune", 0.3f), ("unispread", 0.75f),
                                          ("attack", 0.3f), ("decay", 0.55f), ("sustain", 0.8f), ("release", 0.7f),
                                          ("env2attack", 0.7f), ("env2decay", 0.7f), ("env2sustain", 0.9f), ("env2release", 0.8f),
                                          ("cutoff", 0.5f), ("resonance", 0.2f), ("fil1env", 0.72f), ("mtx1_2", 0.92f),
                                          ("fxchorus", 0.3f), ("fxreverb", 0.5f), ("fxreverbmode", 0.5f),
                                          ("mac0val", 1f), ("mac0dest", 4f / 11f), ("mac0amt", 0.9f), ("gain", 0.74f));
        Inst("aurora", 5, "Split Filter", ("table", 0f), ("position", 0.5f), ("routeosc1", 0f),
                                          ("osc2on", 1f), ("osc2table", 0.667f), ("osc2position", 0.6f), ("osc2level", 0.7f), ("osc2detune", 0.57f), ("routeosc2", 0.333f),
                                          ("fil1type", 0f), ("cutoff", 0.44f), ("fil2type", 0.25f), ("fil2freq", 0.56f),
                                          ("attack", 0.2f), ("decay", 0.45f), ("sustain", 0.75f), ("release", 0.45f),
                                          ("unison", 0.333f), ("unidetune", 0.24f), ("unispread", 0.85f),
                                          ("lfo2rate", 0.14f), ("lfo2depth", 0.6f), ("mtx3_6", 0.72f), ("gain", 0.76f));

        // ---- Nota Volt (kind 6) — 25 patches across basses, leads, pads, keys and motion.
        //      Bipolar knobs (octave/semi/detune/env/lfo/pan/macro amount) are neutral at
        //      0.5; octave spans ±3 (.333 = −1 oct), semi ±12 (.5 + n/24), detune ±50 cents.
        //      Filter type: LP 0 / HP .33 / BP .66 / Notch 1 · slope 12 dB 0 / 24 dB 1 ·
        //      wave Saw 0 / Square .333 / Tri .667 / Sine 1 · LFO shape sin 0 / tri .333 /
        //      sqr .667 / S&H 1 · LFO sync free 0 then 1 bar … 1/64 at n/7 (1/4 = .4286,
        //      1/8 = .5714, 1/16 = .7143) · route F1 0 / F2 1 · noise dark 0 / pink .5 /
        //      white 1. Matrix cells are mtx{src}_{dst}: src 0 amp env · 1 filter env ·
        //      2 LFO 1 · 3 LFO 2 · 4 velocity · 5 key · 6 mod wheel; dst 0 pitch ·
        //      1 osc 2 pitch · 2 cutoff · 3 reso · 4 level · 5 pan. A macro's dest is
        //      n/11 over the twelve targets (3 = osc 2 level, 4 = cutoff, 8 = LFO 1 rate).
        Section("Pads");
        Inst("volt", 6, "Warm Pad",   ("osc2detune", 0.55f), ("fil1freq", 0.5f), ("fil1reso", 0.1f), ("fil1env", 0.58f), ("unison", 0.6f),
                                      ("fattack", 0.5f), ("fdecay", 0.5f), ("fsustain", 0.6f), ("frelease", 0.6f),
                                      ("attack", 0.55f), ("decay", 0.4f), ("sustain", 0.85f), ("release", 0.65f), ("amp1level", 0.8f), ("volume", 0.8f));
        Inst("volt", 6, "String Machine",("osc2detune", 0.60f), ("osc1level", 0.85f), ("osc2level", 0.85f), ("unison", 0.8f),
                                      ("fil1freq", 0.60f), ("fil1reso", 0.12f), ("fil1env", 0.58f),
                                      ("fattack", 0.35f), ("fdecay", 0.55f), ("fsustain", 0.55f), ("frelease", 0.6f),
                                      ("attack", 0.42f), ("decay", 0.5f), ("sustain", 0.9f), ("release", 0.7f),
                                      ("lfo2rate", 0.16f), ("lfo2depth", 0.5f), ("mtx3_5", 0.72f), ("amp1level", 0.8f), ("volume", 0.72f));
        Inst("volt", 6, "Choir Pad",    ("osc1wave", 0.667f), ("osc2wave", 0.667f), ("osc2detune", 0.56f), ("noise", 0.06f), ("noisecolor", 1.0f),
                                      ("fil1freq", 0.54f), ("fil1reso", 0.10f), ("fil1env", 0.56f), ("unison", 0.6f),
                                      ("fattack", 0.45f), ("fdecay", 0.5f), ("fsustain", 0.6f), ("frelease", 0.6f),
                                      ("attack", 0.55f), ("decay", 0.5f), ("sustain", 0.92f), ("release", 0.78f),
                                      ("amp1level", 0.8f), ("volume", 0.74f));
        Inst("volt", 6, "Glass Pad",    ("osc1wave", 1.0f), ("osc2wave", 0.667f), ("osc2octave", 0.667f), ("osc2detune", 0.54f), ("osc2level", 0.45f),
                                      ("fil1freq", 0.86f), ("fil1reso", 0.08f), ("fil1env", 0.5f), ("unison", 0.5f),
                                      ("attack", 0.45f), ("decay", 0.6f), ("sustain", 0.75f), ("release", 0.82f),
                                      ("mac0val", 0.4f), ("mac0dest", 0.3636f), ("mac0amt", 0.72f), ("amp1level", 0.8f), ("volume", 0.74f));
        Section("Bass");
        Inst("volt", 6, "Fat Bass",   ("osc1octave", 0.333f), ("osc2octave", 0.333f), ("osc2detune", 0.58f), ("osc1level", 0.9f), ("osc2level", 0.8f),
                                      ("fil1freq", 0.34f), ("fil1reso", 0.26f), ("fil1env", 0.74f), ("fattack", 0.0f), ("fdecay", 0.28f), ("fsustain", 0.2f),
                                      ("attack", 0.0f), ("decay", 0.3f), ("sustain", 0.5f), ("release", 0.15f), ("amp1level", 0.9f), ("unison", 0.3f), ("velamp", 0.5f), ("volume", 0.85f));
        Inst("volt", 6, "Sub Sine",   ("osc1wave", 1.0f), ("osc1octave", 0.333f), ("osc2level", 0.4f), ("fil1freq", 0.4f), ("fil1reso", 0.1f), ("fil1env", 0.4f),
                                      ("attack", 0.0f), ("decay", 0.3f), ("sustain", 0.7f), ("release", 0.2f), ("amp1level", 0.9f), ("unison", 0.0f), ("volume", 0.85f));
        // v4: tempo-synced LFO 1 → Cutoff via the mod matrix, mono + glide.
        Inst("volt", 6, "Wobble Bass",("osc1octave", 0.333f), ("osc2octave", 0.333f), ("osc2detune", 0.58f), ("osc1level", 0.9f), ("osc2level", 0.85f),
                                      ("fil1freq", 0.32f), ("fil1reso", 0.42f), ("fil1slope", 1.0f), ("mono", 1.0f), ("glide", 0.28f),
                                      ("lfo1sync", 0.571f), ("lfo1shape", 0.0f), ("lfo1depth", 0.8f), ("mtx2_2", 0.9f),
                                      ("attack", 0.0f), ("decay", 0.3f), ("sustain", 0.6f), ("release", 0.18f), ("amp1level", 0.9f), ("volume", 0.85f));
        // v5: the rest of the library — basses, leads, pads, keys and motion patches.
        Inst("volt", 6, "Acid Bass",    ("osc1wave", 0.0f), ("osc1octave", 0.333f), ("osc2level", 0.0f), ("osc1level", 0.95f),
                                      ("fil1freq", 0.30f), ("fil1reso", 0.72f), ("fil1env", 0.90f), ("fil1slope", 1.0f),
                                      ("fattack", 0.0f), ("fdecay", 0.26f), ("fsustain", 0.04f), ("frelease", 0.16f),
                                      ("attack", 0.0f), ("decay", 0.3f), ("sustain", 0.45f), ("release", 0.14f),
                                      ("mono", 1.0f), ("glide", 0.2f), ("amp1level", 0.9f), ("velfilter", 0.6f), ("volume", 0.85f));
        Inst("volt", 6, "Reese Bass",   ("osc1octave", 0.333f), ("osc2octave", 0.333f), ("osc2detune", 0.66f), ("osc1level", 0.9f), ("osc2level", 0.9f),
                                      ("fil1freq", 0.36f), ("fil1reso", 0.18f), ("fil1env", 0.60f), ("fil1slope", 1.0f), ("unison", 0.55f),
                                      ("attack", 0.0f), ("decay", 0.4f), ("sustain", 0.8f), ("release", 0.2f), ("amp1level", 0.9f),
                                      ("mac0val", 0.5f), ("mac0dest", 0.2727f), ("mac0amt", 0.78f), ("volume", 0.82f));
        Inst("volt", 6, "Growl Bass",   ("osc1octave", 0.333f), ("osc2octave", 0.333f), ("osc2detune", 0.60f), ("osc2wave", 0.333f),
                                      ("fil1freq", 0.30f), ("fil1reso", 0.50f), ("fil1env", 0.72f), ("fil1slope", 1.0f),
                                      ("lfo1shape", 0.333f), ("lfo1sync", 0.5714f), ("lfo1depth", 0.75f), ("mtx2_2", 0.78f),
                                      ("attack", 0.0f), ("decay", 0.35f), ("sustain", 0.6f), ("release", 0.18f),
                                      ("mono", 1.0f), ("amp1level", 0.88f), ("volume", 0.82f));
        Section("Leads");
        Inst("volt", 6, "Bright Lead",("osc2detune", 0.56f), ("fil1freq", 0.72f), ("fil1reso", 0.3f), ("fil1env", 0.55f), ("unison", 0.5f),
                                      ("vibrate", 0.45f), ("vibamt", 0.12f), ("attack", 0.02f), ("decay", 0.25f), ("sustain", 0.78f), ("release", 0.2f), ("amp1level", 0.82f), ("volume", 0.8f));
        Inst("volt", 6, "Super Saw",    ("osc2detune", 0.64f), ("osc1level", 0.85f), ("osc2level", 0.85f), ("unison", 0.9f),
                                      ("fil1freq", 0.80f), ("fil1reso", 0.14f), ("fil1env", 0.56f),
                                      ("attack", 0.08f), ("decay", 0.5f), ("sustain", 0.88f), ("release", 0.4f),
                                      ("amp1level", 0.8f), ("volume", 0.72f));
        Inst("volt", 6, "Solo Lead",    ("osc2detune", 0.55f), ("fil1freq", 0.70f), ("fil1reso", 0.28f), ("fil1env", 0.60f),
                                      ("attack", 0.02f), ("decay", 0.4f), ("sustain", 0.82f), ("release", 0.25f),
                                      ("mono", 1.0f), ("glide", 0.18f), ("vibrate", 0.45f), ("vibamt", 0.30f), ("vibwheel", 1.0f),
                                      ("bendrange", 0.3636f), ("amp1level", 0.85f), ("volume", 0.8f));
        Inst("volt", 6, "Hard Lead",    ("osc1wave", 0.333f), ("osc2wave", 0.333f), ("osc2detune", 0.58f), ("osc2semi", 0.5417f),
                                      ("fil1freq", 0.66f), ("fil1reso", 0.42f), ("fil1env", 0.66f), ("fil1slope", 1.0f),
                                      ("attack", 0.0f), ("decay", 0.35f), ("sustain", 0.72f), ("release", 0.2f),
                                      ("mono", 1.0f), ("velfilter", 0.5f), ("amp1level", 0.85f), ("volume", 0.78f));
        Section("Keys & Plucks");
        Inst("volt", 6, "Soft Pluck", ("osc1wave", 0.66f), ("osc2detune", 0.54f), ("fil1freq", 0.56f), ("fil1reso", 0.2f), ("fil1env", 0.8f),
                                      ("fattack", 0.0f), ("fdecay", 0.35f), ("fsustain", 0.0f), ("frelease", 0.2f),
                                      ("attack", 0.0f), ("decay", 0.4f), ("sustain", 0.0f), ("release", 0.25f), ("amp1level", 0.85f), ("unison", 0.2f), ("volume", 0.8f));
        // v4: slow LFO 2 → Pan auto-panning warm keys.
        Inst("volt", 6, "Drifting Keys",("osc1wave", 0.0f), ("osc2wave", 0.33f), ("osc2detune", 0.55f), ("fil1freq", 0.56f), ("fil1reso", 0.16f), ("fil1env", 0.5f),
                                      ("lfo2rate", 0.18f), ("lfo2depth", 0.7f), ("mtx3_5", 0.85f), ("fattack", 0.2f), ("fdecay", 0.5f), ("fsustain", 0.4f),
                                      ("attack", 0.1f), ("decay", 0.4f), ("sustain", 0.7f), ("release", 0.45f), ("amp1level", 0.82f), ("unison", 0.35f), ("volume", 0.8f));
        Inst("volt", 6, "Electric Keys",("osc1wave", 0.667f), ("osc2wave", 1.0f), ("osc2detune", 0.53f), ("osc2level", 0.5f),
                                      ("fil1freq", 0.66f), ("fil1reso", 0.12f), ("fil1env", 0.66f),
                                      ("fattack", 0.0f), ("fdecay", 0.45f), ("fsustain", 0.1f), ("frelease", 0.3f),
                                      ("attack", 0.0f), ("decay", 0.62f), ("sustain", 0.28f), ("release", 0.45f),
                                      ("velamp", 0.7f), ("amp1level", 0.85f), ("volume", 0.8f));
        Inst("volt", 6, "Bell Tone",    ("osc1wave", 1.0f), ("osc2wave", 1.0f), ("osc2semi", 0.7917f), ("osc2level", 0.55f), ("osc1octave", 0.667f),
                                      ("fil1freq", 0.90f), ("fil1reso", 0.10f), ("fil1env", 0.5f),
                                      ("attack", 0.0f), ("decay", 0.80f), ("sustain", 0.0f), ("release", 0.72f),
                                      ("velamp", 0.6f), ("amp1level", 0.82f), ("volume", 0.76f));
        Inst("volt", 6, "Clav Stab",    ("osc1wave", 0.333f), ("osc2wave", 0.333f), ("osc2detune", 0.54f), ("osc1phase", 0.25f), ("osc2phase", 0.25f),
                                      ("fil1freq", 0.58f), ("fil1reso", 0.38f), ("fil1env", 0.82f), ("fil1key", 0.5f),
                                      ("fattack", 0.0f), ("fdecay", 0.22f), ("fsustain", 0.0f), ("frelease", 0.14f),
                                      ("attack", 0.0f), ("decay", 0.3f), ("sustain", 0.0f), ("release", 0.18f),
                                      ("velfilter", 0.6f), ("amp1level", 0.88f), ("volume", 0.82f));
        Section("Textures & FX");
        Inst("volt", 6, "Split Filter",("osc1route", 0.0f), ("osc2route", 1.0f), ("osc2detune", 0.6f), ("fil1type", 0.0f), ("fil1freq", 0.45f), ("fil2type", 0.33f), ("fil2freq", 0.5f),
                                      ("amp1level", 0.8f), ("amp1pan", 0.32f), ("amp2level", 0.8f), ("amp2pan", 0.68f), ("unison", 0.3f), ("volume", 0.75f));
        Inst("volt", 6, "Dark Drone",   ("osc1octave", 0.333f), ("osc2octave", 0.333f), ("osc2detune", 0.70f), ("unison", 0.9f),
                                      ("fil1freq", 0.30f), ("fil1reso", 0.24f), ("fil1env", 0.56f), ("fil1slope", 1.0f),
                                      ("fattack", 0.6f), ("fdecay", 0.7f), ("fsustain", 0.7f), ("frelease", 0.8f),
                                      ("attack", 0.68f), ("decay", 0.7f), ("sustain", 1.0f), ("release", 0.85f),
                                      ("lfo1rate", 0.10f), ("lfo1depth", 0.6f), ("mtx2_2", 0.68f), ("amp1level", 0.78f), ("volume", 0.7f));
        Inst("volt", 6, "Sample & Hold",("osc1wave", 0.333f), ("osc2detune", 0.57f),
                                      ("fil1freq", 0.48f), ("fil1reso", 0.44f), ("fil1env", 0.5f),
                                      ("lfo1shape", 1.0f), ("lfo1sync", 0.7143f), ("lfo1depth", 0.9f), ("mtx2_2", 0.88f),
                                      ("attack", 0.0f), ("decay", 0.4f), ("sustain", 0.75f), ("release", 0.3f),
                                      ("mac0val", 0.5f), ("mac0dest", 0.7273f), ("mac0amt", 0.70f), ("amp1level", 0.82f), ("volume", 0.78f));
        Inst("volt", 6, "Noise Sweep",  ("osc1level", 0.0f), ("osc2level", 0.0f), ("noise", 0.95f), ("noisecolor", 0.85f),
                                      ("fil1type", 0.667f), ("fil1freq", 0.35f), ("fil1reso", 0.62f), ("fil1env", 0.95f), ("fil1slope", 1.0f),
                                      ("fattack", 0.55f), ("fdecay", 0.6f), ("fsustain", 0.8f), ("frelease", 0.6f),
                                      ("attack", 0.4f), ("decay", 0.5f), ("sustain", 0.9f), ("release", 0.6f),
                                      ("amp1level", 0.8f), ("volume", 0.7f));
        Inst("volt", 6, "Siren",        ("osc1wave", 0.667f), ("osc2level", 0.0f),
                                      ("fil1freq", 0.70f), ("fil1reso", 0.20f),
                                      ("lfo1shape", 0.333f), ("lfo1rate", 0.18f), ("lfo1depth", 0.8f), ("mtx2_0", 0.62f),
                                      ("attack", 0.05f), ("decay", 0.4f), ("sustain", 0.9f), ("release", 0.25f),
                                      ("mono", 1.0f), ("amp1level", 0.82f), ("volume", 0.76f));
        // Both filters in series — Filter 1 spills into Filter 2, which is what "To F2" is for.
        Inst("volt", 6, "Serial Filters",("osc1route", 0.0f), ("osc2route", 0.0f), ("noiseroute", 0.0f), ("osc2detune", 0.57f),
                                      ("fil1type", 0.0f), ("fil1freq", 0.58f), ("fil1reso", 0.30f), ("fil1env", 0.72f), ("fil1tof2", 1.0f),
                                      ("fil2type", 0.333f), ("fil2freq", 0.26f), ("fil2reso", 0.24f),
                                      ("amp1level", 0.0f), ("amp2level", 0.9f),
                                      ("attack", 0.0f), ("decay", 0.4f), ("sustain", 0.7f), ("release", 0.25f), ("volume", 0.82f));

        // ---- Nota Bass (kind 7) — bass synth. Osc Shape morphs sine 0 → tri .333 → saw .667 →
        //      pulse 1. Bipolar knobs (octave/semi/env/lfo-amt/pitch) are neutral at 0.5; octave
        //      −2 0 / −1 .25 / 0 .5 / +1 .75. Sub wave sine 0 / square .5 / tri 1; sub octave
        //      −1 0 / −2 1. Filter type LP 0 / HP .333 / BP .667 / Notch 1; slope 12 = 0 / 24 = 1.
        //      LFO wave Sin 0 / Tri .25 / Saw .5 / Sqr .75 / S&H 1. Mono: Poly 0 / Mono 1; Legato
        //      1 = a note played over a held one slides in without a new attack.
        Section("Sub");
        Inst("bass", 7, "Sub Rumble",  ("oscshape", 0.0f), ("osclevel", 0.5f), ("subwave", 0.0f), ("sublevel", 0.95f),
                                       ("filfreq", 0.3f), ("filreso", 0.1f), ("filenv", 0.55f), ("fildrive", 0.1f),
                                       ("attack", 0.0f), ("decay", 0.5f), ("sustain", 0.9f), ("release", 0.2f), ("drive", 0.1f), ("volume", 0.9f), ("mono", 1.0f));
        // Sine an octave down with a long pluck and a slide between notes — the 808 shape.
        Inst("bass", 7, "808 Sub",     ("oscshape", 0.0f), ("oscoctave", 0.25f), ("osclevel", 0.95f), ("sublevel", 0.0f),
                                       ("filfreq", 0.8f), ("filenv", 0.5f), ("filkey", 0.0f), ("fildrive", 0.15f),
                                       ("attack", 0.0f), ("decay", 0.78f), ("sustain", 0.0f), ("release", 0.35f),
                                       ("glide", 0.25f), ("drive", 0.35f), ("volume", 0.85f));
        Inst("bass", 7, "Dub Sub",     ("oscshape", 0.2f), ("osclevel", 0.7f), ("sublevel", 0.8f),
                                       ("filslope", 0.0f), ("filfreq", 0.25f), ("filreso", 0.15f), ("filenv", 0.55f), ("fillfo", 0.56f), ("lforate", 0.3f),
                                       ("decay", 0.5f), ("sustain", 0.9f), ("release", 0.3f), ("glide", 0.12f), ("volume", 0.88f));
        Inst("bass", 7, "Techno Rumble", ("oscshape", 0.667f), ("subwave", 0.5f), ("sublevel", 0.7f),
                                       ("filfreq", 0.22f), ("filreso", 0.35f), ("fildrive", 0.75f), ("filenv", 0.8f), ("fdecay", 0.25f), ("fsustain", 0.0f),
                                       ("decay", 0.4f), ("sustain", 0.2f), ("release", 0.15f), ("drive", 0.45f), ("glide", 0.0f), ("volume", 0.76f));
        Inst("bass", 7, "Soft Round",  ("oscshape", 0.333f), ("osclevel", 0.8f), ("sublevel", 0.6f),
                                       ("filslope", 0.0f), ("filfreq", 0.3f), ("filreso", 0.1f), ("filenv", 0.58f),
                                       ("attack", 0.35f), ("decay", 0.5f), ("sustain", 0.9f), ("release", 0.4f),
                                       ("glide", 0.35f), ("legato", 1.0f), ("velamp", 0.2f), ("drive", 0.05f), ("volume", 0.88f));
        Section("Analog");
        Inst("bass", 7, "Pluck Bass",  ("oscshape", 0.6f), ("osclevel", 0.85f), ("sublevel", 0.55f),
                                       ("filfreq", 0.5f), ("filreso", 0.3f), ("filenv", 0.8f), ("fattack", 0.0f), ("fdecay", 0.3f), ("fsustain", 0.0f), ("frelease", 0.2f),
                                       ("attack", 0.0f), ("decay", 0.35f), ("sustain", 0.0f), ("release", 0.18f), ("drive", 0.2f), ("volume", 0.82f), ("mono", 1.0f));
        Inst("bass", 7, "Classic Mono", ("oscshape", 0.667f), ("subwave", 0.5f), ("sublevel", 0.6f),
                                       ("filfreq", 0.33f), ("filreso", 0.3f), ("filenv", 0.75f), ("fdecay", 0.4f), ("fsustain", 0.2f),
                                       ("decay", 0.45f), ("sustain", 0.8f), ("glide", 0.1f), ("volume", 0.82f));
        Inst("bass", 7, "Pulse Bass",  ("oscshape", 1.0f), ("oscpw", 0.3f), ("osclevel", 0.8f), ("sublevel", 0.55f),
                                       ("filfreq", 0.42f), ("filreso", 0.2f), ("filenv", 0.65f), ("fdecay", 0.3f), ("fsustain", 0.2f),
                                       ("sustain", 0.75f), ("volume", 0.8f));
        Inst("bass", 7, "Rubber Bass", ("oscshape", 0.333f), ("osclevel", 0.9f), ("sublevel", 0.5f),
                                       ("filfreq", 0.28f), ("filreso", 0.55f), ("filenv", 0.78f), ("fdecay", 0.38f), ("fsustain", 0.1f),
                                       ("decay", 0.5f), ("sustain", 0.5f), ("glide", 0.3f), ("legato", 1.0f), ("volume", 0.84f));
        Inst("bass", 7, "Stab Bass",   ("mono", 0.0f), ("oscshape", 0.667f), ("unison", 0.35f), ("sublevel", 0.35f),
                                       ("filfreq", 0.38f), ("filreso", 0.3f), ("filenv", 0.8f), ("fdecay", 0.25f), ("fsustain", 0.0f),
                                       ("decay", 0.35f), ("sustain", 0.0f), ("release", 0.2f), ("glide", 0.0f), ("volume", 0.72f));
        Inst("bass", 7, "Octave Bass", ("oscshape", 0.667f), ("oscoctave", 0.75f), ("osclevel", 0.55f),
                                       ("subwave", 0.0f), ("suboctave", 1.0f), ("sublevel", 0.9f),
                                       ("filfreq", 0.4f), ("filreso", 0.2f), ("filenv", 0.65f), ("volume", 0.82f));
        Inst("bass", 7, "Drift Bass",  ("oscshape", 0.667f), ("unison", 0.45f), ("sublevel", 0.55f),
                                       ("filfreq", 0.38f), ("filreso", 0.25f), ("filenv", 0.66f),
                                       ("lfopitch", 0.515f), ("lforate", 0.3f), ("fillfo", 0.55f), ("glide", 0.15f), ("volume", 0.82f));
        Section("Acid");
        Inst("bass", 7, "Acid 303",    ("oscshape", 0.66f), ("osclevel", 0.9f), ("sublevel", 0.2f),
                                       ("filslope", 1.0f), ("filfreq", 0.32f), ("filreso", 0.75f), ("fildrive", 0.4f), ("filenv", 0.86f), ("filkey", 0.4f),
                                       ("fdecay", 0.25f), ("fsustain", 0.1f), ("attack", 0.0f), ("decay", 0.35f), ("sustain", 0.6f), ("release", 0.12f),
                                       ("glide", 0.2f), ("legato", 1.0f), ("drive", 0.4f), ("volume", 0.82f), ("mono", 1.0f));
        // A square 303 line: notes that overlap slide into each other without a new attack.
        Inst("bass", 7, "Acid Slide",  ("oscshape", 1.0f), ("oscpw", 0.5f), ("osclevel", 0.9f), ("sublevel", 0.0f),
                                       ("filfreq", 0.28f), ("filreso", 0.85f), ("fildrive", 0.5f), ("filenv", 0.9f), ("filkey", 0.3f),
                                       ("fdecay", 0.3f), ("fsustain", 0.0f), ("decay", 0.4f), ("sustain", 0.55f), ("release", 0.1f),
                                       ("glide", 0.35f), ("legato", 1.0f), ("drive", 0.45f), ("velfilter", 0.6f), ("volume", 0.78f));
        Section("Growl & Wobble");
        Inst("bass", 7, "Reese Bass",  ("oscshape", 0.7f), ("osclevel", 0.9f), ("sublevel", 0.4f),
                                       ("filslope", 1.0f), ("filfreq", 0.45f), ("filreso", 0.4f), ("fildrive", 0.3f), ("fillfo", 0.62f), ("lforate", 0.3f),
                                       ("unison", 0.7f), ("drive", 0.3f), ("volume", 0.82f), ("mono", 0.0f));
        Inst("bass", 7, "Growl Bass",  ("oscshape", 0.88f), ("oscpw", 0.35f), ("osclevel", 0.85f), ("sublevel", 0.5f),
                                       ("filfreq", 0.4f), ("filreso", 0.5f), ("fildrive", 0.5f), ("fillfo", 0.72f), ("lforate", 0.45f), ("lfowave", 0.25f),
                                       ("drive", 0.55f), ("volume", 0.8f), ("mono", 1.0f));
        Inst("bass", 7, "Wobble Bass", ("oscshape", 0.7f), ("osclevel", 0.85f), ("sublevel", 0.4f),
                                       ("filslope", 1.0f), ("filfreq", 0.35f), ("filreso", 0.55f), ("fillfo", 0.85f), ("lforate", 0.6f), ("lfowave", 0.0f),
                                       ("drive", 0.35f), ("volume", 0.8f), ("mono", 1.0f));
        Inst("bass", 7, "Hoover Bass", ("oscshape", 0.667f), ("osclevel", 0.9f), ("sublevel", 0.3f),
                                       ("filfreq", 0.6f), ("filreso", 0.15f), ("filenv", 0.55f),
                                       ("unison", 1.0f), ("lfopitch", 0.53f), ("lforate", 0.55f),
                                       ("glide", 0.45f), ("legato", 1.0f), ("drive", 0.35f), ("volume", 0.72f));
        Inst("bass", 7, "Fuzz Bass",   ("oscshape", 1.0f), ("oscpw", 0.45f), ("subwave", 0.5f), ("sublevel", 0.5f),
                                       ("filfreq", 0.5f), ("filreso", 0.2f), ("fildrive", 0.8f), ("filenv", 0.6f),
                                       ("drive", 0.8f), ("volume", 0.66f));
        Inst("bass", 7, "Vowel Bass",  ("oscshape", 0.667f), ("sublevel", 0.55f),
                                       ("filtype", 0.667f), ("filslope", 0.0f), ("filfreq", 0.45f), ("filreso", 0.6f), ("filenv", 0.5f),
                                       ("fillfo", 0.75f), ("lforate", 0.42f), ("lfowave", 0.25f), ("drive", 0.3f), ("volume", 0.86f));
        // The wobble is on the mod wheel — ride it.
        Inst("bass", 7, "Wheel Wobble", ("oscshape", 0.7f), ("sublevel", 0.5f),
                                       ("filfreq", 0.3f), ("filreso", 0.5f), ("fildrive", 0.35f), ("filenv", 0.55f), ("fillfo", 0.5f),
                                       ("lforate", 0.6f), ("lfowave", 0.25f), ("modwheel", 0.6f), ("drive", 0.3f), ("volume", 0.8f));
        Inst("bass", 7, "S&H Bass",    ("oscshape", 0.8f), ("sublevel", 0.45f),
                                       ("filfreq", 0.38f), ("filreso", 0.55f), ("fildrive", 0.4f), ("filenv", 0.55f),
                                       ("fillfo", 0.8f), ("lforate", 0.62f), ("lfowave", 1.0f), ("drive", 0.3f), ("volume", 0.8f));
        Section("Electric");
        Inst("bass", 7, "Finger Bass", ("oscshape", 0.4f), ("osclevel", 0.85f), ("sublevel", 0.5f),
                                       ("filslope", 0.0f), ("filfreq", 0.3f), ("filreso", 0.1f), ("filenv", 0.66f), ("fdecay", 0.3f), ("fsustain", 0.25f),
                                       ("attack", 0.08f), ("decay", 0.5f), ("sustain", 0.35f), ("release", 0.2f),
                                       ("velamp", 0.6f), ("velfilter", 0.5f), ("glide", 0.0f), ("volume", 0.86f));
        Inst("bass", 7, "Picked Bass", ("oscshape", 0.667f), ("sublevel", 0.45f),
                                       ("filfreq", 0.36f), ("filreso", 0.25f), ("filenv", 0.82f), ("fdecay", 0.22f), ("fsustain", 0.05f),
                                       ("decay", 0.45f), ("sustain", 0.3f), ("release", 0.15f), ("velfilter", 0.6f), ("glide", 0.0f), ("volume", 0.82f));
        Inst("bass", 7, "Funk Slap",   ("oscshape", 0.85f), ("oscpw", 0.4f), ("sublevel", 0.35f),
                                       ("filfreq", 0.45f), ("filreso", 0.6f), ("filenv", 0.85f), ("fdecay", 0.15f), ("fsustain", 0.0f),
                                       ("decay", 0.35f), ("sustain", 0.35f), ("release", 0.12f),
                                       ("velamp", 0.7f), ("velfilter", 0.8f), ("glide", 0.0f), ("volume", 0.8f));

        // ---- Nota Synth and Nota Bass live on in Volt (specs/026): every patch above, converted
        //      by VoltPort, filed into Volt's folders. The originals stay for the in-card picker of
        //      tracks saved with those instruments.
        PortToVolt();

        // ---- Nota Pendulum (kind 8) — generative keys, 28 patches. Balls 0 2 … 1 6 (quarter
        //      steps); Sync Free 0 / Sync 1; Division 0 1/1 · .25 1/2 · .5 1/4 · .75 1/8 · 1 1/16;
        //      Rate 0.5 = stop, <0.5 reverse; Motion 0 Linear/.33 Pendulum/.67 Ease/1 Bounce;
        //      Quantize 0 Off/.5 1/16/1 1/8; Chord Sort Up 0 / Down 1; Wave 0 Keys/.25 Glass/
        //      .5 Saw/.75 Sqr/1 Bell; Scale Mode 0 Off/.2 Major/.4 Minor/.6 Dorian/.8 Mixolydian/
        //      1 Minor penta, Root = semitone/11.
        Section("Pads");
        Inst("pendulum", 8, "Slow Bloom",    ("balls", 0.2f), ("rate", 0.62f), ("sync", 0f), ("freerate", 0.7f), ("motion", 0.67f), ("quantize", 0f), ("spread", 0.4f), ("notelen", 0.7f), ("tone", 0.35f), ("attack", 0.3f), ("decay", 0.6f), ("release", 0.7f), ("detune", 0.45f), ("volume", 0.78f), ("wave", 0.5f), ("bright", 0.3f), ("panspread", 0.55f), ("humanize", 0.35f));
        Inst("pendulum", 8, "Reverse Drift", ("balls", 0.6f), ("rate", 0.28f), ("sync", 1f), ("division", 0.25f), ("motion", 0.67f), ("quantize", 0.5f), ("spread", 0.6f), ("notelen", 0.45f), ("tone", 0.4f), ("attack", 0.18f), ("decay", 0.5f), ("release", 0.5f), ("detune", 0.35f), ("volume", 0.8f), ("wave", 1f), ("bright", 0.6f), ("fm", 0.4f), ("humanize", 0.3f));
        Inst("pendulum", 8, "Dorian Drift",      ("balls", 0.5f), ("rate", 0.6f), ("sync", 0f), ("freerate", 0.6f), ("motion", 0.33f), ("quantize", 0f), ("spread", 0.5f), ("notelen", 0.6f), ("tone", 0.4f), ("attack", 0.25f), ("decay", 0.6f), ("release", 0.8f), ("detune", 0.4f), ("bright", 0.35f), ("panspread", 0.5f), ("humanize", 0.3f), ("scalemode", 0.6f), ("root", 2f / 11f), ("volume", 0.8f));
        Inst("pendulum", 8, "Hold Pad",          ("balls", 0.5f), ("rate", 0.58f), ("sync", 0f), ("freerate", 0.8f), ("motion", 0.67f), ("quantize", 0f), ("spread", 0.3f), ("notelen", 1f), ("tone", 0.38f), ("attack", 0.6f), ("decay", 0.8f), ("release", 0.85f), ("detune", 0.5f), ("bright", 0.25f), ("panspread", 0.6f), ("humanize", 0.15f), ("hold", 1f), ("volume", 0.74f));
        Inst("pendulum", 8, "Rewind",            ("balls", 0.5f), ("rate", 0.2f), ("sync", 1f), ("division", 0.5f), ("motion", 0.33f), ("quantize", 0.5f), ("spread", 0.3f), ("notelen", 0.3f), ("tone", 0.5f), ("attack", 0.05f), ("decay", 0.4f), ("release", 0.45f), ("detune", 0.25f), ("wave", 0.25f), ("bright", 0.55f), ("panspread", 0.45f), ("humanize", 0.15f), ("volume", 0.78f));
        Inst("pendulum", 8, "Slow Swing",        ("balls", 0.25f), ("rate", 0.56f), ("sync", 0f), ("freerate", 0.9f), ("motion", 0.33f), ("quantize", 0f), ("spread", 0.2f), ("notelen", 0.8f), ("tone", 0.35f), ("attack", 0.35f), ("decay", 0.7f), ("release", 0.8f), ("detune", 0.4f), ("bright", 0.3f), ("panspread", 0.5f), ("humanize", 0.25f), ("volume", 0.82f));
        Section("Keys & Plucks");
        Inst("pendulum", 8, "Warm Cascade",  ("balls", 0.4f), ("rate", 0.72f), ("sync", 1f), ("division", 0.25f), ("motion", 0.33f), ("quantize", 0.5f), ("spread", 0.25f), ("notelen", 0.4f), ("tone", 0.42f), ("attack", 0.14f), ("decay", 0.45f), ("release", 0.45f), ("detune", 0.3f), ("volume", 0.8f), ("panspread", 0.4f), ("humanize", 0.2f));
        Inst("pendulum", 8, "Down Runs",     ("balls", 0.4f), ("rate", 0.75f), ("sync", 1f), ("division", 0.25f), ("motion", 0f), ("quantize", 1f), ("chordsort", 1f), ("spread", 0.2f), ("notelen", 0.4f), ("tone", 0.48f), ("attack", 0.1f), ("decay", 0.4f), ("release", 0.4f), ("detune", 0.3f), ("volume", 0.8f), ("panspread", 0.3f));
        Inst("pendulum", 8, "Linear Ladder",     ("balls", 0.5f), ("rate", 0.76f), ("sync", 1f), ("division", 0.25f), ("motion", 0f), ("quantize", 0.5f), ("spread", 0f), ("notelen", 0.3f), ("tone", 0.5f), ("attack", 0.03f), ("decay", 0.35f), ("release", 0.35f), ("detune", 0.2f), ("panspread", 0.3f), ("humanize", 0f), ("volume", 0.8f));
        Inst("pendulum", 8, "Lullaby",           ("balls", 0.25f), ("rate", 0.6f), ("sync", 1f), ("division", 0.25f), ("motion", 0.33f), ("quantize", 0.5f), ("spread", 0.1f), ("notelen", 0.55f), ("tone", 0.3f), ("attack", 0.3f), ("decay", 0.6f), ("release", 0.75f), ("detune", 0.35f), ("bright", 0.2f), ("panspread", 0.3f), ("humanize", 0.15f), ("scalemode", 0.2f), ("volume", 0.82f));
        Inst("pendulum", 8, "Minor Cascade",     ("balls", 0.75f), ("rate", 0.74f), ("sync", 1f), ("division", 0.5f), ("motion", 0.67f), ("quantize", 0.5f), ("spread", 0.3f), ("notelen", 0.35f), ("tone", 0.45f), ("attack", 0.06f), ("decay", 0.45f), ("release", 0.55f), ("detune", 0.3f), ("bright", 0.45f), ("panspread", 0.5f), ("humanize", 0.2f), ("scalemode", 0.4f), ("volume", 0.78f));
        Inst("pendulum", 8, "Deep Keys",         ("balls", 0.5f), ("rate", 0.66f), ("sync", 1f), ("division", 0.25f), ("motion", 0.33f), ("quantize", 0.5f), ("spread", 0.2f), ("notelen", 0.5f), ("tone", 0.22f), ("attack", 0.12f), ("decay", 0.55f), ("release", 0.6f), ("detune", 0.45f), ("bright", 0.15f), ("panspread", 0.3f), ("humanize", 0.15f), ("volume", 0.85f));
        Inst("pendulum", 8, "Restart Motif",     ("balls", 0.25f), ("rate", 0.75f), ("sync", 1f), ("division", 0.25f), ("motion", 0.33f), ("quantize", 0.5f), ("spread", 0.25f), ("firstnote", 1f), ("notelen", 0.35f), ("tone", 0.5f), ("attack", 0.04f), ("decay", 0.4f), ("release", 0.45f), ("detune", 0.3f), ("panspread", 0.35f), ("humanize", 0.1f), ("volume", 0.8f));
        Section("Bells & Mallets");
        Inst("pendulum", 8, "Fast Sparkle",  ("balls", 1.0f), ("rate", 0.85f), ("sync", 1f), ("division", 0.5f), ("motion", 0.33f), ("quantize", 0.5f), ("spread", 0.3f), ("notelen", 0.25f), ("tone", 0.6f), ("attack", 0.05f), ("decay", 0.3f), ("release", 0.3f), ("detune", 0.25f), ("volume", 0.8f), ("wave", 0.25f), ("bright", 0.7f), ("panspread", 0.5f));
        Inst("pendulum", 8, "Glass Bounce",  ("balls", 0.8f), ("rate", 0.8f), ("sync", 1f), ("division", 0.5f), ("motion", 1f), ("quantize", 0.5f), ("spread", 0.35f), ("notelen", 0.2f), ("tone", 0.7f), ("attack", 0.02f), ("decay", 0.35f), ("release", 0.35f), ("detune", 0.2f), ("volume", 0.8f), ("wave", 0.25f), ("bright", 0.8f), ("fm", 0.15f), ("panspread", 0.6f), ("humanize", 0.25f));
        Inst("pendulum", 8, "Music Box",         ("balls", 0.4f), ("rate", 0.7f), ("sync", 1f), ("division", 0.5f), ("motion", 0.33f), ("quantize", 0.5f), ("spread", 0.15f), ("notelen", 0.2f), ("tone", 0.75f), ("attack", 0.02f), ("decay", 0.3f), ("release", 0.5f), ("detune", 0.12f), ("wave", 0.25f), ("bright", 0.75f), ("fm", 0.1f), ("panspread", 0.5f), ("humanize", 0.1f), ("volume", 0.78f));
        Inst("pendulum", 8, "Bell Garden",       ("balls", 0.75f), ("rate", 0.66f), ("sync", 1f), ("division", 0.25f), ("motion", 0.67f), ("quantize", 0.5f), ("spread", 0.35f), ("notelen", 0.35f), ("tone", 0.6f), ("attack", 0.05f), ("decay", 0.55f), ("release", 0.7f), ("detune", 0.2f), ("wave", 1f), ("bright", 0.55f), ("fm", 0.2f), ("panspread", 0.65f), ("humanize", 0.2f), ("scalemode", 0.2f), ("volume", 0.76f));
        Inst("pendulum", 8, "Pentatonic Rain",   ("balls", 1f), ("rate", 0.78f), ("sync", 1f), ("division", 0.5f), ("motion", 0.33f), ("quantize", 0.5f), ("spread", 0.45f), ("notelen", 0.25f), ("tone", 0.55f), ("attack", 0.03f), ("decay", 0.35f), ("release", 0.45f), ("detune", 0.25f), ("wave", 0.25f), ("bright", 0.6f), ("panspread", 0.8f), ("humanize", 0.3f), ("scalemode", 1f), ("root", 9f / 11f), ("volume", 0.76f));
        Inst("pendulum", 8, "FM Glints",         ("balls", 0.75f), ("rate", 0.82f), ("sync", 1f), ("division", 0.5f), ("motion", 0.33f), ("quantize", 0.5f), ("spread", 0.25f), ("notelen", 0.15f), ("tone", 0.7f), ("attack", 0.01f), ("decay", 0.25f), ("release", 0.35f), ("detune", 0.15f), ("bright", 0.6f), ("fm", 0.55f), ("panspread", 0.55f), ("humanize", 0.15f), ("volume", 0.76f));
        Inst("pendulum", 8, "Free Chimes",       ("balls", 0.75f), ("rate", 0.7f), ("sync", 0f), ("freerate", 0.35f), ("motion", 0.67f), ("quantize", 0f), ("spread", 0.6f), ("notelen", 0.3f), ("tone", 0.7f), ("attack", 0.01f), ("decay", 0.6f), ("release", 0.9f), ("detune", 0.1f), ("wave", 1f), ("bright", 0.7f), ("fm", 0.15f), ("panspread", 0.85f), ("humanize", 0.35f), ("volume", 0.72f));
        Inst("pendulum", 8, "Mixolydian Sun",    ("balls", 0.75f), ("rate", 0.7f), ("sync", 1f), ("division", 0.5f), ("motion", 0.33f), ("quantize", 0.5f), ("spread", 0.4f), ("notelen", 0.3f), ("tone", 0.65f), ("attack", 0.03f), ("decay", 0.35f), ("release", 0.45f), ("detune", 0.2f), ("wave", 0.25f), ("bright", 0.65f), ("panspread", 0.6f), ("humanize", 0.2f), ("scalemode", 0.8f), ("root", 7f / 11f), ("volume", 0.76f));
        Inst("pendulum", 8, "Wide Shimmer",      ("balls", 1f), ("rate", 0.72f), ("sync", 1f), ("division", 0.5f), ("motion", 0.67f), ("quantize", 0.5f), ("spread", 0.5f), ("notelen", 0.2f), ("tone", 0.8f), ("attack", 0.02f), ("decay", 0.3f), ("release", 0.6f), ("detune", 0.6f), ("wave", 0.25f), ("bright", 0.85f), ("fm", 0.2f), ("panspread", 1f), ("humanize", 0.3f), ("volume", 0.72f));
        Section("Sequences");
        Inst("pendulum", 8, "Saw Arp",           ("balls", 0.25f), ("rate", 0.8f), ("sync", 1f), ("division", 0.75f), ("motion", 0f), ("quantize", 0.5f), ("spread", 0f), ("notelen", 0.2f), ("tone", 0.55f), ("attack", 0.01f), ("decay", 0.3f), ("release", 0.25f), ("detune", 0.35f), ("wave", 0.5f), ("bright", 0.5f), ("panspread", 0.2f), ("humanize", 0f), ("volume", 0.7f));
        Inst("pendulum", 8, "Square Steps",      ("balls", 0.25f), ("rate", 0.75f), ("sync", 1f), ("division", 0.5f), ("motion", 0f), ("quantize", 1f), ("spread", 0.1f), ("notelen", 0.25f), ("tone", 0.5f), ("attack", 0.02f), ("decay", 0.3f), ("release", 0.3f), ("detune", 0.25f), ("wave", 0.75f), ("bright", 0.45f), ("panspread", 0.3f), ("humanize", 0.05f), ("volume", 0.72f));
        Inst("pendulum", 8, "Two Clocks",        ("balls", 0f), ("rate", 0.7f), ("sync", 1f), ("division", 0.25f), ("motion", 0.33f), ("quantize", 0.5f), ("spread", 1f), ("notelen", 0.35f), ("tone", 0.45f), ("attack", 0.08f), ("decay", 0.45f), ("release", 0.5f), ("detune", 0.3f), ("panspread", 0.9f), ("humanize", 0.1f), ("volume", 0.82f));
        Inst("pendulum", 8, "Six Pendulums",     ("balls", 1f), ("rate", 0.64f), ("sync", 1f), ("division", 0f), ("motion", 0.33f), ("quantize", 0.5f), ("spread", 0.55f), ("notelen", 0.4f), ("tone", 0.45f), ("attack", 0.1f), ("decay", 0.5f), ("release", 0.55f), ("detune", 0.3f), ("panspread", 0.7f), ("humanize", 0.2f), ("volume", 0.74f));
        Inst("pendulum", 8, "Rubber Bounce",     ("balls", 0.5f), ("rate", 0.74f), ("sync", 1f), ("division", 0.25f), ("motion", 1f), ("quantize", 0f), ("spread", 0.2f), ("notelen", 0.25f), ("tone", 0.45f), ("attack", 0.02f), ("decay", 0.4f), ("release", 0.35f), ("detune", 0.25f), ("wave", 0.75f), ("bright", 0.35f), ("fm", 0.1f), ("panspread", 0.4f), ("humanize", 0.25f), ("volume", 0.76f));
        Inst("pendulum", 8, "Eighth Machine",    ("balls", 0.5f), ("rate", 0.85f), ("sync", 1f), ("division", 0.75f), ("motion", 0f), ("quantize", 0.5f), ("spread", 0f), ("notelen", 0.12f), ("tone", 0.6f), ("attack", 0.005f), ("decay", 0.2f), ("release", 0.15f), ("detune", 0.2f), ("wave", 0.5f), ("bright", 0.6f), ("panspread", 0.25f), ("humanize", 0f), ("volume", 0.7f));

        // ---- Nota Operator (kind 9) — 4-op FM, 25 patches across keys, bells, basses,
        //      leads, pads and percussion. Coarse = ratio index / 15 (0 ×0.5 · .0667 ×1 ·
        //      .1333 ×2 · .2 ×3 · .2667 ×4 · .3333 ×5 · .4 ×6 · .4667 ×7 · .5333 ×8 ·
        //      .9333 ×14); Fine is neutral at 0.5. Algo 0..1 = the 11 topologies
        //      (index = round(v*10)); Wave 0 Sine / .33 Tri / .67 Saw / 1 Sqr. A modulator's
        //      Level is its FM index, a carrier's is its amplitude.
        Section("Pads");
        Inst("operator", 9, "Glass Pad",    ("algo", 1f),    ("acoarse", 0.2f), ("alevel", 0.4f), ("bcoarse", 0.133f), ("blevel", 0.4f),
                                             ("ccoarse", 0.0667f), ("clevel", 0.6f), ("dcoarse", 0.0667f), ("dlevel", 0.7f),
                                             ("aatk", 0.4f), ("batk", 0.4f), ("catk", 0.35f), ("datk", 0.4f), ("dsus", 0.8f), ("drel", 0.6f),
                                             ("filfreq", 0.75f), ("volume", 0.75f));
        Inst("operator", 9, "Air Pad",      ("algo", 0.9f),  ("acoarse", 0.4667f), ("alevel", 0.18f), ("aatk", 0.5f), ("adec", 0.6f), ("asus", 0.5f), ("arel", 0.7f),
                                             ("bcoarse", 0.0667f), ("blevel", 0.5f), ("batk", 0.55f), ("bsus", 0.85f), ("brel", 0.75f),
                                             ("ccoarse", 0.1333f), ("clevel", 0.4f), ("catk", 0.5f), ("csus", 0.8f), ("crel", 0.72f),
                                             ("dcoarse", 0.0667f), ("dlevel", 0.7f), ("datk", 0.6f), ("dsus", 0.9f), ("drel", 0.8f),
                                             ("filfreq", 0.8f), ("filkeytrk", 0.5f), ("volume", 0.72f));
        Inst("operator", 9, "Choir Pad",    ("algo", 0.6f),  ("acoarse", 0.0667f), ("alevel", 0.2f), ("aatk", 0.45f), ("asus", 0.6f), ("arel", 0.6f),
                                             ("bcoarse", 0.0667f), ("bfine", 0.56f), ("blevel", 0.5f), ("batk", 0.5f), ("bsus", 0.85f), ("brel", 0.7f),
                                             ("ccoarse", 0.1333f), ("clevel", 0.35f), ("catk", 0.5f), ("csus", 0.8f), ("crel", 0.7f),
                                             ("dcoarse", 0.0667f), ("dfine", 0.45f), ("dlevel", 0.8f), ("datk", 0.5f), ("dsus", 0.9f), ("drel", 0.75f),
                                             ("filfreq", 0.7f), ("volume", 0.74f));
        Inst("operator", 9, "Warm Strings", ("algo", 0.5f),  ("acoarse", 0.0667f), ("alevel", 0.3f), ("aatk", 0.35f), ("asus", 0.6f), ("arel", 0.6f),
                                             ("bcoarse", 0.0667f), ("bfine", 0.54f), ("blevel", 0.7f), ("batk", 0.4f), ("bsus", 0.9f), ("brel", 0.7f),
                                             ("ccoarse", 0.0667f), ("clevel", 0.28f), ("catk", 0.35f), ("csus", 0.6f), ("crel", 0.6f),
                                             ("dcoarse", 0.0667f), ("dfine", 0.46f), ("dlevel", 0.7f), ("datk", 0.42f), ("dsus", 0.9f), ("drel", 0.72f),
                                             ("filfreq", 0.66f), ("volume", 0.72f));
        Section("Bass");
        Inst("operator", 9, "FM Bass",      ("algo", 0f),    ("ccoarse", 0.0667f), ("clevel", 0.6f), ("cdec", 0.3f), ("csus", 0.2f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("ddec", 0.4f), ("dsus", 0.7f), ("drel", 0.2f),
                                             ("mono", 1f), ("glide", 0.35f), ("filfreq", 0.5f), ("filreso", 0.2f), ("volume", 0.85f));
        Inst("operator", 9, "Slap Bass",    ("algo", 0.2f),  ("bcoarse", 0.0667f), ("blevel", 0.55f), ("bdec", 0.3f), ("bsus", 0.15f),
                                             ("ccoarse", 0.4667f), ("clevel", 0.2f), ("cdec", 0.1f), ("csus", 0f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("ddec", 0.4f), ("dsus", 0.4f), ("drel", 0.2f),
                                             ("mono", 1f), ("veltofm", 0.8f), ("filfreq", 0.6f), ("filreso", 0.2f), ("volume", 0.85f));
        Inst("operator", 9, "Sub Sine",     ("algo", 1f),    ("alevel", 0f), ("blevel", 0f), ("clevel", 0f),
                                             ("dcoarse", 0f), ("dlevel", 1f), ("ddec", 0.5f), ("dsus", 0.85f), ("drel", 0.25f),
                                             ("mono", 1f), ("glide", 0.2f), ("filfreq", 0.4f), ("volume", 0.88f));
        Inst("operator", 9, "Growl Bass",   ("algo", 0.4f),  ("acoarse", 0.0667f), ("alevel", 0.35f), ("adec", 0.4f), ("asus", 0.3f),
                                             ("bcoarse", 0.1333f), ("blevel", 0.3f), ("bdec", 0.35f), ("bsus", 0.2f),
                                             ("ccoarse", 0.2f), ("clevel", 0.25f), ("cdec", 0.3f), ("csus", 0.15f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("ddec", 0.45f), ("dsus", 0.6f), ("drel", 0.25f),
                                             ("feedback", 0.3f), ("mono", 1f), ("filfreq", 0.5f), ("filreso", 0.3f), ("volume", 0.84f));
        Section("Leads");
        Inst("operator", 9, "Bright Lead",  ("algo", 0.3f),  ("bcoarse", 0.133f), ("blevel", 0.5f), ("ccoarse", 0.0667f), ("clevel", 0.55f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("dsus", 0.8f), ("drel", 0.25f),
                                             ("veltofm", 0.8f), ("feedback", 0.35f), ("filfreq", 0.9f), ("volume", 0.78f));
        Inst("operator", 9, "Reed Lead",    ("algo", 0f),    ("ccoarse", 0.0667f), ("clevel", 0.5f), ("catk", 0.12f), ("cdec", 0.4f), ("csus", 0.5f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("datk", 0.06f), ("dsus", 0.85f), ("drel", 0.25f),
                                             ("mono", 1f), ("glide", 0.12f), ("veltofm", 0.5f), ("bendrange", 0.0909f),
                                             ("filfreq", 0.78f), ("volume", 0.8f));
        Inst("operator", 9, "Metal Lead",   ("algo", 0.4f),  ("acoarse", 0.5333f), ("alevel", 0.22f), ("adec", 0.5f), ("asus", 0.6f),
                                             ("bcoarse", 0.2f), ("blevel", 0.3f), ("bdec", 0.45f), ("bsus", 0.5f),
                                             ("ccoarse", 0.1333f), ("clevel", 0.35f), ("cdec", 0.45f), ("csus", 0.6f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("dsus", 0.8f), ("drel", 0.25f),
                                             ("feedback", 0.4f), ("mono", 1f), ("bendrange", 0.3636f), ("filfreq", 0.85f), ("volume", 0.76f));
        Inst("operator", 9, "Whistle",      ("algo", 1f),    ("alevel", 0f), ("blevel", 0f), ("clevel", 0f),
                                             ("dcoarse", 0.1333f), ("dlevel", 1f), ("datk", 0.25f), ("ddec", 0.5f), ("dsus", 0.9f), ("drel", 0.3f),
                                             ("mono", 1f), ("glide", 0.15f), ("filfreq", 0.95f), ("volume", 0.74f));
        Section("Keys & Plucks");
        Inst("operator", 9, "E-Piano",      ("algo", 0f),    ("ccoarse", 0.0667f), ("clevel", 0.4f), ("cdec", 0.5f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("ddec", 0.55f), ("dsus", 0.55f), ("drel", 0.35f),
                                             ("filfreq", 0.85f), ("keylevel", 0.25f), ("volume", 0.8f));
        Inst("operator", 9, "Tine Keys",    ("algo", 0.2f),  ("bcoarse", 0.0667f), ("blevel", 0.5f), ("bdec", 0.45f), ("bsus", 0.1f),
                                             ("ccoarse", 0.9333f), ("clevel", 0.12f), ("cdec", 0.12f), ("csus", 0f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("ddec", 0.6f), ("dsus", 0.35f), ("drel", 0.4f),
                                             ("veltofm", 0.6f), ("keylevel", 0.3f), ("filfreq", 0.88f), ("volume", 0.8f));
        Inst("operator", 9, "Wurly",        ("algo", 0f),    ("ccoarse", 0.2f), ("clevel", 0.5f), ("cdec", 0.28f), ("csus", 0.05f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("ddec", 0.55f), ("dsus", 0.3f), ("drel", 0.3f),
                                             ("feedback", 0.12f), ("veltofm", 0.7f), ("filfreq", 0.72f), ("volume", 0.82f));
        Inst("operator", 9, "Clav",         ("algo", 0f),    ("ccoarse", 0.133f), ("clevel", 0.65f), ("cdec", 0.35f), ("csus", 0.1f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("ddec", 0.3f), ("dsus", 0.2f), ("drel", 0.2f),
                                             ("feedback", 0.15f), ("filfreq", 0.8f), ("filkeytrk", 0.5f), ("volume", 0.82f));
        Inst("operator", 9, "Harpsichord",  ("algo", 0f),    ("ccoarse", 0.1333f), ("clevel", 0.55f), ("cdec", 0.25f), ("csus", 0.05f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("ddec", 0.35f), ("dsus", 0f), ("drel", 0.18f),
                                             ("feedback", 0.1f), ("veltolevel", 0.3f), ("filfreq", 0.9f), ("volume", 0.8f));
        Inst("operator", 9, "Drawbar Organ",("algo", 1f),    ("acoarse", 0.0667f), ("alevel", 0.5f), ("aatk", 0f), ("adec", 0f), ("asus", 1f), ("arel", 0.12f),
                                             ("bcoarse", 0.1333f), ("blevel", 0.35f), ("batk", 0f), ("bdec", 0f), ("bsus", 1f), ("brel", 0.12f),
                                             ("ccoarse", 0.2f), ("clevel", 0.22f), ("catk", 0f), ("cdec", 0f), ("csus", 1f), ("crel", 0.12f),
                                             ("dcoarse", 0.2667f), ("dlevel", 0.6f), ("datk", 0f), ("ddec", 0f), ("dsus", 1f), ("drel", 0.12f),
                                             ("veltolevel", 0.2f), ("filfreq", 0.8f), ("volume", 0.76f));
        Section("Bells & Mallets");
        Inst("operator", 9, "FM Bell",      ("algo", 0.4f),  ("ccoarse", 0.2f), ("clevel", 0.7f), ("cdec", 0.3f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("ddec", 0.25f), ("dsus", 0f), ("drel", 0.5f),
                                             ("feedback", 0.2f), ("filfreq", 1f), ("volume", 0.78f));
        Inst("operator", 9, "Tubular Bell", ("algo", 0.3f),  ("acoarse", 0.2667f), ("alevel", 0.3f), ("adec", 0.4f), ("asus", 0f),
                                             ("bcoarse", 0.4667f), ("blevel", 0.5f), ("bdec", 0.35f), ("bsus", 0f),
                                             ("ccoarse", 0.1333f), ("clevel", 0.4f), ("cdec", 0.85f), ("csus", 0f), ("crel", 0.7f),
                                             ("dcoarse", 0.0667f), ("dlevel", 0.9f), ("ddec", 0.9f), ("dsus", 0f), ("drel", 0.75f),
                                             ("filfreq", 1f), ("volume", 0.74f));
        Inst("operator", 9, "Music Box",    ("algo", 0.5f),  ("acoarse", 0.9333f), ("alevel", 0.25f), ("adec", 0.12f), ("asus", 0f),
                                             ("bcoarse", 0.0667f), ("blevel", 0.55f), ("bdec", 0.6f), ("bsus", 0f), ("brel", 0.5f),
                                             ("ccoarse", 0.2f), ("clevel", 0.2f), ("cdec", 0.15f), ("csus", 0f),
                                             ("dcoarse", 0.1333f), ("dlevel", 0.7f), ("ddec", 0.65f), ("dsus", 0f), ("drel", 0.55f),
                                             ("filfreq", 1f), ("volume", 0.72f));
        Inst("operator", 9, "Marimba",      ("algo", 0f),    ("ccoarse", 0.2667f), ("clevel", 0.45f), ("cdec", 0.14f), ("csus", 0f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("ddec", 0.42f), ("dsus", 0f), ("drel", 0.3f),
                                             ("veltofm", 0.5f), ("filfreq", 0.8f), ("volume", 0.82f));
        Inst("operator", 9, "Kalimba",      ("algo", 0f),    ("ccoarse", 0.4f), ("clevel", 0.35f), ("cdec", 0.1f), ("csus", 0f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("ddec", 0.38f), ("dsus", 0f), ("drel", 0.3f),
                                             ("keylevel", 0.4f), ("filfreq", 0.85f), ("volume", 0.8f));
        Inst("operator", 9, "Log Drum",     ("algo", 0f),    ("ccoarse", 0.1333f), ("clevel", 0.6f), ("cdec", 0.08f), ("csus", 0f),
                                             ("dcoarse", 0f), ("dlevel", 1f), ("ddec", 0.3f), ("dsus", 0f), ("drel", 0.22f),
                                             ("veltofm", 0.6f), ("filfreq", 0.55f), ("volume", 0.85f));
        Section("Brass");
        Inst("operator", 9, "Brass Section",("algo", 0f),    ("ccoarse", 0.0667f), ("clevel", 0.6f), ("catk", 0.2f), ("cdec", 0.4f), ("csus", 0.55f),
                                             ("dcoarse", 0.0667f), ("dlevel", 1f), ("datk", 0.14f), ("dsus", 0.85f), ("drel", 0.3f),
                                             ("veltofm", 0.85f), ("filfreq", 0.7f), ("volume", 0.8f));

        // ---- Nota Grain (kind 10) — granular, 50 presets. Every preset outside Basics brings its
        //      own source (GrainSources: rendered once, then loaded with the preset); Basics shape
        //      whatever sample is loaded. Scan Mode 0 Scan · .5 Freeze · 1 Key (C4 reads Position,
        //      an octave moves a third of the file, unpitched); Scan .5 = still (±4×, .625 = 1×);
        //      Size 4 ms·100^v (.5 ≈ 40 ms, .7 ≈ 100 ms, .75 ≈ 125 ms, .9 ≈ 250 ms); Density =
        //      overlap 1 + 7v; Spray / Pos Rand ±25 % of the file at 1; Coarse .5 = 0 st (±24,
        //      .25 = −12, .75 = +12); window 0 Hann · 1/3 Gauss · 2/3 Tukey · 1 Tri; filter 0 LP ·
        //      .5 HP · 1 BP, freq 60 Hz·300^v (.5 ≈ 1 k, .7 ≈ 3.2 k, .9 ≈ 10 k); attack 1 ms·3000^v,
        //      release 3 ms·2000^v; Dry/Wet 1 = the cloud alone, 0 = the sample played straight.
        Section("Basics");
        Inst("grain", 10, "Half Frozen",  ("scanmode", 0.5f), ("grainsize", 0.7f), ("density", 0.8f), ("spread", 0.6f), ("posrand", 0.1f), ("drywet", 0.5f), ("attack", 0.5f), ("release", 0.7f), ("volume", 0.8f));
        Inst("grain", 10, "Sample Plus",  ("scanmode", 0.5f), ("grainsize", 0.45f), ("density", 0.7f), ("spread", 0.8f), ("panrand", 0.6f), ("pitchrand", 0.02f), ("drywet", 0.25f), ("attack", 0.1f), ("release", 0.5f), ("volume", 0.8f));
        Inst("grain", 10, "Plain Sampler",("drywet", 0f), ("filfreq", 1f), ("attack", 0.05f), ("release", 0.45f), ("volume", 0.8f));
        Inst("grain", 10, "Slow Scan",    ("scanmode", 0f), ("scan", 0.56f), ("position", 0f), ("grainsize", 0.6f), ("density", 0.8f), ("spread", 0.6f), ("posrand", 0.05f), ("attack", 0.3f), ("release", 0.6f), ("volume", 0.8f));
        Section("Pads");
        Grain("Warm Ensemble", "saw-ensemble", ("scanmode", 0.5f), ("position", 0.4f), ("spray", 0.1f), ("grainsize", 0.7f), ("density", 0.85f), ("spread", 0.7f), ("posrand", 0.1f), ("filfreq", 0.75f), ("attack", 0.55f), ("release", 0.7f), ("volume", 0.9f));
        Grain("Slow Bloom",    "saw-ensemble", ("scanmode", 0f), ("scan", 0.53f), ("grainshape", 1f / 3f), ("grainsize", 0.8f), ("density", 0.9f), ("spread", 0.7f), ("posrand", 0.2f), ("filfreq", 0.6f), ("filreso", 0.2f), ("attack", 0.85f), ("release", 0.9f), ("volume", 1f));
        Grain("Glass Pad",     "glass-pad",    ("scanmode", 0.5f), ("position", 0.35f), ("spray", 0.2f), ("grainsize", 0.65f), ("density", 0.9f), ("spread", 0.8f), ("panrand", 0.4f), ("posrand", 0.1f), ("filfreq", 0.85f), ("attack", 0.6f), ("release", 0.8f), ("volume", 0.97f));
        Grain("Shimmer",       "glass-pad",    ("scanmode", 0.5f), ("coarse", 0.75f), ("grainsize", 0.55f), ("density", 0.85f), ("pitchrand", 0.03f), ("spread", 1f), ("panrand", 0.6f), ("filtype", 0.5f), ("filfreq", 0.3f), ("attack", 0.7f), ("release", 0.85f), ("volume", 1f));
        Grain("Tape Memory",   "tape-chord",   ("scanmode", 0f), ("scan", 0.53f), ("position", 0.1f), ("grainsize", 0.75f), ("density", 0.8f), ("spread", 0.5f), ("posrand", 0.08f), ("filfreq", 0.7f), ("attack", 0.5f), ("release", 0.75f), ("volume", 0.64f));
        Grain("String Cloud",  "strings",      ("scanmode", 0.5f), ("position", 0.5f), ("spray", 0.2f), ("grainsize", 0.6f), ("density", 0.9f), ("spread", 0.8f), ("posrand", 0.15f), ("filfreq", 0.8f), ("attack", 0.6f), ("release", 0.75f), ("volume", 0.71f));
        Grain("Brass Haze",    "brass",        ("scanmode", 0.5f), ("position", 0.6f), ("spray", 0.1f), ("grainsize", 0.7f), ("density", 0.8f), ("spread", 0.5f), ("posrand", 0.08f), ("filfreq", 0.65f), ("attack", 0.5f), ("release", 0.65f), ("volume", 0.76f));
        Section("Voices & Choirs");
        Grain("Frozen Choir",  "choir",        ("scanmode", 0.5f), ("position", 0.45f), ("spray", 0.2f), ("grainsize", 0.55f), ("density", 0.85f), ("spread", 0.7f), ("posrand", 0.12f), ("filfreq", 0.85f), ("attack", 0.45f), ("release", 0.7f), ("volume", 0.63f));
        Grain("Angel Octave",  "choir",        ("scanmode", 0.5f), ("position", 0.5f), ("coarse", 0.75f), ("grainsize", 0.6f), ("density", 0.9f), ("pitchrand", 0.02f), ("spread", 1f), ("panrand", 0.5f), ("filfreq", 0.85f), ("attack", 0.7f), ("release", 0.85f), ("volume", 0.64f));
        Grain("Vowel Drift",   "vowels",       ("scanmode", 0f), ("scan", 0.56f), ("position", 0f), ("grainsize", 0.5f), ("density", 0.8f), ("spread", 0.5f), ("posrand", 0.03f), ("attack", 0.3f), ("release", 0.6f), ("volume", 0.58f));
        Grain("Vowel Slicer",  "vowels",       ("scanmode", 1f), ("position", 0.5f), ("spray", 0.02f), ("grainsize", 0.55f), ("density", 0.75f), ("spread", 0.4f), ("posrand", 0.02f), ("attack", 0.15f), ("release", 0.5f), ("volume", 0.65f));
        Grain("Whisper Cloud", "whisper",      ("scanmode", 0.5f), ("position", 0.4f), ("spray", 0.3f), ("grainsize", 0.4f), ("density", 0.95f), ("posrand", 0.4f), ("panrand", 0.8f), ("spread", 0.9f), ("filtype", 1f), ("filfreq", 0.6f), ("filreso", 0.3f), ("attack", 0.5f), ("release", 0.75f), ("volume", 1f));
        Section("Bass");
        Grain("Sub Grain",     "sub",          ("scanmode", 0.5f), ("position", 0.3f), ("spray", 0f), ("grainsize", 0.75f), ("density", 0.7f), ("spread", 0.05f), ("panrand", 0f), ("posrand", 0.02f), ("filfreq", 0.5f), ("attack", 0.05f), ("release", 0.3f), ("drywet", 0.5f), ("volume", 0.86f));
        Grain("Grain Bass",    "saw-bass",     ("scanmode", 0.5f), ("position", 0.02f), ("spray", 0f), ("grainsize", 0.65f), ("density", 0.7f), ("spread", 0.15f), ("panrand", 0.05f), ("posrand", 0.01f), ("filfreq", 0.55f), ("filreso", 0.25f), ("attack", 0.03f), ("decay", 0.45f), ("sustain", 0.7f), ("release", 0.3f), ("drywet", 0.4f), ("volume", 0.91f));
        Grain("Growl Cloud",   "fm-growl",     ("scanmode", 0f), ("scan", 0.6f), ("grainsize", 0.5f), ("density", 0.75f), ("spray", 0.05f), ("spread", 0.25f), ("panrand", 0.1f), ("posrand", 0.03f), ("filfreq", 0.6f), ("filreso", 0.3f), ("attack", 0.03f), ("release", 0.3f), ("volume", 0.62f));
        Grain("Pluck Bass",    "nylon",        ("scanmode", 0.5f), ("position", 0f), ("spray", 0f), ("posrand", 0f), ("coarse", 0.25f), ("grainsize", 0.55f), ("density", 0.6f), ("spread", 0.1f), ("panrand", 0f), ("filfreq", 0.6f), ("attack", 0f), ("decay", 0.62f), ("sustain", 0f), ("release", 0.35f), ("drywet", 0.3f), ("volume", 1f));
        Grain("Deep Swell",    "drone",        ("scanmode", 0.5f), ("position", 0.5f), ("spray", 0.1f), ("grainsize", 0.9f), ("density", 0.9f), ("spread", 0.3f), ("posrand", 0.05f), ("filfreq", 0.45f), ("attack", 0.45f), ("release", 0.7f), ("volume", 1f));
        Section("Keys & Plucks");
        // Dry/Wet puts the sample's own attack under the cloud.
        Grain("Grain Keys",    "epiano",       ("scanmode", 0.5f), ("position", 0.02f), ("spray", 0.03f), ("posrand", 0.02f), ("grainsize", 0.6f), ("density", 0.7f), ("attack", 0.05f), ("decay", 0.68f), ("sustain", 0.35f), ("release", 0.55f), ("drywet", 0.55f), ("volume", 1f));
        Grain("Soft Pluck",    "nylon",        ("scanmode", 0.5f), ("position", 0f), ("spray", 0f), ("posrand", 0.01f), ("grainsize", 0.5f), ("density", 0.6f), ("filfreq", 0.7f), ("attack", 0.02f), ("decay", 0.65f), ("sustain", 0f), ("release", 0.45f), ("drywet", 0.5f), ("volume", 1f));
        Grain("Nylon Halo",    "nylon",        ("scanmode", 0.5f), ("position", 0.12f), ("spray", 0.1f), ("grainsize", 0.7f), ("density", 0.9f), ("spread", 0.8f), ("pitchrand", 0.015f), ("posrand", 0.1f), ("attack", 0.3f), ("release", 0.75f), ("volume", 0.99f));
        Grain("Harp Scan",     "harp-run",     ("scanmode", 0f), ("scan", 0.625f), ("position", 0f), ("spray", 0.01f), ("posrand", 0.01f), ("grainsize", 0.5f), ("density", 0.7f), ("spread", 0.5f), ("attack", 0.02f), ("release", 0.5f), ("volume", 0.46f));
        Grain("Box Slicer",    "music-box",    ("scanmode", 1f), ("position", 0.3f), ("spray", 0.01f), ("posrand", 0.01f), ("grainsize", 0.5f), ("density", 0.6f), ("spread", 0.4f), ("attack", 0.02f), ("decay", 0.7f), ("sustain", 0.6f), ("release", 0.45f), ("volume", 1f));
        Grain("Organ Keys",    "organ",        ("scanmode", 0.5f), ("position", 0.3f), ("spray", 0.05f), ("grainsize", 0.5f), ("density", 0.7f), ("spread", 0.5f), ("attack", 0.02f), ("decay", 0.5f), ("sustain", 0.8f), ("release", 0.35f), ("drywet", 0.6f), ("volume", 0.83f));
        Grain("Breath Lead",   "flute",        ("scanmode", 0.5f), ("position", 0.4f), ("spray", 0.1f), ("grainsize", 0.55f), ("density", 0.85f), ("spread", 0.4f), ("posrand", 0.05f), ("attack", 0.25f), ("release", 0.5f), ("drywet", 1f), ("volume", 1f));
        Section("Bells & Mallets");
        Grain("Kalimba Cloud", "kalimba",      ("scanmode", 0.5f), ("position", 0f), ("spray", 0f), ("posrand", 0.02f), ("grainsize", 0.45f), ("density", 0.7f), ("spread", 0.5f), ("attack", 0f), ("decay", 0.7f), ("sustain", 0f), ("release", 0.6f), ("drywet", 0.6f), ("volume", 0.41f));
        Grain("Marimba Grains","marimba",      ("scanmode", 0.5f), ("position", 0.01f), ("spray", 0f), ("posrand", 0.05f), ("grainsize", 0.35f), ("density", 0.6f), ("spread", 0.4f), ("attack", 0f), ("decay", 0.62f), ("sustain", 0f), ("release", 0.45f), ("drywet", 0.5f), ("volume", 0.65f));
        Grain("Frozen Bell",   "bell",         ("scanmode", 0.5f), ("position", 0.08f), ("spray", 0.1f), ("grainsize", 0.7f), ("density", 0.9f), ("spread", 0.8f), ("posrand", 0.08f), ("attack", 0.5f), ("release", 0.85f), ("volume", 0.38f));
        Grain("Bell Tower",    "bell",         ("scanmode", 0f), ("scan", 0.625f), ("position", 0f), ("spray", 0f), ("posrand", 0.01f), ("grainsize", 0.6f), ("density", 0.7f), ("spread", 0.5f), ("attack", 0f), ("decay", 0.8f), ("sustain", 0.2f), ("release", 0.8f), ("drywet", 0.7f), ("volume", 0.42f));
        Grain("Music Box Drift","music-box",   ("scanmode", 0f), ("scan", 0.6f), ("grainsize", 0.5f), ("density", 0.75f), ("spread", 0.7f), ("panrand", 0.4f), ("posrand", 0.03f), ("attack", 0.3f), ("release", 0.7f), ("volume", 0.71f));
        Grain("Glass Chimes",  "chimes",       ("scanmode", 0.5f), ("position", 0.5f), ("spray", 0.4f), ("posrand", 0.6f), ("grainsize", 0.6f), ("density", 0.7f), ("spread", 1f), ("panrand", 0.8f), ("attack", 0.1f), ("release", 0.7f), ("volume", 0.78f));
        Section("Drones & Atmospheres");
        Grain("Deep Drone",    "drone",        ("scanmode", 0f), ("scan", 0.52f), ("grainsize", 0.9f), ("density", 0.9f), ("spread", 0.5f), ("posrand", 0.05f), ("filfreq", 0.5f), ("attack", 0.8f), ("release", 0.9f), ("volume", 1f));
        Grain("Ocean Air",     "ocean",        ("scanmode", 0f), ("scan", 0.6f), ("grainsize", 0.7f), ("density", 0.9f), ("spread", 1f), ("panrand", 0.6f), ("posrand", 0.1f), ("attack", 0.7f), ("release", 0.85f), ("volume", 1f));
        Grain("Bowed Metal",   "metal",        ("scanmode", 0.5f), ("position", 0.4f), ("spray", 0.2f), ("grainsize", 0.6f), ("density", 0.9f), ("spread", 0.8f), ("posrand", 0.2f), ("attack", 0.6f), ("release", 0.85f), ("volume", 0.58f));
        Grain("Low Choir",     "choir",        ("scanmode", 0.5f), ("position", 0.5f), ("coarse", 0.25f), ("grainsize", 0.85f), ("density", 1f), ("spread", 0.7f), ("posrand", 0.1f), ("filfreq", 0.55f), ("attack", 0.8f), ("release", 0.9f), ("volume", 0.83f));
        Grain("Tape Ghosts",   "tape-chord",   ("scanmode", 0f), ("scan", 0.45f), ("grainsize", 0.6f), ("density", 0.8f), ("spread", 0.8f), ("posrand", 0.2f), ("pitchrand", 0.01f), ("filfreq", 0.55f), ("attack", 0.7f), ("release", 0.85f), ("volume", 0.95f));
        Grain("Dust Cloud",    "rain",         ("scanmode", 0.5f), ("grainshape", 1f), ("grainsize", 0.2f), ("density", 0.95f), ("spray", 0.5f), ("posrand", 0.6f), ("panrand", 0.8f), ("spread", 0.9f), ("filtype", 1f), ("filfreq", 0.75f), ("filreso", 0.35f), ("attack", 0.5f), ("release", 0.75f), ("volume", 1f));
        // The Held-chord preview suits these: a loop or a sequence makes its own rhythm.
        Section("Loops & Sequences");
        Grain("Break Stutter", "drums",        ("scanmode", 0.5f), ("position", 0.5f), ("grainshape", 2f / 3f), ("grainsize", 0.75f), ("density", 0f), ("spray", 0.1f), ("posrand", 0.1f), ("spread", 0.3f), ("attack", 0.02f), ("release", 0.3f), ("volume", 0.85f));
        Grain("Break Scan",    "drums",        ("scanmode", 0f), ("scan", 0.625f), ("position", 0f), ("grainshape", 2f / 3f), ("grainsize", 0.45f), ("density", 0.6f), ("spray", 0f), ("posrand", 0f), ("spread", 0.3f), ("attack", 0.02f), ("release", 0.3f), ("volume", 0.98f));
        Grain("Arp Smear",     "arp",          ("scanmode", 0f), ("scan", 0.625f), ("position", 0f), ("grainsize", 0.6f), ("density", 0.85f), ("spread", 0.8f), ("posrand", 0.02f), ("filfreq", 0.75f), ("attack", 0.1f), ("release", 0.5f), ("volume", 0.52f));
        Grain("Glitch Spray",  "bits",         ("scanmode", 0.5f), ("grainsize", 0.15f), ("density", 0.9f), ("spray", 0.6f), ("posrand", 0.5f), ("pitchrand", 0.3f), ("attack", 0.02f), ("release", 0.2f), ("volume", 0.61f));
        Grain("Bit Rain",      "bits",         ("scanmode", 0.5f), ("grainshape", 1f), ("grainsize", 0.05f), ("density", 0.35f), ("spray", 0.8f), ("posrand", 0.8f), ("pitchrand", 0.5f), ("panrand", 1f), ("filtype", 0.5f), ("filfreq", 0.45f), ("attack", 0.05f), ("release", 0.4f), ("volume", 0.84f));
        Section("Textures & FX");
        Grain("Broken Radio",  "radio",        ("scanmode", 0f), ("scan", 0.7f), ("grainsize", 0.25f), ("density", 0.5f), ("spray", 0.4f), ("pitchrand", 0.15f), ("filtype", 1f), ("filfreq", 0.6f), ("filreso", 0.6f), ("volume", 1f));
        Grain("Reverse Bells", "bell",         ("scanmode", 0f), ("scan", 0.4f), ("position", 0.3f), ("grainsize", 0.6f), ("density", 0.75f), ("spread", 0.6f), ("panrand", 0.4f), ("attack", 0.65f), ("release", 0.8f), ("volume", 0.84f));
        Grain("Whisper Swarm", "whisper",      ("scanmode", 0f), ("scan", 0.7f), ("grainsize", 0.15f), ("density", 1f), ("posrand", 0.5f), ("panrand", 1f), ("pitchrand", 0.2f), ("spread", 1f), ("attack", 0.3f), ("release", 0.6f), ("volume", 0.73f));
        Grain("Detuned Swarm", "strings",      ("scanmode", 0.5f), ("fine", 0.52f), ("pitchrand", 0.03f), ("grainsize", 0.55f), ("density", 1f), ("spread", 1f), ("panrand", 0.7f), ("attack", 0.6f), ("release", 0.7f), ("volume", 0.75f));
        Grain("Metal Rain",    "chimes",       ("scanmode", 0.5f), ("grainshape", 1f), ("grainsize", 0.1f), ("density", 0.6f), ("spray", 0.7f), ("posrand", 0.7f), ("pitchrand", 0.25f), ("panrand", 1f), ("spread", 1f), ("attack", 0.02f), ("release", 0.6f), ("volume", 1f));

        // ---- Nota Flux (kind 11) — vector-morph synth, 25 presets. Vector (X,Y) blends the
        //      corners WARM (0,0) · GLASS (1,0) · MOOG (0,1) · GRAIN (1,1); target: 0 Filter,
        //      1/3 Pitch, 2/3 Space, 1 Vector; motrate 0 1/1 · .2 1/2 · .4 1/4 · .6 1/8 ·
        //      .8 1/8T · 1 1/16; env 0 pad → 1 pluck; tune 0.5 = 0 ct. React needs a source
        //      track — without one the patch plays as it is drawn.
        Section("Pads");
        Inst("flux", 11, "Warm Drift",     ("vecx", 0.34f), ("vecy", 0.28f), ("age", 0.30f), ("motion", 0.45f), ("motrate", 0.4f), ("filter", 0.62f), ("env", 0.55f), ("space", 0.40f), ("listen", 0.72f), ("target", 1f));
        Inst("flux", 11, "Velvet Pad",     ("vecx", 0.12f), ("vecy", 0.18f), ("age", 0.35f), ("motion", 0.35f), ("motrate", 0.2f), ("filter", 0.50f), ("env", 0.10f), ("space", 0.60f), ("listen", 0.50f), ("target", 1f));
        Inst("flux", 11, "Grain Pad",      ("vecx", 0.80f), ("vecy", 0.85f), ("age", 0.60f), ("motion", 0.50f), ("motrate", 0.2f), ("filter", 0.50f), ("env", 0.35f), ("space", 0.55f), ("listen", 0.5f), ("target", 1f));
        Inst("flux", 11, "Tape Choir",     ("vecx", 0.30f), ("vecy", 0.35f), ("age", 0.75f), ("motion", 0.40f), ("motrate", 0f), ("filter", 0.45f), ("env", 0.20f), ("space", 0.70f), ("listen", 0.40f), ("target", 2f / 3f));
        Inst("flux", 11, "Slow Tide",      ("vecx", 0.60f), ("vecy", 0.20f), ("age", 0.40f), ("motion", 0.80f), ("motrate", 0f), ("filter", 0.52f), ("env", 0f), ("space", 0.75f), ("listen", 0.30f), ("target", 1f));
        Section("Bass");
        Inst("flux", 11, "Moog Bass",      ("vecx", 0.05f), ("vecy", 0.90f), ("age", 0.35f), ("motion", 0.10f), ("filter", 0.45f), ("env", 0.70f), ("space", 0.15f), ("listen", 0.3f), ("target", 0f));
        Inst("flux", 11, "Sub Pressure",   ("vecx", 0f), ("vecy", 1f), ("age", 0.10f), ("motion", 0f), ("filter", 0.35f), ("env", 0.65f), ("space", 0.05f), ("listen", 0.80f), ("target", 0f));
        Inst("flux", 11, "Rubber Bass",    ("vecx", 0.20f), ("vecy", 0.95f), ("age", 0.20f), ("motion", 0.05f), ("filter", 0.40f), ("env", 0.80f), ("space", 0.05f), ("glide", 0.15f), ("listen", 0.50f), ("target", 0f));
        Section("Leads");
        Inst("flux", 11, "Moog Lead",      ("vecx", 0.10f), ("vecy", 0.75f), ("age", 0.25f), ("motion", 0.10f), ("filter", 0.66f), ("env", 0.60f), ("space", 0.20f), ("glide", 0.30f), ("listen", 0.30f), ("target", 1f / 3f));
        Inst("flux", 11, "Portamento Lead",("vecx", 0.55f), ("vecy", 0.15f), ("age", 0.15f), ("motion", 0.10f), ("filter", 0.70f), ("env", 0.55f), ("space", 0.30f), ("glide", 0.45f), ("listen", 0.30f), ("target", 1f / 3f));
        Inst("flux", 11, "Analog Brass",   ("vecx", 0.15f), ("vecy", 0.55f), ("age", 0.30f), ("motion", 0.10f), ("filter", 0.60f), ("env", 0.45f), ("space", 0.25f), ("listen", 0.40f), ("target", 0f));
        Section("Keys & Plucks");
        Inst("flux", 11, "Glass Keys",     ("vecx", 0.85f), ("vecy", 0.15f), ("age", 0.10f), ("motion", 0.20f), ("filter", 0.72f), ("env", 0.82f), ("space", 0.30f), ("listen", 0.4f), ("target", 0f));
        Inst("flux", 11, "Glass Pluck",    ("vecx", 0.90f), ("vecy", 0.08f), ("age", 0.05f), ("motion", 0.10f), ("filter", 0.70f), ("env", 0.95f), ("space", 0.35f), ("listen", 0.60f), ("target", 0f));
        Inst("flux", 11, "Crystal Bells",  ("vecx", 1f), ("vecy", 0f), ("age", 0f), ("motion", 0.15f), ("motrate", 0.6f), ("filter", 0.82f), ("env", 0.90f), ("space", 0.60f), ("listen", 0.40f), ("target", 2f / 3f));
        Inst("flux", 11, "Night Keys",     ("vecx", 0.70f), ("vecy", 0.30f), ("age", 0.45f), ("motion", 0.20f), ("motrate", 0.2f), ("filter", 0.55f), ("env", 0.75f), ("space", 0.45f), ("listen", 0.50f), ("target", 0f));
        Section("Reactive");
        // Reactive — give them a drum or bass track as the source.
        Inst("flux", 11, "Reactive Vector",("vecx", 0.30f), ("vecy", 0.30f), ("age", 0.25f), ("motion", 0.30f), ("filter", 0.6f), ("env", 0.5f), ("space", 0.50f), ("listen", 0.90f), ("target", 1f));
        Inst("flux", 11, "Filter Chase",   ("vecx", 0.45f), ("vecy", 0.50f), ("age", 0.20f), ("motion", 0.25f), ("filter", 0.55f), ("env", 0.5f), ("space", 0.35f), ("listen", 0.85f), ("target", 0f));
        Inst("flux", 11, "Pumping Chords", ("vecx", 0.40f), ("vecy", 0.25f), ("age", 0.20f), ("motion", 0.15f), ("filter", 0.60f), ("env", 0.35f), ("space", 0.40f), ("listen", 1f), ("target", 0f));
        Inst("flux", 11, "Duck Space",     ("vecx", 0.55f), ("vecy", 0.30f), ("age", 0.20f), ("motion", 0.20f), ("filter", 0.58f), ("env", 0.25f), ("space", 0.80f), ("listen", 0.85f), ("target", 2f / 3f));
        Inst("flux", 11, "Vector Dance",   ("vecx", 0.50f), ("vecy", 0.50f), ("age", 0.20f), ("motion", 0.60f), ("motrate", 0.6f), ("filter", 0.60f), ("env", 0.60f), ("space", 0.35f), ("listen", 0.90f), ("target", 1f));
        Inst("flux", 11, "Pitch Wobble",   ("vecx", 0.20f), ("vecy", 0.50f), ("age", 0.30f), ("motion", 0.30f), ("filter", 0.55f), ("env", 0.55f), ("space", 0.30f), ("listen", 0.70f), ("target", 1f / 3f));
        Section("Textures & FX");
        Inst("flux", 11, "Dust Drone",     ("vecx", 0.85f), ("vecy", 0.90f), ("age", 0.90f), ("motion", 0.65f), ("motrate", 0f), ("filter", 0.40f), ("env", 0f), ("space", 0.85f), ("tune", 0.47f), ("listen", 0.40f), ("target", 1f));
        Inst("flux", 11, "Grain Storm",    ("vecx", 1f), ("vecy", 1f), ("age", 0.80f), ("motion", 0.70f), ("motrate", 1f), ("filter", 0.60f), ("env", 0.40f), ("space", 0.50f), ("listen", 0.70f), ("target", 1f));
        Inst("flux", 11, "Digital Rain",   ("vecx", 0.95f), ("vecy", 0.60f), ("age", 0.15f), ("motion", 0.50f), ("motrate", 1f), ("filter", 0.75f), ("env", 0.92f), ("space", 0.55f), ("listen", 0.60f), ("target", 2f / 3f));
        Inst("flux", 11, "Broken Radio",   ("vecx", 0.75f), ("vecy", 0.70f), ("age", 1f), ("motion", 0.55f), ("motrate", 0.6f), ("filter", 0.42f), ("env", 0.50f), ("space", 0.30f), ("listen", 0.60f), ("target", 1f));

        // ---- Nota Rhythm (kind 12): no presets of its own — its kits are the factory drum kits
        //      (KitCatalog), shared with the Drum Rack and loaded by the kit picker / browser.

        // ---- Nota Monolith (kind 13) — mono Model-D synth. Ranges LO..2' = 0/.2/.4/.6/.8/1;
        //      waves tri/shark/saw/square/wide/narrow = 0/.2/.4/.6/.8/1; tunes bipolar (0.5 = 0).
        Section("Pads");
        Inst("monolith", 13, "Pulse Pad",     ("o1range", 0.6f), ("o1wave", 0.8f), ("o2range", 0.4f), ("o2tune", 0.55f), ("o2wave", 0.8f), ("mix2on", 1f), ("mix2lvl", 0.7f), ("cutoff", 0.56f), ("emph", 0.2f), ("contour", 0.55f), ("fsustain", 0.45f), ("fattack", 0.3f), ("aattack", 0.3f), ("asustain", 0.85f), ("adecay", 0.6f), ("decayon", 1f), ("volume", 0.75f));
        Section("Bass");
        Inst("monolith", 13, "Taurus Bass",   ("o1range", 0.2f), ("o1wave", 0.4f), ("o2range", 0.2f), ("o2tune", 0.5f), ("o2wave", 0.4f), ("mix2on", 1f), ("mix2lvl", 0.7f), ("cutoff", 0.42f), ("emph", 0.2f), ("contour", 0.5f), ("fdecay", 0.4f), ("fsustain", 0.4f), ("adecay", 0.4f), ("decayon", 1f), ("glideon", 1f), ("glide", 0.25f), ("volume", 0.85f));
        Inst("monolith", 13, "Fat Bass",      ("o1range", 0.4f), ("o1wave", 0.4f), ("o2range", 0.4f), ("o2tune", 0.54f), ("o2wave", 0.4f), ("mix2on", 1f), ("mix2lvl", 0.8f), ("cutoff", 0.48f), ("emph", 0.25f), ("contour", 0.55f), ("fdecay", 0.35f), ("fsustain", 0.35f), ("adecay", 0.35f), ("decayon", 1f), ("volume", 0.85f));
        Inst("monolith", 13, "Reese Bass",    ("o1range", 0.4f), ("o1wave", 0.4f), ("o2range", 0.4f), ("o2tune", 0.58f), ("o2wave", 0.4f), ("mix2on", 1f), ("mix2lvl", 0.9f), ("cutoff", 0.46f), ("emph", 0.3f), ("contour", 0.4f), ("feedback", 0.2f), ("decayon", 1f), ("adecay", 0.5f), ("volume", 0.82f));
        Inst("monolith", 13, "Funk Square",   ("o1range", 0.4f), ("o1wave", 0.6f), ("cutoff", 0.5f), ("emph", 0.35f), ("contour", 0.75f), ("fdecay", 0.25f), ("fsustain", 0.15f), ("adecay", 0.24f), ("asustain", 0.35f), ("decayon", 1f), ("volume", 0.82f));
        Inst("monolith", 13, "Rubber Bass",   ("o1range", 0.4f), ("o1wave", 1f), ("cutoff", 0.46f), ("emph", 0.3f), ("contour", 0.65f), ("fdecay", 0.3f), ("fsustain", 0.2f), ("adecay", 0.3f), ("asustain", 0.5f), ("decayon", 1f), ("volume", 0.83f));
        Inst("monolith", 13, "Sub Boom",      ("o1range", 0.2f), ("o1wave", 0f), ("cutoff", 0.4f), ("emph", 0.1f), ("contour", 0.4f), ("adecay", 0.45f), ("asustain", 0.6f), ("decayon", 1f), ("volume", 0.9f));
        Inst("monolith", 13, "Growl Overload",("o1range", 0.4f), ("o1wave", 0.4f), ("o2range", 0.4f), ("o2tune", 0.57f), ("o2wave", 0.6f), ("mix2on", 1f), ("mix2lvl", 0.85f), ("cutoff", 0.5f), ("emph", 0.4f), ("contour", 0.5f), ("fsustain", 0.4f), ("feedback", 0.4f), ("exton", 1f), ("extlvl", 0.3f), ("decayon", 1f), ("adecay", 0.5f), ("volume", 0.7f));
        Section("Leads");
        Inst("monolith", 13, "Classic Lead",  ("o1range", 0.6f), ("o1wave", 0.4f), ("o2range", 0.6f), ("o2tune", 0.52f), ("o2wave", 0.4f), ("o3range", 0.6f), ("o3wave", 0.4f), ("mix2on", 1f), ("mix2lvl", 0.75f), ("mix3on", 1f), ("mix3lvl", 0.6f), ("cutoff", 0.7f), ("emph", 0.25f), ("contour", 0.5f), ("fsustain", 0.5f), ("glideon", 1f), ("glide", 0.15f), ("unison", 0.33f), ("volume", 0.78f));
        Inst("monolith", 13, "Hollow Lead",   ("o1range", 0.6f), ("o1wave", 0.8f), ("o2range", 0.6f), ("o2tune", 0.56f), ("o2wave", 0.6f), ("mix2on", 1f), ("mix2lvl", 0.7f), ("cutoff", 0.72f), ("emph", 0.3f), ("contour", 0.45f), ("fsustain", 0.5f), ("legato", 1f), ("volume", 0.78f));
        Inst("monolith", 13, "Brass Section", ("o1range", 0.6f), ("o1wave", 0.4f), ("o2range", 0.6f), ("o2tune", 0.53f), ("o2wave", 0.4f), ("o3range", 0.4f), ("o3wave", 0.4f), ("mix2on", 1f), ("mix2lvl", 0.8f), ("mix3on", 1f), ("mix3lvl", 0.5f), ("cutoff", 0.58f), ("emph", 0.2f), ("contour", 0.72f), ("fattack", 0.12f), ("fdecay", 0.45f), ("fsustain", 0.45f), ("aattack", 0.08f), ("asustain", 0.8f), ("decayon", 1f), ("volume", 0.76f));
        Inst("monolith", 13, "Screaming Lead",("o1range", 0.6f), ("o1wave", 0.4f), ("o2range", 0.6f), ("o2tune", 0.55f), ("o2wave", 0.4f), ("mix2on", 1f), ("mix2lvl", 0.8f), ("cutoff", 0.8f), ("emph", 0.55f), ("contour", 0.5f), ("fsustain", 0.6f), ("feedback", 0.25f), ("kbd1", 1f), ("kbd2", 1f), ("glideon", 1f), ("glide", 0.1f), ("volume", 0.72f));
        Inst("monolith", 13, "Portamento",    ("o1range", 0.6f), ("o1wave", 0.4f), ("o2range", 0.6f), ("o2tune", 0.52f), ("o2wave", 0.2f), ("mix2on", 1f), ("mix2lvl", 0.7f), ("cutoff", 0.66f), ("emph", 0.28f), ("contour", 0.5f), ("fsustain", 0.5f), ("glideon", 1f), ("glide", 0.4f), ("legato", 1f), ("volume", 0.78f));
        Inst("monolith", 13, "Bright Lead",   ("o1range", 0.8f), ("o1wave", 0.4f), ("o2range", 0.6f), ("o2tune", 0.5f), ("o2wave", 0.4f), ("mix2on", 1f), ("mix2lvl", 0.6f), ("cutoff", 0.85f), ("emph", 0.3f), ("contour", 0.4f), ("fsustain", 0.6f), ("unison", 0.33f), ("volume", 0.75f));
        Inst("monolith", 13, "Soft Flute",    ("o1range", 0.6f), ("o1wave", 0f), ("cutoff", 0.62f), ("emph", 0.1f), ("contour", 0.3f), ("fsustain", 0.6f), ("noiseon", 1f), ("noiselvl", 0.08f), ("aattack", 0.15f), ("asustain", 0.85f), ("volume", 0.8f));
        Inst("monolith", 13, "Whistle",       ("o1range", 0.8f), ("o1wave", 0f), ("cutoff", 0.82f), ("emph", 0.4f), ("contour", 0.2f), ("fsustain", 0.7f), ("aattack", 0.1f), ("asustain", 0.9f), ("volume", 0.72f));
        Inst("monolith", 13, "Fifths Stack",  ("o1range", 0.6f), ("o1wave", 0.4f), ("o2range", 0.6f), ("o2tune", 0.75f), ("o2wave", 0.4f), ("mix2on", 1f), ("mix2lvl", 0.7f), ("cutoff", 0.72f), ("emph", 0.25f), ("contour", 0.5f), ("fsustain", 0.55f), ("volume", 0.76f));
        Inst("monolith", 13, "Detune Unison", ("o1range", 0.6f), ("o1wave", 0.4f), ("cutoff", 0.74f), ("emph", 0.2f), ("contour", 0.45f), ("fsustain", 0.6f), ("unison", 0.66f), ("unidetune", 0.5f), ("volume", 0.72f));
        Section("Textures & FX");
        Inst("monolith", 13, "Sci-Fi Mod",    ("o1range", 0.6f), ("o1wave", 0.4f), ("o3range", 0.0f), ("o3wave", 0.4f), ("osc3kbd", 0f), ("oscmodon", 1f), ("modwheel", 0.5f), ("modmix", 0f), ("cutoff", 0.65f), ("emph", 0.35f), ("contour", 0.5f), ("fsustain", 0.55f), ("volume", 0.72f));
        Inst("monolith", 13, "Random Bleeps",  ("o1range", 0.8f), ("o1wave", 1f), ("filtmodon", 1f), ("modwheel", 0.4f), ("o3range", 0.0f), ("osc3kbd", 0f), ("cutoff", 0.7f), ("emph", 0.4f), ("contour", 0.4f), ("fdecay", 0.2f), ("fsustain", 0.3f), ("adecay", 0.2f), ("asustain", 0.2f), ("decayon", 1f), ("volume", 0.74f));

        // ---- Nota Pentad (kind 14) — 5-voice Prophet-5-style poly. Octave 32'/16'/8'/4' =
        //      0/.333/.667/1; semitone .5 = 0 (±12 over 0..1, +7 = .7917); fine .5 = 0 (±50 c);
        //      cutoff v = log10(Hz/20)/3; voice mode Poly/Uni/Mono = 0/.5/1; toggles 0/1.
        //      Unlisted params keep the init patch (two saws, half-open filter).
        Section("Pads");
        Inst("pentad", 14, "Glass Strings",   ("oapulse", 1f), ("oapw", 0.38f), ("obsaw", 0f), ("obpulse", 1f), ("obpw", 0.52f), ("oboct", 0.333f), ("obfine", 0.57f),
                                              ("mixa", 0.82f), ("mixb", 0.7f), ("mixnoise", 0.12f), ("noisecolor", 1f), ("drift", 0.28f), ("glide", 0.418f), ("glidemode", 0.5f),
                                              ("cutoff", 0.656f), ("reso", 0.34f), ("fenvamt", 0.5f), ("velfilt", 0.5f), ("fattack", 0.362f), ("fdecay", 0.648f), ("fsustain", 0.52f), ("frelease", 0.6f),
                                              ("aattack", 0.624f), ("adecay", 0.736f), ("asustain", 0.74f), ("arelease", 0.707f), ("spread", 0.44f), ("volume", 0.574f), ("unidetune", 0.18f));
        Inst("pentad", 14, "Analog Strings",  ("obfine", 0.56f), ("cutoff", 0.5f), ("reso", 0.05f), ("fenvamt", 0.15f), ("aattack", 0.62f), ("adecay", 0.6f), ("asustain", 0.9f), ("arelease", 0.65f), ("lfoamt", 0.12f), ("lforate", 0.62f), ("drift", 0.35f), ("spread", 0.6f));
        Inst("pentad", 14, "Warm Pad",        ("oasaw", 0f), ("oapulse", 1f), ("oapw", 0.45f), ("obfine", 0.55f), ("cutoff", 0.42f), ("fenvamt", 0.3f), ("fattack", 0.7f), ("fdecay", 0.7f), ("fsustain", 0.6f), ("frelease", 0.7f), ("aattack", 0.7f), ("asustain", 0.95f), ("arelease", 0.75f), ("drift", 0.4f));
        Inst("pentad", 14, "PWM Pad",         ("oasaw", 0f), ("oapulse", 1f), ("obsaw", 0f), ("obpulse", 1f), ("wmpwa", 1f), ("wmpwb", 1f), ("wmfreqa", 0f), ("wmfreqb", 0f), ("lfoamt", 0.35f), ("lforate", 0.52f), ("cutoff", 0.52f), ("aattack", 0.6f), ("asustain", 0.9f), ("arelease", 0.6f));
        Inst("pentad", 14, "Choir Vox",       ("oasaw", 0f), ("oapulse", 1f), ("oapw", 0.3f), ("obsaw", 0f), ("obtri", 1f), ("oboct", 1f), ("cutoff", 0.48f), ("reso", 0.35f), ("fenvamt", 0.2f), ("keytrk", 0.7f), ("aattack", 0.6f), ("asustain", 0.9f), ("arelease", 0.6f), ("mixnoise", 0.08f), ("noisecolor", 1f), ("lfoamt", 0.08f), ("lforate", 0.6f));
        Inst("pentad", 14, "Sweep Pad",       ("cutoff", 0.3f), ("reso", 0.45f), ("fenvamt", 0.55f), ("fattack", 0.85f), ("fdecay", 0.85f), ("fsustain", 0.3f), ("frelease", 0.8f), ("aattack", 0.6f), ("asustain", 0.9f), ("arelease", 0.8f), ("drift", 0.3f));
        Inst("pentad", 14, "Per-Voice PWM",   ("oasaw", 0f), ("oapulse", 1f), ("oapw", 0.5f), ("obsaw", 0f), ("obtri", 1f), ("oblofreq", 1f), ("mixb", 0f), ("pmoscb", 0.55f), ("pmpwa", 1f), ("cutoff", 0.55f), ("aattack", 0.5f), ("asustain", 0.9f), ("arelease", 0.6f), ("drift", 0.4f));
        Inst("pentad", 14, "Solar Drift",     ("drift", 0.8f), ("oasaw", 0f), ("oapulse", 1f), ("oapw", 0.3f), ("obsaw", 0f), ("obtri", 1f), ("obsemi", 0.7917f), ("cutoff", 0.5f), ("fenvamt", 0.25f), ("aattack", 0.65f), ("asustain", 0.9f), ("arelease", 0.75f), ("spread", 0.8f));
        Section("Bass");
        Inst("pentad", 14, "Pentad Bass",     ("oaoct", 0.333f), ("oboct", 0.333f), ("obfine", 0.52f), ("cutoff", 0.33f), ("reso", 0.25f), ("fenvamt", 0.55f), ("fdecay", 0.42f), ("fsustain", 0.15f), ("adecay", 0.5f), ("asustain", 0.7f), ("arelease", 0.25f), ("voicemode", 1f));
        Inst("pentad", 14, "Sync Bass",       ("oaoct", 0.333f), ("oboct", 0f), ("oasync", 1f), ("oasemi", 0.7917f), ("mixb", 0.4f), ("cutoff", 0.4f), ("fenvamt", 0.5f), ("fdecay", 0.4f), ("fsustain", 0.2f), ("voicemode", 1f));
        Inst("pentad", 14, "Unison Bass",     ("oaoct", 0.333f), ("oboct", 0.333f), ("voicemode", 0.5f), ("unidetune", 0.25f), ("cutoff", 0.36f), ("reso", 0.2f), ("fenvamt", 0.5f), ("fdecay", 0.45f), ("fsustain", 0.25f), ("asustain", 0.8f), ("arelease", 0.25f));
        Inst("pentad", 14, "Pluck Bass",      ("oaoct", 0.333f), ("oasaw", 0f), ("oapulse", 1f), ("oapw", 0.3f), ("mixb", 0f), ("cutoff", 0.3f), ("reso", 0.35f), ("fenvamt", 0.6f), ("fdecay", 0.35f), ("fsustain", 0f), ("adecay", 0.45f), ("asustain", 0f), ("arelease", 0.3f), ("voicemode", 1f));
        Inst("pentad", 14, "Rubber Bass",     ("oaoct", 0.333f), ("oboct", 0.333f), ("cutoff", 0.28f), ("reso", 0.6f), ("fenvamt", 0.55f), ("fdecay", 0.38f), ("fsustain", 0.1f), ("voicemode", 1f), ("glide", 0.25f));
        Inst("pentad", 14, "Sub Drone",       ("oaoct", 0f), ("oboct", 0f), ("obsaw", 0f), ("obtri", 1f), ("cutoff", 0.3f), ("fenvamt", 0.1f), ("asustain", 1f), ("arelease", 0.5f));
        Section("Leads");
        Inst("pentad", 14, "Sync Lead",       ("oasync", 1f), ("pmenv", 0.45f), ("pmfreqa", 1f), ("mixb", 0f), ("cutoff", 0.75f), ("reso", 0.2f), ("fenvamt", 0.25f), ("fdecay", 0.55f), ("fsustain", 0.4f), ("aattack", 0.1f), ("asustain", 0.9f), ("arelease", 0.35f), ("voicemode", 1f), ("glide", 0.3f));
        Inst("pentad", 14, "Unison Lead",     ("voicemode", 0.5f), ("unidetune", 0.35f), ("cutoff", 0.62f), ("reso", 0.25f), ("fenvamt", 0.4f), ("fdecay", 0.5f), ("fsustain", 0.5f), ("glide", 0.32f));
        Inst("pentad", 14, "Pulse Lead",      ("oasaw", 0f), ("oapulse", 1f), ("oapw", 0.3f), ("mixb", 0f), ("voicemode", 1f), ("cutoff", 0.66f), ("reso", 0.3f), ("fenvamt", 0.35f), ("glide", 0.3f));
        Inst("pentad", 14, "Screamer",        ("voicemode", 1f), ("reso", 0.75f), ("cutoff", 0.55f), ("fenvamt", 0.5f), ("keytrk", 1f), ("mixa", 1f), ("mixb", 0.9f), ("glide", 0.28f));
        Inst("pentad", 14, "Fifth Lead",      ("obsemi", 0.7917f), ("voicemode", 0.5f), ("unidetune", 0.2f), ("cutoff", 0.64f), ("fenvamt", 0.35f), ("glide", 0.3f));
        Inst("pentad", 14, "Whistle Lead",    ("mixa", 0f), ("mixb", 0f), ("mixnoise", 0.01f), ("reso", 0.93f), ("keytrk", 1f), ("cutoff", 0.62f), ("fenvamt", 0.05f), ("voicemode", 1f), ("glide", 0.3f), ("lfoamt", 0.1f), ("lforate", 0.72f));
        Inst("pentad", 14, "Soft Lead",       ("oasaw", 0f), ("oapulse", 1f), ("oapw", 0.5f), ("obsaw", 0f), ("obtri", 1f), ("cutoff", 0.55f), ("fenvamt", 0.2f), ("aattack", 0.35f), ("glide", 0.25f), ("voicemode", 1f));
        Section("Keys & Plucks");
        Inst("pentad", 14, "Poly Keys",       ("cutoff", 0.48f), ("fenvamt", 0.4f), ("fdecay", 0.55f), ("fsustain", 0.2f), ("adecay", 0.65f), ("asustain", 0.3f), ("arelease", 0.5f), ("velfilt", 0.4f), ("velamp", 0.3f));
        Inst("pentad", 14, "Riley Organ",     ("oasaw", 0f), ("oapulse", 1f), ("oapw", 0.5f), ("obsaw", 0f), ("obpulse", 1f), ("oboct", 1f), ("obpw", 0.35f), ("mixb", 0.5f), ("cutoff", 0.6f), ("reso", 0.15f), ("fenvamt", 0.25f), ("fdecay", 0.35f), ("fsustain", 0.3f), ("adecay", 0.4f), ("asustain", 0.6f), ("arelease", 0.2f), ("drift", 0.15f));
        Inst("pentad", 14, "Clavi",           ("oasaw", 0f), ("oapulse", 1f), ("oapw", 0.2f), ("mixb", 0f), ("cutoff", 0.55f), ("reso", 0.3f), ("fenvamt", 0.5f), ("fdecay", 0.3f), ("fsustain", 0f), ("adecay", 0.45f), ("asustain", 0f), ("arelease", 0.15f), ("keytrk", 0.8f), ("velfilt", 0.5f));
        Inst("pentad", 14, "Bell Keys",       ("obsaw", 0f), ("obtri", 1f), ("oboct", 1f), ("obsemi", 0.7917f), ("mixb", 0f), ("pmoscb", 0.35f), ("pmfreqa", 1f), ("cutoff", 0.7f), ("fenvamt", 0.2f), ("adecay", 0.7f), ("asustain", 0f), ("arelease", 0.6f));
        Inst("pentad", 14, "Harpsi",          ("oapulse", 1f), ("oapw", 0.15f), ("oboct", 1f), ("mixb", 0.4f), ("cutoff", 0.62f), ("reso", 0.2f), ("fenvamt", 0.35f), ("fdecay", 0.45f), ("fsustain", 0f), ("adecay", 0.55f), ("asustain", 0f), ("arelease", 0.45f));
        Inst("pentad", 14, "Marimba Pluck",   ("oasaw", 0f), ("obsaw", 0f), ("obtri", 1f), ("mixa", 0f), ("mixb", 1f), ("cutoff", 0.45f), ("reso", 0.5f), ("fenvamt", 0.5f), ("fdecay", 0.3f), ("fsustain", 0f), ("adecay", 0.45f), ("asustain", 0f), ("arelease", 0.35f), ("keytrk", 1f));
        Section("Brass");
        Inst("pentad", 14, "Poly Brass",      ("obfine", 0.53f), ("cutoff", 0.42f), ("reso", 0.15f), ("fenvamt", 0.55f), ("fattack", 0.45f), ("fdecay", 0.55f), ("fsustain", 0.45f), ("frelease", 0.45f), ("aattack", 0.35f), ("adecay", 0.5f), ("asustain", 0.9f), ("arelease", 0.45f));
        Inst("pentad", 14, "Soft Horns",      ("obfine", 0.52f), ("cutoff", 0.38f), ("fenvamt", 0.45f), ("fattack", 0.6f), ("fdecay", 0.6f), ("fsustain", 0.5f), ("aattack", 0.55f), ("asustain", 0.9f), ("arelease", 0.5f), ("drift", 0.35f));
        Inst("pentad", 14, "Brass Stab",      ("cutoff", 0.40f), ("reso", 0.2f), ("fenvamt", 0.6f), ("fattack", 0.2f), ("fdecay", 0.45f), ("fsustain", 0.15f), ("aattack", 0.05f), ("adecay", 0.5f), ("asustain", 0.4f), ("arelease", 0.3f));
        Inst("pentad", 14, "Octave Brass",    ("oboct", 0.333f), ("mixb", 0.7f), ("cutoff", 0.45f), ("fenvamt", 0.5f), ("fattack", 0.4f), ("fdecay", 0.55f), ("fsustain", 0.5f), ("aattack", 0.3f), ("asustain", 0.9f));
        Inst("pentad", 14, "Sync Brass",      ("oasync", 1f), ("oasemi", 0.625f), ("pmenv", 0.35f), ("pmfreqa", 1f), ("cutoff", 0.5f), ("fenvamt", 0.4f), ("fattack", 0.3f), ("fdecay", 0.55f), ("fsustain", 0.4f), ("aattack", 0.2f));
        Section("Textures & FX");
        Inst("pentad", 14, "Poly-Mod Bells",  ("obsaw", 0f), ("obtri", 1f), ("oboct", 1f), ("obfine", 0.6f), ("mixb", 0f), ("pmoscb", 0.45f), ("pmfreqa", 1f), ("cutoff", 0.75f), ("fenvamt", 0.1f), ("adecay", 0.7f), ("asustain", 0.1f), ("arelease", 0.7f));
        Inst("pentad", 14, "Metallic Clang",  ("obsaw", 0f), ("obpulse", 1f), ("obsemi", 0.75f), ("mixb", 0.2f), ("pmoscb", 0.7f), ("pmfreqa", 1f), ("pmfilter", 1f), ("cutoff", 0.6f), ("reso", 0.4f), ("fenvamt", 0.3f), ("fdecay", 0.5f), ("fsustain", 0f), ("adecay", 0.55f), ("asustain", 0f), ("arelease", 0.5f));
        Inst("pentad", 14, "Env Sync Sweep",  ("oasync", 1f), ("pmenv", 0.6f), ("pmfreqa", 1f), ("mixb", 0f), ("fattack", 0.5f), ("fdecay", 0.7f), ("fsustain", 0f), ("cutoff", 0.7f), ("fenvamt", 0.2f), ("asustain", 0.9f));
        Inst("pentad", 14, "Laser Zap",       ("pmenv", 0.8f), ("pmfreqa", 1f), ("mixb", 0f), ("fdecay", 0.35f), ("fsustain", 0f), ("adecay", 0.4f), ("asustain", 0f), ("cutoff", 0.8f), ("fenvamt", 0.1f));
        Inst("pentad", 14, "Wind & Surf",     ("mixa", 0f), ("mixb", 0f), ("mixnoise", 1f), ("noisecolor", 1f), ("cutoff", 0.45f), ("reso", 0.6f), ("keytrk", 0f), ("wmfilter", 1f), ("wmfreqa", 0f), ("wmfreqb", 0f), ("lfoamt", 0.5f), ("lforate", 0.35f), ("aattack", 0.75f), ("asustain", 1f), ("arelease", 0.8f));
        Inst("pentad", 14, "Lo-Freq Growl",   ("oblofreq", 1f), ("obkbd", 0f), ("obsaw", 0f), ("obtri", 1f), ("mixb", 0f), ("pmoscb", 0.35f), ("pmfreqa", 1f), ("pmfilter", 1f), ("cutoff", 0.5f), ("reso", 0.4f));
        Inst("pentad", 14, "Random Computer", ("oasaw", 0f), ("oapulse", 1f), ("lfotri", 0f), ("lfosaw", 1f), ("lfosquare", 1f), ("lforate", 0.75f), ("lfoamt", 0.8f), ("wmfilter", 1f), ("cutoff", 0.6f), ("reso", 0.5f));
        Inst("pentad", 14, "Dive Bomb",       ("oasync", 1f), ("pmenv", 1f), ("pmfreqa", 1f), ("mixb", 0f), ("fattack", 0.8f), ("fdecay", 0.85f), ("fsustain", 0f), ("cutoff", 0.6f), ("reso", 0.3f), ("glide", 0.8f), ("glidemode", 0.5f));

        // ---- Nota Consort (kind 15) — paraphonic semi-modular. Octave 32'/16'/8'/4'/2' =
        //      0/.25/.5/.75/1; freq .5 = 0 (±7 st); wave tri/saw/square/pulse = 0/.333/.667/1;
        //      voice mode Mono/Duo/Para = 0/.5/1 (+ truepoly); filter HP/LP ser, LP/LP st, HP/LP st
        //      = 0/.5/1; cutoff v = log10(Hz/20)/3; spacing .5 + oct/6; env amount .5 + d/20.
        //      ConsortSeq(types, pitches) writes the 16 steps ('n' note, 'r' ratchet, 't' tie,
        //      '.' rest); Cab(slot, source, dest, depth) patches a cable (jack indices, Consort.h).
        Section("Pads");
        Inst("consort", 15, "Stereo Consort", Cat(P(("o2freq", 0.505f), ("o3oct", 0.25f), ("o3wave", 0.667f), ("o4oct", 0.75f), ("o4wave", 1f), ("pw", 0.42f),
            ("mix1", 0.88f), ("mix2", 0.74f), ("mix3", 0.64f), ("mix4", 0.5f), ("filtmode", 0.5f), ("cutoff", 0.497f), ("reso", 0.35f), ("spacing", 0.667f), ("fenvamt", 0.72f),
            ("fattack", 0.25f), ("fdecay", 0.6f), ("fsustain", 0.46f), ("frelease", 0.6f), ("aattack", 0.3f), ("adecay", 0.68f), ("asustain", 0.72f), ("arelease", 0.66f),
            ("drift", 0.34f), ("glide", 0.519f), ("glidetype", 1f), ("lfopitch", 0.546f), ("lforate", 0.6f), ("lfodest", 1f),
            ("dlymix", 0.3f), ("dlyfb", 0.5f), ("dlytime", 0.678f), ("dlyspacing", 0.63f), ("dlyping", 1f))));
        Inst("consort", 15, "Para Strings", ("o2freq", 0.507f), ("o3freq", 0.493f), ("o4freq", 0.511f), ("filtmode", 0.5f), ("cutoff", 0.56f), ("reso", 0.1f), ("spacing", 0.583f),
            ("fenvamt", 0.62f), ("fattack", 0.7f), ("fdecay", 0.75f), ("fsustain", 0.6f), ("frelease", 0.75f), ("aattack", 0.72f), ("adecay", 0.7f), ("asustain", 0.9f), ("arelease", 0.78f),
            ("drift", 0.45f), ("lforate", 0.36f), ("lfopitch", 0.54f), ("dlymix", 0.22f), ("dlydigital", 1f), ("dlyping", 0f), ("dlytime", 0.72f), ("dlyfb", 0.35f));
        Inst("consort", 15, "Spread Voicing", ("o1oct", 0.25f), ("o4oct", 0.75f), ("o3wave", 0.667f), ("cutoff", 0.6f), ("fenvamt", 0.62f), ("fdecay", 0.62f), ("fsustain", 0.45f),
            ("aattack", 0.2f), ("adecay", 0.7f), ("asustain", 0.8f), ("arelease", 0.62f), ("dlymix", 0.25f), ("drift", 0.3f));
        Inst("consort", 15, "Duo Sync Pad", Cat(P(("voicemode", 0.5f), ("o2sync", 1f), ("o2freq", 0.893f), ("o4freq", 0.505f), ("mix1", 0.5f), ("mix2", 0.85f), ("mix3", 0.7f), ("mix4", 0.6f),
            ("cutoff", 0.58f), ("reso", 0.2f), ("fenvamt", 0.6f), ("aattack", 0.62f), ("asustain", 0.9f), ("arelease", 0.72f), ("lfowave", 0f), ("lforate", 0.25f), ("dlymix", 0.3f)),
            Cab(1, 1, 6, 0.3f)));
        Inst("consort", 15, "Poly Pad", ("truepoly", 1f), ("o2freq", 0.507f), ("o3oct", 0.25f), ("o3wave", 0.667f), ("o4oct", 0.75f), ("o4wave", 0f), ("mix3", 0.55f), ("mix4", 0.45f),
            ("cutoff", 0.5f), ("fenvamt", 0.64f), ("fattack", 0.6f), ("fdecay", 0.7f), ("fsustain", 0.55f), ("frelease", 0.7f), ("aattack", 0.7f), ("asustain", 0.9f), ("arelease", 0.8f),
            ("lfocut", 0.25f), ("lforate", 0.3f), ("drift", 0.4f), ("dlymix", 0.2f));
        Section("Bass");
        Inst("consort", 15, "Ladder Bass", ("voicemode", 0f), ("unison", 0f), ("o1oct", 0.25f), ("o2oct", 0.25f), ("o2freq", 0.507f), ("o3oct", 0f), ("o3wave", 0.667f), ("mix1", 0.9f), ("mix2", 0.8f),
            ("mix3", 0.6f), ("mix4", 0f), ("cutoff", 0.36f), ("reso", 0.3f), ("fenvamt", 0.72f), ("fdecay", 0.5f), ("fsustain", 0.2f), ("frelease", 0.4f),
            ("adecay", 0.55f), ("asustain", 0.8f), ("arelease", 0.35f), ("mixdrive", 1f), ("spacing", 0.5f));
        Inst("consort", 15, "Deep Sub", ("voicemode", 0f), ("unison", 0f), ("o1oct", 0.25f), ("o1wave", 0f), ("o2oct", 0f), ("o2wave", 0.667f), ("mix1", 0.9f), ("mix2", 0.6f), ("mix3", 0f), ("mix4", 0f),
            ("cutoff", 0.3f), ("reso", 0.1f), ("fenvamt", 0.6f), ("fdecay", 0.45f), ("fsustain", 0.3f), ("basscomp", 1f), ("spacing", 0.5f), ("arelease", 0.3f));
        Inst("consort", 15, "Feedback Growl", ("voicemode", 0f), ("unison", 0f), ("o1oct", 0.25f), ("o2oct", 0.25f), ("o2freq", 0.505f), ("mix3", 0f), ("mix4", 0f), ("mixext", 0.6f),
            ("mixdrive", 1f), ("cutoff", 0.42f), ("reso", 0.45f), ("fenvamt", 0.7f), ("fdecay", 0.45f), ("fsustain", 0.35f), ("spacing", 0.55f));
        Inst("consort", 15, "FM Growl", Cat(P(("voicemode", 0f), ("unison", 0f), ("o1oct", 0.25f), ("o4oct", 0.25f), ("mix2", 0f), ("mix3", 0f), ("mix4", 0f), ("cutoff", 0.45f), ("reso", 0.3f),
            ("fenvamt", 0.7f), ("fdecay", 0.5f), ("fsustain", 0.3f), ("mixdrive", 1f)),
            Cab(1, 7, 5, 0.28f)));
        Section("Leads");
        Inst("consort", 15, "Consort Brass", ("o2freq", 0.509f), ("o3freq", 0.491f), ("o4freq", 0.505f), ("cutoff", 0.42f), ("reso", 0.15f), ("fenvamt", 0.78f),
            ("fattack", 0.55f), ("fdecay", 0.6f), ("fsustain", 0.5f), ("frelease", 0.5f), ("aattack", 0.45f), ("asustain", 0.9f), ("arelease", 0.5f),
            ("mixdrive", 1f), ("spacing", 0.55f), ("drift", 0.3f));
        Inst("consort", 15, "Duo Fifths", ("voicemode", 0.5f), ("o2freq", 1f), ("o4freq", 1f), ("cutoff", 0.62f), ("reso", 0.3f), ("fenvamt", 0.68f), ("fdecay", 0.55f), ("fsustain", 0.45f),
            ("glide", 0.434f), ("glidetype", 1f), ("dlymix", 0.28f), ("dlytime", 0.627f));
        Inst("consort", 15, "Unison Lead", ("voicemode", 0f), ("unison", 1f), ("drift", 0.45f), ("o4oct", 0.75f), ("cutoff", 0.62f), ("reso", 0.35f), ("fenvamt", 0.65f), ("fdecay", 0.55f),
            ("fsustain", 0.5f), ("glide", 0.36f), ("glidetype", 0.5f), ("glidegated", 1f), ("lfopitch", 0.565f), ("lforate", 0.64f), ("dlymix", 0.3f), ("dlytime", 0.627f));
        Inst("consort", 15, "Sync Lead", Cat(P(("voicemode", 0f), ("unison", 0f), ("o2sync", 1f), ("o2freq", 0.857f), ("mix1", 0.4f), ("mix2", 0.9f), ("mix3", 0f), ("mix4", 0f),
            ("cutoff", 0.7f), ("fenvamt", 0.62f), ("fdecay", 0.55f), ("fsustain", 0.25f), ("glide", 0.3f), ("dlymix", 0.25f)),
            Cab(1, 2, 6, 0.35f)));
        Inst("consort", 15, "Ladder Whistle", ("voicemode", 0f), ("unison", 0f), ("mix1", 0f), ("mix2", 0f), ("mix3", 0f), ("mix4", 0f), ("mixnoise", 0.02f), ("reso", 1f), ("kbdtrk", 1f),
            ("cutoff", 0.55f), ("fenvamt", 0.5f), ("spacing", 0.667f), ("glide", 0.36f), ("lfocut", 0.12f), ("lforate", 0.7f), ("aattack", 0.3f), ("arelease", 0.5f));
        Inst("consort", 15, "Wheel Wah", Cat(P(("voicemode", 0f), ("cutoff", 0.35f), ("reso", 0.6f), ("fenvamt", 0.55f), ("glide", 0.3f), ("modwheel", 0.4f)),
            Cab(1, 17, 10, 0.8f), Cab(2, 17, 11, 0.6f), Cab(3, 16, 4, 0.1f)));
        Section("Keys & Plucks");
        Inst("consort", 15, "Glass Chords", ("o1wave", 0f), ("o2wave", 1f), ("o2oct", 0.75f), ("o3wave", 0f), ("o4wave", 1f), ("pw", 0.6f), ("filtmode", 1f), ("cutoff", 0.46f),
            ("spacing", 0.833f), ("reso", 0.25f), ("fenvamt", 0.75f), ("fattack", 0f), ("fdecay", 0.55f), ("fsustain", 0.2f), ("frelease", 0.6f),
            ("aattack", 0f), ("adecay", 0.7f), ("asustain", 0.3f), ("arelease", 0.7f), ("lfopwm", 0.3f), ("lforate", 0.45f), ("dlymix", 0.35f), ("dlyfb", 0.45f), ("dlytime", 0.585f));
        Inst("consort", 15, "Poly Keys", ("truepoly", 1f), ("o1wave", 1f), ("o3wave", 1f), ("o3oct", 0.25f), ("mix3", 0.5f), ("mix4", 0.4f), ("pw", 0.5f), ("cutoff", 0.55f), ("fenvamt", 0.75f),
            ("fdecay", 0.55f), ("fsustain", 0.25f), ("aattack", 0.1f), ("adecay", 0.65f), ("asustain", 0.5f), ("arelease", 0.55f), ("velvca", 1f), ("dlymix", 0.25f));
        Section("Sequences");
        Inst("consort", 15, "Ratchet Run", Cat(P(("seqmode", 0.5f), ("seqrate", 0.6f), ("seqswing", 0.24f), ("cutoff", 0.5f), ("reso", 0.4f), ("fenvamt", 0.72f), ("fdecay", 0.45f),
            ("fsustain", 0.15f), ("adecay", 0.5f), ("asustain", 0.3f), ("arelease", 0.35f), ("dlymix", 0.3f), ("dlyfb", 0.45f)),
            ConsortSeq("n.nrnt.nn.rnnt.n", 0, 0, 5, -2, 7, 7, 0, 10, 12, 0, -2, 5, 7, 7, 0, 3)));
        Inst("consort", 15, "Acid Run", Cat(P(("voicemode", 0f), ("unison", 0f), ("seqmode", 0.5f), ("seqrate", 0.6f), ("seqswing", 0.2f), ("o1oct", 0.25f), ("mix1", 0.9f), ("mix2", 0f),
            ("mix3", 0f), ("mix4", 0f), ("cutoff", 0.38f), ("reso", 0.82f), ("fenvamt", 0.82f), ("fdecay", 0.45f), ("fsustain", 0.05f), ("adecay", 0.5f), ("asustain", 0.6f),
            ("glide", 0.3f), ("glidetype", 0.5f), ("glidegated", 1f), ("mixdrive", 1f), ("spacing", 0.5f), ("dlymix", 0.2f)),
            ConsortSeq("nntnrn.nntn.nrtn", 0, 0, 0, 12, 0, 3, 0, -2, 0, 0, 10, 0, 7, 12, 12, 0)));
        Inst("consort", 15, "Arp Cascade", ("seqmode", 1f), ("arpoct", 0.5f), ("seqrate", 0.6f), ("o1wave", 0f), ("o3wave", 0f), ("cutoff", 0.6f), ("fenvamt", 0.7f), ("fdecay", 0.42f),
            ("fsustain", 0.1f), ("adecay", 0.45f), ("asustain", 0.2f), ("arelease", 0.45f), ("dlymix", 0.38f), ("dlyfb", 0.55f), ("dlyping", 1f));
        Inst("consort", 15, "Random Arp", ("seqmode", 1f), ("seqorder", 1f), ("arpoct", 1f), ("seqrate", 0.8f), ("lfowave", 0.8f), ("lfosync", 1f), ("lforate", 0.846f), ("lfocut", 0.45f),
            ("cutoff", 0.5f), ("reso", 0.35f), ("fdecay", 0.4f), ("fsustain", 0.1f), ("adecay", 0.42f), ("asustain", 0.15f), ("dlymix", 0.35f), ("dlydigital", 1f));
        Inst("consort", 15, "Latch Sequence", Cat(P(("seqmode", 0.5f), ("seqlatch", 1f), ("seqrate", 0.2f), ("seqlen", 0.733f), ("cutoff", 0.52f), ("fenvamt", 0.62f), ("fattack", 0.3f),
            ("fdecay", 0.6f), ("aattack", 0.3f), ("adecay", 0.65f), ("asustain", 0.5f), ("arelease", 0.6f), ("dlymix", 0.3f), ("drift", 0.4f)),
            ConsortSeq("ntn.nrntn.nt....", 0, 0, 7, 0, 3, 5, 10, 10, 12, 0, 7, 7, 0, 0, 0, 0)));
        Inst("consort", 15, "Trance Gate", Cat(P(("lfowave", 0.6f), ("lfosync", 1f), ("lforate", 0.846f), ("cutoff", 0.55f), ("fenvamt", 0.6f), ("aattack", 0.2f), ("adecay", 0.45f),
            ("asustain", 0.6f), ("arelease", 0.3f), ("dlymix", 0.3f)),
            Cab(1, 1, 3, 1f)));
        Section("Textures & FX");
        Inst("consort", 15, "Patched Drift", Cat(P(("lfowave", 1f), ("lforate", 0.36f), ("drift", 0.6f), ("cutoff", 0.52f), ("fenvamt", 0.62f), ("aattack", 0.4f), ("adecay", 0.7f),
            ("asustain", 0.8f), ("arelease", 0.7f), ("dlymix", 0.35f), ("dlyfb", 0.5f)),
            Cab(1, 1, 7, 0.14f), Cab(2, 2, 16, 0.38f), Cab(3, 6, 14, 0.48f)));
        Inst("consort", 15, "Ring Bells", Cat(P(("truepoly", 1f), ("o1wave", 0f), ("o3wave", 0f), ("o3oct", 0.75f), ("o3freq", 0.736f), ("mix1", 0.9f), ("mix2", 0f), ("mix3", 0f), ("mix4", 0f),
            ("cutoff", 0.8f), ("fenvamt", 0.5f), ("adecay", 0.7f), ("asustain", 0f), ("arelease", 0.7f), ("dlymix", 0.3f)),
            Cab(1, 6, 14, 0.95f)));
        Inst("consort", 15, "Wind Noise", Cat(P(("reso", 0.85f), ("kbdtrk", 1f), ("lfowave", 1f), ("lforate", 0.3f), ("lfocut", 0.55f), ("aattack", 0.6f), ("arelease", 0.75f),
            ("cutoff", 0.5f), ("fenvamt", 0.5f), ("spacing", 0.667f), ("dlymix", 0.3f)),
            Cab(1, 8, 13, 1f)));
        Inst("consort", 15, "Touch Stereo", Cat(P(("truepoly", 1f), ("velvca", 1f), ("spacing", 0.5f), ("cutoff", 0.35f), ("fenvamt", 0.6f), ("fdecay", 0.5f), ("fsustain", 0.2f),
            ("adecay", 0.6f), ("asustain", 0.4f), ("arelease", 0.5f)),
            Cab(1, 13, 11, 1f), Cab(2, 15, 10, 0.7f)));
        Inst("consort", 15, "Delay Warp", Cat(P(("lfowave", 0f), ("lforate", 0.28f), ("dlymix", 0.5f), ("dlyfb", 0.7f), ("dlytime", 0.72f), ("cutoff", 0.58f), ("fenvamt", 0.7f),
            ("fdecay", 0.5f), ("fsustain", 0.15f), ("adecay", 0.55f), ("asustain", 0.3f)),
            Cab(1, 1, 16, 0.4f)));

        AddFossilPresets();

        // ---- Nota Keys (kind 16) — modelled electric piano. Model Tine/Suitcase/Reed/Clav =
        //      0/.333/.667/1; sym .5 = centred (bipolar); dist 0 = close (bark) .. 1 = far (clean);
        //      pupos (Clav) Upper/Both/Lower = 0/.5/1; cab Off/Suitcase/Combo/DI = 0/.333/.667/1;
        //      tremmode Mono/Stereo = 0/1; tremrate free v = ln(Hz/0.5)/ln 30 (4.5 Hz = .646),
        //      tempo (tremsync 1) = division/7 over 1/1,1/2,1/4,1/8,1/8T,1/16,1/16T,1/32;
        //      phaserrate v = ln(Hz/0.05)/ln 100. Unnamed params keep the Init ("Mk I Stage").
        Section("Basics");
        Inst("keys", 16, "Mk I Stage",       ("model", 0f));
        Inst("keys", 16, "Suitcase Init",    ("model", 0.333f), ("sym", 0.64f), ("dist", 0.46f), ("cab", 0.333f), ("tremon", 1f), ("tremmode", 1f));
        Inst("keys", 16, "200A Classic",     ("model", 0.667f), ("sym", 0.5f), ("dist", 0.28f), ("cab", 0.667f), ("bass", 0.55f), ("treble", 0.5f));
        Inst("keys", 16, "D6 Funk",          ("model", 1f), ("sym", 0.5f), ("dist", 0.5f), ("pupos", 0.5f), ("damper", 0.85f), ("drive", 0.3f));
        Section("Tine");
        Inst("keys", 16, "Ballad Tine",      ("hard", 0.35f), ("velhard", 0.7f), ("bright", 0.4f), ("decay", 0.65f), ("dist", 0.55f), ("sym", 0.56f), ("choruson", 1f), ("chorusmix", 0.25f), ("age", 0.1f));
        Inst("keys", 16, "Bark Lead",        ("hard", 0.75f), ("velhard", 0.8f), ("dist", 0.12f), ("sym", 0.72f), ("drive", 0.55f), ("bright", 0.6f), ("treble", 0.56f));
        Inst("keys", 16, "Glass Tine",       ("hard", 0.8f), ("bright", 0.85f), ("keybright", 0.7f), ("body", 0.35f), ("dist", 0.7f), ("sym", 0.52f), ("choruson", 1f), ("chorusmix", 0.4f), ("treble", 0.58f));
        Inst("keys", 16, "Mellow Mk II",     ("hard", 0.3f), ("bright", 0.3f), ("body", 0.7f), ("dist", 0.6f), ("sym", 0.55f), ("drive", 0.2f), ("treble", 0.4f), ("decay", 0.6f));
        Inst("keys", 16, "Neo-Soul Tine",    ("hard", 0.45f), ("velhard", 0.75f), ("dist", 0.35f), ("sym", 0.64f), ("phaseron", 1f), ("phaserrate", 0.3f), ("phaserdepth", 0.5f), ("age", 0.25f), ("bass", 0.66f));
        Inst("keys", 16, "Phase Ninety",     ("phaseron", 1f), ("phaserrate", 0.4515f), ("phaserdepth", 0.7f), ("dist", 0.38f));
        Inst("keys", 16, "Chorus Tine",      ("choruson", 1f), ("chorusmix", 0.55f), ("bright", 0.55f), ("dist", 0.45f));
        Inst("keys", 16, "Dry & Close",      ("hard", 0.55f), ("dist", 0.2f), ("sym", 0.66f), ("preon", 0f), ("noise", 0.35f), ("relnoise", 0.4f));
        Inst("keys", 16, "Worn Tines",       ("age", 0.7f), ("stretch", 0.5f), ("decay", 0.4f), ("noise", 0.4f), ("relnoise", 0.45f), ("dist", 0.32f), ("sym", 0.7f), ("tune", 0.47f));
        Inst("keys", 16, "Tine Bells",       ("hard", 0.9f), ("bright", 1f), ("keybright", 0.8f), ("body", 0.25f), ("decay", 0.75f), ("dist", 0.8f), ("sym", 0.5f), ("choruson", 1f), ("chorusmix", 0.35f));
        Section("Suitcase");
        Inst("keys", 16, "Suitcase Stereo",  ("model", 0.333f), ("sym", 0.64f), ("dist", 0.46f), ("cab", 0.333f), ("tremon", 1f), ("tremrate", 0.646f), ("choruson", 1f), ("chorusmix", 0.35f));
        Inst("keys", 16, "Slow Pan",         ("model", 0.333f), ("cab", 0.333f), ("tremon", 1f), ("tremrate", 0.408f), ("tremdepth", 0.7f), ("sym", 0.62f), ("dist", 0.5f));
        Inst("keys", 16, "Fast Pan",         ("model", 0.333f), ("cab", 0.333f), ("tremon", 1f), ("tremrate", 0.776f), ("tremdepth", 0.55f), ("sym", 0.64f), ("dist", 0.46f));
        Inst("keys", 16, "Synced Eighths",   ("model", 0.333f), ("cab", 0.333f), ("tremon", 1f), ("tremsync", 1f), ("tremrate", 0.4286f), ("tremdepth", 0.65f), ("sym", 0.64f), ("dist", 0.46f));
        Inst("keys", 16, "Late Night Case",  ("model", 0.333f), ("cab", 0.333f), ("hard", 0.3f), ("bright", 0.35f), ("body", 0.7f), ("dist", 0.58f), ("tremon", 1f), ("tremrate", 0.527f), ("tremdepth", 0.35f), ("drive", 0.25f), ("treble", 0.4f));
        Inst("keys", 16, "Growl Case",       ("model", 0.333f), ("cab", 0.333f), ("hard", 0.7f), ("velhard", 0.85f), ("dist", 0.15f), ("sym", 0.74f), ("drive", 0.6f), ("tremon", 1f), ("tremdepth", 0.4f));
        Inst("keys", 16, "Mono Trem Case",   ("model", 0.333f), ("cab", 0.333f), ("tremon", 1f), ("tremmode", 0f), ("tremrate", 0.62f), ("tremdepth", 0.55f), ("sym", 0.64f), ("dist", 0.46f));
        Inst("keys", 16, "Dream Case",       ("model", 0.333f), ("cab", 0.333f), ("tremon", 1f), ("tremrate", 0.45f), ("tremdepth", 0.5f), ("choruson", 1f), ("chorusmix", 0.6f), ("phaseron", 1f), ("phaserrate", 0.25f), ("phaserdepth", 0.5f), ("decay", 0.7f), ("damper", 0.5f));
        Section("Reed");
        Inst("keys", 16, "Reed Bark",        ("model", 0.667f), ("cab", 0.667f), ("dist", 0.12f), ("sym", 0.55f), ("hard", 0.7f), ("velhard", 0.85f), ("drive", 0.5f));
        Inst("keys", 16, "School Reed",      ("model", 0.667f), ("cab", 0.667f), ("dist", 0.35f), ("sym", 0.5f), ("hard", 0.45f), ("age", 0.35f), ("noise", 0.35f));
        Inst("keys", 16, "Reed Tremolo",     ("model", 0.667f), ("cab", 0.667f), ("dist", 0.28f), ("sym", 0.5f), ("tremon", 1f), ("tremmode", 0f), ("tremrate", 0.62f), ("tremdepth", 0.5f));
        Inst("keys", 16, "Soft Reed",        ("model", 0.667f), ("cab", 0.667f), ("hard", 0.25f), ("bright", 0.35f), ("dist", 0.5f), ("sym", 0.5f), ("drive", 0.2f), ("treble", 0.42f));
        Inst("keys", 16, "Reed Phaser",      ("model", 0.667f), ("cab", 0.667f), ("dist", 0.25f), ("sym", 0.5f), ("phaseron", 1f), ("phaserrate", 0.35f), ("phaserdepth", 0.65f));
        Inst("keys", 16, "Bright Reed",      ("model", 0.667f), ("bright", 0.75f), ("keybright", 0.7f), ("dist", 0.3f), ("sym", 0.5f), ("treble", 0.6f));
        Inst("keys", 16, "Overdriven Reed",  ("model", 0.667f), ("cab", 0.667f), ("dist", 0.1f), ("sym", 0.6f), ("drive", 0.85f), ("bass", 0.58f), ("treble", 0.55f));
        Inst("keys", 16, "Reed Chorus",      ("model", 0.667f), ("cab", 0.667f), ("dist", 0.32f), ("sym", 0.5f), ("choruson", 1f), ("chorusmix", 0.5f));
        Section("Clav");
        Inst("keys", 16, "D6 Bright",        ("model", 1f), ("pupos", 0f), ("bright", 0.7f), ("sym", 0.5f), ("dist", 0.45f), ("damper", 0.9f));
        Inst("keys", 16, "Clav Lower",       ("model", 1f), ("pupos", 1f), ("body", 0.65f), ("bright", 0.4f), ("sym", 0.5f), ("dist", 0.5f));
        Inst("keys", 16, "Funk Drive",       ("model", 1f), ("pupos", 0.5f), ("hard", 0.8f), ("velhard", 0.8f), ("drive", 0.55f), ("sym", 0.5f), ("dist", 0.5f), ("phaseron", 1f), ("phaserrate", 0.5f), ("phaserdepth", 0.5f));
        Inst("keys", 16, "Muted Clav",       ("model", 1f), ("damper", 1f), ("decay", 0.25f), ("bright", 0.35f), ("hard", 0.4f), ("sym", 0.5f), ("dist", 0.5f));
        Inst("keys", 16, "Clav Phaser",      ("model", 1f), ("pupos", 0f), ("phaseron", 1f), ("phaserrate", 0.4f), ("phaserdepth", 0.7f), ("sym", 0.5f), ("dist", 0.5f));
        Inst("keys", 16, "Clav Combo",       ("model", 1f), ("cab", 0.667f), ("drive", 0.5f), ("sym", 0.5f), ("dist", 0.35f));
        Section("Character");
        Inst("keys", 16, "Lo-Fi Keys",       ("age", 0.8f), ("tune", 0.46f), ("drive", 0.5f), ("cab", 0.667f), ("treble", 0.3f), ("bass", 0.58f), ("noise", 0.45f), ("tremon", 1f), ("tremmode", 0f), ("tremrate", 0.35f), ("tremdepth", 0.2f));
        Inst("keys", 16, "Detuned Tape",     ("age", 1f), ("stretch", 0.8f), ("choruson", 1f), ("chorusmix", 0.7f), ("tremon", 1f), ("tremmode", 0f), ("tremrate", 0.2f), ("tremdepth", 0.15f), ("cab", 0.333f));
        Inst("keys", 16, "Toy Box",          ("model", 0.667f), ("hard", 1f), ("bright", 1f), ("decay", 0.3f), ("body", 0.2f), ("keybright", 0.9f), ("cab", 0.667f), ("dist", 0.4f), ("sym", 0.5f));
        Inst("keys", 16, "Ambient Tine",     ("hard", 0.2f), ("velhard", 0.5f), ("decay", 1f), ("damper", 0.2f), ("choruson", 1f), ("chorusmix", 0.65f), ("phaseron", 1f), ("phaserrate", 0.2f), ("phaserdepth", 0.4f), ("tremon", 1f), ("tremrate", 0.4f), ("tremdepth", 0.35f));

        // ---- Nota Mosaic (kind 17) — multisample. Each preset loads a factory multisample
        //      (MosaicSources: rendered once into the data folder, mapped by its file names);
        //      Init keeps the loaded program and resets the sound. Pack presets (installed sample
        //      packs, "Create multisample") live under Nota Mosaic → Packs, not here. Release /
        //      decay 2 ms·3000^v (.69 ≈ 0.5 s, .83 ≈ 1.5 s, .91 ≈ 3 s); attack 0.5 ms·8000^v
        //      (.71 ≈ 0.3 s); cutoff 20 Hz·1000^v (.67 ≈ 2 kHz); Vel Curve .5 linear (< .5 soft).
        Inst("mosaic", 17, "Init");
        Section("Keys");
        Mos("Felt Piano",        "felt-piano",    ("release", 0.75f), ("velamount", 0.8f));
        Mos("Felt Piano Soft",   "felt-piano",    ("release", 0.72f), ("velamount", 0.75f), ("velcurve", 0.35f), ("filtertype", 1f / 3f), ("cutoff", 0.62f), ("keytrack", 0.5f), ("relvol", 0.6f));
        Mos("Felt Piano Bright", "felt-piano",    ("release", 0.72f), ("velamount", 0.85f), ("velcurve", 0.65f), ("relvol", 0.7f));
        Mos("Music Box",         "music-box",     ("release", 0.78f), ("velamount", 0.6f));
        Section("Mallets & Plucks");
        Mos("Glass Mallets",     "glass-mallets", ("release", 0.76f), ("velamount", 0.75f));
        Mos("Nylon Guitar",      "nylon",         ("release", 0.66f), ("velamount", 0.8f));
        Mos("Brass Pluck",       "brass-pluck",   ("release", 0.55f), ("velamount", 0.8f));
        Mos("Brass Lead",        "brass-pluck",   ("voicemode", 0.5f), ("glide", 0.54f), ("release", 0.5f), ("velamount", 0.6f));
        Section("Pads");
        Mos("Warm Pad",          "warm-pad",      ("attack", 0.71f), ("release", 0.85f), ("velamount", 0.4f));
        Mos("Warm Pad Filtered", "warm-pad",      ("attack", 0.8f), ("release", 0.9f), ("velamount", 0.4f), ("filtertype", 1f / 3f), ("cutoff", 0.55f), ("envcutoff", 1f), ("envamount", 0.7f));

        // ---- Nota Twin (kind 18) — two-part morphing analog poly (specs/055). Tw(name, a, b) writes
        //      the Lower part: `a` is side A, side B is A with `b` laid over it, so Morph travels
        //      from one sound to a related one. Bare ids are side params ("ldcut" → lo.a.ldcut /
        //      lo.b.ldcut); "lo.*" ids are side-less part params.
        //      Wave tri/saw/square = 0/.5/1; coarse v = (st + 24)/48; fine .5 + cents/100;
        //      cutoff v = log10(Hz/20)/3; env amount .5 + oct/16; attack v = ln(s/0.0005)/ln(20000);
        //      decay / release v = ln(s/0.003)/ln(5000); route 0 series … 1 parallel; Filter (bal)
        //      0 multimode … 1 ladder; voice mode Poly/Mono/Legato/Unison = 0/⅓/⅔/1.
        Section("Pads");
        Tw("Warm Two-Filter Pad", P(("lo.vol", 0.6f), ("o2level", 0.8f), ("o2fine", 0.57f), ("o1bal", 0.4f), ("o2bal", 0.7f), ("route", 0.6f),
                ("mmcut", 0.625f), ("mmres", 0.2f), ("ldcut", 0.593f), ("ldres", 0.2f), ("ldenv", 0.6f), ("mmenv", 0.58f),
                ("fenva", 0.6f), ("fenvd", 0.65f), ("fenvs", 0.4f), ("aenva", 0.62f), ("aenvr", 0.7f), ("drift", 0.4f), ("spread", 0.6f)),
            P(("ldcut", 0.78f), ("mmcut", 0.8f), ("mmres", 0.45f), ("o1wave", 0.75f), ("o2wave", 0.25f), ("route", 0.2f), ("aenva", 0.45f)));
        Tw("Glass Pad", P(("o1wave", 0f), ("o1metal", 0.35f), ("o2wave", 0f), ("o2coarse", 0.75f), ("o2level", 0.5f),
                ("o1bal", 0f), ("o2bal", 0f), ("route", 1f), ("mmmode", 0.33f), ("mmcut", 0.7f), ("mmres", 0.35f),
                ("aenva", 0.66f), ("aenvr", 0.76f), ("spread", 0.7f), ("drift", 0.3f)),
            P(("o1metal", 0.8f), ("o2metal", 0.5f), ("mmmode", 0.6f), ("mmres", 0.6f), ("mmcut", 0.8f)));
        Section("Keys");
        Tw("Poly Keys", P(("o2wave", 0.75f), ("o2level", 0.5f), ("ldcut", 0.45f), ("ldenv", 0.72f), ("fenvd", 0.45f),
                ("fenvs", 0.2f), ("fenvvel", 0.6f), ("aenvd", 0.55f), ("aenvs", 0.4f), ("aenvr", 0.45f), ("aenvvel", 0.7f)),
            P(("ldcut", 0.62f), ("ldres", 0.4f), ("fenvd", 0.35f), ("o2coarse", 0.75f), ("aenvs", 0.2f)));
        Tw("Metal Keys", P(("o1wave", 0f), ("o1metal", 0.5f), ("ldcut", 0.7f), ("ldenv", 0.62f), ("fenvd", 0.5f),
                ("fenvs", 0.3f), ("aenvd", 0.6f), ("aenvs", 0.3f), ("aenvr", 0.5f), ("aenvvel", 0.6f)),
            P(("o1metal", 0.9f), ("fm21", 0.35f), ("o2coarse", 0.75f), ("ldcut", 0.85f)));
        Section("Brass");
        Tw("Twin Brass", P(("lo.vol", 0.62f), ("o2level", 1f), ("o1fine", 0.45f), ("o2fine", 0.55f), ("ldcut", 0.4f), ("ldres", 0.15f),
                ("ldenv", 0.7f), ("fenva", 0.4f), ("fenvd", 0.5f), ("fenvs", 0.55f), ("aenva", 0.3f), ("aenvs", 0.85f), ("aenvr", 0.45f)),
            P(("ldcut", 0.55f), ("ldenv", 0.74f), ("fenva", 0.3f), ("drive", 0.35f)));
        Section("Bass");
        Tw("Steiner Bass", P(("lo.voicemode", 1f / 3f), ("lo.glide", 0.3f), ("o1coarse", 0.25f), ("o1wave", 0.75f), ("o1bal", 0f),
                ("route", 1f), ("mmcut", 0.45f), ("mmres", 0.55f), ("mmenv", 0.75f), ("fenvd", 0.45f), ("fenvs", 0.1f), ("drive", 0.4f)),
            P(("mmmode", 0.33f), ("mmres", 0.75f), ("mmenv", 0.85f), ("drive", 0.6f)));
        Tw("Ladder Sub Bass", P(("lo.voicemode", 1f / 3f), ("o1coarse", 0.25f), ("o2coarse", 0f), ("o2level", 0.6f), ("ldcut", 0.35f),
                ("ldres", 0.3f), ("ldenv", 0.62f), ("fenvd", 0.4f), ("fenvs", 0.2f), ("aenvr", 0.3f)),
            P(("ldcut", 0.48f), ("ldres", 0.55f), ("ldslope", 0f), ("brute", 0.3f)));
        Section("Leads");
        Tw("Sync Lead", P(("lo.voicemode", 2f / 3f), ("lo.glide", 0.35f), ("sync", 1f), ("o2coarse", 0.75f), ("o2level", 1f), ("o1level", 0.3f),
                ("ldcut", 0.7f), ("ldenv", 0.6f), ("fenvd", 0.5f), ("vibamt", 0.3f), ("lfo1rate", 0.72f)),
            P(("o2coarse", 0.95f), ("fmfilt", 0.3f), ("ldres", 0.35f)));
        Tw("Brute Lead", P(("lo.voicemode", 1f), ("unidetune", 0.35f), ("brute", 0.6f), ("drive", 0.35f), ("ldcut", 0.6f),
                ("ldres", 0.45f), ("o2level", 0.7f), ("o2wave", 1f), ("vibamt", 0.25f)),
            P(("brute", 0.9f), ("drive", 0.6f), ("ldcut", 0.75f), ("unidetune", 0.55f)));
        Section("Plucks");
        Tw("Twin Pluck", P(("o2wave", 1f), ("o2level", 0.5f), ("ldcut", 0.3f), ("ldres", 0.35f), ("ldenv", 0.8f), ("fenvd", 0.38f),
                ("fenvs", 0f), ("aenvd", 0.45f), ("aenvs", 0f), ("aenvr", 0.45f), ("spread", 0.5f)),
            P(("fenvd", 0.55f), ("aenvd", 0.6f), ("o1wave", 0f), ("o1metal", 0.4f), ("ldres", 0.55f)));
        Section("FX");
        Tw("Noise Sweep", P(("lo.vol", 0.6f), ("o1level", 0f), ("noiselevel", 1f), ("noisebal", 0f), ("route", 1f), ("mmres", 0.85f), ("mmmode", 0.33f),
                ("mmcut", 0.35f), ("mmenv", 0.9f), ("fenva", 0.8f), ("fenvd", 0.85f), ("aenva", 0.5f), ("aenvr", 0.8f)),
            P(("mmmode", 0.9f), ("noisecolor", 0.9f), ("mmcut", 0.55f)));
        Tw("FM Bell", P(("o1wave", 0f), ("fm21", 0.55f), ("o2coarse", 0.896f), ("o2level", 0f), ("ldcut", 0.9f),
                ("aenvd", 0.7f), ("aenvs", 0f), ("aenvr", 0.7f), ("aenvvel", 0.6f)),
            P(("fm21", 0.8f), ("o2coarse", 0.75f), ("o1metal", 0.3f)));

        Section("Pads");
        Tw("Slow Bloom", Cat(P(("o2level", 0.7f), ("o2fine", 0.56f), ("ldcut", 0.42f), ("ldres", 0.25f), ("ldenv", 0.62f), ("fenva", 0.84f), ("fenvd", 0.8f),
                ("fenvs", 0.6f), ("aenva", 0.84f), ("aenvr", 0.74f), ("spread", 0.7f), ("drift", 0.45f), ("revon", 1f), ("revsize", 0.75f), ("revmix", 0.35f)),
                Rt(7, "LFO 2", "ldcut", 0.08f), P(("lfo2rate", 0.25f))),
            P(("ldcut", 0.7f), ("o1metal", 0.4f), ("o1wave", 0.2f), ("mmcut", 0.75f), ("o1bal", 0.5f), ("route", 0.5f), ("revsize", 0.95f)));
        Tw("Dream Morph Pad", Cat(P(("lo.vol", 0.62f), ("o2level", 0.8f), ("o2coarse", 0.646f), ("o2wave", 0f), ("ldcut", 0.5f), ("aenva", 0.77f), ("aenvr", 0.74f),
                ("modfxon", 1f), ("modfxtype", 1f), ("revon", 1f), ("revsize", 0.8f), ("revmix", 0.4f), ("lfo3rate", 0.15f), ("lfo3mode", 1f)),
                Rt(7, "LFO 3", "Morph", 0.9f)),
            P(("o1wave", 1f), ("o1pw", 0.2f), ("ldcut", 0.75f), ("ldres", 0.45f), ("mmmode", 0.5f), ("mmcut", 0.6f), ("o1bal", 0.3f)));
        Tw("Wide Saws", Cat(P(("lo.vol", 0.55f), ("o2level", 0.9f), ("o1fine", 0.42f), ("o2fine", 0.58f), ("ldcut", 0.6f), ("ldenv", 0.55f),
                ("aenva", 0.55f), ("aenvr", 0.65f), ("spread", 1f), ("drift", 0.6f), ("modfxon", 1f), ("modfxmix", 0.45f))),
            P(("o1fine", 0.35f), ("o2fine", 0.65f), ("ldcut", 0.75f), ("modfxtype", 1f), ("dlyon", 1f), ("dlymix", 0.2f)));
        Section("Keys");
        Tw("Twin EP", Cat(P(("o1wave", 0f), ("o1metal", 0.2f), ("o2wave", 0f), ("o2coarse", 0.75f), ("o2level", 0.25f), ("ldcut", 0.6f), ("ldenv", 0.6f),
                ("fenvd", 0.55f), ("fenvs", 0.1f), ("aenvd", 0.72f), ("aenvs", 0.15f), ("aenvr", 0.5f), ("aenvvel", 0.8f), ("modfxon", 1f), ("modfxtype", 0f)),
                Rt(7, "Velocity", "o1metal", 0.3f)),
            P(("o1metal", 0.45f), ("ldcut", 0.72f), ("modfxtype", 2f / 3f)));
        Tw("Clav Funk", Cat(P(("o1wave", 1f), ("o1pw", 0.12f), ("o1bal", 0f), ("route", 1f), ("mmmode", 0.33f), ("mmcut", 0.6f), ("mmres", 0.4f), ("mmenv", 0.7f),
                ("fenvd", 0.38f), ("fenvs", 0f), ("aenvd", 0.5f), ("aenvs", 0f), ("aenvr", 0.3f), ("aenvvel", 0.8f))),
            P(("o1pw", 0.3f), ("mmmode", 0.0f), ("mmres", 0.6f), ("mmenv", 0.8f)));
        Tw("Drawbar Organ", Cat(P(("o1wave", 0f), ("o2wave", 0f), ("o2coarse", 0.75f), ("o2level", 0.6f), ("noiselevel", 0.02f), ("ldcut", 0.85f),
                ("aenva", 0.15f), ("aenvr", 0.3f), ("aenvvel", 0f), ("modfxon", 1f), ("modfxtype", 1f), ("modfxmix", 0.5f))),
            P(("o2coarse", 0.896f), ("o1metal", 0.25f), ("modfxrate", 0.6f), ("drive", 0.3f)));
        Section("Leads");
        Tw("Mono Saw Lead", Cat(P(("lo.voicemode", 2f / 3f), ("lo.glide", 0.4f), ("o2level", 0.8f), ("o2fine", 0.53f), ("ldcut", 0.62f), ("ldres", 0.3f),
                ("ldenv", 0.6f), ("fenvd", 0.55f), ("vibamt", 0.35f), ("lfo1fade", 0.55f), ("dlyon", 1f), ("dlymix", 0.2f))),
            P(("ldcut", 0.78f), ("drive", 0.4f), ("ldres", 0.45f)));
        Tw("Pressure Lead", Cat(P(("lo.voicemode", 1f / 3f), ("lo.glide", 0.3f), ("o1wave", 0.75f), ("o2level", 0.6f), ("ldcut", 0.5f), ("ldres", 0.35f)),
                Rt(7, "Pressure", "brute", 0.6f), Rt(8, "Pressure", "Vibrato", 0.4f)),
            P(("o1wave", 1f), ("ldcut", 0.65f), ("drive", 0.3f)));
        Tw("Filter FM Scream", Cat(P(("lo.vol", 0.6f), ("lo.voicemode", 2f / 3f), ("o2coarse", 0.646f), ("o2level", 0.4f), ("fmfilt", 0.45f), ("o1bal", 0f),
                ("route", 1f), ("mmcut", 0.55f), ("mmres", 0.65f), ("mmenv", 0.65f), ("fenvd", 0.6f), ("drive", 0.35f))),
            P(("fmfilt", 0.75f), ("mmmode", 0.33f), ("mmres", 0.8f)));
        Section("Bass");
        Tw("Pluck Bass", Cat(P(("lo.voicemode", 1f / 3f), ("o1coarse", 0.25f), ("o2coarse", 0.25f), ("o2wave", 1f), ("o2level", 0.6f), ("ldcut", 0.3f),
                ("ldenv", 0.75f), ("fenvd", 0.38f), ("fenvs", 0f), ("aenvd", 0.55f), ("aenvs", 0.2f), ("aenvr", 0.3f))),
            P(("ldcut", 0.4f), ("ldres", 0.4f), ("fenvd", 0.3f)));
        Tw("Acid Ladder", Cat(P(("lo.voicemode", 2f / 3f), ("lo.glide", 0.3f), ("o1coarse", 0.25f), ("o1wave", 0.5f), ("ldcut", 0.3f), ("ldres", 0.75f),
                ("ldenv", 0.8f), ("fenvd", 0.4f), ("fenvs", 0f), ("fenvvel", 0.8f), ("drive", 0.4f))),
            P(("o1wave", 1f), ("ldres", 0.88f), ("ldenv", 0.88f), ("drive", 0.6f)));
        Tw("Sub Wobble", Cat(P(("lo.voicemode", 1f / 3f), ("o1coarse", 0.25f), ("o2coarse", 0f), ("o2level", 0.5f), ("ldcut", 0.4f), ("ldres", 0.4f),
                ("lfo1sync", 1f), ("lfo1div", 9f / 13f), ("vibamt", 0f), ("lfo1mode", 1f)),
                Rt(7, "LFO 1", "ldcut", 0.25f)),
            P(("lfo1div", 11f / 13f), ("ldres", 0.6f), ("drive", 0.35f)));
        Section("Brass");
        Tw("Brass Section", Cat(P(("lo.vol", 0.6f), ("o2level", 1f), ("o1fine", 0.44f), ("o2fine", 0.56f), ("ldcut", 0.42f), ("ldenv", 0.72f), ("fenva", 0.42f),
                ("fenvd", 0.55f), ("fenvs", 0.5f), ("aenva", 0.35f), ("aenvs", 0.8f), ("aenvr", 0.5f), ("spread", 0.8f), ("revon", 1f), ("revmix", 0.2f))),
            P(("ldcut", 0.55f), ("fenva", 0.3f), ("o1wave", 0.6f), ("o2wave", 0.6f)));
        Tw("Soft Horns", Cat(P(("o1wave", 0.35f), ("o2level", 0.6f), ("ldcut", 0.38f), ("ldenv", 0.6f), ("fenva", 0.6f), ("fenvd", 0.6f), ("fenvs", 0.6f),
                ("aenva", 0.55f), ("aenvr", 0.55f), ("vibamt", 0.2f))),
            P(("ldcut", 0.5f), ("o1wave", 0.5f), ("mmcut", 0.7f), ("o1bal", 0.6f)));
        Section("Strings");
        Tw("String Machine", Cat(P(("lo.vol", 0.62f), ("o2level", 0.8f), ("o2coarse", 0.75f), ("ldcut", 0.55f), ("ldenv", 0.5f), ("aenva", 0.7f), ("aenvr", 0.7f),
                ("modfxon", 1f), ("modfxtype", 1f), ("modfxmix", 0.6f), ("revon", 1f), ("revmix", 0.25f))),
            P(("ldcut", 0.68f), ("o1pw", 0.3f), ("o1wave", 0.6f), ("modfxdepth", 0.75f)));
        Tw("Bowed Cello", Cat(P(("lo.voicemode", 2f / 3f), ("lo.glide", 0.25f), ("o1coarse", 0.25f), ("o2coarse", 0.25f), ("o2level", 0.5f), ("o2fine", 0.55f),
                ("ldcut", 0.5f), ("ldres", 0.15f), ("aenva", 0.6f), ("aenvr", 0.5f), ("vibamt", 0.25f), ("lfo1rate", 0.68f), ("lfo1fade", 0.6f),
                ("noiselevel", 0.05f), ("revon", 1f), ("revmix", 0.2f))),
            P(("ldcut", 0.62f), ("o1metal", 0.2f), ("o1wave", 0.45f)));
        Tw("Pizzicato", Cat(P(("o2level", 0.4f), ("ldcut", 0.4f), ("ldenv", 0.7f), ("fenvd", 0.35f), ("fenvs", 0f), ("aenvd", 0.45f), ("aenvs", 0f), ("aenvr", 0.35f),
                ("aenvvel", 0.7f), ("revon", 1f), ("revmix", 0.3f))),
            P(("o1wave", 0.2f), ("ldcut", 0.52f), ("aenvd", 0.55f)));
        Tw("Morphing Strings", Cat(P(("lo.vol", 0.62f), ("o2level", 0.7f), ("o2fine", 0.56f), ("ldcut", 0.45f), ("aenva", 0.72f), ("aenvr", 0.72f),
                ("modfxon", 1f), ("modfxtype", 1f), ("lfo3rate", 0.1f), ("lfo3mode", 1f)),
                Rt(7, "LFO 3", "Morph", 0.8f)),
            P(("ldcut", 0.72f), ("o1wave", 0.75f), ("o2wave", 0.25f), ("ldres", 0.3f)));
        Section("Plucks");
        Tw("Harp Glass", Cat(P(("o1wave", 0f), ("o1metal", 0.3f), ("ldcut", 0.7f), ("aenvd", 0.62f), ("aenvs", 0f), ("aenvr", 0.6f), ("spread", 0.6f),
                ("dlyon", 1f), ("dlymix", 0.2f), ("revon", 1f), ("revmix", 0.3f))),
            P(("o1metal", 0.6f), ("fm21", 0.25f), ("o2coarse", 0.75f)));
        Tw("Kalimba Metal", Cat(P(("o1wave", 0f), ("o1metal", 0.55f), ("fm21", 0.3f), ("o2coarse", 0.896f), ("o2level", 0f), ("ldcut", 0.8f),
                ("aenvd", 0.55f), ("aenvs", 0f), ("aenvr", 0.5f), ("aenvvel", 0.7f))),
            P(("o1metal", 0.8f), ("fm21", 0.5f)));
        Tw("Muted Pluck", Cat(P(("lo.vol", 0.85f), ("o1wave", 0.75f), ("o2level", 0.5f), ("ldcut", 0.45f), ("ldres", 0.2f), ("ldenv", 0.66f), ("fenvd", 0.36f),
                ("fenvs", 0f), ("aenvd", 0.5f), ("aenvs", 0.05f), ("aenvr", 0.35f))),
            P(("ldcut", 0.52f), ("ldres", 0.45f), ("fenvd", 0.42f)));
        Section("Sequences");
        Tw("S&H Bleeps", Cat(P(("o1wave", 1f), ("o1pw", 0.3f), ("o1bal", 0f), ("route", 1f), ("mmmode", 0.2f), ("mmcut", 0.5f), ("mmres", 0.6f),
                ("lfo2shape", 0.8f), ("lfo2sync", 1f), ("lfo2div", 11f / 13f), ("lfo2mode", 1f), ("dlyon", 1f), ("dlymix", 0.3f)),
                Rt(7, "LFO 2", "mmcut", 0.35f)),
            P(("mmmode", 0.5f), ("mmres", 0.75f), ("lfo2div", 9f / 13f)));
        Tw("Pulse Motion", Cat(P(("o2level", 0.6f), ("o2coarse", 0.646f), ("ldcut", 0.5f), ("ldres", 0.35f), ("lfo2shape", 0.6f), ("lfo2sync", 1f),
                ("lfo2div", 9f / 13f), ("lfo2mode", 1f)),
                Rt(7, "LFO 2", "o1level", -0.5f), Rt(8, "LFO 2", "ldcut", 0.15f)),
            P(("lfo2div", 11f / 13f), ("ldres", 0.55f)));
        Tw("Random Steps", Cat(P(("o1wave", 0.75f), ("ldcut", 0.5f), ("ldres", 0.4f), ("aenvd", 0.5f), ("aenvs", 0.2f), ("dlyon", 1f), ("dlymix", 0.3f)),
                Rt(7, "Random", "ldcut", 0.15f), Rt(8, "Random", "o1wave", 0.4f)),
            P(("ldres", 0.6f), ("m8amt", 0.9f)));
        TwSeq("Berlin Bass Seq", P(("lo.voicemode", 1f / 3f), ("o1coarse", 0.25f), ("o1wave", 0.75f), ("ldcut", 0.35f), ("ldres", 0.45f), ("ldenv", 0.7f),
                ("fenvd", 0.36f), ("fenvs", 0f), ("aenvr", 0.3f), ("dlyon", 1f), ("dlymix", 0.2f)),
            P(("ldcut", 0.5f), ("ldres", 0.65f), ("drive", 0.4f)),
            new[] { "C2:110:60%", "C3:80:40%", "C2:100:60%", "G2:80:40%", "C2:110:60%", "C3:80:40%", "D#2:100:50%", "A#2:80:40%",
                    "C2:110:60%", "C3:80:40%", "C2:100:60%", "G2:80:40%", "F2:110:60%", "D#2:80:40%", "C2:100:60%", "G1:90:50%" });
        TwSeq("Chord Stabs Seq", P(("seq.rate", 0.4f), ("o2level", 0.7f), ("o2fine", 0.55f), ("ldcut", 0.5f), ("ldenv", 0.7f), ("fenvd", 0.4f), ("fenvs", 0f),
                ("aenvd", 0.5f), ("aenvs", 0f), ("revon", 1f), ("revmix", 0.25f)),
            P(("ldcut", 0.65f), ("o1wave", 1f), ("o1pw", 0.3f)),
            new[] { ".", "C3 D#3 G3:100:40%", ".", "C3 D#3 G3:90:40%", ".", "A#2 D3 F3:100:40%", ".", "G#2 C3 D#3:90:60%" });
        TwSeq("Arp Glass Up", P(("seq.kind", 1f), ("arp.mode", 0f), ("arp.oct", 1f / 3f), ("arp.gate", 0.4f), ("o1wave", 0f), ("o1metal", 0.35f),
                ("ldcut", 0.75f), ("aenvd", 0.55f), ("aenvs", 0.1f), ("dlyon", 1f), ("dlymix", 0.3f)),
            P(("o1metal", 0.7f), ("fm21", 0.3f), ("o2coarse", 0.75f)), new[] { "." });
        TwSeq("Arp Random Bells", P(("seq.kind", 1f), ("arp.mode", 0.6f), ("arp.oct", 2f / 3f), ("arp.gate", 0.3f), ("o1wave", 0f), ("fm21", 0.45f),
                ("o2coarse", 0.896f), ("o2level", 0f), ("ldcut", 0.9f), ("aenvd", 0.6f), ("aenvs", 0f), ("revon", 1f), ("revmix", 0.35f)),
            P(("fm21", 0.7f), ("o1metal", 0.3f)), new[] { "." });
        TwSeq("Arp Chord Pulse", P(("seq.kind", 1f), ("seq.rate", 0.4f), ("arp.mode", 1f), ("arp.gate", 0.5f), ("o2level", 0.7f), ("ldcut", 0.55f),
                ("ldenv", 0.65f), ("fenvd", 0.42f), ("fenvs", 0.1f), ("modfxon", 1f), ("modfxtype", 1f)),
            P(("ldcut", 0.7f), ("ldres", 0.4f)), new[] { "." });
        TwSeq("Morph Sequence", P(("o2level", 0.7f), ("o2coarse", 0.75f), ("ldcut", 0.5f), ("ldenv", 0.6f), ("fenvd", 0.45f), ("aenvd", 0.55f), ("aenvs", 0.2f)),
            P(("o1wave", 1f), ("o1pw", 0.25f), ("ldcut", 0.8f), ("ldres", 0.5f)),
            new[] { "C3:100:70%", "C3:90:70%", "G3:100:70%", "C3:90:70%", "D#3:100:70%", "C3:90:70%", "G3:100:70%", "A#3:90:70%" },
            (21, true, new[] { 0f, 0.15f, 0.3f, 0.45f, 0.6f, 0.75f, 0.9f, 1f })); // lane on "lo.morph" (param 21)
        TwSeq("Tied Melody", P(("lo.voicemode", 2f / 3f), ("lo.glide", 0.35f), ("seq.rate", 0.4f), ("o2level", 0.6f), ("ldcut", 0.55f), ("vibamt", 0.25f),
                ("dlyon", 1f), ("dlymix", 0.25f)),
            P(("ldcut", 0.7f), ("o1wave", 0.7f)),
            new[] { "C4:100:tie", "C4:100:60%", "D#4:90:60%", "G4:100:tie", "G4:100:60%", "F4:90:60%", "D#4:90:tie", "D#4:90:80%" });
        TwSeq("Swing Keys Seq", P(("seq.swing", 0.55f), ("o1wave", 0f), ("o1metal", 0.2f), ("ldcut", 0.6f), ("aenvd", 0.6f), ("aenvs", 0.1f), ("aenvvel", 0.7f),
                ("modfxon", 1f)),
            P(("o1metal", 0.45f), ("ldcut", 0.72f)),
            new[] { "C3 E3:100:50%", "G3:70:40%", "A3:90:50%", "G3:70:40%", "F3 A3:100:50%", "C4:70:40%", "E3:90:50%", "D3:70:40%" });

        Section("FX");
        Tw("Rising Tension", Cat(P(("lo.vol", 0.6f), ("o2level", 0.8f), ("o2fine", 0.6f), ("menva", 0.9f), ("menvs", 1f), ("ldcut", 0.4f), ("aenva", 0.6f),
                ("revon", 1f), ("revmix", 0.4f)),
                Rt(7, "Mod env", "Pitch", 0.25f), Rt(8, "Mod env", "ldcut", 0.4f)),
            P(("o1metal", 0.4f), ("ldres", 0.5f)));
        Tw("Wind Morph", Cat(P(("o1level", 0f), ("noiselevel", 1f), ("noisecolor", 0.8f), ("noisebal", 0f), ("route", 1f), ("mmmode", 0.33f), ("mmcut", 0.55f),
                ("mmres", 0.6f), ("aenva", 0.7f), ("aenvr", 0.75f), ("lfo3rate", 0.2f), ("lfo3mode", 1f), ("revon", 1f), ("revmix", 0.5f)),
                Rt(7, "LFO 3", "mmcut", 0.2f)),
            P(("noisecolor", 0.2f), ("mmmode", 0.66f), ("mmres", 0.8f)));
        Section("Morph");
        Tw("Day to Night", Cat(P(("o1wave", 0.6f), ("o2level", 0.6f), ("o2coarse", 0.75f), ("ldcut", 0.8f), ("aenva", 0.4f), ("aenvr", 0.6f))),
            P(("o1wave", 0.2f), ("o2level", 0.2f), ("ldcut", 0.35f), ("revon", 1f), ("revsize", 0.9f), ("revmix", 0.5f), ("aenva", 0.7f)));
        Tw("Glass to Grit", Cat(P(("lo.vol", 0.5f), ("o1wave", 0f), ("o1metal", 0.3f), ("ldcut", 0.75f), ("aenvr", 0.55f))),
            P(("o1wave", 0.6f), ("o1metal", 0f), ("brute", 0.4f), ("drive", 0.45f), ("ldcut", 0.5f), ("ldres", 0.4f)));
        Tw("Velocity Morph", Cat(P(("lo.morph", 0f), ("o1wave", 0.5f), ("ldcut", 0.4f), ("aenvd", 0.65f), ("aenvs", 0.3f)),
                Rt(7, "Velocity", "Morph", 1f)),
            P(("o1wave", 1f), ("o1pw", 0.25f), ("ldcut", 0.8f), ("ldres", 0.4f)));
        Tw("Key Split Morph", Cat(P(("o2level", 0.5f), ("ldcut", 0.45f)),
                Rt(7, "Key", "Morph", 1f)),
            P(("o1wave", 0f), ("o1metal", 0.5f), ("o2coarse", 0.75f), ("ldcut", 0.85f), ("aenvd", 0.6f), ("aenvs", 0.1f)));
        Tw("Wheel Morph", Cat(P(("o2level", 0.7f), ("ldcut", 0.4f), ("aenva", 0.5f), ("aenvr", 0.6f), ("vibamt", 0f)),
                Rt(7, "Mod wheel", "Morph", 1f)),
            P(("o1wave", 0.9f), ("o2wave", 0.1f), ("ldcut", 0.75f), ("ldres", 0.45f), ("modfxon", 1f)));
        // Two parts (US9): TwParts(name, globals, lower A, lower B, upper A, upper B). mode Layer .5 /
        // Split 1; splitkey = first Upper key / 127; share .25 / .5 / .75 = Lower 4 / 6 / 8 voices.
        Section("Split & Layer");
        TwParts("Bass + Pad Split", P(("mode", 1f), ("splitkey", 48f / 127f), ("share", 0.25f)),
            P(("lo.voicemode", 1f / 3f), ("lo.glide", 0.25f), ("o1coarse", 0.25f), ("o1wave", 0.75f), ("o1bal", 0f), ("route", 1f),
                ("mmcut", 0.45f), ("mmres", 0.5f), ("mmenv", 0.72f), ("fenvd", 0.42f), ("fenvs", 0.15f), ("drive", 0.35f)),
            P(("mmres", 0.7f), ("mmenv", 0.82f)),
            P(("lo.vol", 0.55f), ("o2level", 0.8f), ("o2fine", 0.57f), ("ldcut", 0.6f), ("ldenv", 0.58f), ("fenva", 0.6f), ("fenvd", 0.65f),
                ("aenva", 0.62f), ("aenvr", 0.7f), ("drift", 0.4f), ("spread", 0.6f), ("revon", 1f)),
            P(("ldcut", 0.78f), ("o1wave", 0.75f), ("aenva", 0.45f)));
        TwParts("Sub + Lead Split", P(("mode", 1f), ("splitkey", 53f / 127f), ("share", 0.5f)),
            P(("lo.voicemode", 1f / 3f), ("o1coarse", 0.25f), ("o2coarse", 0f), ("o2level", 0.6f), ("ldcut", 0.35f), ("ldres", 0.3f),
                ("ldenv", 0.62f), ("fenvd", 0.4f), ("fenvs", 0.2f), ("aenvr", 0.3f)),
            P(("ldcut", 0.48f), ("ldres", 0.55f), ("brute", 0.3f)),
            P(("lo.voicemode", 2f / 3f), ("lo.glide", 0.35f), ("o1wave", 0.5f), ("o2wave", 1f), ("o2level", 0.7f), ("o2fine", 0.56f), ("ldcut", 0.55f),
                ("ldres", 0.35f), ("ldenv", 0.66f), ("fenvd", 0.5f), ("fenvs", 0.5f), ("vibamt", 0.25f), ("dlyon", 1f)),
            P(("ldcut", 0.72f), ("ldres", 0.55f), ("drive", 0.45f), ("sync", 1f)));
        TwParts("Keys + Strings Layer", P(("mode", 0.5f), ("share", 0.5f)),
            P(("lo.vol", 0.6f), ("o2wave", 0.75f), ("o2level", 0.5f), ("ldcut", 0.45f), ("ldenv", 0.72f), ("fenvd", 0.45f), ("fenvs", 0.2f),
                ("fenvvel", 0.6f), ("aenvd", 0.55f), ("aenvs", 0.4f), ("aenvr", 0.45f), ("aenvvel", 0.7f)),
            P(("ldcut", 0.62f), ("ldres", 0.4f), ("fenvd", 0.35f)),
            P(("lo.vol", 0.5f), ("o2level", 1f), ("o2fine", 0.58f), ("o1fine", 0.42f), ("ldcut", 0.62f), ("aenva", 0.66f), ("aenvs", 0.9f), ("aenvr", 0.72f),
                ("spread", 0.8f), ("modfxon", 1f), ("revon", 1f)),
            P(("ldcut", 0.75f), ("aenva", 0.55f), ("o1wave", 0.75f)));
        TwParts("Brass + Pad Layer", P(("mode", 0.5f), ("share", 0.5f)),
            P(("lo.vol", 0.6f), ("o2level", 1f), ("o1fine", 0.45f), ("o2fine", 0.55f), ("ldcut", 0.4f), ("ldres", 0.15f), ("ldenv", 0.7f),
                ("fenva", 0.4f), ("fenvd", 0.5f), ("fenvs", 0.55f), ("aenva", 0.3f), ("aenvs", 0.85f), ("aenvr", 0.45f)),
            P(("ldcut", 0.55f), ("ldenv", 0.74f), ("drive", 0.35f)),
            P(("lo.vol", 0.45f), ("o1wave", 0f), ("o1metal", 0.3f), ("o2wave", 0f), ("o2coarse", 0.75f), ("o2level", 0.5f), ("o1bal", 0f), ("o2bal", 0f),
                ("route", 1f), ("mmmode", 0.33f), ("mmcut", 0.7f), ("aenva", 0.7f), ("aenvr", 0.78f), ("spread", 0.7f), ("revon", 1f)),
            P(("o1metal", 0.7f), ("mmcut", 0.8f), ("mmres", 0.5f)));
        TwParts("Glass Bell Layer", P(("mode", 0.5f), ("share", 0.5f)),
            P(("lo.pan", 0.35f), ("lo.vol", 0.55f), ("o1wave", 0f), ("o1metal", 0.5f), ("ldcut", 0.7f), ("ldenv", 0.62f), ("fenvd", 0.5f),
                ("fenvs", 0.3f), ("aenvd", 0.6f), ("aenvs", 0.2f), ("aenvr", 0.6f), ("aenvvel", 0.6f)),
            P(("o1metal", 0.9f), ("fm21", 0.35f), ("o2coarse", 0.75f)),
            P(("lo.pan", 0.65f), ("lo.vol", 0.45f), ("lo.octave", 0.75f), ("o1wave", 0f), ("o2wave", 0f), ("o2coarse", 0.75f), ("o2level", 0.4f),
                ("ldcut", 0.8f), ("aenva", 0.2f), ("aenvd", 0.7f), ("aenvs", 0f), ("aenvr", 0.65f), ("dlyon", 1f)),
            P(("o1metal", 0.6f), ("ldcut", 0.9f)));
        TwParts("Arp Bass + Pad Split", P(("mode", 1f), ("splitkey", 48f / 127f), ("share", 0.25f), ("seq.on", 1f), ("seq.kind", 1f),
                ("seq.target", 0f), ("arp.mode", 0.4f), ("arp.oct", 1f / 3f), ("arp.gate", 0.4f)),
            P(("lo.voicemode", 1f / 3f), ("o1coarse", 0.25f), ("o1wave", 0.5f), ("o2level", 0.6f), ("o2fine", 0.55f), ("ldcut", 0.42f),
                ("ldres", 0.45f), ("ldenv", 0.68f), ("fenvd", 0.35f), ("fenvs", 0.1f), ("aenvd", 0.45f), ("aenvs", 0.5f), ("aenvr", 0.25f)),
            P(("ldcut", 0.55f), ("ldres", 0.6f), ("brute", 0.25f)),
            P(("lo.vol", 0.5f), ("o2level", 0.8f), ("o2fine", 0.58f), ("ldcut", 0.55f), ("aenva", 0.64f), ("aenvr", 0.72f), ("spread", 0.7f),
                ("modfxon", 1f), ("revon", 1f)),
            P(("ldcut", 0.72f), ("o1wave", 0.75f)));

        // ---- more Nota Twin presets: classics, then the morph / sequencer side of it ----------
        Section("Pads");
        Tw("Soft Analog Pad", P(("lo.vol", 0.6f), ("o2level", 0.75f), ("o2fine", 0.55f), ("ldcut", 0.5f), ("ldres", 0.12f), ("ldenv", 0.56f),
                ("fenva", 0.7f), ("fenvd", 0.7f), ("fenvs", 0.6f), ("aenva", 0.7f), ("aenvr", 0.72f), ("drift", 0.35f), ("spread", 0.5f), ("modfxon", 1f)),
            P(("ldcut", 0.62f), ("o1wave", 0.7f), ("o2wave", 0.7f), ("modfxtype", 1f)));
        Tw("Sweep Pad", Cat(P(("lo.vol", 0.58f), ("o2level", 0.8f), ("o2fine", 0.57f), ("ldcut", 0.32f), ("ldres", 0.45f), ("ldenv", 0.78f),
                ("fenva", 0.84f), ("fenvd", 0.84f), ("fenvs", 0.35f), ("aenva", 0.62f), ("aenvr", 0.75f), ("spread", 0.7f), ("revon", 1f), ("revmix", 0.3f))),
            P(("ldres", 0.65f), ("fenva", 0.9f), ("o1wave", 1f), ("o1pw", 0.3f)));
        Tw("Lush Unison Pad", Cat(P(("lo.vol", 0.5f), ("voices", 0.5f), ("lo.voicemode", 1f), ("unidetune", 0.45f), ("ldcut", 0.55f), ("ldenv", 0.55f), ("aenva", 0.66f),
                ("aenvr", 0.7f), ("spread", 1f), ("modfxon", 1f), ("modfxtype", 1f), ("revon", 1f), ("revmix", 0.3f))),
            P(("unidetune", 0.7f), ("ldcut", 0.68f), ("o1wave", 0.75f)));
        Tw("Dark Ambient Pad", Cat(P(("lo.vol", 0.62f), ("o1wave", 0.2f), ("o2wave", 0.3f), ("o2coarse", 0.25f), ("o2level", 0.7f), ("noiselevel", 0.08f),
                ("ldcut", 0.38f), ("ldres", 0.3f), ("aenva", 0.84f), ("aenvr", 0.76f), ("lfo2rate", 0.2f), ("drift", 0.5f),
                ("revon", 1f), ("revsize", 0.9f), ("revmix", 0.45f)),
                Rt(7, "LFO 2", "ldcut", 0.1f)),
            P(("ldcut", 0.5f), ("o1metal", 0.3f), ("noisecolor", 0.2f), ("revdamp", 0.8f)));
        Tw("Warm Choir Pad", Cat(P(("lo.vol", 0.62f), ("o1wave", 0.3f), ("o2level", 0.6f), ("o2fine", 0.56f), ("o1bal", 0.3f), ("o2bal", 0.6f), ("route", 0.6f),
                ("mmmode", 0.5f), ("mmcut", 0.6f), ("mmres", 0.5f), ("ldcut", 0.55f), ("aenva", 0.66f), ("aenvr", 0.7f), ("vibamt", 0.12f),
                ("modfxon", 1f), ("modfxtype", 1f), ("revon", 1f), ("revmix", 0.3f))),
            P(("mmcut", 0.68f), ("mmres", 0.65f), ("o1wave", 0.45f)));
        Section("Keys");
        Tw("Reed Piano", Cat(P(("o1wave", 0.85f), ("o1pw", 0.4f), ("o2wave", 0f), ("o2coarse", 0.75f), ("o2level", 0.3f), ("ldcut", 0.5f), ("ldenv", 0.66f),
                ("fenvd", 0.5f), ("fenvs", 0.15f), ("fenvvel", 0.7f), ("aenvd", 0.66f), ("aenvs", 0.2f), ("aenvr", 0.45f), ("aenvvel", 0.8f), ("modfxon", 1f), ("modfxtype", 2f / 3f)),
                Rt(7, "Velocity", "drive", 0.4f)),
            P(("o1pw", 0.25f), ("ldcut", 0.6f), ("drive", 0.25f)));
        Tw("Poly Stab Keys", Cat(P(("o2level", 0.8f), ("o2fine", 0.55f), ("ldcut", 0.42f), ("ldres", 0.25f), ("ldenv", 0.75f), ("fenvd", 0.42f), ("fenvs", 0f),
                ("aenvd", 0.5f), ("aenvs", 0.1f), ("aenvr", 0.35f), ("revon", 1f), ("revmix", 0.2f))),
            P(("ldres", 0.45f), ("fenvd", 0.36f), ("o1wave", 1f), ("o1pw", 0.35f)));
        Tw("Bell Piano", Cat(P(("o1wave", 0f), ("o1metal", 0.25f), ("o2wave", 0f), ("o2coarse", 0.896f), ("o2level", 0.2f), ("fm21", 0.2f), ("ldcut", 0.7f),
                ("aenvd", 0.72f), ("aenvs", 0.05f), ("aenvr", 0.55f), ("aenvvel", 0.75f), ("revon", 1f), ("revmix", 0.2f))),
            P(("fm21", 0.35f), ("o1metal", 0.4f), ("ldcut", 0.8f)));
        Tw("Synth Clav", Cat(P(("o1wave", 1f), ("o1pw", 0.08f), ("o2wave", 1f), ("o2pw", 0.2f), ("o2coarse", 0.75f), ("o2level", 0.35f), ("ldcut", 0.55f),
                ("ldres", 0.3f), ("ldenv", 0.72f), ("fenvd", 0.34f), ("fenvs", 0f), ("aenvd", 0.42f), ("aenvs", 0f), ("aenvr", 0.25f), ("aenvvel", 0.85f))),
            P(("o1pw", 0.2f), ("ldres", 0.5f), ("fenvd", 0.3f), ("modfxon", 1f), ("modfxtype", 2f / 3f)));
        Tw("Percussive Organ", Cat(P(("o1wave", 0f), ("o2wave", 0f), ("o2coarse", 0.646f), ("o2level", 0.5f), ("ldcut", 0.8f), ("aenvr", 0.25f), ("aenvvel", 0f),
                ("menvd", 0.45f), ("modfxon", 1f), ("modfxtype", 1f)),
                Rt(7, "Mod env", "o2level", 0.4f)),
            P(("o2coarse", 0.75f), ("drive", 0.35f), ("modfxrate", 0.65f)));
        Section("Brass");
        Tw("Synth Brass Swell", Cat(P(("lo.vol", 0.6f), ("o2level", 1f), ("o1fine", 0.46f), ("o2fine", 0.54f), ("ldcut", 0.36f), ("ldenv", 0.74f), ("fenva", 0.62f),
                ("fenvd", 0.65f), ("fenvs", 0.65f), ("aenva", 0.55f), ("aenvs", 0.9f), ("aenvr", 0.5f), ("spread", 0.6f))),
            P(("fenva", 0.72f), ("ldcut", 0.48f), ("ldres", 0.25f)));
        Tw("Bright Brass Stab", Cat(P(("lo.vol", 0.6f), ("o2level", 1f), ("o2fine", 0.55f), ("ldcut", 0.45f), ("ldenv", 0.8f), ("fenva", 0.3f), ("fenvd", 0.45f),
                ("fenvs", 0.3f), ("aenva", 0.25f), ("aenvd", 0.5f), ("aenvs", 0.5f), ("aenvr", 0.4f), ("drive", 0.2f))),
            P(("ldenv", 0.85f), ("drive", 0.4f), ("ldres", 0.3f)));
        Tw("Sync Brass", Cat(P(("lo.vol", 0.55f), ("sync", 1f), ("o2coarse", 0.646f), ("o2level", 1f), ("o1level", 0.4f), ("ldcut", 0.5f), ("ldenv", 0.68f),
                ("fenva", 0.4f), ("fenvd", 0.55f), ("fenvs", 0.5f), ("aenva", 0.35f), ("aenvr", 0.45f), ("menva", 0.45f), ("menvd", 0.6f)),
                Rt(7, "Mod env", "Osc 2 pitch", 0.3f)),
            P(("o2coarse", 0.75f), ("m7amt", 0.75f), ("ldres", 0.3f)));
        Tw("Mellow Brass", Cat(P(("o1wave", 0.4f), ("o2wave", 0.45f), ("o2level", 0.8f), ("o2fine", 0.55f), ("ldcut", 0.34f), ("ldenv", 0.62f), ("fenva", 0.5f),
                ("fenvd", 0.62f), ("fenvs", 0.6f), ("aenva", 0.45f), ("aenvr", 0.5f), ("vibamt", 0.15f), ("revon", 1f), ("revmix", 0.2f))),
            P(("ldcut", 0.44f), ("o1wave", 0.55f), ("o2wave", 0.55f)));
        Section("Bass");
        Tw("Fat Ladder Bass", Cat(P(("lo.voicemode", 1f / 3f), ("o1coarse", 0.25f), ("o2coarse", 0.25f), ("o2level", 0.9f), ("o2fine", 0.54f), ("ldcut", 0.32f),
                ("ldres", 0.35f), ("ldenv", 0.7f), ("fenvd", 0.45f), ("fenvs", 0.2f), ("aenvr", 0.3f), ("drive", 0.3f))),
            P(("ldcut", 0.42f), ("ldres", 0.55f), ("drive", 0.5f)));
        Tw("Saw Bass", Cat(P(("lo.voicemode", 1f / 3f), ("o1coarse", 0.25f), ("o2level", 0.5f), ("o2coarse", 0f), ("o2wave", 0.5f), ("ldcut", 0.42f), ("ldres", 0.2f),
                ("ldenv", 0.65f), ("fenvd", 0.4f), ("fenvs", 0.3f), ("aenvr", 0.25f))),
            P(("ldcut", 0.55f), ("brute", 0.35f)));
        Tw("Square Sub", Cat(P(("lo.voicemode", 1f / 3f), ("o1coarse", 0f), ("o1wave", 1f), ("o2coarse", 0.25f), ("o2wave", 0f), ("o2level", 0.6f), ("ldcut", 0.3f),
                ("ldenv", 0.56f), ("aenvr", 0.3f))),
            P(("o1pw", 0.3f), ("ldcut", 0.38f), ("drive", 0.3f)));
        Tw("Rubber Bass", Cat(P(("lo.voicemode", 2f / 3f), ("lo.glide", 0.25f), ("o1coarse", 0.25f), ("o1wave", 0.75f), ("o1bal", 0f), ("route", 1f), ("mmcut", 0.36f),
                ("mmres", 0.6f), ("mmenv", 0.75f), ("fenvd", 0.42f), ("fenvs", 0.05f), ("fenvvel", 0.6f), ("aenvr", 0.25f))),
            P(("mmres", 0.75f), ("mmenv", 0.82f), ("mmmode", 0.2f)));
        Tw("Reese Bass", Cat(P(("lo.vol", 0.55f), ("lo.voicemode", 1f), ("unidetune", 0.4f), ("o1coarse", 0.25f), ("ldcut", 0.4f), ("ldres", 0.2f),
                ("aenvr", 0.3f), ("modfxon", 1f), ("modfxtype", 1f / 3f), ("modfxmix", 0.3f))),
            P(("unidetune", 0.6f), ("ldcut", 0.5f), ("drive", 0.45f), ("brute", 0.3f)));
        Tw("Glide Mono Bass", Cat(P(("lo.voicemode", 2f / 3f), ("lo.glide", 0.45f), ("lo.glidelegato", 1f), ("o1coarse", 0.25f), ("o1wave", 0.6f), ("o2level", 0.5f),
                ("o2coarse", 0.25f), ("o2fine", 0.56f), ("ldcut", 0.38f), ("ldres", 0.4f), ("ldenv", 0.66f), ("fenvd", 0.5f), ("fenvs", 0.3f))),
            P(("ldcut", 0.5f), ("ldres", 0.6f), ("o1wave", 1f)));
        Section("Leads");
        Tw("Square Lead", Cat(P(("lo.voicemode", 2f / 3f), ("lo.glide", 0.3f), ("o1wave", 1f), ("o1pw", 0.45f), ("ldcut", 0.65f), ("ldenv", 0.56f), ("vibamt", 0.3f),
                ("lfo1fade", 0.55f), ("dlyon", 1f), ("dlymix", 0.2f))),
            P(("o1pw", 0.2f), ("ldcut", 0.75f), ("ldres", 0.3f)));
        Tw("Unison Saw Lead", Cat(P(("lo.vol", 0.55f), ("lo.voicemode", 1f), ("unidetune", 0.35f), ("lo.glide", 0.2f), ("ldcut", 0.66f), ("ldres", 0.2f),
                ("ldenv", 0.6f), ("vibamt", 0.2f), ("dlyon", 1f), ("dlymix", 0.2f), ("revon", 1f), ("revmix", 0.15f))),
            P(("unidetune", 0.55f), ("ldcut", 0.8f), ("drive", 0.3f)));
        Tw("Whistle Lead", Cat(P(("lo.voicemode", 2f / 3f), ("lo.glide", 0.35f), ("o1wave", 0f), ("o1coarse", 0.75f), ("noiselevel", 0.05f), ("ldcut", 0.8f),
                ("aenva", 0.4f), ("aenvr", 0.45f), ("vibamt", 0.35f), ("lfo1rate", 0.7f), ("lfo1fade", 0.6f), ("revon", 1f), ("revmix", 0.3f))),
            P(("o1metal", 0.25f), ("noiselevel", 0.12f), ("vibamt", 0.5f)));
        Tw("Screaming Brute", Cat(P(("lo.vol", 0.5f), ("lo.voicemode", 2f / 3f), ("o2level", 0.8f), ("o2fine", 0.56f), ("brute", 0.75f), ("drive", 0.55f),
                ("ldcut", 0.55f), ("ldres", 0.55f), ("ldenv", 0.62f), ("fenvd", 0.55f))),
            P(("brute", 0.95f), ("ldres", 0.7f), ("ldcut", 0.68f), ("drive", 0.75f)));
        Tw("Portamento Lead", Cat(P(("lo.voicemode", 1f / 3f), ("lo.glide", 0.55f), ("o1wave", 0.6f), ("o2wave", 1f), ("o2level", 0.6f), ("o2coarse", 0.75f),
                ("ldcut", 0.6f), ("ldres", 0.3f), ("vibamt", 0.25f), ("dlyon", 1f), ("dlymix", 0.25f))),
            P(("ldres", 0.45f), ("ldcut", 0.72f), ("o1wave", 0.9f)));
        Section("Plucks");
        Tw("Bright Pluck", Cat(P(("o2level", 0.7f), ("o2fine", 0.55f), ("ldcut", 0.38f), ("ldres", 0.3f), ("ldenv", 0.85f), ("fenvd", 0.36f), ("fenvs", 0f),
                ("aenvd", 0.48f), ("aenvs", 0f), ("aenvr", 0.42f), ("dlyon", 1f), ("dlymix", 0.25f))),
            P(("fenvd", 0.42f), ("ldres", 0.5f), ("o1wave", 1f), ("o1pw", 0.3f)));
        Tw("Marimba", Cat(P(("o1wave", 0f), ("o2wave", 0f), ("o2coarse", 0.896f), ("o2level", 0.15f), ("ldcut", 0.6f), ("ldenv", 0.6f), ("fenvd", 0.34f), ("fenvs", 0f),
                ("aenvd", 0.5f), ("aenvs", 0f), ("aenvr", 0.42f), ("aenvvel", 0.8f), ("revon", 1f), ("revmix", 0.15f))),
            P(("o1metal", 0.3f), ("aenvd", 0.58f), ("ldcut", 0.7f)));
        Tw("Synth Harp", Cat(P(("o1wave", 0.3f), ("o2wave", 0.3f), ("o2coarse", 0.75f), ("o2level", 0.35f), ("ldcut", 0.55f), ("ldenv", 0.66f), ("fenvd", 0.5f),
                ("fenvs", 0f), ("aenvd", 0.66f), ("aenvs", 0f), ("aenvr", 0.62f), ("spread", 0.7f), ("revon", 1f), ("revmix", 0.3f))),
            P(("o1wave", 0f), ("o1metal", 0.3f), ("ldcut", 0.68f)));
        Tw("Short Stab", Cat(P(("lo.vol", 0.62f), ("o2level", 0.8f), ("o2coarse", 0.646f), ("ldcut", 0.5f), ("ldenv", 0.7f), ("fenvd", 0.3f), ("fenvs", 0f),
                ("aenvd", 0.36f), ("aenvs", 0f), ("aenvr", 0.3f), ("revon", 1f), ("revmix", 0.25f))),
            P(("o2coarse", 0.75f), ("ldres", 0.4f), ("drive", 0.3f)));
        Section("Strings");
        Tw("Ensemble Strings", Cat(P(("lo.vol", 0.6f), ("o1wave", 0.55f), ("o2level", 0.8f), ("o2fine", 0.55f), ("ldcut", 0.6f), ("ldenv", 0.52f), ("aenva", 0.62f),
                ("aenvr", 0.68f), ("spread", 0.8f), ("modfxon", 1f), ("modfxtype", 1f), ("modfxmix", 0.55f), ("revon", 1f), ("revmix", 0.25f))),
            P(("ldcut", 0.7f), ("modfxdepth", 0.7f), ("o1pw", 0.3f), ("o1wave", 0.7f)));
        Tw("Slow Violins", Cat(P(("lo.vol", 0.6f), ("o2level", 0.7f), ("o2fine", 0.56f), ("ldcut", 0.5f), ("ldres", 0.1f), ("aenva", 0.75f), ("aenvr", 0.72f),
                ("vibamt", 0.2f), ("lfo1fade", 0.7f), ("spread", 0.7f), ("revon", 1f), ("revsize", 0.7f), ("revmix", 0.3f))),
            P(("ldcut", 0.6f), ("aenva", 0.65f), ("o1metal", 0.15f)));
        Tw("Solo Viola", Cat(P(("lo.voicemode", 2f / 3f), ("lo.glide", 0.2f), ("o2level", 0.4f), ("o2fine", 0.53f), ("ldcut", 0.52f), ("ldres", 0.2f),
                ("aenva", 0.55f), ("aenvr", 0.5f), ("vibamt", 0.3f), ("lfo1rate", 0.66f), ("lfo1fade", 0.6f), ("noiselevel", 0.04f), ("revon", 1f), ("revmix", 0.2f)),
                Rt(7, "Pressure", "ldcut", 0.2f)),
            P(("ldcut", 0.6f), ("o1wave", 0.45f), ("vibamt", 0.4f)));

        Section("Morph");
        Tw("Saw to Bell", Cat(P(("o2level", 0.6f), ("ldcut", 0.55f), ("aenvd", 0.66f), ("aenvs", 0.3f), ("aenvr", 0.55f))),
            P(("o1wave", 0f), ("o1metal", 0.6f), ("fm21", 0.45f), ("o2coarse", 0.896f), ("o2level", 0f), ("ldcut", 0.9f), ("aenvs", 0f)));
        Tw("Bass to Pad", Cat(P(("lo.vol", 0.6f), ("o1coarse", 0.25f), ("o2level", 0.6f), ("ldcut", 0.35f), ("ldenv", 0.7f), ("fenvd", 0.42f), ("fenvs", 0.1f),
                ("aenvr", 0.3f))),
            P(("o1coarse", 0.5f), ("ldcut", 0.6f), ("ldenv", 0.55f), ("fenvd", 0.7f), ("aenva", 0.66f), ("aenvr", 0.72f), ("revon", 1f), ("revmix", 0.35f)));
        Tw("Pressure Bloom", Cat(P(("lo.morph", 0f), ("o2level", 0.6f), ("ldcut", 0.4f), ("aenva", 0.4f), ("aenvr", 0.55f)),
                Rt(7, "Pressure", "Morph", 1f)),
            P(("o1wave", 1f), ("o1pw", 0.25f), ("ldcut", 0.75f), ("ldres", 0.45f), ("modfxon", 1f), ("revon", 1f)));
        Tw("Breathing Morph", Cat(P(("lo.vol", 0.6f), ("o2level", 0.7f), ("o2fine", 0.56f), ("ldcut", 0.45f), ("aenva", 0.6f), ("aenvr", 0.66f),
                ("lfo3shape", 0.2f), ("lfo3rate", 0.2f), ("lfo3sym", 0.85f), ("lfo3curve", 0.7f), ("lfo3mode", 1f)),
                Rt(7, "LFO 3", "Morph", 0.9f)),
            P(("o1wave", 0.9f), ("ldcut", 0.7f), ("ldres", 0.4f), ("mmmode", 0.4f)));
        Tw("Random Morph Keys", Cat(P(("o2level", 0.5f), ("ldcut", 0.5f), ("ldenv", 0.62f), ("fenvd", 0.5f), ("aenvd", 0.6f), ("aenvs", 0.3f)),
                Rt(7, "Random", "Morph", 1f)),
            P(("o1wave", 0f), ("o1metal", 0.5f), ("o2coarse", 0.75f), ("ldcut", 0.7f)));
        Tw("Envelope Morph", Cat(P(("o2level", 0.6f), ("ldcut", 0.5f), ("menva", 0.6f), ("menvd", 0.75f), ("menvs", 0.3f), ("aenva", 0.3f), ("aenvr", 0.6f)),
                Rt(7, "Mod env", "Morph", 1f)),
            P(("o1wave", 1f), ("o1pw", 0.15f), ("o2coarse", 0.646f), ("ldcut", 0.8f), ("ldres", 0.5f)));
        Section("FX");
        Tw("Laser Zap", Cat(P(("o1wave", 0.5f), ("o2level", 0f), ("ldcut", 0.8f), ("menvd", 0.42f), ("aenvd", 0.45f), ("aenvs", 0f), ("aenvr", 0.4f),
                ("dlyon", 1f), ("dlymix", 0.3f)),
                Rt(7, "Mod env", "Pitch", 1f)),
            P(("o1wave", 1f), ("menvd", 0.5f), ("ldres", 0.5f)));
        Tw("Metal Rain", Cat(P(("lo.vol", 0.62f), ("o1wave", 0f), ("o1metal", 0.8f), ("noiselevel", 0.3f), ("noisecolor", 0.8f), ("ldcut", 0.75f),
                ("aenvd", 0.55f), ("aenvs", 0f), ("aenvr", 0.6f), ("dlyon", 1f), ("dlyfb", 0.55f), ("dlymix", 0.35f), ("revon", 1f), ("revmix", 0.35f)),
                Rt(7, "Random", "o1metal", 0.2f)),
            P(("fm21", 0.5f), ("o2coarse", 0.896f), ("o1metal", 1f), ("noisecolor", 0.95f)));
        Tw("Sci-Fi Drone", Cat(P(("lo.vol", 0.55f), ("o2lo", 1f), ("o2level", 0f), ("fm21", 0.5f), ("o1coarse", 0.25f), ("ldcut", 0.45f), ("ldres", 0.55f),
                ("aenva", 0.7f), ("aenvr", 0.8f), ("lfo2rate", 0.15f), ("revon", 1f), ("revsize", 0.9f), ("revmix", 0.45f)),
                Rt(7, "LFO 2", "ldcut", 0.15f)),
            P(("fm21", 0.75f), ("o2coarse", 0.75f), ("ldres", 0.7f), ("brute", 0.3f)));
        Tw("Noise Riser", Cat(P(("lo.vol", 0.6f), ("o1level", 0.3f), ("noiselevel", 1f), ("noisebal", 0f), ("route", 1f), ("mmmode", 0.66f), ("mmcut", 0.3f),
                ("mmres", 0.6f), ("mmenv", 0.85f), ("fenva", 0.92f), ("fenvs", 1f), ("aenva", 0.85f), ("aenvr", 0.7f), ("revon", 1f), ("revmix", 0.4f)),
                Rt(7, "Mod env", "Pitch", 0.3f), P(("menva", 0.92f), ("menvs", 1f))),
            P(("mmmode", 1f), ("mmres", 0.8f), ("noisecolor", 0.85f)));
        Tw("Hollow Wind", Cat(P(("o1level", 0f), ("noiselevel", 1f), ("noisecolor", 0.6f), ("noisebal", 0f), ("route", 1f), ("mmmode", 0.4f), ("mmcut", 0.6f),
                ("mmres", 0.75f), ("mmkey", 1f), ("aenva", 0.66f), ("aenvr", 0.72f), ("lfo2rate", 0.3f), ("revon", 1f), ("revmix", 0.4f)),
                Rt(7, "LFO 2", "mmcut", 0.1f)),
            P(("mmres", 0.88f), ("noisecolor", 0.3f), ("mmmode", 0.55f)));
        Tw("Broken Radio", Cat(P(("lo.vol", 0.6f), ("o1wave", 1f), ("o2level", 0.5f), ("o2coarse", 0.604f), ("fmfilt", 0.35f), ("o1bal", 0f), ("o2bal", 0f),
                ("route", 1f), ("mmmode", 0.5f), ("mmcut", 0.6f), ("mmres", 0.55f), ("lfo2shape", 0.8f), ("lfo2rate", 0.6f), ("lfo2mode", 1f), ("drive", 0.4f)),
                Rt(7, "LFO 2", "mmcut", 0.3f)),
            P(("fmfilt", 0.6f), ("mmres", 0.75f), ("lfo2rate", 0.72f)));
        Section("Keys");
        Tw("Glass Harmonica", Cat(P(("o1wave", 0f), ("o2wave", 0f), ("o2coarse", 0.75f), ("o2fine", 0.53f), ("o2level", 0.5f), ("ldcut", 0.75f), ("aenva", 0.5f),
                ("aenvr", 0.66f), ("vibamt", 0.1f), ("revon", 1f), ("revmix", 0.35f)),
                Rt(7, "Velocity", "o1metal", 0.25f)),
            P(("o1metal", 0.35f), ("o2metal", 0.3f), ("aenva", 0.4f)));
        Section("Bass");
        Tw("FM Growl", Cat(P(("lo.voicemode", 1f / 3f), ("o1coarse", 0.25f), ("fm21", 0.35f), ("o2coarse", 0.25f), ("o2level", 0.3f), ("ldcut", 0.42f),
                ("ldres", 0.4f), ("drive", 0.35f), ("lfo1sync", 1f), ("lfo1div", 9f / 13f), ("lfo1mode", 1f), ("vibamt", 0f)),
                Rt(7, "LFO 1", "fm21", 0.3f)),
            P(("fm21", 0.6f), ("brute", 0.35f), ("ldcut", 0.5f)));

        Section("Sequences");
        TwSeq("Techno Stab Seq", P(("o2level", 0.8f), ("o2coarse", 0.646f), ("ldcut", 0.45f), ("ldres", 0.35f), ("ldenv", 0.72f), ("fenvd", 0.36f), ("fenvs", 0f),
                ("aenvd", 0.42f), ("aenvs", 0f), ("dlyon", 1f), ("dlymix", 0.3f), ("revon", 1f), ("revmix", 0.2f)),
            P(("ldcut", 0.58f), ("ldres", 0.55f)),
            new[] { "C3 D#3 G3:110:30%", ".", ".", "C3 D#3 G3:80:30%", ".", ".", "C3 D#3 G3:100:30%", ".", ".", ".", "A#2 D3 F3:100:30%", ".", ".", "C3 D#3 G3:80:30%", ".", "." });
        TwSeq("Minimal Pluck Seq", P(("o1wave", 0.2f), ("o2level", 0.3f), ("ldcut", 0.5f), ("ldenv", 0.7f), ("fenvd", 0.34f), ("fenvs", 0f), ("aenvd", 0.42f),
                ("aenvs", 0f), ("dlyon", 1f), ("dlyfb", 0.5f), ("dlymix", 0.35f)),
            P(("o1wave", 0f), ("o1metal", 0.4f), ("ldcut", 0.62f)),
            new[] { "C4:100:30%", ".", "G3:80:30%", ".", "D#4:90:30%", ".", "C4:70:30%", "G4:90:30%", ".", "D#4:80:30%", ".", "C4:90:30%", ".", "A#3:80:30%", ".", "G3:70:30%" });
        TwSeq("Acid Line Seq", P(("lo.voicemode", 2f / 3f), ("lo.glide", 0.22f), ("o1coarse", 0.25f), ("o1wave", 0.5f), ("ldcut", 0.32f), ("ldres", 0.78f),
                ("ldenv", 0.8f), ("fenvd", 0.38f), ("fenvs", 0f), ("fenvvel", 0.8f), ("drive", 0.45f), ("dlyon", 1f), ("dlymix", 0.15f)),
            P(("o1wave", 1f), ("ldres", 0.88f), ("drive", 0.6f)),
            new[] { "C2:110:50%", "C3:80:tie", "C3:80:40%", "D#2:100:50%", "C2:110:50%", "G2:80:40%", "A#2:100:tie", "A#2:100:40%",
                    "C2:110:50%", "C3:90:40%", "F2:100:50%", "D#2:80:40%", "C2:110:50%", "G1:80:40%", "A#1:100:50%", "C2:120:40%" },
            (21, true, new[] { 0f, 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 1f, 0.85f, 0.7f, 0.5f, 0.3f, 0.1f })); // lane on "lo.morph" (param 21)
        TwSeq("Trance Gate Pad", P(("lo.vol", 0.55f), ("o2level", 0.9f), ("o2fine", 0.57f), ("ldcut", 0.6f), ("ldenv", 0.5f), ("aenvd", 0.4f), ("aenvs", 0.6f),
                ("aenvr", 0.3f), ("spread", 0.8f), ("revon", 1f), ("revmix", 0.3f)),
            P(("ldcut", 0.72f), ("ldres", 0.3f), ("o1wave", 0.75f)),
            new[] { "C3 G3 D#4:100:40%", "C3 G3 D#4:70:40%", "C3 G3 D#4:100:40%", ".", "C3 G3 D#4:100:40%", "C3 G3 D#4:70:40%", ".", "C3 G3 D#4:90:40%",
                    "A#2 F3 D4:100:40%", "A#2 F3 D4:70:40%", "A#2 F3 D4:100:40%", ".", "G#2 D#3 C4:100:40%", "G#2 D#3 C4:70:40%", ".", "G#2 D#3 C4:90:40%" });
        TwSeq("Swung House Chords", P(("seq.swing", 0.6f), ("o1wave", 0.6f), ("o2level", 0.6f), ("o2coarse", 0.75f), ("ldcut", 0.5f), ("ldenv", 0.66f), ("fenvd", 0.42f),
                ("fenvs", 0.1f), ("aenvd", 0.5f), ("aenvs", 0.2f), ("modfxon", 1f), ("revon", 1f), ("revmix", 0.25f)),
            P(("ldcut", 0.62f), ("o1metal", 0.2f)),
            new[] { ".", ".", "D#3 G3 A#3 D4:100:40%", ".", ".", "D#3 G3 A#3 D4:80:30%", ".", ".", ".", ".", "C3 D#3 G3 A#3:100:40%", ".", ".", "C3 D#3 G3 A#3:80:30%", ".", "." });
        TwSeq("Arp Up Down Saws", P(("seq.kind", 1f), ("arp.mode", 0.4f), ("arp.oct", 1f / 3f), ("arp.gate", 0.45f), ("o2level", 0.7f), ("o2fine", 0.55f),
                ("ldcut", 0.5f), ("ldres", 0.3f), ("ldenv", 0.66f), ("fenvd", 0.4f), ("fenvs", 0.1f), ("dlyon", 1f), ("dlymix", 0.25f)),
            P(("ldcut", 0.65f), ("ldres", 0.5f)), new[] { "." });
        TwSeq("Arp As Played Keys", P(("seq.kind", 1f), ("arp.mode", 0.8f), ("arp.oct", 0f), ("arp.gate", 0.6f), ("seq.rate", 0.2f), ("o1wave", 0f), ("o1metal", 0.25f),
                ("ldcut", 0.65f), ("aenvd", 0.6f), ("aenvs", 0.2f), ("modfxon", 1f), ("revon", 1f), ("revmix", 0.25f)),
            P(("o1metal", 0.5f), ("ldcut", 0.75f)), new[] { "." });
        TwSeq("Arp Octave Bass", P(("seq.kind", 1f), ("arp.mode", 0f), ("arp.oct", 1f / 3f), ("arp.gate", 0.4f), ("lo.voicemode", 1f / 3f), ("o1coarse", 0.25f),
                ("o1wave", 0.75f), ("ldcut", 0.35f), ("ldres", 0.45f), ("ldenv", 0.7f), ("fenvd", 0.36f), ("fenvs", 0f)),
            P(("ldcut", 0.48f), ("ldres", 0.6f), ("drive", 0.4f)), new[] { "." });

        Section("Split & Layer");
        TwParts("Bass + Keys Split", P(("mode", 1f), ("splitkey", 48f / 127f), ("share", 0.25f)),
            P(("lo.voicemode", 1f / 3f), ("o1coarse", 0.25f), ("o2coarse", 0.25f), ("o2level", 0.8f), ("o2fine", 0.54f), ("ldcut", 0.32f), ("ldres", 0.35f),
                ("ldenv", 0.7f), ("fenvd", 0.45f), ("fenvs", 0.2f), ("aenvr", 0.3f)),
            P(("ldcut", 0.42f), ("ldres", 0.55f)),
            P(("lo.vol", 0.55f), ("o1wave", 0f), ("o1metal", 0.2f), ("o2wave", 0f), ("o2coarse", 0.75f), ("o2level", 0.25f), ("ldcut", 0.6f), ("ldenv", 0.6f),
                ("fenvd", 0.55f), ("fenvs", 0.1f), ("aenvd", 0.72f), ("aenvs", 0.15f), ("aenvr", 0.5f), ("modfxon", 1f)),
            P(("o1metal", 0.45f), ("ldcut", 0.72f)));
        TwParts("Organ + Lead Split", P(("mode", 1f), ("splitkey", 60f / 127f), ("share", 0.75f)),
            P(("lo.vol", 0.55f), ("o1wave", 0f), ("o2wave", 0f), ("o2coarse", 0.75f), ("o2level", 0.6f), ("ldcut", 0.85f), ("aenvr", 0.3f), ("aenvvel", 0f),
                ("modfxon", 1f), ("modfxtype", 1f)),
            P(("o2coarse", 0.896f), ("drive", 0.3f)),
            P(("lo.voicemode", 2f / 3f), ("lo.glide", 0.3f), ("o1wave", 1f), ("o1pw", 0.4f), ("ldcut", 0.65f), ("ldenv", 0.56f), ("vibamt", 0.3f), ("dlyon", 1f)),
            P(("o1pw", 0.2f), ("ldcut", 0.75f), ("ldres", 0.35f)));
        TwParts("Pad + Bell Layer", P(("mode", 0.5f), ("share", 0.5f)),
            P(("lo.vol", 0.5f), ("o2level", 0.75f), ("o2fine", 0.55f), ("ldcut", 0.5f), ("aenva", 0.7f), ("aenvr", 0.72f), ("spread", 0.6f), ("modfxon", 1f)),
            P(("ldcut", 0.62f), ("o1wave", 0.7f)),
            P(("lo.vol", 0.42f), ("lo.octave", 0.75f), ("o1wave", 0f), ("fm21", 0.45f), ("o2coarse", 0.896f), ("o2level", 0f), ("ldcut", 0.9f),
                ("aenvd", 0.7f), ("aenvs", 0f), ("aenvr", 0.7f), ("revon", 1f)),
            P(("fm21", 0.7f), ("o1metal", 0.3f)));
        TwParts("Strings + Brass Layer", P(("mode", 0.5f), ("share", 0.5f)),
            P(("lo.vol", 0.5f), ("o1wave", 0.55f), ("o2level", 0.8f), ("o2fine", 0.55f), ("ldcut", 0.6f), ("aenva", 0.62f), ("aenvr", 0.68f), ("spread", 0.8f),
                ("modfxon", 1f), ("modfxtype", 1f)),
            P(("ldcut", 0.7f), ("o1pw", 0.3f)),
            P(("lo.vol", 0.45f), ("o2level", 1f), ("o1fine", 0.46f), ("o2fine", 0.54f), ("ldcut", 0.38f), ("ldenv", 0.72f), ("fenva", 0.45f), ("fenvd", 0.55f),
                ("fenvs", 0.55f), ("aenva", 0.35f), ("aenvr", 0.5f)),
            P(("ldcut", 0.5f), ("drive", 0.3f)));
        TwParts("Wide Detune Layer", P(("mode", 0.5f), ("share", 0.5f)),
            P(("lo.pan", 0.2f), ("lo.vol", 0.5f), ("o1fine", 0.42f), ("o2level", 0.7f), ("o2fine", 0.4f), ("ldcut", 0.6f), ("aenva", 0.5f), ("aenvr", 0.6f)),
            P(("o1wave", 0.8f), ("ldcut", 0.7f)),
            P(("lo.pan", 0.8f), ("lo.vol", 0.5f), ("o1fine", 0.58f), ("o2level", 0.7f), ("o2fine", 0.6f), ("ldcut", 0.6f), ("aenva", 0.5f), ("aenvr", 0.6f)),
            P(("o1wave", 0.8f), ("ldcut", 0.7f)));
        TwParts("Arp Keys + Pad Layer", P(("mode", 0.5f), ("share", 0.5f), ("seq.on", 1f), ("seq.kind", 1f), ("seq.target", 0f), ("arp.mode", 0.4f),
                ("arp.oct", 1f / 3f), ("arp.gate", 0.35f)),
            P(("lo.vol", 0.5f), ("o1wave", 0f), ("o1metal", 0.3f), ("ldcut", 0.7f), ("aenvd", 0.55f), ("aenvs", 0.1f), ("dlyon", 1f), ("dlymix", 0.25f)),
            P(("o1metal", 0.6f), ("fm21", 0.25f), ("o2coarse", 0.75f)),
            P(("lo.vol", 0.45f), ("o2level", 0.8f), ("o2fine", 0.57f), ("ldcut", 0.5f), ("aenva", 0.7f), ("aenvr", 0.74f), ("spread", 0.7f), ("revon", 1f)),
            P(("ldcut", 0.66f), ("o1wave", 0.75f)));

        // ---- Nota EQ-8 (kind 0) — raw units. Eq8(…) spells out every band it uses with B(band, type,
        //      Hz, dB, Q, slope, channel); a band it does not name is switched off. Type: 0 Low cut,
        //      1 Low shelf, 2 Bell, 3 Notch, 4 High shelf, 5 High cut. Slope (cuts): 0 = 12, 1 = 24,
        //      2 = 48 dB/oct. Channel: 0 St, 1 Mid, 2 Side, 3 L, 4 R. Globals: Scale %, Output dB,
        //      Auto Gain. The first four keep the names of the original EQ-8 presets.
        const int HP = 0, LS = 1, BL = 2, NT = 3, HS = 4, LP = 5, S12 = 0, S24 = 1, S48 = 2, M = 1, SD = 2, L = 3, R = 4;
        Eq8("Init", B(2, LS, 100, 0, 0.7f), B(3, BL, 300, 0, 0.7f), B(5, BL, 2000, 0, 0.7f), B(7, HS, 8000, 0, 0.7f));
        Section("Tone Shaping");
        Eq8("Bass Boost", B(1, LS, 110, 5, 0.7f));
        Eq8("Air & Presence", B(3, BL, 3000, 2.5f, 0.7f), B(4, HS, 9000, 5, 0.7f));
        Eq8("Low Cut", B(1, HP, 80, 0, 0.7f));
        Eq8("Sub Rumble Filter", B(1, HP, 25, 0, 0.71f, S48));
        Eq8("Smile Curve", B(1, LS, 90, 3, 0.71f), B(3, BL, 800, -2, 0.7f), B(7, HS, 9000, 3, 0.71f));
        Eq8("Loudness Contour", [("Auto Gain", 1f)], B(1, LS, 100, 4, 0.71f), B(7, HS, 10000, 3, 0.71f));
        Section("Mix & Bus");
        Eq8("Mix", B(1, LS, 110, -4, 0.6f), B(3, BL, 1300, 3, 0.9f), B(6, BL, 4172, -4.5f, 0.7f));
        Eq8("Clean Mix Bus", B(1, HP, 30, 0, 0.71f, S24), B(2, BL, 250, -1.5f, 0.9f), B(7, HS, 12000, 1.5f, 0.71f));
        Eq8("Mud Cut", B(1, HP, 60, 0, 0.71f), B(2, BL, 300, -3.5f, 1.2f));
        Eq8("Pad Tuck", [("Output", -1f)], B(1, HP, 200, 0, 0.71f, S24), B(4, BL, 1000, -2, 0.6f), B(8, LP, 10000, 0, 0.71f, S24));
        Eq8("Double-Track Split", B(3, BL, 800, 2, 1.2f, ch: L), B(4, BL, 1600, 2, 1.2f, ch: R),
            B(5, BL, 1600, -1.5f, 1.2f, ch: L), B(6, BL, 800, -1.5f, 1.2f, ch: R));
        Section("Vocals");
        Eq8("Vocal Wide", [("Output", -1f), ("Auto Gain", 1f)],
            B(1, HP, 100, 0, 0.71f, S24), B(2, BL, 300, -3, 1.6f, ch: M), B(3, BL, 2800, 2, 1.1f, ch: M),
            B(4, HP, 220, 0, 0.71f, S12, SD), B(5, BL, 5000, -2, 4f, ch: M), B(7, HS, 9000, 4, 0.71f, ch: SD));
        Eq8("Vocal Presence", B(1, HP, 90, 0, 0.71f, S24), B(2, BL, 250, -2, 1f), B(4, BL, 3500, 3, 0.9f), B(7, HS, 10000, 2, 0.71f));
        Eq8("De-Box Vocal", B(1, HP, 80, 0, 0.71f), B(3, BL, 500, -4, 1.4f), B(5, BL, 2500, 1.5f, 1f));
        Eq8("Sibilance Tamer", B(6, BL, 6500, -6, 4f), B(7, HS, 11000, -1.5f, 0.71f));
        Eq8("Podcast Voice", B(1, HP, 80, 0, 0.71f, S24), B(2, BL, 200, 1.5f, 0.8f), B(3, BL, 400, -2.5f, 1.2f),
            B(5, BL, 3000, 2, 1f), B(8, LP, 14000, 0, 0.71f));
        Section("Drums");
        Eq8("Kick Punch", B(1, HP, 30, 0, 0.71f, S24), B(2, BL, 60, 4, 1.2f), B(3, BL, 350, -5, 1.5f), B(5, BL, 4000, 3, 1f));
        Eq8("Snare Crack", B(1, HP, 80, 0, 0.71f), B(2, BL, 200, 3, 1.2f), B(4, BL, 900, -3, 1.5f), B(6, BL, 5000, 3, 1f));
        Eq8("Overheads Air", B(1, HP, 250, 0, 0.71f, S24), B(4, BL, 1000, -1.5f, 0.8f), B(7, HS, 10000, 4, 0.71f));
        Eq8("Hi-Hat Clean", B(1, HP, 400, 0, 0.71f, S48), B(6, BL, 8000, -2, 2f));
        Section("Instruments");
        Eq8("Bass Definition", B(1, HP, 35, 0, 0.71f, S24), B(2, BL, 100, 2.5f, 1f), B(3, BL, 250, -3, 1.3f),
            B(4, BL, 800, 2, 1.2f), B(8, LP, 8000, 0, 0.71f));
        Eq8("Acoustic Guitar", B(1, HP, 80, 0, 0.71f, S24), B(2, BL, 200, -3, 1f), B(5, BL, 5000, 2, 1f), B(7, HS, 12000, 2, 0.71f));
        Eq8("Electric Guitar Cab", B(1, HP, 90, 0, 0.71f, S24), B(3, BL, 400, -2, 1f), B(5, BL, 2500, 2, 1.2f), B(8, LP, 7000, 0, 0.71f, S24));
        Eq8("Piano Clarity", B(1, HP, 40, 0, 0.71f), B(3, BL, 300, -2, 0.8f), B(5, BL, 3000, 2, 0.8f), B(7, HS, 10000, 1.5f, 0.71f));
        Section("Mastering");
        Eq8("Master Tilt", [("Scale", 60f)],
            B(1, HP, 28, 0, 0.71f, S48), B(2, LS, 80, 2, 0.71f), B(3, BL, 250, -1.5f, 0.8f), B(4, BL, 2500, -1, 0.7f),
            B(5, HS, 10000, 2.5f, 0.6f), B(8, LP, 20000, 0, 0.71f, S24));
        Eq8("Mono Low End", B(1, HP, 20, 0, 0.71f), B(2, HP, 120, 0, 0.71f, S24, SD));
        Eq8("Wide Air", B(6, BL, 3000, -1, 0.8f, ch: SD), B(7, HS, 8000, 3, 0.71f, ch: SD));
        Eq8("Focus Center", B(3, BL, 2000, 2, 1f, ch: M), B(4, BL, 2000, -1.5f, 0.8f, ch: SD), B(5, LS, 250, -2, 0.71f, ch: SD));
        Section("Repair & Lo-Fi");
        Eq8("Telephone", B(1, HP, 450, 0, 0.7f), B(2, BL, 1200, 6, 1.2f), B(4, LP, 3000, 0, 0.7f));
        Eq8("Hum Removal 50 Hz", B(1, NT, 50, 0, 8f), B(2, NT, 100, 0, 8f), B(3, NT, 150, 0, 8f), B(4, NT, 200, 0, 8f));
        Eq8("Hum Removal 60 Hz", B(1, NT, 60, 0, 8f), B(2, NT, 120, 0, 8f), B(3, NT, 180, 0, 8f), B(4, NT, 240, 0, 8f));
        Eq8("Lo-Fi Radio", [("Output", 2f)], B(1, HP, 300, 0, 0.71f, S48), B(4, BL, 1500, 4, 1f), B(8, LP, 4000, 0, 0.71f, S48));
        Eq8("Band Pass", B(1, HP, 500, 0, 1.5f, S24), B(8, LP, 2000, 0, 1.5f, S24));

        // ---- Nota EQ-3 (kind 16) — three-band isolator, all params normalized 0..1 (unnamed ones
        //      reset to their defaults: flat, 250 Hz / 2.5 kHz, 24 dB/oct). Eq3(…) presets are in the
        //      Isolator law (Range 1): band gain dB = −24 + 30v (0.8 = 0 dB, 0.9 = +3, 1 = +6, 0.6 = −6,
        //      0.4 = −12, 0 = −24); "<band> Kill" 1 removes the band; "Low Freq" 50·40^v Hz (0.188 =
        //      100, 0.298 = 150, 0.376 = 200, 0.436 = 250, 0.486 = 300, 0.564 = 400, 0.812 = 1 k);
        //      "High Freq" 500·36^v Hz (0.387 = 2 k, 0.449 = 2.5 k, 0.5 = 3 k, 0.58 = 4 k, 0.774 = 8 k);
        //      "Slope" 0 = 24 / 1 = 48 dB/oct; "Gain" output (v − 0.5)·48 dB. A preset without "Range"
        //      loads in the Classic ±15 dB law (PresetService), so Eq3 always names it.
        Eq3("Init");
        Section("DJ");
        Eq3("Isolator 48", ("Low Freq", 0.4857f), ("High Freq", 0.5f), ("Slope", 1f));
        Eq3("DJ Kill Bass", ("Low Kill", 1f));
        Eq3("Kill Mids", ("Mid Kill", 1f));
        Eq3("Kill Highs", ("High Kill", 1f));
        Eq3("Bass Swap", ("High", 0.8833f), ("Low Kill", 1f), ("Low Freq", 0.3472f), ("High Freq", 0.518f));
        Eq3("Bass Only", ("Mid Kill", 1f), ("High Kill", 1f), ("Low Freq", 0.2978f), ("Slope", 1f));
        Eq3("Mids Only", ("Low Kill", 1f), ("High Kill", 1f), ("Low Freq", 0.4363f), ("High Freq", 0.4491f));
        Eq3("Highs Only", ("Low Kill", 1f), ("Mid Kill", 1f), ("High Freq", 0.5803f));
        Eq3("Transition Build", ("Low", 0.4f), ("Mid", 0.7f), ("High", 0.8667f), ("Low Freq", 0.3758f), ("High Freq", 0.5f), ("Slope", 1f));
        Eq3("Breakdown Thin", ("Low", 0.0f), ("Mid", 0.6f), ("Low Freq", 0.4857f), ("Slope", 1f));
        Section("Tone Shaping");
        Eq3("Scoop", ("Low", 0.85f), ("Mid", 0.3333f), ("Low Freq", 0.5637f), ("High Freq", 0.3575f), ("Slope", 1f));
        Eq3("Mid Scoop", ("Low", 0.9f), ("Mid", 0.6f), ("High", 0.9f));
        Eq3("Deep Scoop", ("Mid", 0.0f), ("Low Freq", 0.4857f), ("High Freq", 0.4491f), ("Slope", 1f));
        Eq3("Smile", ("Low", 0.9333f), ("Mid", 0.6667f), ("High", 0.9333f), ("Low Freq", 0.3758f), ("High Freq", 0.5803f));
        Eq3("Bass Boost", ("Low", 1.0f), ("High", 0.8667f), ("Low Freq", 0.2978f));
        Eq3("Warm Up", ("Low", 0.9f), ("High", 0.65f), ("Slope", 1f));
        Eq3("Air Lift", ("High", 0.9667f), ("High Freq", 0.6934f));
        Eq3("Presence", ("Mid", 0.9f), ("Low Freq", 0.8121f), ("High Freq", 0.6425f));
        Section("Mix & Bus");
        Eq3("Sub Tighten", ("Low", 0.6f), ("Low Freq", 0.1593f));
        Eq3("Mud Cut", ("Mid", 0.6f), ("Low Freq", 0.3758f), ("High Freq", 0.0509f));
        Eq3("Vocal Focus", ("Low", 0.5333f), ("Mid", 0.8667f), ("High", 0.7333f), ("Low Freq", 0.3758f), ("High Freq", 0.5803f));
        Eq3("Kick Focus", ("Low", 0.9f), ("Mid", 0.6f), ("Low Freq", 0.2373f), ("High Freq", 0.3869f));
        Eq3("Hat Sizzle", ("Mid", 0.4667f), ("High", 0.9f), ("Low Kill", 1f), ("High Freq", 0.7737f), ("Slope", 1f));
        Eq3("Club Master", ("Low", 0.8667f), ("High", 0.85f), ("Low Freq", 0.1879f), ("High Freq", 0.7737f), ("Gain", 0.4688f));
        Section("Lo-Fi & Character");
        Eq3("Telephone", ("Mid", 0.9f), ("Low Kill", 1f), ("High Kill", 1f), ("Low Freq", 0.5637f), ("High Freq", 0.5f), ("Slope", 1f));
        Eq3("AM Radio", ("Low Kill", 1f), ("High Kill", 1f), ("Low Freq", 0.4857f), ("High Freq", 0.4491f), ("Gain", 0.5625f));
        Eq3("Lo-Fi Dull", ("High", 0.2f), ("High Freq", 0.5f), ("Slope", 1f));
        Eq3("Megaphone", ("Mid", 0.9333f), ("High", 0.0f), ("Low Kill", 1f), ("Low Freq", 0.6736f), ("High Freq", 0.4491f), ("Slope", 1f), ("Gain", 0.4583f));
        Fx("eq3", 16, "Classic Flat", ("Range", 0f), ("Low", 0.5f), ("Mid", 0.5f), ("High", 0.5f));

        // ---- Nota Forge (kind 17) — multi-stage saturation. Written in units through Forge(…):
        //      FgG = the globals (Amount dB, routing 0 Serial / 1 Parallel / 2 M-S / 3 Multi, wet %,
        //      output dB, LFO → drive %, env → tone %, sync division 0 2/1 … 3 1/4 … 7 1/64 or a free
        //      rate in Hz, oversampling 0 Off … 3 8×); FgS = a stage (1..3, type, drive %, out dB,
        //      feedback %, bias %, tone dB, width %). Stages not named are off.
        Forge("Init", FgG(10.5f), FgS(1, FTube, 40));
        Section("Warmth");
        Forge("Cabinet Heat",      FgG(12.6f), FgS(1, FTube, 50, bias: 20, tone: 2.4f));
        Forge("Tape Glue",         FgG(9f, wet: 85), FgS(1, FTape, 32));
        Forge("Tube Warmth",       FgG(6f), FgS(1, FTube, 35, bias: 15, tone: -1));
        Forge("Console Bus",       FgG(4.5f), FgS(1, FTape, 25), FgS(2, FTube, 20, bias: 10));
        Forge("Vocal Silk",        FgG(6f, wet: 70), FgS(1, FTube, 30, bias: 25, tone: 1.5f));
        Forge("Bass Weight",       FgG(9f), FgS(1, FTape, 45, tone: -3), FgS(2, FTube, 30, bias: 20));
        Section("Drive");
        Forge("Diode Crunch",      FgG(15f), FgS(1, FDiode, 68), FgS(2, FFuzz, 40));
        Forge("Amp Stack",         FgG(18f, outDb: -3), FgS(1, FTube, 60, bias: 20), FgS(2, FDiode, 50, tone: -2), FgS(3, FTape, 30));
        Forge("Guitar Edge",       FgG(16.5f, outDb: -3), FgS(1, FDiode, 55, bias: 30, tone: 3));
        Forge("Snare Crack",       FgG(12f, wet: 75, os: 1), FgS(1, FDiode, 50, tone: 4), FgS(2, FDigital, 25));
        Section("Destroy");
        Forge("Fuzz Wall",         FgG(18.6f, outDb: -3), FgS(1, FFuzz, 85, fb: 30), FgS(2, FDiode, 50));
        Forge("Fold Bells",        FgG(6f, os: 2), FgS(1, FFold, 45, tone: 3));
        Forge("Digital Hard Clip", FgG(12f, os: 1), FgS(1, FDigital, 60));
        Forge("Broken Speaker",    FgG(21f, outDb: -6, os: 1), FgS(1, FFuzz, 70, bias: 60, tone: -6, width: 60), FgS(2, FFold, 40, fb: 20));
        Forge("Feedback Scream",   FgG(15f, outDb: -4.5f), FgS(1, FTube, 70, fb: 70), FgS(2, FFuzz, 60, fb: 40, tone: -3));
        Forge("Wavefolder Synth",  FgG(9f, outDb: -3, os: 2), FgS(1, FFold, 60, bias: 20, fb: 15), FgS(2, FTape, 30, tone: -2));
        Section("Parallel");
        Forge("Parallel Warmth",   FgG(12f, routing: 1), FgS(1, FTube, 50), FgS(2, FTape, 35));
        Forge("Drum Glue",         FgG(6f, routing: 1, wet: 60, outDb: -1.5f, lfo: 35, env: 20, div: 2, os: 1),
                                   FgS(1, FTube, 55, fb: 10, bias: 15), FgS(2, FTape, 45, tone: -3), FgS(3, FDiode, 30, outDb: -3, bias: -20));
        Forge("NY Drums",          FgG(12f, routing: 1, wet: 45), FgS(1, FDiode, 70), FgS(2, FFuzz, 50, outDb: -3));
        Forge("Bass Parallel Grit", FgG(9f, routing: 1, wet: 50), FgS(1, FFuzz, 60, tone: -4), FgS(2, FTube, 40));
        Section("Mastering");
        Forge("Wide Air",          FgG(6f, routing: 2), FgS(1, FTube, 20), FgS(2, FTape, 50, tone: 3, width: 140));
        Forge("Mono Grit Core",    FgG(12f, routing: 2), FgS(1, FDiode, 60), FgS(2, FTape, 15));
        Forge("Side Sizzle",       FgG(9f, routing: 2, os: 1), FgS(2, FDigital, 45, tone: 4, width: 130));
        Forge("Multiband Drive",   FgG(13.5f, routing: 3, lfo: 30, os: 1), FgS(1, FTube, 45), FgS(2, FTape, 40), FgS(3, FDigital, 30));
        Forge("Warm Master",       FgG(3f, routing: 3, os: 2), FgS(1, FTape, 35, tone: 1), FgS(2, FTube, 25, bias: 10), FgS(3, FDigital, 15, tone: -4, width: 120));
        Forge("Low-End Only",      FgG(12f, routing: 3), FgS(1, FTube, 60, bias: 15));
        Forge("Presence Lift",     FgG(9f, routing: 3), FgS(2, FTube, 40, tone: 2), FgS(3, FTape, 35, width: 120));
        Section("Motion");
        Forge("Breathing Drive",   FgG(12f, lfo: 50, div: 2), FgS(1, FTube, 50));
        Forge("Wobble Crunch",     FgG(15f, lfo: 70, div: 4, os: 1), FgS(1, FDiode, 55), FgS(2, FFold, 25));
        Forge("Envelope Bite",     FgG(9f, env: 60), FgS(1, FTape, 45));
        Forge("Slow Tide",         FgG(9f, lfo: 40, freeHz: 0.2f), FgS(1, FTape, 50), FgS(2, FTube, 30, width: 130));

        // ---- Nota Level (kind 18) — loudness leveler, all params normalized 0..1 (unnamed ones reset
        //      to their defaults). Written in units through Lv(): target LUFS, scale 0 Mom / 1 Short /
        //      2 Integ, fast Response, glide Window s, Max Gain dB, true-peak Safe with its Ceiling
        //      dBTP, Trim dB; manual = Manual mode at Gain dB. The first six keep their names.
        Section("Delivery Targets");
        Lv("Stream −14 LUFS",       -14, 1);
        Lv("Podcast −16 LUFS",      -16, 2);
        Lv("Broadcast −23 LUFS",    -23, 2, maxG: 14.4f);
        Lv("Club −9 LUFS",           -9, 1, fast: true, maxG: 18);
        Lv("EBU R128 −23",          -23, 2, window: 8);
        Lv("ATSC A/85 −24",         -24, 2, window: 8, ceil: -2);
        Lv("Apple Music −16",       -16, 1);
        Lv("YouTube −14",           -14, 1);
        Lv("Loud Master −11",       -11, 1, window: 4, ceil: -1);
        Lv("Audiobook −18 (ACX)",   -18, 2, window: 8, ceil: -3);
        Lv("Cinema Dialogue −27",   -27, 2, window: 10, ceil: -2);
        Lv("Game Audio −24",        -24, 2, window: 8, ceil: -1);
        Lv("Radio Loud −12",        -12, 1, fast: true, window: 3, maxG: 15);
        Section("Speech & Podcast");
        Lv("Voice Rider",           -18, 1, fast: true, window: 4);
        Lv("Dialogue Leveler",      -20, 1, fast: true, window: 3, maxG: 15);
        Lv("Interview Balance",     -18, 1, window: 2, maxG: 18);
        Lv("Live Stream Rider",     -16, 0, fast: true, window: 2);
        Lv("Quiet Source Boost",    -14, 1, fast: true, window: 1.5f, maxG: 18);
        Section("Mix & Bus");
        Lv("Fast Leveler",          -14, 0, fast: true, window: 3);
        Lv("Match Reference",       -14, 2, window: 6, maxG: 18);
        Lv("Gentle Rider",          -16, 2, window: 10, maxG: 6);
        Lv("Tight Rider",           -14, 0, fast: true, window: 1, maxG: 12);
        Lv("Gain Staging −18",      -18, 1, maxG: 24, safe: false);
        Lv("Mix Bus −20",           -20, 1, window: 8, safe: false);
        Lv("Mastering Prep −18",    -18, 2, window: 10, ceil: -3);
        Lv("Music Bed −28",         -28, 1, window: 6, maxG: 18);
        Lv("Sample Normalizer −12", -12, 0, fast: true, window: 0.5f, maxG: 24);
        Lv("Match Reference Fast",  -14, 1, fast: true, window: 2, maxG: 18);
        Section("Utility");
        Lv("True-Peak Guard",       -14, 1, manual: 0, ceil: -1);
        Lv("Static Boost +6",       -14, 1, manual: 6, maxG: 12, ceil: -1);

        // ---- Nota Shutter (kind 19) — noise gate / ducker, all params normalized 0..1 (unnamed ones
        //      reset to their defaults). Threshold −70 + 70v dB (.286 = −50, .357 = −45, .4 = −42,
        //      .457 = −38, .5 = −35, .543 = −32, .571 = −30, .6 = −28, .629 = −26, .714 = −20);
        //      Return 24v dB (.042 = 1, .083 = 2, .125 = 3, .167 = 4, .229 = 5.5, .25 = 6, .333 = 8,
        //      .417 = 10); Attack 0.01·10000^v ms (.075 = 0.02, .175 = 0.05, .25 = 0.1, .425 = 0.5,
        //      .5 = 1, .52 = 1.2, .575 = 2, .675 = 5, .75 = 10, .825 = 20, .869 = 30); Hold 0.1·5000^v
        //      ms (.27 = 1, .459 = 5, .541 = 10, .588 = 15, .622 = 20, .67 = 30, .704 = 40, .73 = 50,
        //      .785 = 80, .811 = 100, .859 = 150, .892 = 200, .94 = 300); Release 2000^v ms (.303 = 10,
        //      .394 = 20, .447 = 30, .515 = 50, .576 = 80, .606 = 100, .63 = 120, .659 = 150, .697 =
        //      200, .721 = 240, .75 = 300, .788 = 400, .818 = 500, .879 = 800, .909 = 1000); Floor 0 =
        //      −∞, else −70 + 70v dB (.429 = −40, .543 = −32, .571 = −30, .657 = −24, .714 = −20,
        //      .743 = −18, .786 = −15, .829 = −12, .857 = −10, .886 = −8); Lookahead 0/.5/1 = 0/1/5 ms;
        //      Flip 1 = Duck; Det HP 20·100^v Hz (.088 = 30, .151 = 40, .239 = 60, .301 = 80, .349 =
        //      100, .438 = 150, .588 = 300, 1 = 2 k); Det LP 200·100^v Hz (.088 = 300, .301 = 800,
        //      .438 = 1.5 k, .548 = 2.5 k, .651 = 4 k, .699 = 5 k, .801 = 8 k, .952 = 16 k); Shape
        //      0 Linear/.5 Log/1 Snap; toggles 1 = on (Det Filter and External Key default on).
        Fx("shutter", 19, "Init",                ("Threshold", 0.457f));
        Section("Drums");
        Fx("shutter", 19, "Tight Drums",         ("Threshold", 0.457f), ("Return", 0.125f), ("Attack", 0.175f), ("Hold", 0.588f), ("Release", 0.63f), ("Floor", 0f));
        Fx("shutter", 19, "Kick Gate",           ("Threshold", 0.571f), ("Return", 0.167f), ("Attack", 0.175f), ("Hold", 0.67f), ("Release", 0.576f), ("Det HP", 0.088f), ("Det LP", 0.088f), ("Peak Hold", 1f));
        Fx("shutter", 19, "Snare Gate",          ("Threshold", 0.6f), ("Return", 0.208f), ("Attack", 0.25f), ("Hold", 0.704f), ("Release", 0.659f), ("Floor", 0.657f), ("Det HP", 0.438f), ("Det LP", 0.699f));
        Fx("shutter", 19, "Tom Gate",            ("Threshold", 0.4f), ("Return", 0.229f), ("Attack", 0.52f), ("Hold", 0.704f), ("Release", 0.721f), ("Floor", 0.743f), ("Shape", 0f), ("Peak Hold", 1f), ("Det HP", 0.239f), ("Det LP", 0.438f));
        Fx("shutter", 19, "Hi-Hat Cleanup",      ("Threshold", 0.5f), ("Return", 0.125f), ("Attack", 0.175f), ("Hold", 0.459f), ("Release", 0.447f), ("Floor", 0.714f), ("Det HP", 1f), ("Det LP", 0.952f));
        Fx("shutter", 19, "Overhead Tamer",      ("Threshold", 0.357f), ("Return", 0.25f), ("Attack", 0.5f), ("Hold", 0.73f), ("Release", 0.788f), ("Floor", 0.829f));
        Fx("shutter", 19, "Room Mic Gate",       ("Threshold", 0.429f), ("Return", 0.25f), ("Attack", 0.575f), ("Hold", 0.785f), ("Release", 0.818f), ("Floor", 0.786f));
        Fx("shutter", 19, "Hard Slice",          ("Threshold", 0.6f), ("Return", 0.1f), ("Attack", 0.05f), ("Hold", 0.3f), ("Release", 0.3f), ("Floor", 0f));
        Fx("shutter", 19, "Gated Reverb",        ("Threshold", 0.571f), ("Return", 0.083f), ("Attack", 0.175f), ("Hold", 0.892f), ("Release", 0.394f), ("Floor", 0f), ("Shape", 1f), ("Retrigger", 1f));
        Fx("shutter", 19, "Drum Trigger",        ("Threshold", 0.543f), ("Return", 0.125f), ("Attack", 0.075f), ("Hold", 0.622f), ("Release", 0.515f), ("Floor", 0f), ("Shape", 1f), ("Retrigger", 1f));
        Section("Vocals");
        Fx("shutter", 19, "Vocal Gate",          ("Threshold", 0.5f), ("Return", 0.3f), ("Attack", 0.3f), ("Hold", 0.75f), ("Release", 0.72f), ("Floor", 0.3f), ("Det HP", 0.45f));
        Fx("shutter", 19, "Gentle Cleanup",      ("Threshold", 0.34f), ("Return", 0.25f), ("Attack", 0.4f), ("Hold", 0.7f), ("Release", 0.8f), ("Floor", 0.4f));
        Fx("shutter", 19, "Podcast Voice",       ("Threshold", 0.286f), ("Return", 0.333f), ("Attack", 0.675f), ("Hold", 0.859f), ("Release", 0.75f), ("Floor", 0.829f), ("Det HP", 0.349f), ("Det LP", 0.801f));
        Fx("shutter", 19, "Breath Softener",     ("Threshold", 0.5f), ("Return", 0.25f), ("Attack", 0.575f), ("Hold", 0.73f), ("Release", 0.659f), ("Floor", 0.886f), ("Det HP", 0.588f), ("Det LP", 0.651f));
        Fx("shutter", 19, "Dialogue Room Tone",  ("Threshold", 0.357f), ("Return", 0.333f), ("Attack", 0.675f), ("Hold", 0.892f), ("Release", 0.818f), ("Floor", 0.857f), ("Det HP", 0.349f), ("Det LP", 0.699f));
        Fx("shutter", 19, "Soft Expander",       ("Threshold", 0.429f), ("Return", 0.417f), ("Attack", 0.5f), ("Hold", 0.73f), ("Release", 0.75f), ("Floor", 0.857f), ("Det Filter", 0f));
        Section("Instruments");
        Fx("shutter", 19, "Guitar Noise Gate",   ("Threshold", 0.214f), ("Return", 0.25f), ("Attack", 0.25f), ("Hold", 0.622f), ("Release", 0.606f), ("Floor", 0f), ("Det LP", 0.651f), ("Peak Hold", 1f));
        Fx("shutter", 19, "High-Gain Chug",      ("Threshold", 0.357f), ("Return", 0.125f), ("Attack", 0.175f), ("Hold", 0.459f), ("Release", 0.394f), ("Floor", 0f), ("Lookahead", 1f), ("Shape", 1f), ("Peak Hold", 1f));
        Fx("shutter", 19, "Bass DI Gate",        ("Threshold", 0.286f), ("Return", 0.25f), ("Attack", 0.425f), ("Hold", 0.67f), ("Release", 0.63f), ("Floor", 0.571f), ("Det HP", 0.088f), ("Det LP", 0.301f), ("Peak Hold", 1f));
        Fx("shutter", 19, "Pad Tail Cut",        ("Threshold", 0.314f), ("Return", 0.167f), ("Attack", 0.75f), ("Hold", 0.811f), ("Release", 0.879f), ("Floor", 0.429f), ("Det Filter", 0f));
        Section("Rhythmic");
        Fx("shutter", 19, "Trance Gate",         ("Threshold", 0.55f), ("Return", 0.08f), ("Attack", 0.15f), ("Hold", 0.45f), ("Release", 0.4f), ("Floor", 0f), ("Lookahead", 1f));
        Fx("shutter", 19, "Stutter Chop",        ("Threshold", 0.714f), ("Return", 0.042f), ("Attack", 0.175f), ("Hold", 0.27f), ("Release", 0.303f), ("Floor", 0f), ("Shape", 1f), ("Retrigger", 1f));
        Fx("shutter", 19, "Soft Pulse",          ("Threshold", 0.571f), ("Return", 0.125f), ("Attack", 0.825f), ("Hold", 0.541f), ("Release", 0.697f), ("Floor", 0.657f));
        Fx("shutter", 19, "Reverse Swell",       ("Threshold", 0.571f), ("Flip", 1f), ("Attack", 0.869f), ("Hold", 0.73f), ("Release", 0.909f), ("Floor", 0.429f), ("Shape", 0f));
        Section("Sidechain");
        // Ducking — route a key in the Sidechain tab
        Fx("shutter", 19, "Kick Duck",           ("Threshold", 0.42f), ("Flip", 1f), ("Attack", 0.2f), ("Hold", 0.5f), ("Release", 0.55f), ("Floor", 0.55f));
        Fx("shutter", 19, "Sidechain Pump",      ("Threshold", 0.629f), ("Return", 0.25f), ("Flip", 1f), ("Attack", 0.5f), ("Hold", 0.541f), ("Release", 0.721f), ("Floor", 0.543f), ("Lookahead", 1f));
        Fx("shutter", 19, "Bass Under Kick",     ("Threshold", 0.571f), ("Flip", 1f), ("Attack", 0.425f), ("Hold", 0.622f), ("Release", 0.63f), ("Floor", 0.857f), ("Det HP", 0.088f), ("Det LP", 0.088f));
        Fx("shutter", 19, "Voice-Over Duck",     ("Threshold", 0.429f), ("Return", 0.25f), ("Flip", 1f), ("Attack", 0.75f), ("Hold", 0.94f), ("Release", 0.879f), ("Floor", 0.829f), ("Det HP", 0.438f), ("Det LP", 0.651f));
        Fx("shutter", 19, "Key Tuning (Listen)", ("Threshold", 0.457f), ("Listen", 1f), ("Det HP", 0.349f), ("Det LP", 0.349f));
        Section("Pattern");
        // Rhythmic gate (the Pattern tab). Steps are written in eighths ('0'..'8' → 0..1, 8 levels);
        // their count sets Pattern Steps. Pattern Target .5 = Volume, 1 = Map (Pattern Out, a CV
        // source); Pattern Rate idx/4 = Sync 1/4 · 1/2 · 1 Bar · 2 Bars · 4 Bars (Free 4 · 2 · 1 ·
        // 0.5 · 0.25 Hz); Swing 0..1 → 0..75 %; Lookahead 0 keeps the pure patterns latency-free.
        Pat("Trance 16ths",     "8080880880808808", ("Pattern Smooth", 0.1f));
        Pat("Offbeat Pump",     "0080008000800080", ("Pattern Depth", 0.85f), ("Pattern Smooth", 0.35f));
        Pat("Four-Floor Pump",  "1468146814681468", ("Pattern Depth", 0.9f), ("Pattern Smooth", 0.5f));
        Pat("Stutter Bar",      "8888000080808800");
        Pat("Halftime Chop",    "8880000088800040", ("Pattern Rate", 0.75f), ("Pattern Smooth", 0.08f));
        Pat("Ramp Up",          "1234567812345678", ("Pattern Smooth", 0.5f));
        Pat("Chop Shop",        "8060830580628040", ("Pattern Smooth", 0.05f));
        Pat("Swung Gate",       "8080808080808080", ("Pattern Swing", 0.667f), ("Pattern Smooth", 0.1f));
        Pat("Dotted Eighths",   "8008008008008008", ("Pattern Smooth", 0.15f));
        Pat("Slow Pad Gate",    "80608040",         ("Pattern Rate", 1f), ("Pattern Depth", 0.75f), ("Pattern Smooth", 0.6f));
        Pat("Free Tremolo",     "84848484",         ("Pattern Sync", 0f), ("Pattern Rate", 0.5f), ("Pattern Depth", 0.6f), ("Pattern Smooth", 1f));
        Pat("32nd Roll",        "80008000800080008080808080808080");
        Pat("Gate Rider",       "8080808880808088", ("Pattern Gated", 1f), ("Pattern Depth", 0.7f), ("Pattern Smooth", 0.2f), ("Lookahead", 0.5f));
        Pat("MIDI Retrig Chop", "88088080",         ("Pattern Retrig", 1f), ("Pattern Rate", 0.25f), ("Pattern Smooth", 0.05f));
        Pat("Map Sequencer",    "1357864213578642", ("Pattern Target", 1f), ("Pattern Smooth", 0.3f));

        // ---- Nota Chamber (kind 20) — hybrid reverb, all params normalized 0..1 (unnamed params
        //      reset to their defaults). IR = index/16 (0 Concert Hall · .0625 Stone Vault · .125
        //      Cathedral · .1875 Scoring Stage · .25 Wood Chamber · .3125 Live Room · .375 Drum Room ·
        //      .4375 Tiled Bathroom · .5 Vocal Plate · .5625 Bright Plate · .625 Spring Tank · .6875
        //      Car Park · .75 Stairwell · .8125 Forest · .875 Gated Room · .9375 Metal Tank · 1 user).
        //      Blend = algorithm share; Algo Mode 0 Dark Hall/.333 Plate/.667 Quartz/1 Shimmer;
        //      Algo Decay 0.2·100^v s; predelays 500·v² ms; IR Size 0.5·4^v; Algo Size 0.4·6.25^v;
        //      Damping 500·36^v Hz; Low/High Decay ×0.25·16^v; EQ Low Cut 20·100^v, High Cut 1k·20^v,
        //      gains (v−.5)·36 dB; Duck Amount v·24 dB; Output −24+36·v dB; Width v·200 %.
        Section("Halls");
        Fx("chamber", 20, "Stone Vault",       ("IR", 0.0625f), ("Blend", 0.62f), ("Dry/Wet", 0.42f), ("Conv Predelay", 0.219f), ("IR Size", 0.619f), ("IR Attack", 0.19f), ("IR Decay", 0.74f),
                                               ("Algo Decay", 0.681f), ("Algo Size", 0.405f), ("Algo Diffusion", 0.62f), ("Algo Damping", 0.518f), ("Algo Predelay", 0.268f), ("Algo Low Decay", 0.595f), ("Algo High Decay", 0.235f),
                                               ("Duck Amount", 0.142f), ("Duck Release", 0.602f), ("EQ Low Cut", 0.389f), ("EQ High Cut", 0.8f));
        Fx("chamber", 20, "Concert Hall",      ("IR", 0f), ("Blend", 0.45f), ("Dry/Wet", 0.3f), ("Conv Predelay", 0.2f), ("Algo Decay", 0.6f), ("Algo Size", 0.6f), ("Algo Damping", 0.65f), ("EQ Low Cut", 0.301f));
        Fx("chamber", 20, "Cathedral Wash",    ("IR", 0.125f), ("Blend", 0.35f), ("Dry/Wet", 0.45f), ("Conv Predelay", 0.3f), ("IR Size", 0.6f), ("Algo Decay", 0.8f), ("Algo Size", 0.878f),
                                               ("Algo Diffusion", 0.85f), ("Algo Damping", 0.45f), ("Algo Low Decay", 0.646f), ("Mod Depth", 0.45f), ("Width", 0.7f));
        Fx("chamber", 20, "Scoring Stage",     ("IR", 0.1875f), ("Blend", 0.3f), ("Dry/Wet", 0.25f), ("Conv Predelay", 0.141f), ("Algo Decay", 0.5f), ("Algo Size", 0.55f));
        Fx("chamber", 20, "Vintage Hall",      ("Blend", 0.85f), ("Dry/Wet", 0.3f), ("Algo Vintage", 1f), ("Algo Decay", 0.65f), ("Mod Rate", 0.55f), ("Mod Depth", 0.5f), ("EQ High Cut", 0.694f));
        Fx("chamber", 20, "Ducked Vocal Hall", ("IR", 0.1875f), ("Blend", 0.55f), ("Dry/Wet", 0.35f), ("Conv Predelay", 0.3f), ("Algo Decay", 0.62f), ("Duck Amount", 0.375f), ("Duck Release", 0.548f));
        Section("Rooms");
        Fx("chamber", 20, "Wood Chamber",      ("IR", 0.25f), ("Blend", 0.25f), ("Dry/Wet", 0.25f), ("Conv Predelay", 0.1f), ("Algo Mode", 0.667f), ("Algo Decay", 0.4f), ("Algo Size", 0.3f));
        Fx("chamber", 20, "Drum Room",         ("IR", 0.375f), ("Blend", 0.1f), ("Dry/Wet", 0.22f), ("Conv Predelay", 0f), ("Algo Decay", 0.3f), ("EQ Low Cut", 0.437f), ("Duck Amount", 0.2f), ("Duck Release", 0.4f));
        Fx("chamber", 20, "Live Room",         ("IR", 0.3125f), ("Blend", 0.2f), ("Dry/Wet", 0.2f), ("Algo Decay", 0.35f), ("EQ Low Cut", 0.5f), ("EQ High Cut", 0.8f));
        Fx("chamber", 20, "Car Park",          ("IR", 0.6875f), ("Blend", 0.3f), ("Dry/Wet", 0.3f), ("Algo Mode", 0.667f), ("Algo Decay", 0.62f));
        Fx("chamber", 20, "Gated Snare",       ("IR", 0.875f), ("Blend", 0f), ("Algo On", 0f), ("Dry/Wet", 0.35f), ("EQ Low Cut", 0.5f));
        Section("Plates & Springs");
        Fx("chamber", 20, "Vocal Plate",       ("IR", 0.5f), ("Blend", 0.5f), ("Dry/Wet", 0.28f), ("Conv Predelay", 0.245f), ("Algo Mode", 0.333f), ("Algo Decay", 0.5f), ("Algo Size", 0.45f),
                                               ("Algo Diffusion", 0.8f), ("Algo Damping", 0.8f), ("Algo High Decay", 0.45f), ("Algo Predelay", 0.245f), ("EQ Low Cut", 0.5f), ("Duck Amount", 0.25f), ("Duck Release", 0.477f));
        Fx("chamber", 20, "Snare Plate",       ("IR", 0.5625f), ("Blend", 0.55f), ("Dry/Wet", 0.3f), ("Algo Mode", 0.333f), ("Algo Decay", 0.42f), ("Algo Damping", 0.85f), ("EQ Low Cut", 0.588f));
        Fx("chamber", 20, "Spring Box",        ("IR", 0.625f), ("Blend", 0f), ("Algo On", 0f), ("Dry/Wet", 0.3f), ("EQ Low Cut", 0.5f), ("EQ High Cut", 0.6f));
        Fx("chamber", 20, "Metal Tank",        ("IR", 0.9375f), ("Blend", 0.2f), ("Dry/Wet", 0.3f), ("IR Size", 0.4f));
        Section("Ambient");
        Fx("chamber", 20, "Wide Shimmer",      ("IR", 0.125f), ("Blend", 0.48f), ("Dry/Wet", 0.55f), ("Algo Mode", 1f), ("Algo Decay", 0.8f), ("Algo Diffusion", 0.9f),
                                               ("Mod Rate", 0.419f), ("Mod Depth", 0.38f), ("Shimmer Amount", 0.52f), ("Shimmer Pitch", 1f), ("Shimmer Feedback", 1f),
                                               ("EQ Low Cut", 0.389f), ("EQ Low Gain", 0.389f), ("EQ High Shelf", 0.589f), ("EQ High Cut", 0.8f), ("Width", 0.64f), ("Bass Mono", 0.548f), ("Output", 0.611f));
        Fx("chamber", 20, "Octave Down Bloom", ("Blend", 1f), ("Conv On", 0f), ("Dry/Wet", 0.45f), ("Algo Mode", 1f), ("Algo Decay", 0.75f), ("Shimmer Amount", 0.45f), ("Shimmer Pitch", 0f),
                                               ("Shimmer Feedback", 0f), ("Algo Damping", 0.45f), ("Mod Depth", 0.4f));
        Fx("chamber", 20, "Endless Pad",       ("Blend", 1f), ("Conv On", 0f), ("Dry/Wet", 0.5f), ("Algo Mode", 1f), ("Algo Decay", 1f), ("Algo Size", 0.8f), ("Algo Diffusion", 0.9f),
                                               ("Shimmer Amount", 0.6f), ("Mod Depth", 0.5f), ("Width", 0.75f), ("EQ Low Cut", 0.5f));
        Fx("chamber", 20, "Reverse Swell",     ("IR", 0.0625f), ("IR Reverse", 1f), ("IR Decay", 0.55f), ("Blend", 0.15f), ("Dry/Wet", 0.4f), ("Conv Predelay", 0f), ("Algo Decay", 0.5f));
        Fx("chamber", 20, "Forest Echoes",     ("IR", 0.8125f), ("Blend", 0.2f), ("Dry/Wet", 0.3f), ("Algo Mode", 0.667f), ("Algo Decay", 0.45f), ("Algo Diffusion", 0.3f));
        Section("Sends");
        Fx("chamber", 20, "Send · Big Hall",   ("IR", 0f), ("Blend", 0.5f), ("Wet Only", 1f), ("Conv Predelay", 0.2f), ("Algo Decay", 0.65f), ("EQ Low Cut", 0.437f), ("EQ High Cut", 0.8f), ("Bass Mono", 0.548f));
        Fx("chamber", 20, "Send · Plate",      ("IR", 0.5f), ("Blend", 0.5f), ("Wet Only", 1f), ("Algo Mode", 0.333f), ("Algo Decay", 0.5f), ("Conv Predelay", 0.2f), ("Algo Predelay", 0.2f), ("EQ Low Cut", 0.5f));

        // ---- Nota Prism (kind 21) — three-band dynamics, all params normalized 0..1 (unnamed params
        //      reset to their defaults: every band compresses −18 dB 2:1). Bands 0 = 3 / .5 = 2 / 1 = 1;
        //      Crossover 20·1000^v Hz (180 Hz .318, 2.4 kHz .693); Above Thresh −60+60·v dB; Above Ratio
        //      = 1 − 1/ratio (.5 = 2:1, .75 = 4:1, 1 = ∞:1, 0 = off); Below Thresh −80+80·v dB; Below Ratio
        //      4^((v−.5)·2) (.5 = 1:1, .75 = 2:1 expansion, .25 = 2:1 upward); Attack 0.1·3000^v ms;
        //      Release 5·600^v ms; Gain / Input / Output (v−.5)·48 dB; Floor v·48 dB; Knee v·24 dB; Lookahead v·10 ms.
        Section("Mix & Bus");
        // OTT — stereo-power RMS multiband dynamics: 88.3 Hz / 2.5 kHz LR4,
        // 10 ms stereo-power RMS, fast-rise / smooth-fall linear envelope (tA 7.17 / 3.36 / 2.025 ms,
        // tR 70.5 / 70.5 / 33 ms), Depth-scaled pre/post band weights, 2-sample sync, uniform +36 dB lift.
        Fx("prism", 21, "OTT",                ("Amount", 1f), ("Mix", 1f), ("Time", 0.5f), ("Input", 0.5f), ("Output", 0.5f),
                                              ("Upward", 1f), ("Downward", 1f), ("Detect", 0.5f), ("Soft Clip", 1f),
                                              ("Stereo Link", 1f), ("Depth Scale", 0f),
                                              ("Crossover Low", 0.2149769f), ("Crossover High", 0.6989700f),
                                              ("Low Above Thresh", 26.2f / 60), ("Low Above Ratio", 0.999f), ("Low Attack", 0.533637f), ("Low Release", 0.413663f),
                                              ("Low Below On", 1f), ("Low Below Thresh", 39.2f / 80), ("Low Below Ratio", 0f), ("Low Below Attack", 0.533637f), ("Low Below Release", 0.413663f),
                                              ("Low Gain", 0.5f), ("Low Floor", 36f / 48), ("Low Knee", 0f),
                                              ("Mid Above Thresh", 29.8f / 60), ("Mid Above Ratio", 0.99f), ("Mid Attack", 0.438966f), ("Mid Release", 0.413663f),
                                              ("Mid Below On", 1f), ("Mid Below Thresh", 38.2f / 80), ("Mid Below Ratio", 0f), ("Mid Below Attack", 0.438966f), ("Mid Below Release", 0.413663f),
                                              ("Mid Gain", 0.5f), ("Mid Floor", 36f / 48), ("Mid Knee", 0f),
                                              ("High Above Thresh", 24.5f / 60), ("High Above Ratio", 0.99f), ("High Attack", 0.375720f), ("High Release", 0.294996f),
                                              ("High Below On", 1f), ("High Below Thresh", 39.2f / 80), ("High Below Ratio", 0f), ("High Below Attack", 0.375720f), ("High Below Release", 0.294996f),
                                              ("High Gain", 0.5f), ("High Floor", 36f / 48), ("High Knee", 0f));
        Fx("prism", 21, "Bus Glue",           ("Amount", 0.74f), ("Output", 0.525f), ("Soft Clip", 1f),
                                              ("Low Above Thresh", 0.767f), ("Low Above Ratio", 0.667f), ("Low Gain", 0.529f),
                                              ("Mid Below On", 1f), ("Mid Below Thresh", 0.475f), ("Mid Below Ratio", 0.6214f),
                                              ("High Above Thresh", 0.6f), ("High Above Ratio", 0.75f), ("High Gain", 0.483f));
        Fx("prism", 21, "Upward Squash",      ("Amount", 0.8f), ("Mix", 0.65f), ("Output", 0.4375f), ("Soft Clip", 1f),
                                              ("Low Above Thresh", 0.533f), ("Low Above Ratio", 0.9f), ("Low Attack", 0.4248f), ("Low Release", 0.4334f), ("Low Gain", 0.5625f),
                                              ("Low Below On", 1f), ("Low Below Ratio", 0f), ("Low Below Attack", 0.4248f), ("Low Below Release", 0.4334f), ("Low Floor", 0.75f),
                                              ("Mid Above Thresh", 0.533f), ("Mid Above Ratio", 0.9f), ("Mid Attack", 0.4248f), ("Mid Release", 0.4334f),
                                              ("Mid Below On", 1f), ("Mid Below Ratio", 0f), ("Mid Below Attack", 0.4248f), ("Mid Below Release", 0.4334f), ("Mid Floor", 0.75f),
                                              ("High Above Thresh", 0.533f), ("High Above Ratio", 0.9f), ("High Attack", 0.4248f), ("High Release", 0.4334f), ("High Gain", 0.5625f),
                                              ("High Below On", 1f), ("High Below Ratio", 0f), ("High Below Attack", 0.4248f), ("High Below Release", 0.4334f), ("High Floor", 0.75f));
        Fx("prism", 21, "Noise Floor Cleanup",("Low Above Ratio", 0f), ("Mid Above Ratio", 0f), ("High Above Ratio", 0f),
                                              ("Low Below On", 1f), ("Low Below Thresh", 0.375f), ("Low Below Ratio", 0.8962f),
                                              ("Mid Below On", 1f), ("Mid Below Thresh", 0.375f), ("Mid Below Ratio", 0.8962f),
                                              ("High Below On", 1f), ("High Below Thresh", 0.4375f), ("High Below Ratio", 0.8962f), ("High Floor", 0.625f));
        Fx("prism", 21, "Single-Band Leveler",("Bands", 1f), ("Detect", 1f), ("Auto Makeup", 1f),
                                              ("Mid Above Thresh", 0.6f), ("Mid Above Ratio", 0.667f), ("Mid Attack", 0.7124f), ("Mid Release", 0.6401f), ("Mid Auto Release", 1f), ("Mid Knee", 0.5f));
        Fx("prism", 21, "Parallel Crush",     ("Mix", 0.4f), ("Output", 0.54f),
                                              ("Low Above Thresh", 0.5f), ("Low Above Ratio", 0.9f), ("Low Attack", 0.4248f), ("Low Release", 0.4334f), ("Low Gain", 0.625f),
                                              ("Mid Above Thresh", 0.5f), ("Mid Above Ratio", 0.9f), ("Mid Attack", 0.4248f), ("Mid Release", 0.4334f), ("Mid Gain", 0.625f),
                                              ("High Above Thresh", 0.5f), ("High Above Ratio", 0.9f), ("High Attack", 0.4248f), ("High Release", 0.4334f), ("High Gain", 0.625f));
        Fx("prism", 21, "Gentle OTT",         ("Amount", 0.35f), ("Mix", 0.5f), ("Detect", 0.5f), ("Soft Clip", 1f), ("Stereo Link", 1f),
                                              ("Crossover Low", 0.2149769f), ("Crossover High", 0.6989700f),
                                              ("Low Above Thresh", 26.2f / 60), ("Low Above Ratio", 0.999f), ("Low Attack", 0.533637f), ("Low Release", 0.413663f),
                                              ("Low Below On", 1f), ("Low Below Thresh", 39.2f / 80), ("Low Below Ratio", 0f), ("Low Below Attack", 0.533637f), ("Low Below Release", 0.413663f),
                                              ("Low Floor", 36f / 48), ("Low Knee", 0f),
                                              ("Mid Above Thresh", 29.8f / 60), ("Mid Above Ratio", 0.99f), ("Mid Attack", 0.438966f), ("Mid Release", 0.413663f),
                                              ("Mid Below On", 1f), ("Mid Below Thresh", 38.2f / 80), ("Mid Below Ratio", 0f), ("Mid Below Attack", 0.438966f), ("Mid Below Release", 0.413663f),
                                              ("Mid Floor", 36f / 48), ("Mid Knee", 0f),
                                              ("High Above Thresh", 24.5f / 60), ("High Above Ratio", 0.99f), ("High Attack", 0.375720f), ("High Release", 0.294996f),
                                              ("High Below On", 1f), ("High Below Thresh", 39.2f / 80), ("High Below Ratio", 0f), ("High Below Attack", 0.375720f), ("High Below Release", 0.294996f),
                                              ("High Floor", 36f / 48), ("High Knee", 0f));
        Fx("prism", 21, "Warm Feedback Glue", ("Detect", 1f), ("Feedback", 1f), ("Stereo Link", 0.7f), ("Auto Makeup", 1f), ("Soft Clip", 1f),
                                              ("Crossover Low", 0.2917f), ("Crossover High", 0.7254f),
                                              ("Low Above Thresh", 0.667f), ("Low Above Ratio", 0.5f), ("Low Attack", 0.6897f), ("Low Release", 0.5767f), ("Low Knee", 0.5f), ("Low Auto Release", 1f),
                                              ("Mid Above Thresh", 0.667f), ("Mid Above Ratio", 0.5f), ("Mid Attack", 0.6258f), ("Mid Release", 0.5317f), ("Mid Knee", 0.5f), ("Mid Auto Release", 1f),
                                              ("High Above Thresh", 0.633f), ("High Above Ratio", 0.6f), ("High Attack", 0.5473f), ("High Release", 0.4683f), ("High Knee", 0.5f), ("High Auto Release", 1f));
        Fx("prism", 21, "Mud Cleaner",        ("Crossover Low", 0.2594f), ("Crossover High", 0.4337f), ("Detect", 1f), ("Lookahead", 0.1f),
                                              ("Low On", 0f), ("High On", 0f),
                                              ("Mid Above Thresh", 0.633f), ("Mid Above Ratio", 0.667f), ("Mid Attack", 0.5940f), ("Mid Release", 0.4683f), ("Mid Knee", 0.375f), ("Mid Auto Release", 1f));
        Fx("prism", 21, "Harshness Tamer",    ("Crossover Low", 0.6667f), ("Crossover High", 0.8257f), ("Detect", 1f), ("Lookahead", 0.2f),
                                              ("Low On", 0f), ("High On", 0f),
                                              ("Mid Above Thresh", 0.6f), ("Mid Above Ratio", 0.714f), ("Mid Attack", 0.4248f), ("Mid Release", 0.3885f), ("Mid Knee", 0.25f));
        Fx("prism", 21, "Mid-Side Width",     ("Mid/Side", 1f), ("Stereo Link", 0f), ("Low Side Suppress", 1f), ("Detect", 1f), ("Soft Clip", 1f),
                                              ("Crossover Low", 0.2917f), ("Crossover High", 0.7254f),
                                              ("Low Above Thresh", 0.667f), ("Low Above Ratio", 0.667f), ("Low Attack", 0.6618f), ("Low Release", 0.5317f), ("Low Knee", 0.25f),
                                              ("Mid Above Thresh", 0.7f), ("Mid Above Ratio", 0.5f), ("Mid Attack", 0.5752f), ("Mid Release", 0.4968f),
                                              ("Mid Below On", 1f), ("Mid Below Thresh", 0.5f), ("Mid Below Ratio", 0.3537f), ("Mid Floor", 0.125f),
                                              ("High Above Thresh", 0.667f), ("High Above Ratio", 0.5f), ("High Attack", 0.4886f), ("High Release", 0.4334f), ("High Gain", 0.5208f),
                                              ("High Below On", 1f), ("High Below Thresh", 0.475f), ("High Below Ratio", 0.3537f), ("High Floor", 0.125f));
        Section("Mastering");
        Fx("prism", 21, "Low-End Tamer",      ("Crossover Low", 0.2594f), ("Crossover High", 0.699f),
                                              ("Low Above Thresh", 0.6f), ("Low Above Ratio", 0.75f), ("Low Attack", 0.6618f), ("Low Release", 0.5317f),
                                              ("Mid Above Ratio", 0f), ("High Above Ratio", 0f));
        Fx("prism", 21, "Gentle Master",      ("Lookahead", 0.5f), ("Soft Clip", 1f), ("Crossover Low", 0.3333f), ("Crossover High", 0.7253f),
                                              ("Low Above Thresh", 0.667f), ("Low Above Ratio", 0.333f), ("Low Attack", 0.7124f), ("Low Release", 0.6401f), ("Low Knee", 0.5f), ("Low Auto Release", 1f),
                                              ("Mid Above Thresh", 0.667f), ("Mid Above Ratio", 0.333f), ("Mid Attack", 0.7124f), ("Mid Release", 0.6401f), ("Mid Knee", 0.5f), ("Mid Auto Release", 1f),
                                              ("High Above Thresh", 0.667f), ("High Above Ratio", 0.333f), ("High Attack", 0.6618f), ("High Release", 0.5767f), ("High Knee", 0.5f), ("High Auto Release", 1f));
        Fx("prism", 21, "Air Lift",           ("Crossover High", 0.8257f), ("Low Above Ratio", 0f), ("Mid Above Ratio", 0f),
                                              ("High Above Thresh", 0.6f), ("High Above Ratio", 0.5f), ("High Gain", 0.5417f),
                                              ("High Below On", 1f), ("High Below Thresh", 0.4375f), ("High Below Ratio", 0.25f), ("High Floor", 0.25f));
        Fx("prism", 21, "Mid-Side Master",    ("Mid/Side", 1f), ("Stereo Link", 0.35f), ("Low Side Suppress", 1f), ("Detect", 1f), ("Lookahead", 0.3f), ("Soft Clip", 1f),
                                              ("Crossover Low", 0.2594f), ("Crossover High", 0.7477f),
                                              ("Low Above Thresh", 0.7f), ("Low Above Ratio", 0.333f), ("Low Attack", 0.7124f), ("Low Release", 0.6116f), ("Low Knee", 0.5f), ("Low Auto Release", 1f),
                                              ("Mid Above Thresh", 0.7f), ("Mid Above Ratio", 0.333f), ("Mid Attack", 0.6618f), ("Mid Release", 0.5767f), ("Mid Knee", 0.5f), ("Mid Auto Release", 1f),
                                              ("High Above Thresh", 0.667f), ("High Above Ratio", 0.5f), ("High Attack", 0.5752f), ("High Release", 0.4968f), ("High Knee", 0.5f), ("High Auto Release", 1f), ("High Gain", 0.5104f));
        Fx("prism", 21, "Broadcast Loudness", ("Detect", 1f), ("Lookahead", 0.4f), ("Auto Makeup", 1f), ("Soft Clip", 1f),
                                              ("Crossover Low", 0.2917f), ("Crossover High", 0.7254f),
                                              ("Low Above Thresh", 0.633f), ("Low Above Ratio", 0.6f), ("Low Attack", 0.6618f), ("Low Release", 0.5767f), ("Low Knee", 0.375f), ("Low Auto Release", 1f),
                                              ("Low Below On", 1f), ("Low Below Thresh", 0.55f), ("Low Below Ratio", 0.3537f), ("Low Floor", 0.125f),
                                              ("Mid Above Thresh", 0.633f), ("Mid Above Ratio", 0.6f), ("Mid Attack", 0.6258f), ("Mid Release", 0.5317f), ("Mid Knee", 0.375f), ("Mid Auto Release", 1f),
                                              ("Mid Below On", 1f), ("Mid Below Thresh", 0.55f), ("Mid Below Ratio", 0.3537f), ("Mid Floor", 0.125f),
                                              ("High Above Thresh", 0.6f), ("High Above Ratio", 0.6f), ("High Attack", 0.5473f), ("High Release", 0.4683f), ("High Knee", 0.375f), ("High Auto Release", 1f),
                                              ("High Below On", 1f), ("High Below Thresh", 0.5f), ("High Below Ratio", 0.3537f), ("High Floor", 0.125f));
        Section("Vocals");
        Fx("prism", 21, "Vocal Control",      ("Amount", 0.8f), ("Detect", 1f), ("Lookahead", 0.3f), ("Output", 0.55f), ("Auto Makeup", 1f),
                                              ("Crossover Low", 0.2917f), ("Crossover High", 0.7993f),
                                              ("Low Above Thresh", 0.6f), ("Low Above Ratio", 0.75f), ("Low Attack", 0.7038f), ("Low Release", 0.6596f), ("Low Auto Release", 1f), ("Low Gain", 0.479f),
                                              ("Mid Above Thresh", 0.667f), ("Mid Attack", 0.5752f), ("Mid Release", 0.6052f),
                                              ("High Above Thresh", 0.5f), ("High Above Ratio", 0.667f), ("High Attack", 0.4248f), ("High Release", 0.4968f), ("High Auto Release", 1f));
        Fx("prism", 21, "De-Esser",           ("Crossover Low", 0.534f), ("Crossover High", 0.8257f), ("Lookahead", 0.2f),
                                              ("Low Above Ratio", 0f), ("Mid Above Ratio", 0f),
                                              ("High Above Thresh", 0.5f), ("High Above Ratio", 0.833f), ("High Attack", 0.2876f), ("High Release", 0.36f), ("High Knee", 0.125f));
        Fx("prism", 21, "Vocal Presence",     ("Detect", 1f), ("Lookahead", 0.2f), ("Auto Makeup", 1f), ("Soft Clip", 1f),
                                              ("Crossover Low", 0.3181f), ("Crossover High", 0.7477f),
                                              ("Low Above Thresh", 0.633f), ("Low Above Ratio", 0.667f), ("Low Attack", 0.6258f), ("Low Release", 0.5317f), ("Low Gain", 0.4792f),
                                              ("Mid Above Thresh", 0.667f), ("Mid Above Ratio", 0.5f), ("Mid Attack", 0.5473f), ("Mid Release", 0.4968f), ("Mid Auto Release", 1f),
                                              ("Mid Below On", 1f), ("Mid Below Thresh", 0.55f), ("Mid Below Ratio", 0.3537f), ("Mid Floor", 0.125f),
                                              ("High Above Thresh", 0.6f), ("High Above Ratio", 0.75f), ("High Attack", 0.3742f), ("High Release", 0.3885f), ("High Gain", 0.5313f));
        Fx("prism", 21, "Podcast & Dialogue", ("Detect", 1f), ("Lookahead", 0.3f), ("Auto Makeup", 1f), ("Soft Clip", 1f),
                                              ("Crossover Low", 0.3333f), ("Crossover High", 0.7670f),
                                              ("Low Above Thresh", 0.6f), ("Low Above Ratio", 0.75f), ("Low Attack", 0.5752f), ("Low Release", 0.4968f), ("Low Gain", 0.4792f),
                                              ("Low Below On", 1f), ("Low Below Thresh", 0.4375f), ("Low Below Ratio", 0.75f), ("Low Floor", 0.25f),
                                              ("Mid Above Thresh", 0.633f), ("Mid Above Ratio", 0.667f), ("Mid Attack", 0.5473f), ("Mid Release", 0.4968f), ("Mid Auto Release", 1f),
                                              ("Mid Below On", 1f), ("Mid Below Thresh", 0.4f), ("Mid Below Ratio", 0.75f), ("Mid Floor", 0.25f),
                                              ("High Above Thresh", 0.567f), ("High Above Ratio", 0.75f), ("High Attack", 0.3742f), ("High Release", 0.3885f));
        Section("Drums & Bass");
        Fx("prism", 21, "Drum Punch",         ("Crossover Low", 0.3333f), ("Crossover High", 0.7253f), ("Output", 0.52f),
                                              ("Low Above Thresh", 0.8f), ("Low Attack", 0.7124f), ("Low Release", 0.4683f), ("Low Gain", 0.5417f),
                                              ("Low Below On", 1f), ("Low Below Thresh", 0.5625f), ("Low Below Ratio", 0.75f), ("Low Floor", 0.25f),
                                              ("Mid Above Thresh", 0.8f), ("Mid Attack", 0.6618f), ("Mid Release", 0.4334f),
                                              ("Mid Below On", 1f), ("Mid Below Thresh", 0.5625f), ("Mid Below Ratio", 0.75f), ("Mid Floor", 0.25f),
                                              ("High Above Thresh", 0.8f), ("High Attack", 0.5752f), ("High Release", 0.36f),
                                              ("High Below On", 1f), ("High Below Thresh", 0.5f), ("High Below Ratio", 0.75f), ("High Floor", 0.25f));
        Fx("prism", 21, "Drum Bus Glue",      ("Feedback", 1f), ("Stereo Link", 0.85f), ("Soft Clip", 1f),
                                              ("Crossover Low", 0.2917f), ("Crossover High", 0.7670f),
                                              ("Low Above Thresh", 0.7f), ("Low Above Ratio", 0.667f), ("Low Attack", 0.7124f), ("Low Release", 0.4683f), ("Low Gain", 0.5208f), ("Low Knee", 0.25f),
                                              ("Mid Above Thresh", 0.7f), ("Mid Above Ratio", 0.667f), ("Mid Attack", 0.6897f), ("Mid Release", 0.4683f), ("Mid Auto Release", 1f), ("Mid Knee", 0.25f),
                                              ("High Above Thresh", 0.667f), ("High Above Ratio", 0.5f), ("High Attack", 0.5473f), ("High Release", 0.3885f), ("High Knee", 0.25f));
        Fx("prism", 21, "Two-Band Bass",      ("Bands", 0.5f), ("Crossover Low", 0.3333f), ("Detect", 1f),
                                              ("Low Above Thresh", 0.667f), ("Low Above Ratio", 0.75f), ("Low Attack", 0.6618f), ("Low Release", 0.5767f),
                                              ("Mid Above Thresh", 0.6f), ("Mid Attack", 0.4886f), ("Mid Release", 0.4683f));
        Fx("prism", 21, "Tight Sub & Bass",   ("Detect", 1f), ("Lookahead", 0.2f), ("Crossover Low", 0.2594f), ("Crossover High", 0.6514f),
                                              ("Low Above Thresh", 0.633f), ("Low Above Ratio", 0.8f), ("Low Attack", 0.6258f), ("Low Release", 0.5317f), ("Low Gain", 0.5208f),
                                              ("Low Below On", 1f), ("Low Below Thresh", 0.525f), ("Low Below Ratio", 0.3537f), ("Low Floor", 0.125f),
                                              ("Mid Above Thresh", 0.667f), ("Mid Above Ratio", 0.5f), ("Mid Attack", 0.5473f), ("Mid Release", 0.4683f),
                                              ("High On", 0f));
        Fx("prism", 21, "Cymbal & Overhead Tamer", ("Crossover Low", 0.4660f), ("Crossover High", 0.7670f), ("Lookahead", 0.2f), ("Stereo Link", 0.6f),
                                              ("Low On", 0f), ("Mid On", 0f),
                                              ("High Above Thresh", 0.633f), ("High Above Ratio", 0.75f), ("High Attack", 0.3742f), ("High Release", 0.4334f), ("High Knee", 0.25f));
        Section("Instruments");
        Fx("prism", 21, "Acoustic Guitar Polish", ("Lookahead", 0.2f), ("Crossover Low", 0.3333f), ("Crossover High", 0.7477f),
                                              ("Low Above Thresh", 0.633f), ("Low Above Ratio", 0.714f), ("Low Attack", 0.6258f), ("Low Release", 0.5317f), ("Low Gain", 0.4792f),
                                              ("Mid Above Thresh", 0.7f), ("Mid Above Ratio", 0.5f), ("Mid Attack", 0.6618f), ("Mid Release", 0.5317f), ("Mid Knee", 0.375f),
                                              ("High Above Thresh", 0.633f), ("High Above Ratio", 0.667f), ("High Attack", 0.4248f), ("High Release", 0.4137f), ("High Gain", 0.5208f));
        Fx("prism", 21, "Electric Guitar Chug", ("Crossover Low", 0.2594f), ("Crossover High", 0.4143f), ("Lookahead", 0.1f),
                                              ("Low On", 0f), ("High On", 0f),
                                              ("Mid Above Thresh", 0.667f), ("Mid Above Ratio", 0.75f), ("Mid Attack", 0.5752f), ("Mid Release", 0.4334f), ("Mid Knee", 0.25f));
        Fx("prism", 21, "Synth & Pad Sculpt", ("Mid/Side", 1f), ("Stereo Link", 0.4f), ("Low Side Suppress", 1f), ("Detect", 1f),
                                              ("Crossover Low", 0.3181f), ("Crossover High", 0.7254f),
                                              ("Low Above Thresh", 0.633f), ("Low Above Ratio", 0.667f), ("Low Attack", 0.6618f), ("Low Release", 0.5767f),
                                              ("Mid Above Thresh", 0.667f), ("Mid Above Ratio", 0.5f), ("Mid Attack", 0.6258f), ("Mid Release", 0.5317f), ("Mid Auto Release", 1f),
                                              ("High Above Thresh", 0.667f), ("High Above Ratio", 0.5f), ("High Attack", 0.5473f), ("High Release", 0.4968f),
                                              ("High Below On", 1f), ("High Below Thresh", 0.475f), ("High Below Ratio", 0.3537f), ("High Floor", 0.125f));
        Fx("prism", 21, "Piano & Keys Balance", ("Detect", 1f), ("Stereo Link", 0.7f), ("Crossover Low", 0.3656f), ("Crossover High", 0.6990f),
                                              ("Low Above Thresh", 0.667f), ("Low Above Ratio", 0.6f), ("Low Attack", 0.6897f), ("Low Release", 0.5767f), ("Low Knee", 0.5f), ("Low Auto Release", 1f),
                                              ("Mid Above Thresh", 0.667f), ("Mid Above Ratio", 0.5f), ("Mid Attack", 0.6258f), ("Mid Release", 0.5317f), ("Mid Knee", 0.5f), ("Mid Auto Release", 1f),
                                              ("High Above Thresh", 0.667f), ("High Above Ratio", 0.5f), ("High Attack", 0.5752f), ("High Release", 0.4968f), ("High Knee", 0.5f), ("High Auto Release", 1f));

        // ---- Nota Lens (kind 22) — analyzer, all params normalized 0..1 (unnamed params reset to
        //      their defaults: a 4096-point Hann spectrum, −6 dB top over 90 dB). Discrete choices:
        //      Graph Spectrum 0 / Scope .5 / Waterfall 1 · Spectrum FFT 512 0 / 2048 .333 / 4096 .667 /
        //      16384 1 · Window Hann 0 / Blackman-Harris .5 / Flat-top 1 · Scope Trigger Auto 0 /
        //      Normal .5 / Single 1 · Edge rising 0 / falling 1 · Waterfall Speed 4 s 0 / 12 s .5 /
        //      60 s 1 · Waterfall Overlap 0 % 0 / 50 % .333 / 75 % .667 / 87.5 % 1.
        //      Continuous: Average = (n−1)/15 · Tilt = dB per octave / 9 · Floor / Waterfall Floor =
        //      (dB + 120)/80 · Scale Top = (24 − dB)/60 · Scale Range = (dB − 30)/90 · Waterfall Gain =
        //      (dB + 24)/48 · Rate = (fps − 10)/50 · Level = level/2 + .5 · Holdoff = ms/200 ·
        //      exponential: Decay 0.05…8 s, Peak Time 0.5…30 s, Persist Time 0.05…2 s,
        //      Time/Div 20 µs…20 ms, Volt/Div 0.02…2.
        Section("Spectrum");
        Fx("lens", 22, "Mix Overview",         ("Graph", 0f), ("Spectrum FFT", 0.667f), ("Spectrum Average", 0.2f), ("Spectrum Smooth", 0.35f),
                                               ("Spectrum Decay", 0.5463f), ("Spectrum Tilt", 0.5f), ("Scale Top", 0.5f), ("Scale Range", 0.667f),
                                               ("Spectrum Peak Hold", 1f), ("Spectrum Peak Time", 0.5079f));
        Fx("lens", 22, "Fine Resolution",      ("Graph", 0f), ("Spectrum FFT", 1f), ("Spectrum Window", 0.5f), ("Spectrum Average", 0.4667f),
                                               ("Spectrum Smooth", 0.2f), ("Spectrum Decay", 0.6702f), ("Scale Top", 0.5f), ("Scale Range", 0.667f), ("Display Rate", 0.4f));
        Fx("lens", 22, "Fast Response",        ("Graph", 0f), ("Spectrum FFT", 0f), ("Spectrum Average", 0f), ("Spectrum Smooth", 0.15f),
                                               ("Spectrum Decay", 0.1366f), ("Spectrum Peak Hold", 0f), ("Display Rate", 1f), ("Scale Range", 0.4667f));
        Fx("lens", 22, "Low End Focus",        ("Graph", 0f), ("Spectrum FFT", 1f), ("Spectrum Average", 0.4667f), ("Spectrum Smooth", 0.5f),
                                               ("Spectrum Tilt", 0f), ("Scale Top", 0.6f), ("Scale Range", 0.333f), ("Display Note Grid", 1f));
        Fx("lens", 22, "Tonal Balance",        ("Graph", 0f), ("Spectrum FFT", 0.667f), ("Spectrum Average", 0.4667f), ("Spectrum Smooth", 0.8f),
                                               ("Spectrum Tilt", 0.5f), ("Spectrum Decay", 0.8068f), ("Scale Top", 0.4f), ("Scale Range", 0.4667f));
        Fx("lens", 22, "Peak Finder",          ("Graph", 0f), ("Spectrum FFT", 1f), ("Spectrum Window", 1f), ("Spectrum Average", 0f),
                                               ("Spectrum Smooth", 0f), ("Spectrum Peak Hold", 1f), ("Spectrum Peak Time", 1f), ("Scale Range", 0.778f));
        Fx("lens", 22, "Flat-Top Calibration", ("Graph", 0f), ("Spectrum FFT", 1f), ("Spectrum Window", 1f), ("Spectrum Average", 1f),
                                               ("Spectrum Smooth", 0f), ("Spectrum Tilt", 0f), ("Scale Top", 0.4f), ("Scale Range", 0.667f), ("Display Rate", 0.2f));
        Fx("lens", 22, "Mid / Side Check",     ("Graph", 0f), ("Mid/Side", 1f), ("Source", 0.5f), ("Spectrum FFT", 0.667f),
                                               ("Spectrum Tilt", 0.5f), ("Spectrum Smooth", 0.45f), ("Scale Range", 0.667f));
        Fx("lens", 22, "Noise Floor",          ("Graph", 0f), ("Spectrum FFT", 1f), ("Spectrum Average", 1f), ("Spectrum Decay", 0.8068f),
                                               ("Spectrum Floor", 0f), ("Scale Top", 0.8f), ("Scale Range", 1f), ("Spectrum Peak Hold", 1f), ("Spectrum Peak Time", 1f));
        Fx("lens", 22, "Tuning Check",         ("Graph", 0f), ("Spectrum FFT", 1f), ("Spectrum Window", 1f), ("Spectrum Smooth", 0f),
                                               ("Spectrum Average", 0.4667f), ("Display Note Grid", 1f), ("Scale Top", 0.6f), ("Scale Range", 0.333f));
        Fx("lens", 22, "Loudness Watch",       ("Graph", 0f), ("Spectrum FFT", 0.667f), ("Spectrum Tilt", 0.5f), ("Spectrum Average", 1f),
                                               ("Spectrum Decay", 0.8068f), ("Scale Top", 0.4f), ("Scale Range", 0.333f), ("Spectrum Peak Hold", 1f));
        Fx("lens", 22, "Linear Sweep",         ("Graph", 0f), ("Display Log Freq", 0f), ("Spectrum FFT", 1f), ("Spectrum Smooth", 0.2f),
                                               ("Spectrum Average", 0.2f), ("Scale Range", 0.667f));
        Fx("lens", 22, "Master Bus",           ("Graph", 0f), ("Spectrum FFT", 1f), ("Spectrum Window", 0.5f), ("Spectrum Tilt", 0.5f),
                                               ("Spectrum Average", 0.4667f), ("Spectrum Smooth", 0.45f), ("Scale Top", 0.4f), ("Scale Range", 0.667f),
                                               ("Spectrum Peak Hold", 1f), ("Spectrum Peak Time", 0.6772f));
        Section("Scope");
        Fx("lens", 22, "Scope · Waveform",     ("Graph", 0.5f), ("Scope Time/Div", 0.667f), ("Scope Volt/Div", 0.699f), ("Scope Trigger", 0f),
                                               ("Scope Level", 0.59f), ("Scope Persist", 1f), ("Scope Persist Time", 0.5769f), ("Scope Traces", 0.286f), ("Scope Bright", 0.66f));
        Fx("lens", 22, "Scope · Transient",    ("Graph", 0.5f), ("Scope Time/Div", 0.466f), ("Scope Volt/Div", 0.8495f), ("Scope Trigger", 0.5f),
                                               ("Scope Level", 0.65f), ("Scope Holdoff", 0f), ("Scope Persist", 0f), ("Scope Bright", 1f));
        Fx("lens", 22, "Scope · Single Shot",  ("Graph", 0.5f), ("Scope Time/Div", 0.799f), ("Scope Volt/Div", 0.8495f), ("Scope Trigger", 1f),
                                               ("Scope Level", 0.75f), ("Scope Persist", 0f), ("Cursor On", 1f), ("Cursor A", 0.25f), ("Cursor B", 0.5f));
        Fx("lens", 22, "Scope · Sub Bass",     ("Graph", 0.5f), ("Scope Time/Div", 0.9f), ("Scope Volt/Div", 0.8495f), ("Scope Trigger", 0f),
                                               ("Scope Level", 0.52f), ("Scope Holdoff", 0.1f), ("Scope Persist", 1f), ("Scope Persist Time", 0.7517f), ("Scope Traces", 0.571f));
        Fx("lens", 22, "Scope · Clip Watch",   ("Graph", 0.5f), ("Scope Time/Div", 1f), ("Scope Volt/Div", 0.8495f), ("Scope Trigger", 0.5f),
                                               ("Scope Level", 0.975f), ("Scope Persist", 1f), ("Scope Persist Time", 0.922f), ("Scope Traces", 1f), ("Scope Bright", 1f));
        Fx("lens", 22, "Scope · Side Signal",  ("Graph", 0.5f), ("Mid/Side", 1f), ("Source", 1f), ("Scope Time/Div", 0.667f),
                                               ("Scope Volt/Div", 0.5f), ("Scope Trigger", 0f), ("Scope Persist", 1f), ("Scope Traces", 0.429f));
        Fx("lens", 22, "Scope · Afterglow",    ("Graph", 0.5f), ("Scope Time/Div", 0.667f), ("Scope Volt/Div", 0.699f), ("Scope Persist", 1f),
                                               ("Scope Persist Time", 0.922f), ("Scope Traces", 1f), ("Scope Bright", 1f), ("Scope Trigger", 0f));
        Fx("lens", 22, "Scope · Cursor Measure",("Graph", 0.5f), ("Scope Time/Div", 0.667f), ("Scope Volt/Div", 0.699f), ("Scope Trigger", 0.5f),
                                               ("Cursor On", 1f), ("Cursor A", 0.25f), ("Cursor B", 0.5f), ("Cursor Snap", 1f), ("Scope Persist", 0f));
        Fx("lens", 22, "Scope · High Frequency",("Graph", 0.5f), ("Scope Time/Div", 0.233f), ("Scope Volt/Div", 0.5f), ("Scope Trigger", 0.5f),
                                               ("Scope Level", 0.55f), ("Scope Holdoff", 0.01f), ("Scope Persist", 1f), ("Scope Persist Time", 0.1879f));
        Fx("lens", 22, "Scope · Left Channel", ("Graph", 0.5f), ("Source", 0.5f), ("Scope Time/Div", 0.667f), ("Scope Volt/Div", 0.699f),
                                               ("Scope Trigger", 0f), ("Scope Persist", 1f), ("Scope Traces", 0.286f));
        Fx("lens", 22, "Scope · Right Channel",("Graph", 0.5f), ("Source", 1f), ("Scope Time/Div", 0.667f), ("Scope Volt/Div", 0.699f),
                                               ("Scope Trigger", 0f), ("Scope Persist", 1f), ("Scope Traces", 0.286f));
        Fx("lens", 22, "Scope · Falling Edge", ("Graph", 0.5f), ("Scope Time/Div", 0.566f), ("Scope Volt/Div", 0.699f), ("Scope Trigger", 0.5f),
                                               ("Scope Edge", 1f), ("Scope Level", 0.4f), ("Scope Persist", 1f), ("Scope Traces", 0.286f));
        Section("Waterfall");
        Fx("lens", 22, "Waterfall · Arrangement",("Graph", 1f), ("Waterfall Speed", 1f), ("Waterfall Gain", 0.5f), ("Waterfall Floor", 0.375f),
                                               ("Waterfall Contrast", 0.7f), ("Waterfall Overlap", 0.667f), ("Spectrum FFT", 0.333f), ("Scale Top", 0.6f));
        Fx("lens", 22, "Waterfall · Detail",   ("Graph", 1f), ("Waterfall Speed", 0f), ("Spectrum FFT", 1f), ("Waterfall Overlap", 1f),
                                               ("Waterfall Contrast", 0.85f), ("Waterfall Gain", 0.625f), ("Waterfall Floor", 0.45f));
        Fx("lens", 22, "Waterfall · Resonance Hunt",("Graph", 1f), ("Waterfall Speed", 0.5f), ("Spectrum Window", 0.5f), ("Waterfall Overlap", 0.667f),
                                               ("Waterfall Gain", 0.75f), ("Waterfall Floor", 0.525f), ("Waterfall Contrast", 0.9f), ("Display Note Grid", 1f), ("Spectrum FFT", 1f));
        Fx("lens", 22, "Waterfall · Reverb Tail",("Graph", 1f), ("Waterfall Speed", 0.5f), ("Waterfall Gain", 0.625f), ("Waterfall Floor", 0.25f),
                                               ("Waterfall Contrast", 0.5f), ("Waterfall Overlap", 0.667f), ("Spectrum FFT", 0.667f));
        Fx("lens", 22, "Waterfall · Noise Print",("Graph", 1f), ("Waterfall Speed", 1f), ("Waterfall Gain", 0.875f), ("Waterfall Floor", 0f),
                                               ("Waterfall Contrast", 1f), ("Spectrum Average", 0.4667f), ("Spectrum FFT", 1f));
        Fx("lens", 22, "Waterfall · Drum Pattern",("Graph", 1f), ("Waterfall Speed", 0f), ("Waterfall Gain", 0.625f), ("Waterfall Contrast", 0.9f),
                                               ("Waterfall Overlap", 1f), ("Spectrum FFT", 0.333f), ("Spectrum Average", 0f));
        Fx("lens", 22, "Waterfall · Vocal Formants",("Graph", 1f), ("Waterfall Speed", 0.5f), ("Spectrum FFT", 0.667f), ("Waterfall Overlap", 0.667f),
                                               ("Waterfall Gain", 0.6667f), ("Waterfall Floor", 0.4f), ("Waterfall Contrast", 0.75f), ("Spectrum Smooth", 0.3f));

        // ---- Compressor (kind 1) — 31 presets, raw units: Thresh −60..0 dB, Ratio 1..20, Attack .1..100 ms,
        //      Release 5..1000 ms, Makeup 0..24 dB, Knee 0..24 dB, Mix 0..100 %, Lookahead 0..10 ms,
        //      Range 0..48 dB (48 = off), SC HP 20..2000 Hz (20 = off), SC LP 200..20000 Hz (20000 = off),
        //      SC Gain ±24 dB, Hold 0..500 ms, SC Q .5..4. Character: Clean 0 / Glue 1 / Punch 2 / Opto 3 /
        //      FET 4 · Detection: Peak 0 / RMS 1 / Auto 2. External Key and Stereo Link default on. The
        //      sidechain presets need a key source picked on the card's Sidechain tab (or set_device_sidechain).
        Section("Drums");
        Fx("comp", 1, "Drum Glue",         ("Character", 1f), ("Thresh", -18f), ("Ratio", 3f),  ("Attack", 30f),  ("Release", 200f), ("Knee", 8f),  ("AutoGain", 1f), ("Mix", 100f));
        Fx("comp", 1, "Drum Punch",        ("Character", 2f), ("Thresh", -24f), ("Ratio", 4f),  ("Attack", 8f),   ("Release", 90f),  ("Knee", 2f),  ("Makeup", 5f));
        Fx("comp", 1, "Snare Punch",       ("Character", 2f), ("Thresh", -28.5f), ("Ratio", 8f), ("Attack", 1.4f), ("Release", 60f), ("Knee", 2f),  ("Range", 12f), ("Mix", 64f), ("AutoGain", 1f));
        Fx("comp", 1, "Kick Tighten",      ("Character", 2f), ("Thresh", -20f), ("Ratio", 4f),  ("Attack", 15f),  ("Release", 60f),  ("Knee", 3f),  ("Makeup", 3f));
        Fx("comp", 1, "Room Smash",        ("Character", 4f), ("Thresh", -35f), ("Ratio", 20f), ("Attack", 0.5f), ("Release", 120f), ("Knee", 0f),  ("Makeup", 10f), ("Mix", 35f));
        Fx("comp", 1, "Overheads Tame",    ("Character", 3f), ("Thresh", -22f), ("Ratio", 2.5f), ("Attack", 20f), ("Release", 250f), ("Knee", 10f), ("Detection", 1f), ("SC HP", 200f), ("Makeup", 2f));
        Fx("comp", 1, "Hat Smooth",        ("Character", 0f), ("Thresh", -26f), ("Ratio", 3f),  ("Attack", 3f),   ("Release", 80f),  ("Knee", 4f),  ("SC HP", 1500f), ("Makeup", 2f));
        Section("Mix & Bus");
        Fx("comp", 1, "Bus Glue",          ("Character", 1f), ("Thresh", -18f), ("Ratio", 3f),  ("Attack", 30f),  ("Release", 200f), ("Knee", 8f),  ("Lookahead", 2.9f), ("AutoRelease", 1f), ("Makeup", 3f));
        Fx("comp", 1, "Bus Parallel",      ("Character", 0f), ("Thresh", -30f), ("Ratio", 6f),  ("Attack", 5f),   ("Release", 120f), ("Mix", 45f),  ("Makeup", 3f));
        Fx("comp", 1, "Mix Bus Gentle",    ("Character", 1f), ("Thresh", -14f), ("Ratio", 1.5f), ("Attack", 30f), ("Release", 300f), ("Knee", 10f), ("Detection", 2f), ("AutoRelease", 1f), ("SC HP", 90f), ("Makeup", 1.5f));
        Section("Mastering");
        Fx("comp", 1, "Master Leveler",    ("Character", 3f), ("Thresh", -16f), ("Ratio", 2f),  ("Attack", 40f),  ("Release", 400f), ("Knee", 12f), ("Detection", 1f), ("AutoRelease", 1f), ("Range", 6f), ("Makeup", 2f));
        Fx("comp", 1, "Brick Limit",       ("Character", 4f), ("Thresh", -8f),  ("Ratio", 20f), ("Attack", 0.5f), ("Release", 50f),  ("Lookahead", 4f), ("Range", 12f), ("Makeup", 2f));
        Fx("comp", 1, "Peak Catcher",      ("Character", 0f), ("Thresh", -6f),  ("Ratio", 20f), ("Attack", 0.1f), ("Release", 40f),  ("Knee", 0f),  ("Lookahead", 5f), ("Range", 6f));
        Section("Vocals");
        Fx("comp", 1, "Vocal Opto",        ("Character", 3f), ("Thresh", -20f), ("Ratio", 3f),  ("Attack", 12f),  ("Release", 180f), ("Knee", 8f),  ("AutoRelease", 1f), ("Makeup", 4f));
        Fx("comp", 1, "Vocal Leveler",     ("Character", 3f), ("Thresh", -24f), ("Ratio", 3f),  ("Attack", 15f),  ("Release", 220f), ("Knee", 10f), ("Detection", 1f), ("AutoRelease", 1f), ("AutoGain", 1f));
        Fx("comp", 1, "Vocal Presence",    ("Character", 4f), ("Thresh", -20f), ("Ratio", 4f),  ("Attack", 2f),   ("Release", 60f),  ("Knee", 3f),  ("Makeup", 4f), ("Mix", 70f));
        Fx("comp", 1, "Rap Vocal",         ("Character", 4f), ("Thresh", -22f), ("Ratio", 6f),  ("Attack", 1f),   ("Release", 70f),  ("Knee", 2f),  ("Makeup", 5f));
        Fx("comp", 1, "De-Esser",          ("Character", 0f), ("Thresh", -30f), ("Ratio", 6f),  ("Attack", 0.5f), ("Release", 40f),  ("Knee", 2f),  ("Lookahead", 1f), ("Range", 8f), ("SC HP", 2000f), ("SC LP", 12000f), ("SC Q", 1.2f));
        Section("Bass & Instruments");
        Fx("comp", 1, "Bass Even",         ("Character", 3f), ("Thresh", -22f), ("Ratio", 4f),  ("Attack", 20f),  ("Release", 150f), ("Knee", 6f),  ("Detection", 1f), ("Makeup", 4f));
        Fx("comp", 1, "Bass Pluck",        ("Character", 2f), ("Thresh", -26f), ("Ratio", 5f),  ("Attack", 8f),   ("Release", 80f),  ("Knee", 2f),  ("Makeup", 5f));
        Fx("comp", 1, "Acoustic Guitar",   ("Character", 1f), ("Thresh", -20f), ("Ratio", 2.5f), ("Attack", 18f), ("Release", 180f), ("Knee", 8f),  ("Detection", 1f), ("SC HP", 100f), ("Makeup", 3f));
        Fx("comp", 1, "Guitar Sustain",    ("Character", 4f), ("Thresh", -30f), ("Ratio", 8f),  ("Attack", 5f),   ("Release", 400f), ("Knee", 4f),  ("Makeup", 8f));
        Fx("comp", 1, "Piano Smooth",      ("Character", 3f), ("Thresh", -18f), ("Ratio", 2f),  ("Attack", 25f),  ("Release", 300f), ("Knee", 10f), ("Detection", 2f), ("AutoRelease", 1f), ("Makeup", 2f));
        Fx("comp", 1, "Pad Breathe",       ("Character", 0f), ("Thresh", -30f), ("Ratio", 3f),  ("Attack", 50f),  ("Release", 600f), ("Knee", 12f), ("Detection", 1f), ("Mix", 60f));
        Fx("comp", 1, "Wide Dual Mono",    ("Character", 0f), ("Thresh", -20f), ("Ratio", 3f),  ("Attack", 10f),  ("Release", 150f), ("Knee", 6f),  ("Stereo Link", 0f), ("Makeup", 2f));
        Fx("comp", 1, "Lo-fi Squash",      ("Character", 4f), ("Thresh", -40f), ("Ratio", 20f), ("Attack", 0.1f), ("Release", 30f),  ("Knee", 0f),  ("Makeup", 18f), ("Mix", 50f));
        Section("Sidechain");
        // Sidechain — pick the key source on the Sidechain tab
        Fx("comp", 1, "Kick Duck",         ("Character", 0f), ("Thresh", -21.6f), ("Ratio", 6f), ("Attack", 0.5f), ("Release", 120f), ("Knee", 2f), ("SC HP", 120f), ("SC LP", 8000f), ("SC Gain", 2f), ("Hold", 18f), ("Range", 9f), ("Makeup", 2.4f));
        Fx("comp", 1, "EDM Pump",          ("Character", 0f), ("Thresh", -30f), ("Ratio", 20f), ("Attack", 0.1f), ("Release", 180f), ("Knee", 0f),  ("SC LP", 200f), ("Hold", 30f));
        Fx("comp", 1, "Gentle Duck",       ("Character", 1f), ("Thresh", -24f), ("Ratio", 3f),  ("Attack", 10f),  ("Release", 250f), ("Knee", 8f),  ("SC LP", 400f), ("Hold", 10f));
        Fx("comp", 1, "Voice-over Duck",   ("Character", 3f), ("Thresh", -30f), ("Ratio", 4f),  ("Attack", 20f),  ("Release", 500f), ("Knee", 10f), ("Detection", 1f), ("Range", 10f), ("SC HP", 150f), ("SC LP", 5000f));
        Fx("comp", 1, "Bass Under Kick",   ("Character", 2f), ("Thresh", -24f), ("Ratio", 4f),  ("Attack", 1f),   ("Release", 90f),  ("Knee", 3f),  ("SC LP", 150f), ("Hold", 20f), ("Range", 8f));

        // ---- Reverb (kind 2) — 30 presets, all params normalized 0..1. Algorithm: Hall 0 / Room .333 /
        //      Plate .667 / Chamber 1. Decay = ln(RT60 / 0.2) / ln(60) (1.9 s ≈ .55) · Pre-Delay = ms / 200 ·
        //      Low Cut = log(Hz / 20) / log(50) · High Cut = log(Hz / 1000) / log(20) (1 = 20 kHz) ·
        //      Mod Rate = log(Hz / .05) / log(100) · Bass Mono = log(Hz / 30) / log(16.7) (0 = off) ·
        //      Dry Level and Output are 0 dB at .707 and .5. Early Refl / Mod on Tail / Latency Comp default on.
        Section("Rooms");
        Fx("reverb", 2, "Small Room",     ("Algorithm", 0.333f), ("Decay", 0.32f), ("HF Damp", 0.55f), ("Size", 0.35f), ("Diffusion", 0.6f), ("Dry/Wet", 0.2f));
        Fx("reverb", 2, "Tight Room",     ("Algorithm", 0.333f), ("Decay", 0.17f), ("HF Damp", 0.6f),  ("Pre-Delay", 0.02f), ("Size", 0.2f), ("Diffusion", 0.7f), ("Width", 0.5f), ("Dry/Wet", 0.18f));
        Fx("reverb", 2, "Drum Room",      ("Algorithm", 0.333f), ("Decay", 0.34f), ("HF Damp", 0.35f), ("Pre-Delay", 0.03f), ("Size", 0.5f), ("Diffusion", 0.75f), ("Low Cut", 0.35f), ("Width", 0.75f), ("Dry/Wet", 0.25f));
        Fx("reverb", 2, "Vocal Booth",    ("Algorithm", 0.333f), ("Decay", 0.12f), ("HF Damp", 0.7f),  ("Size", 0.1f), ("Diffusion", 0.5f), ("High Cut", 0.7f), ("Width", 0.35f), ("Dry/Wet", 0.15f));
        Fx("reverb", 2, "Live Room",      ("Algorithm", 0.333f), ("Decay", 0.44f), ("HF Damp", 0.45f), ("Pre-Delay", 0.05f), ("Size", 0.65f), ("Diffusion", 0.65f), ("Low Cut", 0.3f), ("Width", 0.7f), ("Dry/Wet", 0.24f));
        Section("Halls");
        Fx("reverb", 2, "Wide Hall",      ("Algorithm", 0f), ("Decay", 0.55f), ("HF Damp", 0.5f),  ("Pre-Delay", 0.1f), ("Size", 0.6f), ("Diffusion", 0.6f), ("Width", 0.8f), ("Dry/Wet", 0.3f));
        Fx("reverb", 2, "Long Hall",      ("Algorithm", 0f), ("Decay", 0.72f), ("HF Damp", 0.4f),  ("Pre-Delay", 0.12f), ("Size", 0.85f), ("Width", 0.8f), ("Dry/Wet", 0.32f));
        Fx("reverb", 2, "Concert Hall",   ("Algorithm", 0f), ("Decay", 0.64f), ("HF Damp", 0.55f), ("Pre-Delay", 0.14f), ("Size", 0.9f), ("Diffusion", 0.7f), ("Low Cut", 0.3f), ("High Cut", 0.77f), ("Width", 0.75f), ("Dry/Wet", 0.28f));
        Fx("reverb", 2, "Cathedral",      ("Algorithm", 0f), ("Decay", 0.9f),  ("HF Damp", 0.6f),  ("Pre-Delay", 0.2f), ("Size", 1f), ("Diffusion", 0.8f), ("Low Cut", 0.35f), ("High Cut", 0.65f), ("Width", 0.9f), ("Mod Depth", 0.3f), ("Dry/Wet", 0.35f));
        Fx("reverb", 2, "Dark Hall",      ("Algorithm", 0f), ("Decay", 0.66f), ("HF Damp", 0.85f), ("Pre-Delay", 0.08f), ("Size", 0.75f), ("High Cut", 0.45f), ("Width", 0.7f), ("Dry/Wet", 0.3f));
        Section("Plates");
        Fx("reverb", 2, "Bright Plate",   ("Algorithm", 0.667f), ("Decay", 0.5f),  ("HF Damp", 0.15f), ("High Cut", 1.0f), ("Diffusion", 0.8f), ("Dry/Wet", 0.3f));
        Fx("reverb", 2, "Vocal Plate",    ("Algorithm", 0.667f), ("Decay", 0.44f), ("HF Damp", 0.35f), ("Pre-Delay", 0.1f), ("Diffusion", 0.8f), ("Low Cut", 0.46f), ("High Cut", 0.83f), ("Mod Rate", 0.3f), ("Mod Depth", 0.25f), ("Early Refl", 0f), ("Dry/Wet", 0.26f));
        Fx("reverb", 2, "Snare Plate",    ("Algorithm", 0.667f), ("Decay", 0.36f), ("HF Damp", 0.2f),  ("Pre-Delay", 0.04f), ("Size", 0.45f), ("Diffusion", 0.9f), ("Low Cut", 0.59f), ("Early Refl", 0f), ("Width", 0.7f), ("Dry/Wet", 0.3f));
        Fx("reverb", 2, "Gold Plate",     ("Algorithm", 0.667f), ("Decay", 0.58f), ("HF Damp", 0.3f),  ("Pre-Delay", 0.06f), ("Diffusion", 0.85f), ("Low Cut", 0.4f), ("High Cut", 0.9f), ("Mod Rate", 0.39f), ("Mod Depth", 0.35f), ("Early Refl", 0f), ("Width", 0.75f), ("Dry/Wet", 0.3f));
        Fx("reverb", 2, "Vintage Plate",  ("Algorithm", 0.667f), ("Decay", 0.5f),  ("HF Damp", 0.4f),  ("Pre-Delay", 0.05f), ("Diffusion", 0.8f), ("Low Cut", 0.4f), ("High Cut", 0.6f), ("Vintage", 1f), ("Early Refl", 0f), ("Dry/Wet", 0.3f));
        Section("Chambers");
        Fx("reverb", 2, "Echo Chamber",   ("Algorithm", 1f), ("Decay", 0.5f),  ("HF Damp", 0.45f), ("Pre-Delay", 0.08f), ("Size", 0.6f), ("Diffusion", 0.65f), ("Low Cut", 0.35f), ("Dry/Wet", 0.28f));
        Fx("reverb", 2, "Studio Chamber", ("Algorithm", 1f), ("Decay", 0.42f), ("HF Damp", 0.55f), ("Pre-Delay", 0.06f), ("Size", 0.5f), ("Diffusion", 0.7f), ("Low Cut", 0.4f), ("High Cut", 0.75f), ("Width", 0.65f), ("Dry/Wet", 0.24f));
        Fx("reverb", 2, "Stone Chamber",  ("Algorithm", 1f), ("Decay", 0.62f), ("HF Damp", 0.3f),  ("Pre-Delay", 0.13f), ("Size", 0.84f), ("Diffusion", 0.72f), ("Width", 0.7f), ("Dry/Wet", 0.3f));
        Section("Ambient");
        Fx("reverb", 2, "Shimmer Freeze", ("Algorithm", 0.0f), ("Freeze", 1.0f), ("Mod Rate", 0.4f), ("Mod Depth", 0.6f), ("Width", 1.0f), ("Dry/Wet", 0.5f));
        Fx("reverb", 2, "Stone Hold",     ("Algorithm", 1f), ("Freeze", 1f), ("HF Damp", 0.34f), ("Pre-Delay", 0.13f), ("Size", 0.84f), ("Diffusion", 0.72f), ("Dry Level", 0f), ("Dry/Wet", 1f), ("Output", 0.38f));
        Fx("reverb", 2, "Infinite Pad",   ("Algorithm", 0f), ("Decay", 1f), ("HF Damp", 0.55f), ("Pre-Delay", 0.1f), ("Size", 1f), ("Diffusion", 0.9f), ("Low Cut", 0.46f), ("High Cut", 0.6f), ("Mod Rate", 0.3f), ("Mod Depth", 0.45f), ("Width", 1f), ("Dry/Wet", 0.55f));
        Fx("reverb", 2, "Ambient Wash",   ("Algorithm", 0f), ("Decay", 0.83f), ("HF Damp", 0.5f), ("Pre-Delay", 0.25f), ("Size", 0.95f), ("Diffusion", 0.85f), ("Low Cut", 0.46f), ("Mod Rate", 0.3f), ("Mod Depth", 0.4f), ("Width", 0.9f), ("Dry/Wet", 0.45f));
        Fx("reverb", 2, "Still Water",    ("Algorithm", 0f), ("Decay", 0.7f), ("HF Damp", 0.45f), ("Pre-Delay", 0.15f), ("Size", 0.85f), ("Mod on Tail", 0f), ("Mod Depth", 0.5f), ("Width", 0.8f), ("Dry/Wet", 0.35f));
        Section("Creative");
        Fx("reverb", 2, "Lo-Fi Cloud",    ("Algorithm", 1f), ("Decay", 0.7f), ("HF Damp", 0.6f), ("Pre-Delay", 0.1f), ("Size", 0.8f), ("Low Cut", 0.5f), ("High Cut", 0.37f), ("Vintage", 1f), ("Mod Rate", 0.45f), ("Mod Depth", 0.6f), ("Dry/Wet", 0.4f));
        Fx("reverb", 2, "Seasick",        ("Algorithm", 0f), ("Decay", 0.66f), ("Size", 0.7f), ("Mod Rate", 0.6f), ("Mod Depth", 1f), ("Vintage", 1f), ("Width", 0.9f), ("Dry/Wet", 0.38f));
        Fx("reverb", 2, "Short Burst",    ("Algorithm", 0f), ("Decay", 0.2f), ("HF Damp", 0.2f), ("Size", 1f), ("Diffusion", 1f), ("Early Refl", 0f), ("Width", 1f), ("Dry/Wet", 0.35f));
        Fx("reverb", 2, "Slap Space",     ("Algorithm", 0.333f), ("Decay", 0.25f), ("Pre-Delay", 0.4f), ("Size", 0.4f), ("Diffusion", 0.4f), ("Early Refl", 1f), ("Dry/Wet", 0.25f));
        Section("Sends");
        // Sends (wet only, for a return track)
        Fx("reverb", 2, "Send · Hall",    ("Wet Only", 1f), ("Algorithm", 0f), ("Decay", 0.58f), ("HF Damp", 0.5f), ("Pre-Delay", 0.12f), ("Size", 0.75f), ("Low Cut", 0.46f), ("High Cut", 0.77f), ("Bass Mono", 0.49f), ("Width", 0.8f), ("Dry/Wet", 1f));
        Fx("reverb", 2, "Send · Plate",   ("Wet Only", 1f), ("Algorithm", 0.667f), ("Decay", 0.47f), ("HF Damp", 0.3f), ("Pre-Delay", 0.08f), ("Diffusion", 0.85f), ("Low Cut", 0.52f), ("Bass Mono", 0.57f), ("Early Refl", 0f), ("Dry/Wet", 1f));
        Fx("reverb", 2, "Send · Room",    ("Wet Only", 1f), ("Algorithm", 0.333f), ("Decay", 0.3f), ("HF Damp", 0.5f), ("Pre-Delay", 0.03f), ("Size", 0.45f), ("Low Cut", 0.46f), ("Bass Mono", 0.49f), ("Dry/Wet", 1f));

        // ---- Delay (kind 3) — 29 presets, all params normalized 0..1. Div: 1/16 0 · 1/8T .143 ·
        //      1/8 .286 · 1/8. .429 · 1/4T .571 · 1/4 .714 · 1/4. .857 · 1/2 1. Time L/R = ms / 2000.
        //      Low Cut = log(Hz / 20) / log(100) · High Cut = log(Hz / 200) / log(100) (1 = off) ·
        //      Bass Mono = log(Hz / 30) / log(16.7) (0 = off) · Wow Rate = log(Hz / .05) / log(160) ·
        //      Dry Level and Output are 0 dB at .707 and .5 · Width is 100 % at .5 · Spread = ms / 50.
        Section("Short & Classic");
        Fx("delay", 3, "Slapback",        ("Sync", 0f), ("Time L", 0.060f), ("Time R", 0.060f), ("Link L/R", 1f), ("Feedback", 0.10f), ("High Cut", 0.80f), ("Dry/Wet", 0.25f));
        Fx("delay", 3, "Doubler",         ("Sync", 0f), ("Time L", 0.014f), ("Time R", 0.019f), ("Feedback", 0f), ("Width", 0.70f), ("Dry/Wet", 0.35f));
        Fx("delay", 3, "Rockabilly Slap", ("Sync", 0f), ("Time L", 0.055f), ("Link L/R", 1f), ("Feedback", 0.22f), ("Tape Mode", 1f), ("High Cut", 0.70f), ("Dry/Wet", 0.28f));
        Fx("delay", 3, "Haas Widener",    ("Sync", 0f), ("Time L", 0.008f), ("Time R", 0.013f), ("Feedback", 0f), ("Width", 0.85f), ("Dry/Wet", 0.50f));
        Fx("delay", 3, "Vocal Throw",     ("Sync", 1f), ("Div L", 0.714f), ("Link L/R", 1f), ("Feedback", 0.30f), ("Low Cut", 0.42f), ("High Cut", 0.70f), ("Dry/Wet", 0.22f));
        Section("Tempo-Synced");
        Fx("delay", 3, "Eighth Bounce",   ("Sync", 1f), ("Div L", 0.286f), ("Div R", 0.286f), ("Ping-Pong", 1f), ("Feedback", 0.38f), ("Spread", 0.48f), ("Dry/Wet", 0.30f));
        Fx("delay", 3, "Dub Eighths",     ("Sync", 1f), ("Div L", 0.286f), ("Div R", 0.286f), ("Ping-Pong", 1f), ("Feedback", 0.62f), ("Low Cut", 0.48f), ("High Cut", 0.75f), ("Wow Depth", 0.30f), ("Dry/Wet", 0.35f));
        Fx("delay", 3, "Ping Quarter",    ("Sync", 1f), ("Div L", 0.714f), ("Div R", 0.714f), ("Ping-Pong", 1f), ("Feedback", 0.45f), ("Spread", 0.30f), ("Dry/Wet", 0.30f));
        Fx("delay", 3, "Dotted Eighth",   ("Sync", 1f), ("Div L", 0.429f), ("Link L/R", 1f), ("Feedback", 0.40f), ("High Cut", 0.78f), ("Dry/Wet", 0.28f));
        Fx("delay", 3, "Triplet Roll",    ("Sync", 1f), ("Div L", 0.143f), ("Link L/R", 1f), ("Feedback", 0.48f), ("Dry/Wet", 0.30f));
        Fx("delay", 3, "Sixteenth Stutter",("Sync", 1f), ("Div L", 0f),    ("Link L/R", 1f), ("Feedback", 0.55f), ("High Cut", 0.72f), ("Dry/Wet", 0.35f));
        Fx("delay", 3, "Half-Note Wash",  ("Sync", 1f), ("Div L", 1f),     ("Link L/R", 1f), ("Feedback", 0.55f), ("Diffuse", 0.45f), ("Dry/Wet", 0.35f));
        Fx("delay", 3, "Cross Rhythm",    ("Sync", 1f), ("Div L", 0.286f), ("Div R", 0.429f), ("Ping-Pong", 1f), ("Feedback", 0.44f), ("Dry/Wet", 0.32f));
        Fx("delay", 3, "Polyrhythm 3:4",  ("Sync", 1f), ("Div L", 0.571f), ("Div R", 0.714f), ("Feedback", 0.40f), ("Width", 0.65f), ("Dry/Wet", 0.30f));
        Fx("delay", 3, "Wide Quarters",   ("Sync", 1f), ("Div L", 0.714f), ("Div R", 0.714f), ("Ping-Pong", 1f), ("Spread", 0.60f), ("Width", 0.80f), ("Feedback", 0.42f), ("Dry/Wet", 0.30f));
        Fx("delay", 3, "Trance Gate Echo",("Sync", 1f), ("Div L", 0f),     ("Div R", 0.143f), ("Ping-Pong", 1f), ("Feedback", 0.62f), ("Low Cut", 0.50f), ("High Cut", 0.82f), ("Dry/Wet", 0.34f));
        Section("Tape & Character");
        Fx("delay", 3, "Tape Echo",       ("Sync", 0f), ("Time L", 0.140f), ("Link L/R", 1f), ("Feedback", 0.45f), ("Tape Mode", 1f), ("Fade on Change", 0f), ("Wow Rate", 0.30f), ("Wow Depth", 0.25f), ("Low Cut", 0.35f), ("High Cut", 0.60f), ("Dry/Wet", 0.32f));
        Fx("delay", 3, "Space Echo",      ("Sync", 0f), ("Time L", 0.185f), ("Link L/R", 1f), ("Feedback", 0.55f), ("Tape Mode", 1f), ("Diffuse", 0.35f), ("Wow Depth", 0.30f), ("Low Cut", 0.42f), ("High Cut", 0.55f), ("Dry/Wet", 0.36f));
        Fx("delay", 3, "Warped Tape",     ("Sync", 0f), ("Time L", 0.220f), ("Link L/R", 1f), ("Feedback", 0.50f), ("Tape Mode", 1f), ("Fade on Change", 0f), ("Wow Rate", 0.45f), ("Wow Depth", 0.70f), ("Dry/Wet", 0.34f));
        Fx("delay", 3, "Bucket Brigade",  ("Sync", 0f), ("Time L", 0.090f), ("Link L/R", 1f), ("Feedback", 0.42f), ("Tape Mode", 1f), ("Low Cut", 0.30f), ("High Cut", 0.45f), ("Dry/Wet", 0.30f));
        Fx("delay", 3, "Slap Wide",       ("Sync", 0f), ("Time L", 0.156f), ("Time R", 0.187f), ("Feedback", 0.18f), ("Spread", 0.44f), ("Width", 0.67f), ("Dry/Wet", 0.44f));
        Fx("delay", 3, "Repitch Riser",   ("Sync", 0f), ("Time L", 0.300f), ("Link L/R", 1f), ("Feedback", 0.60f), ("Tape Mode", 1f), ("Fade on Change", 0f), ("Wow Depth", 0.35f), ("Dry/Wet", 0.40f));
        Fx("delay", 3, "Telephone Echo",  ("Sync", 1f), ("Div L", 0.286f), ("Link L/R", 1f), ("Feedback", 0.50f), ("Low Cut", 0.70f), ("High Cut", 0.50f), ("Dry/Wet", 0.32f));
        Section("Ambient");
        Fx("delay", 3, "Diffuse Cloud",   ("Sync", 1f), ("Div L", 0.857f), ("Link L/R", 1f), ("Feedback", 0.70f), ("Diffuse", 0.85f), ("Low Cut", 0.44f), ("High Cut", 0.66f), ("Width", 0.75f), ("Dry/Wet", 0.42f));
        Fx("delay", 3, "Ambient Wash",    ("Sync", 1f), ("Div L", 1f), ("Div R", 1f), ("Ping-Pong", 1f), ("Feedback", 0.72f), ("Diffuse", 0.75f), ("Low Cut", 0.50f), ("High Cut", 0.65f), ("Width", 0.80f), ("Dry/Wet", 0.45f));
        Fx("delay", 3, "Dark Cavern",     ("Sync", 0f), ("Time L", 0.350f), ("Link L/R", 1f), ("Feedback", 0.68f), ("Diffuse", 0.60f), ("Low Cut", 0.30f), ("High Cut", 0.40f), ("Dry/Wet", 0.40f));
        Fx("delay", 3, "Tape Hold",       ("Sync", 1f), ("Div L", 0.286f), ("Link L/R", 1f), ("Freeze", 1f), ("Feedback", 1f), ("Diffuse", 0.56f), ("Low Cut", 0.477f), ("High Cut", 0.753f), ("Wow Rate", 0.30f), ("Wow Depth", 0.15f), ("Spread", 0.88f), ("Dry Level", 0f), ("Dry/Wet", 1f), ("Output", 0.38f));
        Fx("delay", 3, "Frozen Bed",      ("Sync", 1f), ("Div L", 1f), ("Link L/R", 1f), ("Freeze", 1f), ("Diffuse", 1f), ("High Cut", 0.60f), ("Width", 0.80f), ("Dry/Wet", 0.70f), ("Output", 0.42f));
        Section("Sends");
        // Sends (wet only, for a return track)
        Fx("delay", 3, "Send · Eighth",   ("Wet Only", 1f), ("Sync", 1f), ("Div L", 0.286f), ("Div R", 0.286f), ("Ping-Pong", 1f), ("Feedback", 0.40f), ("Low Cut", 0.42f), ("High Cut", 0.78f), ("Bass Mono", 0.49f), ("Dry/Wet", 1f));
        Fx("delay", 3, "Send · Quarter",  ("Wet Only", 1f), ("Sync", 1f), ("Div L", 0.714f), ("Div R", 0.714f), ("Ping-Pong", 1f), ("Feedback", 0.45f), ("Spread", 0.55f), ("Width", 0.80f), ("Low Cut", 0.45f), ("Dry/Wet", 1f));

        // ---- Nota Utility (kind 4) — real units: Gain −24..24 dB · Balance −1..1 · Width 0..400 % ·
        //      Channel Mode 0 Stereo/1 Left/2 Right/3 Swap · Mono Freq 20..2000 Hz · Mono Slope 0 = 6 /
        //      1 = 12 / 2 = 24 dB/oct · Width Mode 0 L/R / 1 M/S (mid ↔ side, 200 % = side only) ·
        //      Match To 0 input / 1 Target · Target −36..0 in the Meter's unit · Meter 0 LUFS-S / 1 Peak /
        //      2 RMS · TP Ceiling −6..0 dBTP · toggles 1 = on. Unnamed → default (the device as added).
        Fx("util", 4, "Init",            ("Width", 100f));
        Section("Stereo Width");
        Fx("util", 4, "Stereo Widener",  ("Width", 175f));
        Fx("util", 4, "Wide, Level Held",("Width", 150f), ("Width Mode", 1f));
        Fx("util", 4, "Wide Master",     ("Width", 125f), ("Mono Below", 1f), ("Mono Freq", 120f), ("Mono Slope", 1f));
        Fx("util", 4, "Wide Pad",        ("Width", 160f), ("Width Mode", 1f), ("Mono Below", 1f), ("Mono Freq", 200f), ("Mono Slope", 1f));
        Fx("util", 4, "Bus Glue",        ("Width", 115f), ("Mono Below", 1f), ("Mono Freq", 120f), ("Mono Slope", 1f));
        Fx("util", 4, "Narrow",          ("Width", 55f));
        Fx("util", 4, "Mono",            ("Width", 0f));
        Fx("util", 4, "Side Only",       ("Width", 200f), ("Width Mode", 1f));
        Section("Bass Mono");
        Fx("util", 4, "Bass Mono",       ("Width", 130f), ("Mono Below", 1f), ("Mono Freq", 140f));
        Fx("util", 4, "Mono Maker",      ("Width", 100f), ("Mono Below", 1f), ("Mono Freq", 500f));
        Fx("util", 4, "Club Low End",    ("Mono Below", 1f), ("Mono Freq", 100f), ("Mono Slope", 2f));
        Fx("util", 4, "Sub Mono 60",     ("Mono Below", 1f), ("Mono Freq", 60f), ("Mono Slope", 2f));
        Fx("util", 4, "Vinyl Safe",      ("Mono Below", 1f), ("Mono Freq", 250f), ("Mono Slope", 1f), ("Width", 90f), ("TP Limit", 1f), ("TP Ceiling", -1f));
        Section("Routing");
        Fx("util", 4, "Swap L/R",        ("Channel Mode", 3f));
        Fx("util", 4, "Left Only",       ("Channel Mode", 1f));
        Fx("util", 4, "Right Only",      ("Channel Mode", 2f));
        Fx("util", 4, "Polarity Flip",   ("Invert L", 1f), ("Invert R", 1f));
        Fx("util", 4, "Fix Left Polarity", ("Invert L", 1f));
        Fx("util", 4, "Mute",            ("Mute", 1f));
        Section("Gain & Loudness");
        Fx("util", 4, "Trim −6 dB",      ("Gain", -6f));
        Fx("util", 4, "Boost +6 dB",     ("Gain", 6f));
        Fx("util", 4, "Level Match",     ("Auto Match", 1f));
        Fx("util", 4, "RMS Match",       ("Auto Match", 1f), ("Meter", 2f));
        Fx("util", 4, "Gain Match −9",   ("Match To", 1f), ("Target", -9f), ("TP Limit", 1f), ("TP Ceiling", -1f));
        Fx("util", 4, "Streaming −14 LUFS", ("Auto Match", 1f), ("Match To", 1f), ("Target", -14f), ("TP Limit", 1f), ("TP Ceiling", -1f));
        Fx("util", 4, "Podcast −16 LUFS",   ("Auto Match", 1f), ("Match To", 1f), ("Target", -16f), ("TP Limit", 1f), ("TP Ceiling", -1f));
        Fx("util", 4, "Broadcast −23 LUFS", ("Auto Match", 1f), ("Match To", 1f), ("Target", -23f), ("TP Limit", 1f), ("TP Ceiling", -1f));
        Fx("util", 4, "Peak Target −3 dB",  ("Meter", 1f), ("Match To", 1f), ("Target", -3f));
        Fx("util", 4, "True-Peak Safety",   ("TP Limit", 1f), ("TP Ceiling", -1f));

        // ---- Nota Valve (kind 6) — the first 14 params keep their raw units: Model 0 Clean/1 Boost/
        //      2 Blues/3 Rock/4 Lead/5 Heavy/6 Bass; Gain / Bass / Middle / Treble / Presence / Output
        //      0..10 (tone and Output 5 = flat / 0 dB); Mix 0..1; Cab On 0/1; Cabinet 0 Match/1 1×12/
        //      2 2×12/3 4×12/4 1×15; Mic 0 Dyn/1 Cond/2 Ribbon; Axis / Gate 0..1; Oversampling .333 2×/
        //      .667 4×. The appended ones are 0..1: Mid Freq 200·10^v Hz (.301 = 400, .398 = 500, .512 =
        //      650, .602 = 800, .699 = 1 k, .875 = 1.5 k); Mic Distance 1·30^v cm (.204 = 2, .323 = 3,
        //      .473 = 5, .611 = 8); Mic Position 0 cap/1 edge; Low Cut 0 off, else 20·15^v Hz (.256 = 40,
        //      .512 = 80, .594 = 100, .662 = 120); High Cut 1 off, else 2000·10^v Hz (.176 = 3 k, .398 =
        //      5 k, .477 = 6 k, .602 = 8 k); toggles 1 = on. Unnamed → default. Output level-matched.
        Section("Clean");
        Fx("amp", 6, "Clean Combo",       ("Model", 0f), ("Gain", 2.0f), ("Treble", 6f), ("Cabinet", 1f), ("Mic", 1f), ("Output", 4.12f));
        Fx("amp", 6, "Jazz Box",          ("Model", 0f), ("Gain", 2.5f), ("Bass", 6f), ("Middle", 4.5f), ("Treble", 4f), ("Presence", 3.5f), ("Cabinet", 1f), ("Mic", 2f), ("Mic Distance", 0.611f), ("High Cut", 0.602f), ("Output", 4.25f));
        Fx("amp", 6, "Glassy Clean",      ("Model", 0f), ("Gain", 2.0f), ("Treble", 6.5f), ("Presence", 6f), ("Bright", 1f), ("Cabinet", 2f), ("Mic", 1f), ("Axis", 0.1f), ("Output", 4.12f));
        Fx("amp", 6, "Funk Snap",         ("Model", 0f), ("Gain", 3.0f), ("Middle", 6f), ("Mid Freq", 0.699f), ("Treble", 6.5f), ("Bright", 1f), ("Cabinet", 1f), ("Low Cut", 0.594f), ("Output", 3.5f));
        Fx("amp", 6, "Country Twang",     ("Model", 1f), ("Gain", 3.5f), ("Bass", 4.5f), ("Middle", 4f), ("Mid Freq", 0.398f), ("Treble", 7f), ("Presence", 6.5f), ("Bright", 1f), ("Cabinet", 2f), ("Mic", 1f), ("Output", 4.33f));
        Section("Crunch & Blues");
        Fx("amp", 6, "Blues Breakup",     ("Model", 2f), ("Gain", 5.0f), ("Middle", 6f), ("Cabinet", 2f), ("Output", 4.17f));
        Fx("amp", 6, "Edge of Breakup",   ("Model", 1f), ("Gain", 5.5f), ("Middle", 5.5f), ("Cabinet", 2f), ("Axis", 0.2f), ("Output", 3.71f));
        Fx("amp", 6, "Texas Blues",       ("Model", 2f), ("Gain", 6.0f), ("Middle", 6.5f), ("Mid Freq", 0.602f), ("Treble", 5.5f), ("Cabinet", 2f), ("Mic Distance", 0.323f), ("Output", 4.46f));
        Fx("amp", 6, "Smooth Blues Lead", ("Model", 2f), ("Gain", 7.5f), ("Middle", 6f), ("Treble", 4.5f), ("Mic", 2f), ("Axis", 0.3f), ("Oversampling", 0.333f), ("Output", 5.33f));
        Fx("amp", 6, "Even Warmth",       ("Model", 2f), ("Gain", 6.0f), ("Even Only", 1f), ("Deep", 1f), ("Auto Comp", 1f), ("Cabinet", 2f), ("Oversampling", 0.333f), ("Output", 5f));
        Section("Rock");
        Fx("amp", 6, "Rock Crunch",       ("Model", 3f), ("Gain", 6.0f), ("Bass", 6f), ("Treble", 6f), ("Presence", 6f), ("Cabinet", 3f), ("Output", 6.29f));
        Fx("amp", 6, "Classic Stack",     ("Model", 3f), ("Gain", 6.5f), ("Bass", 6f), ("Middle", 6.5f), ("Treble", 6f), ("Presence", 6f), ("Cabinet", 3f), ("Mic Distance", 0.323f), ("Oversampling", 0.333f), ("Output", 5.71f));
        Fx("amp", 6, "Arena Rhythm",      ("Model", 3f), ("Gain", 7.0f), ("Bass", 5.5f), ("Treble", 6f), ("Deep", 1f), ("Cabinet", 3f), ("Gate", 0.2f), ("Oversampling", 0.333f), ("Output", 6.67f));
        Fx("amp", 6, "Indie Jangle",      ("Model", 1f), ("Gain", 4.0f), ("Middle", 4.5f), ("Mid Freq", 0.699f), ("Treble", 6.5f), ("Bright", 1f), ("Cabinet", 2f), ("Mic", 1f), ("Mic Distance", 0.611f), ("Output", 3.75f));
        Fx("amp", 6, "Garage Fuzz",       ("Model", 3f), ("Gain", 9.5f), ("Bass", 6f), ("Middle", 7f), ("Mid Freq", 0.699f), ("Treble", 4f), ("Cabinet", 1f), ("Low Cut", 0.594f), ("High Cut", 0.398f), ("Oversampling", 0.333f), ("Output", 7.08f));
        Section("Lead");
        Fx("amp", 6, "Lead Sustain",      ("Model", 4f), ("Gain", 7.5f), ("Middle", 7f), ("Treble", 6f), ("Presence", 6f), ("Cabinet", 3f), ("Gate", 0.25f), ("Output", 6.92f));
        Fx("amp", 6, "Singing Lead",      ("Model", 4f), ("Gain", 8.0f), ("Middle", 7f), ("Mid Freq", 0.602f), ("Treble", 5.5f), ("Deep", 1f), ("Cabinet", 3f), ("Axis", 0.25f), ("Gate", 0.2f), ("Oversampling", 0.667f), ("Output", 7.38f));
        Fx("amp", 6, "Shred Lead",        ("Model", 4f), ("Gain", 9.0f), ("Middle", 6.5f), ("Mid Freq", 0.699f), ("Presence", 6.5f), ("Cabinet", 3f), ("Low Cut", 0.512f), ("Gate", 0.35f), ("Oversampling", 0.667f), ("Output", 8.12f));
        Section("Heavy");
        Fx("amp", 6, "Heavy Chug",        ("Model", 5f), ("Gain", 8.0f), ("Bass", 7f), ("Middle", 3.5f), ("Treble", 6f), ("Presence", 7f), ("Cabinet", 3f), ("Gate", 0.4f), ("Axis", 0.3f), ("Output", 9.58f));
        Fx("amp", 6, "Modern Metal",      ("Model", 5f), ("Gain", 8.5f), ("Bass", 6f), ("Middle", 3.5f), ("Treble", 6.5f), ("Presence", 7f), ("Deep", 1f), ("Cabinet", 3f), ("Mic Distance", 0.204f), ("Low Cut", 0.512f), ("Gate", 0.45f), ("Oversampling", 0.667f), ("Output", 9.29f));
        Fx("amp", 6, "Doom Sludge",       ("Model", 5f), ("Gain", 9.0f), ("Bass", 8f), ("Middle", 6f), ("Mid Freq", 0.301f), ("Treble", 3.5f), ("Presence", 3f), ("Deep", 1f), ("Cabinet", 3f), ("Mic", 2f), ("High Cut", 0.398f), ("Oversampling", 0.333f), ("Output", 8.04f));
        Fx("amp", 6, "Djent Tight",       ("Model", 5f), ("Gain", 7.5f), ("Bass", 4.5f), ("Middle", 6f), ("Mid Freq", 0.602f), ("Treble", 6f), ("Presence", 7f), ("Cabinet", 3f), ("Low Cut", 0.662f), ("Gate", 0.5f), ("Oversampling", 0.667f), ("Output", 8.25f));
        Section("Bass");
        Fx("amp", 6, "Bass Amp",          ("Model", 6f), ("Gain", 3.0f), ("Bass", 7f), ("Treble", 4f), ("Presence", 3f), ("Cabinet", 4f), ("Output", 3.58f));
        Fx("amp", 6, "Bass Growl",        ("Model", 6f), ("Gain", 7.0f), ("Bass", 6.5f), ("Middle", 6.5f), ("Mid Freq", 0.602f), ("Cabinet", 4f), ("Oversampling", 0.333f), ("Output", 4.25f));
        Fx("amp", 6, "Bass DI Clean",     ("Model", 6f), ("Gain", 2.0f), ("Cab On", 0f), ("Bass", 6f), ("Treble", 5.5f), ("Low Cut", 0.256f), ("Output", 3.54f));
        Fx("amp", 6, "Bass Drive Blend",  ("Model", 6f), ("Gain", 9.0f), ("Bass", 6f), ("Cabinet", 4f), ("Mix", 0.5f), ("Oversampling", 0.333f), ("Output", 5.46f));
        Section("Beyond Guitar");
        Fx("amp", 6, "Lo-Fi Radio Amp",   ("Model", 0f), ("Gain", 5.0f), ("Middle", 7f), ("Mid Freq", 0.875f), ("Cabinet", 1f), ("Mic", 1f), ("Low Cut", 1f), ("High Cut", 0.176f), ("Output", 3.5f));
        Fx("amp", 6, "Keys Grit",         ("Model", 1f), ("Gain", 5.0f), ("Treble", 5.5f), ("Cabinet", 2f), ("Mix", 0.7f), ("Oversampling", 0.333f), ("Output", 4.17f));
        Fx("amp", 6, "Vocal Tube Color",  ("Model", 0f), ("Gain", 4.0f), ("Even Only", 1f), ("Cab On", 0f), ("Auto Comp", 1f), ("Mix", 0.6f), ("Oversampling", 0.333f));
        Fx("amp", 6, "Drum Crunch",       ("Model", 3f), ("Gain", 6.0f), ("Cab On", 0f), ("Auto Comp", 1f), ("Mix", 0.4f), ("Oversampling", 0.333f));
        Fx("amp", 6, "Parallel Grind",    ("Model", 5f), ("Gain", 7.0f), ("Cabinet", 3f), ("Auto Comp", 1f), ("Mix", 0.35f), ("Oversampling", 0.667f));

        // ---- Auto Filter (kind 7) — all params normalized 0..1. Freq 30·600^v Hz (.55 ≈ 1 k);
        //      Res Q 0.5+14.5v; Type 0 LP/.333 BP/.667 HP/1 Notch; Slope 0=12/1=24 dB; Env Amt
        //      0.5 = 0 (bipolar); Env Attack 0.1·5000^v ms; Env Release 2000^v ms; Env Hold Time
        //      400v² ms (1 = ∞); LFO Rate free 0.01·4000^v Hz, Sync round(v·7) → 2/1…1/64 (.429 =
        //      1/4, .571 = 1/8, .714 = 1/16); LFO Wave .25 steps; Mod Target 0 Freq/.5 Reso/1 Both;
        //      Mod Smooth 120v² ms; LFO Stereo 0.5 = 90°; LFO Offset 0..360°. Unnamed → default.
        Section("Sweeps & Tone");
        Fx("autofilter", 7, "Clean Sweep",     ("Type", 0f), ("Freq", 0.548f), ("Res", 0.015f), ("Env Amt", 0.5f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "24 dB Low Cut",   ("Type", 0.667f), ("Slope", 1f), ("Freq", 0.22f), ("Res", 0.12f), ("Env Amt", 0.5f), ("Gain", 0.34f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Telephone",       ("Type", 0.333f), ("Slope", 1f), ("Freq", 0.62f), ("Res", 0.18f), ("Drive", 0.35f), ("Circuit", 1f), ("Gain", 0.344f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Warm Analog LP",  ("Type", 0f), ("Slope", 1f), ("Freq", 0.70f), ("Res", 0.22f), ("Drive", 0.25f), ("Circuit", 1f), ("Gain", 0.3125f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Resonant Peak",   ("Type", 0f), ("Freq", 0.60f), ("Res", 0.72f), ("Circuit", 1f), ("Gain", 0.44f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Notch Carve",     ("Type", 1f), ("Freq", 0.55f), ("Res", 0.10f), ("Dry/Wet", 1f));
        Section("Envelope");
        // Envelope — the input plays the filter
        Fx("autofilter", 7, "Envelope Wah",    ("Type", 0f), ("Freq", 0.32f), ("Res", 0.55f), ("Env Amt", 0.85f), ("Env Attack", 0.08f), ("Env Release", 0.40f), ("Drive", 0.18f), ("Gain", 0.4f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Clav Wah",        ("Type", 0.333f), ("Slope", 1f), ("Freq", 0.37f), ("Res", 0.44f), ("Env Amt", 0.69f), ("Env Attack", 0.163f), ("Env Release", 0.447f), ("Env Hold", 1f), ("Env Hold Time", 0.173f), ("Mod Smooth", 0.258f), ("Gain", 0.229f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Funk Quack",      ("Type", 0.333f), ("Freq", 0.34f), ("Res", 0.62f), ("Env Amt", 0.92f), ("Env Attack", 0.10f), ("Env Release", 0.52f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Bass Auto-Wah",   ("Type", 0f), ("Slope", 1f), ("Freq", 0.24f), ("Res", 0.40f), ("Env Amt", 0.80f), ("Env Attack", 0.20f), ("Env Release", 0.58f), ("Drive", 0.20f), ("Circuit", 1f), ("Gain", 0.17f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Reverse Wah",     ("Type", 0f), ("Freq", 0.78f), ("Res", 0.38f), ("Env Amt", 0.18f), ("Env Attack", 0.30f), ("Env Release", 0.62f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Drum Snap",       ("Type", 0.667f), ("Freq", 0.30f), ("Res", 0.25f), ("Env Amt", 0.82f), ("Env Attack", 0.05f), ("Env Release", 0.35f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Swell Opener",    ("Type", 0f), ("Slope", 1f), ("Freq", 0.30f), ("Res", 0.20f), ("Env Amt", 0.90f), ("Env Attack", 0.78f), ("Env Release", 0.85f), ("Mod Smooth", 0.40f), ("Gain", 0.3125f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Resonance Bloom", ("Type", 0f), ("Freq", 0.55f), ("Res", 0.15f), ("Mod Target", 0.5f), ("Env Amt", 0.90f), ("Env Attack", 0.35f), ("Env Release", 0.65f), ("Circuit", 1f), ("Gain", 0.42f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Hold & Release",  ("Type", 0f), ("Freq", 0.40f), ("Res", 0.45f), ("Env Amt", 0.80f), ("Env Attack", 0.20f), ("Env Release", 0.70f), ("Env Hold", 1f), ("Env Hold Time", 0.55f), ("Dry/Wet", 1f));
        Section("LFO Motion");
        Fx("autofilter", 7, "Slow LFO Sweep",  ("Type", 0f), ("Freq", 0.48f), ("Res", 0.35f), ("Env Amt", 0.5f), ("LFO Amt", 0.7f), ("LFO Rate", 0.22f), ("LFO Wave", 0f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Pad Motion",      ("Type", 0f), ("Freq", 0.64f), ("Res", 0.28f), ("LFO Sync", 1f), ("LFO Rate", 0.429f), ("LFO Amt", 0.32f), ("LFO Wave", 0f), ("LFO Morph", 0.40f), ("Drive", 0.36f), ("LFO Retrig", 1f), ("Gain", 0.39f), ("Dry/Wet", 0.82f));
        Fx("autofilter", 7, "Wobble 1/8",      ("Type", 0f), ("Slope", 1f), ("Freq", 0.35f), ("Res", 0.55f), ("LFO Sync", 1f), ("LFO Rate", 0.571f), ("LFO Amt", 0.60f), ("LFO Wave", 0f), ("Drive", 0.40f), ("Circuit", 1f), ("Gain", 0.125f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Dubstep Wub 1/16",("Type", 0f), ("Slope", 1f), ("Freq", 0.30f), ("Res", 0.62f), ("LFO Sync", 1f), ("LFO Rate", 0.714f), ("LFO Amt", 0.72f), ("LFO Wave", 0.25f), ("Drive", 0.55f), ("Circuit", 1f), ("LFO Retrig", 1f), ("Gain", 0.104f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Trance Gate",     ("Type", 0f), ("Slope", 1f), ("Freq", 0.45f), ("Res", 0.20f), ("LFO Sync", 1f), ("LFO Rate", 0.714f), ("LFO Amt", 0.85f), ("LFO Wave", 0.75f), ("LFO Morph", 0.2f), ("Mod Smooth", 0.12f), ("Gain", 0.38f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "S&H Random",      ("Type", 0f), ("Freq", 0.50f), ("Res", 0.42f), ("LFO Amt", 0.62f), ("LFO Rate", 0.42f), ("LFO Wave", 1f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Glide Random",    ("Type", 0.333f), ("Freq", 0.55f), ("Res", 0.40f), ("LFO Sync", 1f), ("LFO Rate", 0.571f), ("LFO Amt", 0.55f), ("LFO Wave", 1f), ("Mod Smooth", 0.45f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Saw Ramp Bar",    ("Type", 0f), ("Slope", 1f), ("Freq", 0.45f), ("Res", 0.35f), ("LFO Sync", 1f), ("LFO Rate", 0.143f), ("LFO Amt", 0.55f), ("LFO Wave", 0.5f), ("LFO Retrig", 1f), ("Gain", 0.07f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Stereo Swirl",    ("Type", 0.333f), ("Freq", 0.58f), ("Res", 0.35f), ("LFO Amt", 0.45f), ("LFO Rate", 0.42f), ("LFO Wave", 0f), ("LFO Stereo", 1f), ("Dry/Wet", 0.9f));
        Fx("autofilter", 7, "Notch Motion",    ("Type", 1f), ("Freq", 0.55f), ("Res", 0.30f), ("Morph", 0.4f), ("LFO Amt", 0.5f), ("LFO Rate", 0.3f), ("LFO Wave", 1f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Phaser-ish Notch",("Type", 1f), ("Freq", 0.55f), ("Res", 0.25f), ("LFO Amt", 0.55f), ("LFO Rate", 0.33f), ("LFO Wave", 0.25f), ("LFO Stereo", 0.5f), ("Dry/Wet", 0.6f));
        Fx("autofilter", 7, "Reso Pulse",      ("Type", 0f), ("Freq", 0.62f), ("Res", 0.30f), ("Mod Target", 0.5f), ("LFO Sync", 1f), ("LFO Rate", 0.571f), ("LFO Amt", 0.70f), ("LFO Wave", 0.5f), ("Circuit", 1f), ("Dry/Wet", 1f));
        Section("Sidechain");
        Fx("autofilter", 7, "Sidechain Duck",  ("Type", 0f), ("Freq", 0.72f), ("Res", 0.20f), ("Env Amt", 0.14f), ("Env Attack", 0.05f), ("Env Release", 0.45f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Kick Pump HP",    ("Type", 0.667f), ("Slope", 1f), ("Freq", 0.15f), ("Res", 0.15f), ("Env Amt", 0.85f), ("Env Attack", 0.08f), ("Env Release", 0.62f), ("Mod Smooth", 0.2f), ("Gain", 0.38f), ("Dry/Wet", 1f));
        Fx("autofilter", 7, "Talking Filter",  ("Type", 0.333f), ("Slope", 1f), ("Freq", 0.45f), ("Res", 0.55f), ("Mod Target", 1f), ("Env Amt", 0.75f), ("Env Attack", 0.25f), ("Env Release", 0.55f), ("LFO Amt", 0.25f), ("LFO Rate", 0.60f), ("LFO Wave", 0.25f), ("Morph", 0.3f), ("Gain", 0.22f), ("Dry/Wet", 1f));

        // ---- Nota Vintage (kind 8) — all params normalized 0..1. Mode 0 Vinyl/.2 Cassette/
        //      .4 Reel/.6 VHS/.8 Tube/1 Analog; Tone 0.5 = neutral tilt; Output 0.5 = 0 dB (±12);
        //      Tone Low/High 0.5 = 0 dB (±12); Tone Model 0 Warm/.5 Flat/1 Dark; Wow Rate free
        //      0.1·40^v Hz (.462 = 0.55 Hz), synced round(v·5) → 4 bars/2 bars/1 bar/1/2/1/4/1/8;
        //      Flutter Rate 2·10^v Hz (.544 = 7 Hz); Hiss HP 20·100^v Hz; Output Stage 0 off/.5
        //      Tube/1 Analog; Oversampling .333 2×/.667 4×/1 8×. Unnamed → default (note the
        //      defaults carry some wow, flutter, noise and crackle — clean presets zero them).
        Section("Vinyl");
        Fx("vintage", 8, "Dusty Vinyl",       ("Mode", 0.0f), ("Drive", 0.35f), ("Tone", 0.42f), ("Wow", 0.35f), ("Flutter", 0.20f), ("Noise", 0.30f), ("Crackle", 0.55f), ("Wear", 0.25f), ("Mix", 1f), ("Output", 0.408f));
        Fx("vintage", 8, "78 RPM Shellac",    ("Mode", 0.0f), ("Drive", 0.50f), ("Tone", 0.35f), ("Tone Model", 1f), ("Tone High", 0.38f), ("Wow", 0.20f), ("Flutter", 0.10f), ("Noise", 0.50f), ("Hiss HP", 0.5f), ("Crackle", 0.80f), ("Wear", 0.70f), ("Output", 0.4625f));
        Fx("vintage", 8, "Lo-Fi Beat Tape",   ("Mode", 0.0f), ("Drive", 0.30f), ("Tone", 0.40f), ("Tone Low", 0.58f), ("Wow", 0.35f), ("Flutter", 0.15f), ("Noise", 0.20f), ("Crackle", 0.50f), ("Wear", 0.30f), ("Output", 0.392f));
        Fx("vintage", 8, "Clean Crackle",     ("Mode", 0.0f), ("Drive", 0.10f), ("Tone Model", 0.5f), ("Wow", 0f), ("Flutter", 0f), ("Noise", 0.12f), ("Crackle", 0.55f), ("Wear", 0.10f), ("Output", 0.35f));
        Fx("vintage", 8, "Warped Record",     ("Mode", 0.0f), ("Drive", 0.30f), ("Wow", 0.75f), ("Wow Rate", 0.298f), ("Flutter", 0.10f), ("Noise", 0.25f), ("Crackle", 0.40f), ("Wear", 0.35f), ("Stereo Drift", 1f), ("Output", 0.392f));
        Section("Tape");
        Fx("vintage", 8, "Warped Cassette",   ("Mode", 0.2f), ("Drive", 0.45f), ("Tone", 0.40f), ("Wow", 0.45f), ("Flutter", 0.55f), ("Noise", 0.45f), ("Crackle", 0.10f), ("Wear", 0.40f), ("Mix", 1f), ("Output", 0.5f));
        Fx("vintage", 8, "Worn Deck",         ("Mode", 0.2f), ("Drive", 0.52f), ("Tone Model", 1f), ("Wow", 0.30f), ("Flutter", 0.25f), ("Flutter Rate", 0.6f), ("Noise", 0.30f), ("Hiss HP", 0.48f), ("Crackle", 0.45f), ("Wear", 0.64f), ("Wear Follow", 1f), ("Mix", 0.78f), ("Output", 0.73f));
        Fx("vintage", 8, "Chewed Tape",       ("Mode", 0.2f), ("Drive", 0.50f), ("Wow", 0.80f), ("Flutter", 0.70f), ("Flutter Rate", 0.78f), ("Noise", 0.45f), ("Crackle", 0.20f), ("Wear", 0.85f), ("Stereo Drift", 1f), ("Output", 0.53f));
        Fx("vintage", 8, "Walkman",           ("Mode", 0.2f), ("Drive", 0.40f), ("Tone", 0.45f), ("Wow", 0.25f), ("Flutter", 0.45f), ("Flutter Rate", 0.70f), ("Noise", 0.35f), ("Crackle", 0f), ("Wear", 0.30f), ("Output", 0.5f));
        Fx("vintage", 8, "Reel Warmth",       ("Mode", 0.4f), ("Drive", 0.55f), ("Tone", 0.52f), ("Wow", 0.25f), ("Flutter", 0.20f), ("Noise", 0.18f), ("Crackle", 0.05f), ("Wear", 0.15f), ("Mix", 1f), ("Output", 0.617f));
        Fx("vintage", 8, "Tape Saturation",   ("Mode", 0.4f), ("Drive", 0.70f), ("Tone Low", 0.56f), ("Wow", 0.05f), ("Flutter", 0.05f), ("Noise", 0.06f), ("Crackle", 0f), ("Wear", 0f), ("Auto Comp", 1f), ("Oversampling", 0.333f));
        Fx("vintage", 8, "Mastering Tape",    ("Mode", 0.4f), ("Drive", 0.40f), ("Tone Model", 0.5f), ("Tone High", 0.54f), ("Wow", 0.02f), ("Flutter", 0.03f), ("Noise", 0.03f), ("Crackle", 0f), ("Wear", 0f), ("Auto Comp", 1f), ("Oversampling", 0.667f), ("Output", 0.47f));
        Fx("vintage", 8, "Tape Sway 1/2",     ("Mode", 0.4f), ("Drive", 0.35f), ("Wow", 0.50f), ("Wow Sync", 1f), ("Wow Rate", 0.6f), ("Flutter", 0.10f), ("Noise", 0.10f), ("Crackle", 0f), ("Wear", 0.10f), ("Output", 0.533f));
        Fx("vintage", 8, "Seasick 2 Bars",    ("Mode", 0.2f), ("Drive", 0.30f), ("Wow", 0.90f), ("Wow Sync", 1f), ("Wow Rate", 0.2f), ("Flutter", 0.10f), ("Noise", 0.15f), ("Crackle", 0f), ("Wear", 0.20f), ("Stereo Drift", 1f), ("Output", 0.47f));
        Section("VHS");
        Fx("vintage", 8, "VHS Fever",         ("Mode", 0.6f), ("Drive", 0.40f), ("Tone", 0.32f), ("Wow", 0.45f), ("Flutter", 0.70f), ("Noise", 0.50f), ("Crackle", 0.30f), ("Wear", 0.55f), ("Mix", 1f), ("Output", 0.45f));
        Fx("vintage", 8, "VHS Dream",         ("Mode", 0.6f), ("Drive", 0.30f), ("Tone Model", 1f), ("Wow", 0.45f), ("Wow Rate", 0.5f), ("Flutter", 0.50f), ("Noise", 0.30f), ("Crackle", 0.10f), ("Wear", 0.40f), ("Stereo Drift", 1f), ("Mix", 0.8f), ("Output", 0.5f));
        Fx("vintage", 8, "Broken Tracking",   ("Mode", 0.6f), ("Drive", 0.50f), ("Wow", 0.70f), ("Flutter", 0.90f), ("Flutter Rate", 0.875f), ("Noise", 0.60f), ("Crackle", 0.50f), ("Wear", 0.90f), ("Stereo Drift", 1f), ("Output", 0.5f));
        Section("Tube");
        Fx("vintage", 8, "Tube Glow",         ("Mode", 0.8f), ("Drive", 0.60f), ("Tone", 0.58f), ("Wow", 0f), ("Flutter", 0f), ("Noise", 0.08f), ("Crackle", 0f), ("Wear", 0.05f), ("Mix", 1f), ("Output", 0.7125f));
        Fx("vintage", 8, "Tube Glue",         ("Mode", 0.8f), ("Drive", 0.72f), ("Tone", 0.76f), ("Wow", 0f), ("Flutter", 0f), ("Noise", 0.18f), ("Crackle", 0f), ("Wear", 0.40f), ("Output Stage", 0.5f), ("Auto Comp", 1f), ("Mix", 0.64f), ("Output", 0.54f), ("Oversampling", 0.667f));
        Fx("vintage", 8, "Even Warmth",       ("Mode", 0.8f), ("Drive", 0.50f), ("Even Only", 1f), ("Wow", 0f), ("Flutter", 0f), ("Noise", 0f), ("Crackle", 0f), ("Wear", 0f), ("Auto Comp", 1f), ("Oversampling", 0.333f), ("Output", 0.446f));
        Fx("vintage", 8, "Hot Preamp",        ("Mode", 0.8f), ("Drive", 0.90f), ("Tone", 0.55f), ("Tone Low", 0.55f), ("Output Stage", 0.5f), ("Wow", 0f), ("Flutter", 0f), ("Noise", 0.05f), ("Crackle", 0f), ("Wear", 0f), ("Auto Comp", 1f), ("Oversampling", 0.667f), ("Output", 0.667f));
        Fx("vintage", 8, "Parallel Tube",     ("Mode", 0.8f), ("Drive", 0.95f), ("Output Stage", 0.5f), ("Wow", 0f), ("Flutter", 0f), ("Noise", 0f), ("Crackle", 0f), ("Wear", 0f), ("Auto Comp", 1f), ("Mix", 0.4f), ("Oversampling", 0.333f), ("Output", 0.54f));
        Section("Analog");
        Fx("vintage", 8, "Analog Glue",       ("Mode", 1.0f), ("Drive", 0.45f), ("Tone", 0.50f), ("Wow", 0f), ("Flutter", 0f), ("Noise", 0.05f), ("Crackle", 0f), ("Wear", 0f), ("Mix", 1f), ("Output", 0.533f));
        Fx("vintage", 8, "Console Bus",       ("Mode", 1.0f), ("Drive", 0.35f), ("Output Stage", 1f), ("Tone Low", 0.53f), ("Tone High", 0.53f), ("Wow", 0f), ("Flutter", 0f), ("Noise", 0.04f), ("Crackle", 0f), ("Wear", 0f), ("Auto Comp", 1f), ("Oversampling", 0.333f));
        Fx("vintage", 8, "Transformer Color", ("Mode", 1.0f), ("Drive", 0.55f), ("Even Only", 1f), ("Output Stage", 1f), ("Tone Low", 0.60f), ("Tone High", 0.45f), ("Wow", 0f), ("Flutter", 0f), ("Noise", 0f), ("Crackle", 0f), ("Wear", 0f), ("Output", 0.533f));
        Fx("vintage", 8, "Crunch Drive",      ("Mode", 1.0f), ("Drive", 0.95f), ("Tone", 0.60f), ("Output Stage", 0.5f), ("Wow", 0f), ("Flutter", 0f), ("Noise", 0f), ("Crackle", 0f), ("Wear", 0f), ("Auto Comp", 1f), ("Oversampling", 0.667f));
        Section("Special");
        Fx("vintage", 8, "Telephone Line",    ("Mode", 0.6f), ("Drive", 0.60f), ("Tone Model", 1f), ("Tone Low", 0.10f), ("Tone High", 0.30f), ("Wow", 0f), ("Flutter", 0.10f), ("Noise", 0.25f), ("Hiss HP", 0.65f), ("Crackle", 0.20f), ("Wear", 1f), ("Output", 0.5f));
        Fx("vintage", 8, "AM Radio",          ("Mode", 0.6f), ("Drive", 0.50f), ("Tone Low", 0.15f), ("Tone High", 0.30f), ("Wow", 0.05f), ("Flutter", 0.30f), ("Noise", 0.50f), ("Hiss HP", 0.85f), ("Crackle", 0.25f), ("Wear", 0.90f), ("Output", 0.5f));
        Fx("vintage", 8, "Neutral Saturator", ("Character", 0f), ("Drive", 0.50f), ("Tone Model", 0.5f), ("Wow", 0f), ("Flutter", 0f), ("Noise", 0f), ("Crackle", 0f), ("Wear", 0f), ("Auto Comp", 1f), ("Oversampling", 0.667f));
        Fx("vintage", 8, "Gated Dust",        ("Character", 0f), ("Drive", 0f), ("Wow", 0f), ("Flutter", 0f), ("Noise", 0.35f), ("Hiss HP", 0.5f), ("Crackle", 0.30f), ("Wear", 0.20f), ("Wear Follow", 1f), ("Output", 0.42f));

        // ---- Nota Orbit (kind 9, formerly Auto Pan) — all params normalized 0..1 (unnamed ones reset
        //      to their defaults). Waveform 0 Sine/.25 Tri/.5 Saw/.75 Sqr/1 S&H; Shape sharpens the
        //      smooth waves, on S&H it is the glide; Phase 0..1 = 0..360° (0 tremolo, .25 = 90°, .5 =
        //      180° pan); Rate exp 0.01*4000^v Hz (.278 = 0.1, .361 = 0.2, .472 = 0.5, .555 = 1, .6 =
        //      1.45, .639 = 2, .749 = 5, .771 = 6, .855 = 12 Hz); Sync 1 = Division sets the rate: round(15v)
        //      of 4/1, 2/1, 1/1, 1/2D, 1/2, 1/2T, 1/4D, 1/4, 1/4T, 1/8D, 1/8, 1/8T, 1/16D, 1/16, 1/16T, 1/32
        //      (.133 = 1/1, .267 = 1/2, .4 = 1/4D, .467 = 1/4, .6 = 1/8D, .667 = 1/8, .733 = 1/8T, .867 = 1/16).
        Fx("autopan", 9, "Init",             ("Rate", 0.60f), ("Amount", 0.70f), ("Waveform", 0f), ("Shape", 0f), ("Phase", 0.5f), ("Mix", 1f), ("Sync", 0f), ("Division", 0.667f));
        Section("Pan");
        Fx("autopan", 9, "Classic Pan",      ("Rate", 0.60f), ("Amount", 0.80f), ("Waveform", 0f),    ("Shape", 0f),    ("Phase", 0.5f), ("Mix", 1f));
        Fx("autopan", 9, "Slow Sweep",       ("Rate", 0.40f), ("Amount", 0.90f), ("Waveform", 0f),    ("Shape", 0f),    ("Phase", 0.5f), ("Mix", 1f));
        Fx("autopan", 9, "Hard Square",      ("Rate", 0.66f), ("Amount", 0.85f), ("Waveform", 0f),    ("Shape", 0.9f),  ("Phase", 0.5f), ("Mix", 1f));
        Fx("autopan", 9, "Wide Drift",       ("Rate", 0.278f), ("Amount", 0.90f), ("Phase", 0.5f));
        Fx("autopan", 9, "Gentle Sway",      ("Rate", 0.472f), ("Amount", 0.45f), ("Phase", 0.5f));
        Fx("autopan", 9, "Quarter Circle",   ("Rate", 0.555f), ("Amount", 0.80f), ("Phase", 0.25f));
        Fx("autopan", 9, "Ping Pong",        ("Rate", 0.639f), ("Amount", 0.90f), ("Waveform", 0.75f), ("Phase", 0.5f));
        Section("Tempo-Synced Pan");
        Fx("autopan", 9, "Eighth Swirl",     ("Sync", 1f), ("Division", 0.667f), ("Waveform", 0.25f), ("Shape", 0.45f), ("Amount", 1f), ("Phase", 0.5f));
        Fx("autopan", 9, "Bar Sweep",        ("Sync", 1f), ("Division", 0.133f), ("Amount", 0.85f), ("Phase", 0.5f));
        Fx("autopan", 9, "Two-Bar Drift",    ("Sync", 1f), ("Division", 0.067f), ("Amount", 0.80f), ("Phase", 0.5f));
        Fx("autopan", 9, "Quarter Pan",      ("Sync", 1f), ("Division", 0.467f), ("Amount", 0.70f), ("Phase", 0.5f));
        Fx("autopan", 9, "Dotted Bounce",    ("Sync", 1f), ("Division", 0.6f),   ("Waveform", 0.25f), ("Amount", 0.80f), ("Phase", 0.5f));
        Fx("autopan", 9, "Triplet Roll",     ("Sync", 1f), ("Division", 0.733f), ("Amount", 0.60f), ("Phase", 0.5f));
        Fx("autopan", 9, "Saw Rotor",        ("Sync", 1f), ("Division", 0.467f), ("Waveform", 0.5f), ("Shape", 0.2f), ("Amount", 0.70f), ("Phase", 0.5f));
        Section("Tremolo");
        Fx("autopan", 9, "Tremolo",          ("Rate", 0.70f), ("Amount", 0.70f), ("Waveform", 0f),    ("Shape", 0f),    ("Phase", 0f),   ("Mix", 1f));
        Fx("autopan", 9, "Chop Gate",        ("Rate", 0.72f), ("Amount", 1.0f),  ("Waveform", 0.75f), ("Shape", 0f),    ("Phase", 0f),   ("Mix", 1f));
        Fx("autopan", 9, "Chop Trem",        ("Sync", 1f), ("Division", 0.867f), ("Waveform", 0.75f), ("Amount", 0.60f), ("Phase", 0f), ("Mix", 0.85f));
        Fx("autopan", 9, "Vintage Amp Trem", ("Rate", 0.749f), ("Amount", 0.55f), ("Shape", 0.15f), ("Phase", 0f));
        Fx("autopan", 9, "Deep Throb",       ("Sync", 1f), ("Division", 0.467f), ("Shape", 0.3f), ("Amount", 0.90f), ("Phase", 0f));
        Fx("autopan", 9, "Helicopter",       ("Rate", 0.855f), ("Amount", 0.85f), ("Waveform", 0.75f), ("Phase", 0f));
        Fx("autopan", 9, "Sidechain Pump",   ("Sync", 1f), ("Division", 0.467f), ("Waveform", 0.5f), ("Amount", 0.80f), ("Phase", 0f));
        Fx("autopan", 9, "Stutter 32",       ("Sync", 1f), ("Division", 1f), ("Waveform", 0.75f), ("Amount", 1f), ("Phase", 0f));
        Section("Random");
        Fx("autopan", 9, "Random Space",     ("Rate", 0.62f), ("Amount", 0.75f), ("Waveform", 1f),    ("Shape", 0f),    ("Phase", 0.5f), ("Mix", 0.85f));
        Fx("autopan", 9, "Random Steps",     ("Sync", 1f), ("Division", 0.667f), ("Waveform", 1f), ("Amount", 0.80f), ("Phase", 0.5f));
        Fx("autopan", 9, "Drifting Cloud",   ("Rate", 0.40f), ("Waveform", 1f), ("Shape", 1f), ("Amount", 0.70f), ("Phase", 0.5f));
        Fx("autopan", 9, "Glitch Gate",      ("Sync", 1f), ("Division", 0.867f), ("Waveform", 1f), ("Amount", 1f), ("Phase", 0f));
        Fx("autopan", 9, "Wander",           ("Sync", 1f), ("Division", 0.267f), ("Waveform", 1f), ("Shape", 0.8f), ("Amount", 0.60f), ("Phase", 0.25f));
        Section("Subtle");
        Fx("autopan", 9, "Stereo Breath",    ("Rate", 0.361f), ("Amount", 0.25f), ("Phase", 0.5f));
        Fx("autopan", 9, "Mix Motion",       ("Sync", 1f), ("Division", 0.267f), ("Waveform", 0.25f), ("Amount", 0.35f), ("Phase", 0.5f), ("Mix", 0.6f));
        Fx("autopan", 9, "Offset Swirl",     ("Sync", 1f), ("Division", 0.4f), ("Amount", 0.60f), ("Phase", 0.375f));

        // ---- Nota Flanger (kind 23) — comb filter on a modulated delay. Written in units through Fl():
        //      waveform (FSine / FTri / FSaw), Delay ms 0.1..8, Depth 0..1, Feedback −0.95..+0.95, Mix
        //      0..1 (0.5 = the deepest notches, 1 = wet only / vibrato), Stereo 0..180°, and either a free
        //      rate in Hz (0.02..8) or a Sync division (2/1 1/1 1/2 1/4D 1/4 1/4T 1/8 1/8T 1/16).
        Section("Classic");
        Fl("Jet Plane",          FTri,  2.5f, 0.80f,  0.70f, 0.50f,  90, hz: 0.20f);
        Fl("Slow Jet",           FTri,  3.0f, 0.90f,  0.75f, 0.50f,  90, hz: 0.08f);
        Fl("Takeoff",            FTri,  4.0f, 1.00f,  0.85f, 0.50f,  45, hz: 0.05f);
        Fl("Tape Flange",        FSine, 1.2f, 0.95f,  0.00f, 0.50f,   0, hz: 0.15f);
        Fl("Gentle Sweep",       FSine, 2.0f, 0.60f,  0.30f, 0.40f,  90, hz: 0.25f);
        Fl("Subtle Motion",      FSine, 1.5f, 0.40f,  0.20f, 0.30f, 120, hz: 0.30f);
        Fl("Wide Stereo",        FTri,  2.5f, 0.80f,  0.60f, 0.50f, 180, hz: 0.15f);
        Fl("Mono Sweep",         FTri,  2.5f, 0.80f,  0.70f, 0.50f,   0, hz: 0.20f);
        Section("Hollow");
        Fl("Hollow Bar",         FSine, 1.2f, 0.60f, -0.65f, 0.50f, 180, div: "1/1");
        Fl("Hollow Tube",        FSine, 3.0f, 0.50f, -0.70f, 0.50f,  90, hz: 0.30f);
        Fl("Negative Jet",       FTri,  2.0f, 0.85f, -0.80f, 0.50f,  90, hz: 0.12f);
        Fl("Inside Out",         FSine, 5.0f, 0.40f, -0.50f, 0.50f,  60, hz: 0.40f);
        Fl("Half-Bar Hollow",    FSine, 2.0f, 0.70f, -0.60f, 0.50f, 180, div: "1/2");
        Section("Resonant & FX");
        Fl("Tin Robot",          FTri,  0.6f, 0.35f,  0.90f, 0.60f,   0, div: "1/8");
        Fl("Metal Ring",         FSine, 0.4f, 0.20f,  0.93f, 0.60f,  30, hz: 0.50f);
        Fl("Laser Zap",          FSaw,  0.8f, 1.00f,  0.90f, 0.50f,   0, hz: 4.00f);
        Fl("Comb Drone",         FSine, 5.0f, 0.05f,  0.92f, 0.60f,   0, hz: 0.05f);
        Fl("Siren",              FSaw,  1.5f, 0.90f,  0.80f, 0.50f,  90, hz: 1.00f);
        Section("Tempo-Synced");
        Fl("Quarter Swirl",      FTri,  2.0f, 0.70f,  0.60f, 0.50f,  90, div: "1/4");
        Fl("Two-Bar Sweep",      FTri,  3.0f, 0.90f,  0.75f, 0.50f,  90, div: "2/1");
        Fl("Eighth Pulse",       FSaw,  1.5f, 0.60f,  0.50f, 0.50f,   0, div: "1/8");
        Fl("Dotted Drift",       FSine, 2.5f, 0.70f,  0.55f, 0.50f, 120, div: "1/4D");
        Fl("Triplet Shimmer",    FTri,  1.0f, 0.50f,  0.60f, 0.45f,  90, div: "1/8T");
        Section("Vibrato & Chorus");
        Fl("Vibrato",            FSine, 3.0f, 0.25f,  0.00f, 1.00f,   0, hz: 4.00f);
        Fl("Flange Chorus",      FTri,  6.0f, 0.35f,  0.10f, 0.45f, 180, hz: 0.60f);
        Fl("Doubler Wobble",     FSine, 7.0f, 0.15f,  0.00f, 0.40f, 180, hz: 0.35f);
        Section("By Source");
        Fl("Drum Bus Jet",       FTri,  1.5f, 0.90f,  0.60f, 0.35f,  90, div: "2/1");
        Fl("Guitar Classic",     FTri,  1.8f, 0.75f,  0.55f, 0.50f,  90, hz: 0.30f);
        Fl("Vocal Air",          FSine, 0.8f, 0.50f,  0.30f, 0.30f, 120, hz: 0.20f);
        Fl("Bass Swirl",         FSine, 4.0f, 0.50f,  0.40f, 0.35f,   0, hz: 0.15f);
        Fl("Pad Space",          FSine, 3.0f, 0.90f,  0.50f, 0.50f, 180, hz: 0.07f);

        // ---- Nota Phaser (kind 24) — LFO-swept all-pass stages. Written in units through Ph(): stages
        //      (2 / 4 / 6 / 8 / 12), waveform (FSine / FTri / FSaw), Center Hz 50..5000, Depth 0..1 (= ±3 oct),
        //      Feedback −0.95..+0.95, Mix 0..1 (0.5 = the deepest notches), Stereo 0..180°, and either a free
        //      rate in Hz (0.02..8) or a Sync division (4/1 2/1 1/1 1/2 1/4D 1/4 1/4T 1/8 1/16).
        Section("Classic");
        Ph("Script 45",          4, FSine,  800, 0.70f,  0.40f, 0.50f,  90, hz: 0.40f);
        Ph("Slow Swirl",         4, FSine,  700, 0.80f,  0.30f, 0.50f,  90, hz: 0.12f);
        Ph("Small Stone",        4, FTri,   900, 0.75f,  0.60f, 0.50f,  90, hz: 0.50f);
        Ph("Two-Stage Shimmer",  2, FSine, 1200, 0.60f,  0.20f, 0.50f, 120, hz: 0.80f);
        Ph("Vintage Six",        6, FTri,   650, 0.70f,  0.50f, 0.50f,  90, hz: 0.30f);
        Ph("Eight Stage Sweep",  8, FSine,  700, 0.75f,  0.50f, 0.50f,  90, hz: 0.20f);
        Ph("Gentle Motion",      4, FSine, 1000, 0.40f,  0.10f, 0.35f,  60, hz: 0.25f);
        Ph("Wide Stereo",        6, FSine,  800, 0.70f,  0.40f, 0.50f, 180, hz: 0.20f);
        Ph("Mono Swoosh",        4, FTri,   800, 0.80f,  0.50f, 0.50f,   0, hz: 0.30f);
        Section("Deep & Resonant");
        Ph("Deep Space",        12, FTri,   600, 0.80f,  0.75f, 0.50f, 180, div: "1/1");
        Ph("Whistler",           8, FSine, 1000, 0.70f,  0.90f, 0.50f,  90, hz: 0.15f);
        Ph("Resonant Twelve",   12, FSine,  500, 0.60f,  0.88f, 0.50f,  90, hz: 0.10f);
        Ph("Jet Phase",         12, FTri,   800, 1.00f,  0.80f, 0.50f,  45, hz: 0.06f);
        Ph("Laser Sweep",        8, FSaw,  1500, 1.00f,  0.85f, 0.50f,   0, hz: 3.00f);
        Section("Hollow");
        Ph("Hollow Step",        6, FSaw,  1500, 0.40f, -0.60f, 0.50f,   0, div: "1/4");
        Ph("Hollow Drift",       8, FSine,  700, 0.70f, -0.50f, 0.50f, 120, hz: 0.18f);
        Ph("Inverse Twelve",    12, FTri,   900, 0.60f, -0.70f, 0.50f,  90, hz: 0.25f);
        Ph("Nasal Tube",         4, FSine, 2000, 0.50f, -0.80f, 0.50f,  90, hz: 0.35f);
        Section("Tempo-Synced");
        Ph("Quarter Pulse",      4, FTri,   900, 0.70f,  0.50f, 0.50f,  90, div: "1/4");
        Ph("Two-Bar Sweep",      8, FSine,  700, 0.90f,  0.60f, 0.50f,  90, div: "2/1");
        Ph("Four-Bar Rise",     12, FSaw,   600, 1.00f,  0.60f, 0.50f, 180, div: "4/1");
        Ph("Eighth Chop",        6, FSaw,  1200, 0.60f,  0.50f, 0.55f,   0, div: "1/8");
        Ph("Dotted Wander",      6, FSine,  800, 0.70f,  0.40f, 0.50f, 120, div: "1/4D");
        Ph("Triplet Flutter",    4, FTri,  1500, 0.40f,  0.30f, 0.45f,  90, div: "1/4T");
        Ph("Half-Bar Swell",     8, FSine,  700, 0.80f,  0.55f, 0.50f,  90, div: "1/2");
        Section("Fast & FX");
        Ph("Rotary Fast",        4, FSine, 1100, 0.35f,  0.20f, 0.50f,  90, hz: 6.00f);
        Ph("Rotary Slow",        4, FSine, 1000, 0.40f,  0.20f, 0.50f,  90, hz: 0.80f);
        Ph("Bubble Trouble",     6, FTri,  1800, 0.50f,  0.70f, 0.55f,  60, hz: 4.00f);
        Ph("Static Notch",       8, FSine, 1000, 0.00f,  0.60f, 0.50f,   0, hz: 0.20f);
        Section("By Source");
        Ph("Guitar Classic",     4, FSine,  800, 0.70f,  0.45f, 0.50f,  90, hz: 0.50f);
        Ph("Electric Piano",     4, FSine,  900, 0.55f,  0.25f, 0.40f, 120, hz: 0.30f);
        Ph("Pad Drift",          8, FSine,  600, 0.90f,  0.40f, 0.50f, 180, hz: 0.07f);
        Ph("Drum Bus Swirl",     6, FTri,  1500, 0.60f,  0.30f, 0.35f,  90, div: "2/1");
        Ph("Bass Motion",        4, FSine,  250, 0.50f,  0.30f, 0.35f,   0, hz: 0.20f);
        Ph("Vocal Air",          2, FSine, 2500, 0.50f,  0.20f, 0.30f, 120, hz: 0.25f);

        // ---- Nota Chorus (kind 25) — modulated delay voices. Written in units through Ch(): mode
        //      (CClassic / CEnsemble / CVibrato), Amount 0..1, Feedback −0.9..+0.9, Width % 0..200, Mix 0..1
        //      (ignored in Vibrato, which is wet only), Offset 0..180°, HPF Hz (0 = off, else 20..2000),
        //      Warmth 0..1, and either a free rate in Hz (0.02..8) or a Sync division
        //      (4/1 2/1 1/1 1/2 1/4 1/4T 1/8 1/8T 1/16).
        Section("Classic");
        Ch("Wide Duo",           CClassic,  0.40f,  0.00f, 100, 0.50f, 180, hz: 0.80f);
        Ch("Subtle Thicken",     CClassic,  0.20f,  0.00f, 100, 0.35f,  90, hz: 0.50f);
        Ch("Lush Chorus",        CClassic,  0.60f,  0.10f, 130, 0.50f, 180, hz: 0.60f, warmth: 0.15f);
        Ch("Dimension Wide",     CClassic,  0.30f,  0.00f, 150, 0.45f, 180, hz: 0.35f, hpHz: 150);
        Ch("Dark BBD",           CClassic,  0.55f,  0.15f, 110, 0.50f, 180, hz: 0.60f, warmth: 0.80f);
        Ch("Slow Drift",         CClassic,  0.70f,  0.00f, 120, 0.45f, 180, hz: 0.12f);
        Ch("Mono Chorus",        CClassic,  0.45f,  0.00f,   0, 0.50f,   0, hz: 0.80f);
        Ch("Quadrature",         CClassic,  0.45f,  0.00f, 100, 0.50f,  90, hz: 0.50f);
        Ch("Fast Shimmer",       CClassic,  0.25f,  0.05f, 120, 0.40f, 180, hz: 3.00f);
        Section("Ensemble");
        Ch("String Machine",     CEnsemble, 0.65f,  0.25f, 160, 0.60f, 180, div: "2/1", hpHz: 100, warmth: 0.35f);
        Ch("Solina Strings",     CEnsemble, 0.75f,  0.00f, 140, 0.65f, 180, hz: 0.60f, warmth: 0.30f);
        Ch("Tri-Chorus",         CEnsemble, 0.50f,  0.00f, 120, 0.50f, 180, hz: 0.90f);
        Ch("Wide Ensemble",      CEnsemble, 0.55f,  0.10f, 200, 0.55f, 180, hz: 0.40f, hpHz: 80);
        Ch("Choir Pad",          CEnsemble, 0.70f,  0.15f, 150, 0.60f, 180, hz: 0.25f, warmth: 0.40f);
        Ch("Organ Ensemble",     CEnsemble, 0.40f,  0.00f, 110, 0.50f, 180, hz: 1.20f, hpHz: 200);
        Section("Vibrato");
        Ch("Tape Wobble",        CVibrato,  0.60f,  0.00f,  40, 1.00f,   0, hz: 5.50f, warmth: 0.50f);
        Ch("Gentle Vibrato",     CVibrato,  0.35f,  0.00f,  60, 1.00f,   0, hz: 4.50f);
        Ch("Stereo Vibrato",     CVibrato,  0.45f,  0.00f, 150, 1.00f, 180, hz: 5.00f);
        Ch("Rotary Throb",       CVibrato,  0.50f,  0.00f, 180, 1.00f, 180, hz: 6.50f, warmth: 0.20f);
        Ch("Warped Record",      CVibrato,  0.80f,  0.00f,  30, 1.00f,   0, hz: 0.60f, warmth: 0.60f);
        Ch("Seasick",            CVibrato,  1.00f,  0.00f, 100, 1.00f,  90, hz: 0.35f);
        Section("Feedback");
        Ch("Metallic Chorus",    CClassic,  0.40f,  0.70f, 100, 0.50f, 180, hz: 0.40f);
        Ch("Jet Chorus",         CClassic,  0.80f,  0.60f, 120, 0.50f, 180, hz: 0.15f);
        Ch("Negative Space",     CClassic,  0.50f, -0.50f, 130, 0.50f, 180, hz: 0.30f);
        Section("Tempo-Synced");
        Ch("Quarter Pulse",      CClassic,  0.50f,  0.10f, 120, 0.50f, 180, div: "1/4");
        Ch("Bar Swell",          CEnsemble, 0.60f,  0.10f, 140, 0.55f, 180, div: "1/1");
        Ch("Triplet Shiver",     CClassic,  0.30f,  0.00f, 120, 0.45f, 180, div: "1/8T");
        Ch("Four-Bar Drift",     CClassic,  0.90f,  0.00f, 130, 0.50f, 180, div: "4/1");

        // Experimental spectral retuning, kind 27. All values normalized.
        Section("Color bass");
        Fx("color", 27, "Gentle tuning", ("Amount", 1f), ("Resonance", 0.1f), ("Mix", 0.5f));
        Fx("color", 27, "Color bass", ("Amount", 1f), ("Resonance", 0.65f), ("Mix", 1f));
        Fx("color", 27, "Short chord", ("Scale", 1f), ("Resonance", 0.5f), ("Decay", 0.15f),
            ("C", 1f), ("D", 0f), ("D#", 1f), ("F", 0f), ("G", 1f), ("G#", 0f), ("A#", 0f));
        Fx("color", 27, "Tight bass", ("Resonance", 0.18f), ("Decay", 0.22f),
            ("Mix", 0.9f), ("Morph", 0.12f), ("Gate", 1f), ("Gate threshold", 0.3f));
        Fx("color", 27, "Clear growl", ("Resonance", 0.4f), ("Decay", 0.42f),
            ("Low", 0.39f), ("High", 0.65f), ("Mix", 0.95f), ("Morph", 0.23f));
        Fx("color", 27, "Spacious resonance", ("Resonance", 0.8f), ("Decay", 0.88f),
            ("Mix", 0.8f), ("Output", 0.58f));

        Section("Shifter");
        Fx("shifter", 30, "Upper octave", ("Coarse", .75f), ("Dry/Wet", .45f));
        Fx("shifter", 30, "Falling fifths", ("Coarse", 17f / 48), ("Delay", 1f), ("Delay sync", 1f),
            ("Feedback", .58f), ("Tone", .72f), ("Dry/Wet", .35f));
        Fx("shifter", 30, "Wide doubles", ("Fine", .54f), ("Wide", 1f), ("Dry/Wet", .5f));
        Fx("shifter", 30, "Stereo drift", ("Mode", .5f), ("Wide", 1f), ("Fine Hz", .55f), ("LFO Hz", .013f), ("Dry/Wet", .5f));
        Fx("shifter", 30, "Envelope bells", ("Mode", 1f), ("Frequency", .58f), ("Envelope", 1f), ("Env Hz", .59f));
        Fx("shifter", 30, "Stepped metal", ("Mode", 1f), ("Frequency", .56f), ("Drive", 1f),
            ("Waveform", 1f), ("Sync", 1f), ("Beat", 2f / 12), ("LFO Hz", .1f));

        // Nota Transient (specs/151): raw units — Attack / Sustain in %, Speed / Release in ms,
        // Focus 0 Full · 1 Low · 2 High, Split in Hz, Gain in dB, Clip 0 / 1, Dry/Wet in %.
        Section("Transient");
        Fx("transient", 31, "Punchy kick", ("Attack", 60f), ("Sustain", -10f), ("Speed", 8f), ("Release", 120f), ("Gain", -1.5f), ("Clip", 1f));
        Fx("transient", 31, "Tight snare", ("Attack", 30f), ("Sustain", -45f), ("Speed", 6f), ("Release", 150f));
        Fx("transient", 31, "Less room", ("Sustain", -60f), ("Speed", 10f), ("Release", 250f));
        Fx("transient", 31, "Soft pick", ("Attack", -45f), ("Sustain", 10f), ("Speed", 4f), ("Release", 120f));
        Fx("transient", 31, "Snappy toms", ("Attack", 50f), ("Sustain", -25f), ("Speed", 8f), ("Release", 200f));
        Fx("transient", 31, "Fat snare", ("Attack", 20f), ("Sustain", 45f), ("Speed", 10f), ("Release", 220f), ("Gain", -2f));
        Fx("transient", 31, "Click kick", ("Attack", 80f), ("Speed", 3f), ("Release", 80f), ("Focus", 2f), ("Split", 1500f), ("Clip", 1f));
        Fx("transient", 31, "Smack bus", ("Attack", 35f), ("Sustain", -15f), ("Speed", 15f), ("Release", 180f), ("Clip", 1f), ("Dry/Wet", 60f));
        Fx("transient", 31, "Short hats", ("Attack", 15f), ("Sustain", -55f), ("Speed", 2f), ("Release", 60f));
        Fx("transient", 31, "Tame cymbals", ("Attack", -40f), ("Sustain", -20f), ("Speed", 3f), ("Release", 300f), ("Focus", 2f), ("Split", 4000f));
        Fx("transient", 31, "Pluck guitar", ("Attack", 40f), ("Sustain", -20f), ("Speed", 5f), ("Release", 150f));
        Fx("transient", 31, "Soft keys", ("Attack", -35f), ("Sustain", 15f), ("Speed", 8f), ("Release", 300f));
        Fx("transient", 31, "Dry vocal", ("Sustain", -35f), ("Speed", 12f), ("Release", 300f), ("Dry/Wet", 80f));
        Fx("transient", 31, "Room up", ("Attack", -10f), ("Sustain", 60f), ("Speed", 10f), ("Release", 400f), ("Gain", -3f));
        Fx("transient", 31, "Low punch", ("Attack", 60f), ("Sustain", -10f), ("Speed", 10f), ("Release", 150f), ("Focus", 1f), ("Split", 150f));
        Fx("transient", 31, "Air snap", ("Attack", 50f), ("Sustain", -10f), ("Speed", 3f), ("Release", 100f), ("Focus", 2f), ("Split", 3000f));

        // AUX sidechain morphing patches — route another track into AUX to morph A ↔ AUX.
        Section("Fusion");
        void Fu(string name, int algorithm, params (string Name, float Value)[] shape) =>
            Fx("fusion", 29, name, [("Algorithm", algorithm / 14f), .. shape]);
        Fu("Init", 0, ("Morph", 0.5f), ("X-fade", 0f));
        Fu("Glass spectrum", 0, ("Morph", 0.6f), ("Detail", 0.72f));
        Fu("Whisper weave", 1, ("Morph", 0.65f), ("Formant on", 1f), ("Formant shift", 0.63f));
        Fu("Metal braid", 2, ("Morph", 0.7f), ("X-fade", 0.4f));
        Fu("Attack sparks", 3, ("Transient keep", 1f), ("Transient amount", 0.68f));
        Fu("Bowed bloom", 4, ("Gamma", 0.28f), ("Morph", 0.7f));
        Fu("Crisp imprint", 5, ("Crest", 0.77f), ("Transient keep", 1f), ("Transient mode", 1f));
        Fu("Harmonic ghost", 6, ("Bleed", 0.55f), ("Bleed release", 0.67f));
        Fu("Resonant bell", 7, ("Ring", 0.82f), ("Gamma", 0.42f));
        Fu("Clear shimmer", 8, ("Resolution", 1f), ("Detail", 0.88f));
        Fu("Low voice", 1, ("Formant on", 1f), ("Formant shift", 0.24f), ("Dry/wet", 0.82f));
        Fu("Glass and drums", 2, ("Transient keep", 1f), ("AUX level", 0.58f), ("Morph low cut", 0.28f));
        Fu("Talking bass", 9, ("Morph", 0.55f), ("Detail", 0.52f), ("Gamma", 0.22f), ("Formant on", 1f), ("Formant shift", 0.36f));
        Fu("Cyber fracture", 10, ("Morph", 0.52f), ("Detail", 0.68f), ("Gamma", 0.25f), ("Transient keep", 1f));
        Fu("Vocal creature", 11, ("Morph", 0.55f), ("Detail", 0.85f), ("Gamma", 0.40f), ("Formant on", 1f), ("Formant shift", 0.38f));
        Fu("Glass impact", 12, ("Morph", 0.5f), ("Detail", 0.45f), ("Gamma", 0.55f));
        Fu("Rhythm mosaic", 13, ("Morph", 0.52f), ("Detail", 0.32f), ("Gamma", 0.35f), ("Transient keep", 1f));
        Fu("Phase transplant", 14, ("Morph", 0.55f), ("Detail", 0.35f), ("Gamma", 0.42f));

        // ---- Nota Vocoder (kind 26) — channel vocoder. Written in units through Vo(): bands
        //      8..32, Low Hz 20..1000, High Hz 2000..20000, Q 1..10, Formant −12..+12 st, Attack
        //      ms 0.5..100, Release ms 5..1000, carrier (VSaw / VNoise / VTrack), Tilt dB ±12, Pitch
        //      (semitones above C0, 36 = C3), Unvoiced 0..1, Mix 0..1. The track the vocoder sits on is
        //      the voice; a VTrack preset takes its carrier from a track the project picks (until then
        //      the voice passes through), so presets never name one.
        Section("Voice");
        Vo("Init");
        Vo("Robot choir",    bands: 20, q: 6.0f, pitch: 36, release: 50, unvoiced: 0.40f);
        Vo("Talk box",       bands: 24, lowHz: 120, highHz: 6000, q: 7.0f, attack: 1.5f, release: 30, tilt: 6, unvoiced: 0.25f, carrier: VTrack);
        Vo("Whisper",        bands: 24, q: 4.0f, carrier: VNoise, release: 35, unvoiced: 0.70f);
        Vo("Lo-fi robot",    bands: 8, lowHz: 150, highHz: 4000, q: 3.0f, pitch: 31, release: 25, unvoiced: 0.10f);
        Section("Pads");
        Vo("Strings choir",  bands: 32, q: 8.0f, attack: 12, release: 300, tilt: 4, unvoiced: 0.15f, mix: 0.85f, carrier: VTrack);
        Vo("Deep giant",     bands: 20, formant: -7, q: 5.0f, pitch: 24, release: 60, unvoiced: 0.20f);
        Section("By Source");
        Ch("Vocal Double",       CClassic,  0.15f,  0.00f, 140, 0.35f, 180, hz: 0.40f, hpHz: 200);
        Ch("Bass Chorus",        CClassic,  0.45f,  0.00f, 110, 0.45f, 180, hz: 0.50f, hpHz: 250);
        Ch("Electric Piano",     CClassic,  0.45f,  0.05f, 130, 0.45f, 120, hz: 0.70f, warmth: 0.25f);
        Ch("Clean Guitar",       CClassic,  0.50f,  0.05f, 120, 0.50f, 180, hz: 1.00f, hpHz: 100);
        Ch("Synth Pad Wide",     CEnsemble, 0.60f,  0.10f, 170, 0.50f, 180, hz: 0.30f, hpHz: 120);
        Ch("Drum Bus Air",       CClassic,  0.15f,  0.00f, 130, 0.25f, 180, hz: 0.30f, hpHz: 400);

        // ---- Nota Auto Shift (kind 10) — pitch correction, all params normalized 0..1 (unnamed ones
        //      reset to their defaults). Key round(11v) (0 C, .182 D, .364 E, .455 F, .636 G, .818 A);
        //      Scale 0 Chromatic/.25 Major/.5 Minor/.75 Penta Maj/1 Penta Min; Custom Scale 1 = the
        //      Note C..B toggles are the scale; Speed 2*150^v ms (0 = 2, .1 = 3.3, .2 = 5.4, .3 = 9,
        //      .4 = 15, .5 = 25, .6 = 40, .7 = 67); Range 1 + 11v st (.182 = ±3, .364 = ±5, 1 = ±12);
        //      Shift (v−.5)·24 st (.208 = −7, .333 = −4, .667 = +4, .792 = +7, 0/1 = ∓12); Fine (v−.5)·200 ¢;
        //      Formant 1 = formants preserved (0 = they move with the pitch); Formant Shift (v−.5)·200 %
        //      (±100 % = one octave); Det Low / High MIDI 24 + 72v (.167 C2, .222 E2, .292 A2, .333 C3,
        //      .389 E3, .458 A3, .556 E4, .625 A4, .722 E5, .833 C6, .889 E6, 1 C7); Key Source 0 Auto /
        //      .5 Manual / 1 MIDI (route the MIDI track as the sidechain source); MIDI Mode 0 Note / 1 Scale;
        //      MIDI Glide 5*160^v ms (.273 = 20, .49 = 60, .626 = 120); MIDI Bend Range 6v st.
        Fx("autoshift", 10, "Init",               ("Key", 0f));
        Section("Vocal Tuning");
        Fx("autoshift", 10, "Hard Tune",          ("Scale", 0.25f), ("Amount", 1f), ("Speed", 0f), ("Formant", 1f));
        Fx("autoshift", 10, "Robot Voice",        ("Scale", 0f), ("Amount", 1f), ("Speed", 0f), ("Range", 1f), ("Formant", 1f));
        Fx("autoshift", 10, "Natural Vocal",      ("Scale", 0.25f), ("Amount", 0.7f), ("Speed", 0.5f), ("Human", 0.5f), ("Formant", 1f));
        Fx("autoshift", 10, "Transparent Touch",  ("Scale", 0.25f), ("Amount", 0.5f), ("Speed", 0.7f), ("Human", 0.8f), ("Range", 0.182f), ("Formant", 1f));
        Fx("autoshift", 10, "Pop Lead",           ("Scale", 0.25f), ("Amount", 0.9f), ("Speed", 0.3f), ("Human", 0.25f), ("Formant", 1f), ("Skip Sibilants", 1f));
        Fx("autoshift", 10, "R&B Runs",           ("Key", 0.818f), ("Scale", 0.5f), ("Amount", 0.85f), ("Speed", 0.2f), ("Human", 0.35f), ("Range", 0.182f), ("Formant", 1f));
        Fx("autoshift", 10, "Ballad",             ("Scale", 0.25f), ("Amount", 0.7f), ("Speed", 0.6f), ("Human", 0.7f), ("Formant", 1f));
        Fx("autoshift", 10, "Rap Hook",           ("Key", 0.818f), ("Scale", 0.5f), ("Amount", 1f), ("Speed", 0.1f), ("Human", 0.1f), ("Formant", 1f), ("Skip Sibilants", 1f));
        Fx("autoshift", 10, "Choir Tighten",      ("Scale", 0.25f), ("Amount", 0.6f), ("Speed", 0.55f), ("Human", 0.6f), ("Formant", 1f), ("Det Low", 0.333f));
        Fx("autoshift", 10, "Auto Key",           ("Key Source", 0f), ("Scale", 0.25f), ("Amount", 0.9f), ("Speed", 0.25f), ("Human", 0.3f), ("Formant", 1f));
        Section("Scales");
        Fx("autoshift", 10, "Chromatic Fix",      ("Scale", 0f), ("Amount", 0.8f), ("Speed", 0.25f));
        Fx("autoshift", 10, "Minor Key",          ("Key", 0.818f), ("Scale", 0.5f), ("Amount", 0.9f), ("Speed", 0.2f));
        Fx("autoshift", 10, "Pentatonic Pop",     ("Key", 0.583f), ("Scale", 0.75f), ("Amount", 1f), ("Speed", 0.1f));
        Fx("autoshift", 10, "Blues in A",         ("Key", 0.818f), ("Custom Scale", 1f), ("Note C", 1f), ("Note C#", 0f), ("Note D", 1f), ("Note D#", 1f),
            ("Note E", 1f), ("Note F", 0f), ("Note F#", 0f), ("Note G", 1f), ("Note G#", 0f), ("Note A", 1f), ("Note A#", 0f), ("Note B", 0f),
            ("Amount", 0.85f), ("Speed", 0.3f), ("Human", 0.4f), ("Formant", 1f));
        Fx("autoshift", 10, "Dorian Groove",      ("Key", 0.182f), ("Custom Scale", 1f), ("Note C", 1f), ("Note C#", 0f), ("Note D", 1f), ("Note D#", 0f),
            ("Note E", 1f), ("Note F", 1f), ("Note F#", 0f), ("Note G", 1f), ("Note G#", 0f), ("Note A", 1f), ("Note A#", 0f), ("Note B", 1f),
            ("Amount", 0.9f), ("Speed", 0.2f), ("Formant", 1f));
        Section("Voice Types");
        Fx("autoshift", 10, "Soprano",            ("Scale", 0.25f), ("Amount", 0.8f), ("Speed", 0.35f), ("Human", 0.4f), ("Formant", 1f), ("Det Low", 0.458f), ("Det High", 0.889f));
        Fx("autoshift", 10, "Alto",               ("Scale", 0.25f), ("Amount", 0.8f), ("Speed", 0.35f), ("Human", 0.4f), ("Formant", 1f), ("Det Low", 0.389f), ("Det High", 0.833f));
        Fx("autoshift", 10, "Tenor",              ("Scale", 0.25f), ("Amount", 0.8f), ("Speed", 0.35f), ("Human", 0.4f), ("Formant", 1f), ("Det Low", 0.292f), ("Det High", 0.722f));
        Fx("autoshift", 10, "Bass Voice",         ("Scale", 0.25f), ("Amount", 0.8f), ("Speed", 0.4f), ("Human", 0.4f), ("Formant", 1f), ("Det Low", 0.167f), ("Det High", 0.556f));
        Fx("autoshift", 10, "Lead Instrument",    ("Scale", 0f), ("Amount", 0.8f), ("Speed", 0.3f), ("Formant", 1f), ("Det Low", 0.056f), ("Det High", 1f), ("Det Sens", 0.6f));
        Section("Creative");
        Fx("autoshift", 10, "Octave Up",          ("Scale", 0.25f), ("Amount", 0.6f), ("Speed", 0.3f), ("Shift", 1f), ("Mix", 0.5f));
        Fx("autoshift", 10, "Octave Down",        ("Amount", 0f), ("Shift", 0f), ("Formant", 1f));
        Fx("autoshift", 10, "Chipmunk",           ("Amount", 0f), ("Shift", 0.792f));
        Fx("autoshift", 10, "Monster",            ("Amount", 0f), ("Shift", 0.208f), ("Formant Shift", 0.3f));
        Fx("autoshift", 10, "Gender Up",          ("Amount", 0f), ("Shift", 0.667f), ("Formant", 1f), ("Formant Shift", 0.64f));
        Fx("autoshift", 10, "Gender Down",        ("Amount", 0f), ("Shift", 0.333f), ("Formant", 1f), ("Formant Shift", 0.36f));
        Fx("autoshift", 10, "Formant Up",         ("Amount", 0f), ("Formant", 1f), ("Formant Shift", 0.7f));
        Fx("autoshift", 10, "Detune Double",      ("Amount", 0f), ("Fine", 0.45f), ("Formant", 1f), ("Mix", 0.5f));
        Fx("autoshift", 10, "Fifth Harmony",      ("Scale", 0.25f), ("Amount", 0.8f), ("Speed", 0.3f), ("Shift", 0.792f), ("Formant", 1f), ("Mix", 0.5f));
        Section("MIDI Target");
        // MIDI target — pick the guide track in the MIDI tab (FROM)
        Fx("autoshift", 10, "Harmony Lock",       ("Key Source", 1f), ("MIDI Mode", 0f), ("MIDI Latch", 1f), ("Amount", 0.85f), ("Speed", 0.2f), ("MIDI Glide", 0.49f),
            ("MIDI Bend", 1f), ("MIDI Bend Range", 0.333f), ("Formant", 1f), ("Formant Shift", 0.62f));
        Fx("autoshift", 10, "MIDI Hard Tune",     ("Key Source", 1f), ("Amount", 1f), ("Speed", 0f), ("MIDI Bend", 0f), ("Formant", 1f));
        Fx("autoshift", 10, "MIDI Scale Follow",  ("Key Source", 1f), ("MIDI Mode", 1f), ("MIDI Latch", 1f), ("Amount", 0.9f), ("Speed", 0.25f), ("Human", 0.3f), ("Formant", 1f));
        Fx("autoshift", 10, "MIDI Melody Replace",("Key Source", 1f), ("MIDI Oct Lock", 1f), ("Range", 1f), ("Amount", 1f), ("Speed", 0.1f), ("MIDI Glide", 0.273f), ("Formant", 1f));

        // ---- Nota Beat Repeat (kind 11) — tempo-synced repeater, all params normalized 0..1 (unnamed
        //      ones reset to their defaults). Interval 0 1/8 · .2 1/4 · .4 1/2 · .6 1 bar · .8 2 bars ·
        //      1 4 bars; Grid 0 1/4 · .2 1/8 · .4 1/16 · .6 1/32 (Triplet 1 = triplets); Offset / Gate
        //      n/16 = n × .0625; Variation n steps = n/6 (.167 = 1, .333 = 2, .5 = 3); Pitch .5 + st/24
        //      (0 = −12, .208 = −7, .292 = −5, .375 = −3, .792 = +7, 1 = +12); Pitch Decay st/6 per repeat
        //      (.083 = 0.5, .167 = 1, .333 = 2); Volume .5 + dB/24 (.333 = −4, .375 = −3, .417 = −2,
        //      .583 = +2); Decay = the per-repeat fade (0..55 %); Filter Freq 50·360^v Hz (.353 = 400,
        //      .422 = 600, .5 = 949, .55 = 1.3 k, .6 = 1.7 k, .664 = 2.5 k, .813 = 6 k); Filter Width
        //      .5 + 3v oct (.1 = 0.8, .167 = 1, .333 = 1.5, .5 = 2); Filter Type 0 LP / .5 BP / 1 HP;
        //      Mode 0 Mix / .5 Insert / 1 Gate; Latch 1 = the Repeat button latches.
        Fx("beatrepeat", 11, "Init",                ("Interval", 0.6f));
        Section("Stutters");
        Fx("beatrepeat", 11, "Classic Stutter",     ("Interval", 0.6f), ("Grid", 0.4f), ("Gate", 0.5f), ("Chance", 1f), ("Mode", 0.5f));
        Fx("beatrepeat", 11, "Half-Bar Roll",       ("Interval", 0.4f), ("Grid", 0.2f), ("Gate", 1f), ("Chance", 1f), ("Decay", 0.4f), ("Mode", 0f));
        Fx("beatrepeat", 11, "Snare Stutter",       ("Interval", 0.2f), ("Offset", 0.25f), ("Grid", 0.4f), ("Gate", 0.25f), ("Chance", 0.6f), ("Variation", 0.333f),
            ("Pitch", 0.375f), ("Pitch Decay", 0.2f), ("Decay", 0.14f), ("Volume", 0.417f), ("Mode", 0.5f), ("Latch", 1f));
        Fx("beatrepeat", 11, "End-of-Bar Fill",     ("Interval", 0.6f), ("Offset", 0.75f), ("Grid", 0.6f), ("Gate", 0.25f), ("Chance", 1f), ("Decay", 0.2f), ("Mode", 0.5f));
        Fx("beatrepeat", 11, "Build-Up Roll",       ("Interval", 0.8f), ("Offset", 0.5f), ("Grid", 0.4f), ("Gate", 0.5f), ("Mode", 0.5f),
            ("Filter On", 1f), ("Filter Type", 1f), ("Filter Freq", 0.422f), ("Filter Width", 0.333f), ("Filter Narrow", 1f));
        Fx("beatrepeat", 11, "Stutter Mix",         ("Interval", 0.6f), ("Grid", 0.2f), ("Gate", 0.375f), ("Decay", 0.45f), ("Volume", 0.375f), ("Mode", 0f), ("Mix", 0.8f));
        Section("Glitch");
        Fx("beatrepeat", 11, "Glitch Gate",         ("Interval", 0.4f), ("Grid", 0.6f), ("Gate", 0.7f), ("Chance", 0.6f), ("Variation", 0.333f), ("Mode", 1f));
        Fx("beatrepeat", 11, "Triplet Tumble",      ("Interval", 0.6f), ("Grid", 0.2f), ("Triplet", 1f), ("Gate", 0.6f), ("Chance", 0.8f), ("Variation", 0.333f), ("Decay", 0.3f), ("Mode", 0.5f));
        Fx("beatrepeat", 11, "Random Glitch",       ("Interval", 0.2f), ("Grid", 0.4f), ("Gate", 0.5f), ("Chance", 0.35f), ("Variation", 0.5f), ("Mode", 0.5f));
        Fx("beatrepeat", 11, "Micro Buzz",          ("Interval", 0.4f), ("Grid", 0.6f), ("Variation", 0.167f), ("Gate", 0.5f), ("Chance", 0.7f), ("Decay", 0.1f), ("Mode", 0.5f));
        Fx("beatrepeat", 11, "Buffer Shuffle",      ("Interval", 0.2f), ("Grid", 0.4f), ("Variation", 0.667f), ("Chance", 0.8f), ("Gate", 1f), ("Decay", 0.1f), ("Mode", 0.5f));
        Fx("beatrepeat", 11, "Sparse Surprise",     ("Interval", 1f), ("Offset", 0.75f), ("Grid", 0.2f), ("Gate", 0.25f), ("Chance", 0.5f), ("Variation", 0.333f), ("Pitch Decay", 0.167f), ("Mode", 0.5f));
        Section("Pitch");
        Fx("beatrepeat", 11, "Pitch Drop",          ("Interval", 0.6f), ("Grid", 0.4f), ("Gate", 0.6f), ("Chance", 1f), ("Pitch Decay", 0.6f), ("Mode", 0.5f));
        Fx("beatrepeat", 11, "Tape Drop",           ("Interval", 0.6f), ("Grid", 0.2f), ("Gate", 0.5f), ("Pitch", 0.292f), ("Pitch Decay", 0.7f), ("Mode", 0f),
            ("Filter On", 1f), ("Filter Type", 0.5f), ("Filter Freq", 0.5f), ("Filter Width", 0.5f), ("Filter Narrow", 1f));
        Fx("beatrepeat", 11, "Octave Up Flutter",   ("Interval", 0.4f), ("Grid", 0.6f), ("Gate", 0.375f), ("Pitch", 1f), ("Decay", 0.3f), ("Mode", 0.5f));
        Fx("beatrepeat", 11, "Fifth Echo",          ("Interval", 0.6f), ("Offset", 0.5f), ("Grid", 0.2f), ("Gate", 0.5f), ("Pitch", 0.792f), ("Decay", 0.35f), ("Volume", 0.375f), ("Mode", 0f));
        Fx("beatrepeat", 11, "Dive Bomb",           ("Interval", 0.6f), ("Offset", 0.5f), ("Grid", 0.6f), ("Gate", 0.5f), ("Pitch Decay", 1f), ("Mode", 0.5f));
        Fx("beatrepeat", 11, "Chipmunk Roll",       ("Interval", 0.8f), ("Offset", 0.5f), ("Grid", 0.4f), ("Gate", 0.75f), ("Pitch", 1f), ("Pitch Decay", 0.167f), ("Mode", 0.5f));
        Section("Filter");
        Fx("beatrepeat", 11, "Filtered Chops",      ("Interval", 0.6f), ("Grid", 0.4f), ("Gate", 0.5f), ("Chance", 1f), ("Filter On", 1f), ("Filter Freq", 0.4f), ("Filter Width", 0.1f), ("Mode", 0.5f));
        Fx("beatrepeat", 11, "Telephone Repeats",   ("Interval", 0.6f), ("Grid", 0.2f), ("Gate", 0.5f), ("Decay", 0.3f), ("Mode", 0f),
            ("Filter On", 1f), ("Filter Type", 0.5f), ("Filter Freq", 0.55f), ("Filter Width", 0.333f));
        Fx("beatrepeat", 11, "Low-Pass Fade",       ("Interval", 0.6f), ("Grid", 0.2f), ("Gate", 0.75f), ("Pitch Decay", 0.083f), ("Decay", 0.4f), ("Mode", 0f),
            ("Filter On", 1f), ("Filter Type", 0f), ("Filter Freq", 0.6f), ("Filter Width", 0.5f), ("Filter Narrow", 1f));
        Fx("beatrepeat", 11, "High-Pass Riser",     ("Interval", 0.8f), ("Offset", 0.5f), ("Grid", 0.4f), ("Gate", 1f), ("Mode", 0.5f),
            ("Filter On", 1f), ("Filter Type", 1f), ("Filter Freq", 0.5f), ("Filter Width", 0.333f), ("Filter Narrow", 1f));
        Fx("beatrepeat", 11, "Radio Stutter",       ("Interval", 0.4f), ("Grid", 0.6f), ("Gate", 0.25f), ("Chance", 0.7f), ("Variation", 0.167f), ("Volume", 0.583f), ("Mode", 0.5f),
            ("Filter On", 1f), ("Filter Type", 0.5f), ("Filter Freq", 0.6f), ("Filter Width", 0.1f));
        Section("Drums & Vocals");
        Fx("beatrepeat", 11, "Hat Roll",            ("Interval", 0.2f), ("Offset", 0.5f), ("Grid", 0.6f), ("Gate", 0.5f), ("Chance", 0.5f), ("Volume", 0.375f), ("Mode", 0f),
            ("Filter On", 1f), ("Filter Type", 1f), ("Filter Freq", 0.813f), ("Filter Width", 0.5f));
        Fx("beatrepeat", 11, "Kick Stutter",        ("Interval", 0.6f), ("Grid", 0.2f), ("Gate", 0.125f), ("Mode", 0.5f),
            ("Filter On", 1f), ("Filter Type", 0f), ("Filter Freq", 0.422f), ("Filter Width", 0.5f));
        Fx("beatrepeat", 11, "Vocal Chop",          ("Interval", 0.4f), ("Offset", 0.5f), ("Grid", 0.2f), ("Gate", 0.5f), ("Chance", 0.5f), ("Variation", 0.167f), ("Decay", 0.25f), ("Mode", 0.5f));
        Fx("beatrepeat", 11, "Vocal Echo Tail",     ("Interval", 0.6f), ("Offset", 0.875f), ("Grid", 0.2f), ("Gate", 0.125f), ("Decay", 0.55f), ("Volume", 0.333f), ("Mode", 0f), ("Mix", 0.7f),
            ("Filter On", 1f), ("Filter Type", 0.5f), ("Filter Freq", 0.6f), ("Filter Width", 0.5f));
        Section("Performance");
        // Performance — play the Repeat button (or automate Repeat)
        Fx("beatrepeat", 11, "Hold to Stutter",     ("Chance", 0f), ("Grid", 0.4f), ("Mode", 0.5f));
        Fx("beatrepeat", 11, "Latch Freeze",        ("Chance", 0f), ("Grid", 0.2f), ("Mode", 0.5f), ("Latch", 1f));
        Fx("beatrepeat", 11, "Gate Only Bursts",    ("Interval", 0.6f), ("Offset", 0.5f), ("Grid", 0.4f), ("Gate", 0.5f), ("Mode", 1f));

        // ---- Nota Crush (kind 12) — all params normalized 0..1 (unnamed ones reset to their defaults:
        //      13.7 bit, ~1.9 kHz, Digital, dither 15 %, filter ~10 kHz, wet 100 %, drive 0 dB). Bits
        //      1 + v·23 (0.13 = 4 bit, 0.30 = 8 bit, 0.48 = 12 bit); Rate exp 500 Hz … 0.48·sr (0.185 =
        //      1 kHz, 0.37 = 2 k, 0.555 = 4 k, 0.74 = 8 k, 0.825 = 11 k); Mode 0 Digital / .5 Analog /
        //      1 Fold; Post Filter exp 200 Hz … 20 k (0.5 = 2 k, 0.65 = 4 k, 0.8 = 8 k); Drive −12 … +24 dB
        //      (0.333 = 0 dB, 0.5 = +6, 0.667 = +12); Output ±12 dB (0.5 = 0). Anti-Alias, Auto Gain,
        //      DC Filter 1 = on.
        Fx("crush", 12, "Init");
        Section("Lo-Fi");
        Fx("crush", 12, "Broken Radio",    ("Bits", 0.35f), ("Rate", 0.30f), ("Mode", 0f),   ("Dither", 0.15f), ("Jitter", 0.10f), ("Noise Floor", 0.05f), ("Post Filter", 0.70f), ("Dry/Wet", 0.78f), ("Output", 0.5f));
        Fx("crush", 12, "Lo-Fi Warmth",    ("Bits", 0.45f), ("Rate", 0.40f), ("Mode", 0.5f), ("Dither", 0.30f), ("Jitter", 0.15f), ("Noise Floor", 0.10f), ("Post Filter", 0.60f), ("Dry/Wet", 0.65f), ("Auto Gain", 1f));
        Fx("crush", 12, "Lo-Fi Tape",      ("Bits", 0.30f), ("Rate", 0.66f), ("Mode", 0.5f), ("Dither", 0.30f), ("Jitter", 0.22f), ("Noise Floor", 0.12f), ("Post Filter", 0.68f), ("Dry/Wet", 0.70f), ("Anti-Alias", 1f), ("Drive", 0.5f), ("Output", 0.375f));
        Fx("crush", 12, "Dusty Sampler",   ("Bits", 0.48f), ("Rate", 0.74f), ("Mode", 0.5f), ("Dither", 0.20f), ("Noise Floor", 0.08f), ("Post Filter", 0.78f), ("Dry/Wet", 1f),   ("Anti-Alias", 1f), ("Drive", 0.42f));
        Fx("crush", 12, "SP-1200 Grit",    ("Bits", 0.48f), ("Rate", 0.87f), ("Mode", 0f),   ("Dither", 0f),    ("Post Filter", 0.92f), ("Dry/Wet", 1f),   ("Drive", 0.40f));
        Fx("crush", 12, "MPC Crunch",      ("Bits", 0.65f), ("Rate", 0.92f), ("Mode", 0.5f), ("Dither", 0.10f), ("Post Filter", 0.95f), ("Dry/Wet", 1f),   ("Anti-Alias", 1f), ("Drive", 0.45f));
        Fx("crush", 12, "Telephone Line",  ("Bits", 0.15f), ("Rate", 0.10f), ("Mode", 0f),   ("Dither", 0f),    ("Noise Floor", 0.20f), ("Post Filter", 0.40f), ("Dry/Wet", 1f),   ("Output", 0.5f));
        Fx("crush", 12, "AM Transmitter",  ("Bits", 0.26f), ("Rate", 0.48f), ("Mode", 0.5f), ("Dither", 0.25f), ("Jitter", 0.30f), ("Noise Floor", 0.30f), ("Post Filter", 0.55f), ("Dry/Wet", 1f),   ("Anti-Alias", 1f), ("DC Filter", 1f));
        Fx("crush", 12, "Walkie-Talkie",   ("Bits", 0.17f), ("Rate", 0.28f), ("Mode", 0.5f), ("Dither", 0.40f), ("Jitter", 0.15f), ("Noise Floor", 0.35f), ("Post Filter", 0.52f), ("Dry/Wet", 1f),   ("Drive", 0.6f), ("Auto Gain", 1f));
        Section("Retro Machines");
        Fx("crush", 12, "8-Bit Arcade",    ("Bits", 0.30f), ("Rate", 0.25f), ("Mode", 0f),   ("Dither", 0.05f), ("Jitter", 0f),    ("Noise Floor", 0f),    ("Post Filter", 0.85f), ("Dry/Wet", 1f),   ("Output", 0.5f));
        Fx("crush", 12, "4-Bit Handheld",  ("Bits", 0.13f), ("Rate", 0.56f), ("Mode", 0f),   ("Dither", 0f),    ("Post Filter", 0.80f), ("Dry/Wet", 1f),   ("Drive", 0.40f), ("Auto Gain", 1f));
        Fx("crush", 12, "NES Pulse",       ("Bits", 0.13f), ("Rate", 0.78f), ("Mode", 0f),   ("Dither", 0f),    ("Post Filter", 0.95f), ("Dry/Wet", 1f),   ("DC Filter", 1f));
        Fx("crush", 12, "16-Bit Console",  ("Bits", 0.65f), ("Rate", 0.70f), ("Mode", 0f),   ("Dither", 0.05f), ("Post Filter", 0.76f), ("Dry/Wet", 1f),   ("Anti-Alias", 1f));
        Fx("crush", 12, "Game Boy Wave",   ("Bits", 0.13f), ("Rate", 0.66f), ("Mode", 0f),   ("Dither", 0f),    ("Post Filter", 0.72f), ("Dry/Wet", 1f),   ("DC Filter", 1f), ("Output", 0.42f));
        Fx("crush", 12, "Speak & Spell",   ("Bits", 0.22f), ("Rate", 0.52f), ("Mode", 0.5f), ("Dither", 0.10f), ("Jitter", 0.05f), ("Post Filter", 0.62f), ("Dry/Wet", 1f),   ("Drive", 0.45f));
        Section("Subtle Texture");
        Fx("crush", 12, "Subtle Air",      ("Bits", 0.60f), ("Rate", 0.95f), ("Mode", 0.5f), ("Dither", 0.20f), ("Post Filter", 1f),   ("Dry/Wet", 0.35f));
        Fx("crush", 12, "Parallel Grit",   ("Bits", 0.26f), ("Rate", 0.60f), ("Mode", 0f),   ("Dither", 0.10f), ("Post Filter", 0.75f), ("Dry/Wet", 0.30f), ("Drive", 0.5f), ("Auto Gain", 1f));
        Fx("crush", 12, "Vinyl Dust",      ("Bits", 0.55f), ("Rate", 0.85f), ("Mode", 0.5f), ("Dither", 0.45f), ("Jitter", 0.08f), ("Noise Floor", 0.18f), ("Post Filter", 0.74f), ("Dry/Wet", 0.55f));
        Fx("crush", 12, "Warm 12-Bit",     ("Bits", 0.48f), ("Rate", 0.82f), ("Mode", 0.5f), ("Dither", 0.25f), ("Post Filter", 0.80f), ("Dry/Wet", 1f),   ("Anti-Alias", 1f), ("Auto Gain", 1f));
        Fx("crush", 12, "Hi-Hat Sizzle",   ("Bits", 0.35f), ("Rate", 0.68f), ("Mode", 0f),   ("Dither", 0f),    ("Post Filter", 1f),   ("Dry/Wet", 0.45f));
        Fx("crush", 12, "Drum Bus Dirt",   ("Bits", 0.40f), ("Rate", 0.80f), ("Mode", 0.5f), ("Dither", 0.10f), ("Post Filter", 0.85f), ("Dry/Wet", 0.50f), ("Drive", 0.55f), ("Auto Gain", 1f), ("DC Filter", 1f));
        Section("Destroy");
        Fx("crush", 12, "Digital Grit",    ("Bits", 0.20f), ("Rate", 0.15f), ("Mode", 0f),   ("Dither", 0f),    ("Jitter", 0.25f), ("Noise Floor", 0.15f), ("Post Filter", 0.50f), ("Dry/Wet", 0.85f), ("Output", 0.5f));
        Fx("crush", 12, "1-Bit Buzz",      ("Bits", 0f),    ("Rate", 0.55f), ("Mode", 0f),   ("Dither", 0f),    ("Post Filter", 0.62f), ("Dry/Wet", 1f),   ("Auto Gain", 1f), ("DC Filter", 1f));
        Fx("crush", 12, "Aliasing Storm",  ("Bits", 0.35f), ("Rate", 0.12f), ("Mode", 0f),   ("Dither", 0f),    ("Jitter", 0.10f), ("Post Filter", 1f),   ("Dry/Wet", 1f),   ("Auto Gain", 1f));
        Fx("crush", 12, "Broken Clock",    ("Bits", 0.40f), ("Rate", 0.45f), ("Mode", 0f),   ("Dither", 0.05f), ("Jitter", 1f),    ("Post Filter", 0.80f), ("Dry/Wet", 1f));
        Fx("crush", 12, "Bitrot",          ("Bits", 0.09f), ("Rate", 0.35f), ("Mode", 0.5f), ("Dither", 0.60f), ("Jitter", 0.40f), ("Noise Floor", 0.45f), ("Post Filter", 0.58f), ("Dry/Wet", 1f), ("Drive", 0.6f), ("Auto Gain", 1f), ("DC Filter", 1f));
        Fx("crush", 12, "Sub Destroyer",   ("Bits", 0.10f), ("Rate", 0.20f), ("Mode", 0.5f), ("Dither", 0f),    ("Post Filter", 0.35f), ("Dry/Wet", 0.60f), ("Drive", 0.75f), ("Auto Gain", 1f), ("DC Filter", 1f));
        Section("Fold");
        Fx("crush", 12, "Folded Crunch",   ("Bits", 0.40f), ("Rate", 0.50f), ("Mode", 1f),   ("Dither", 0.10f), ("Jitter", 0.05f), ("Noise Floor", 0.05f), ("Post Filter", 0.75f), ("Dry/Wet", 0.70f), ("Output", 0.5f));
        Fx("crush", 12, "Broken Toy",      ("Bits", 0.13f), ("Rate", 0.82f), ("Mode", 1f),   ("Dither", 0f),    ("Post Filter", 0.80f), ("Dry/Wet", 1f),   ("Drive", 0.667f), ("Output", 0.29f), ("Auto Gain", 1f));
        Fx("crush", 12, "Gentle Fold",     ("Bits", 0.70f), ("Rate", 1f),    ("Mode", 1f),   ("Dither", 0.05f), ("Post Filter", 0.85f), ("Dry/Wet", 0.50f), ("Drive", 0.25f), ("Auto Gain", 1f), ("DC Filter", 1f));
        Fx("crush", 12, "West Coast Fold", ("Bits", 0.80f), ("Rate", 1f),    ("Mode", 1f),   ("Dither", 0f),    ("Post Filter", 0.90f), ("Dry/Wet", 1f),   ("Drive", 0.58f), ("Anti-Alias", 1f), ("Auto Gain", 1f), ("DC Filter", 1f));
        Fx("crush", 12, "Metal Fold",      ("Bits", 0.22f), ("Rate", 0.62f), ("Mode", 1f),   ("Dither", 0.05f), ("Jitter", 0.10f), ("Post Filter", 0.70f), ("Dry/Wet", 1f),   ("Drive", 0.83f), ("Auto Gain", 1f), ("DC Filter", 1f));

        // ---- Nota Dynamic EQ-8 (kind 13) — raw units, param names "<band> <field>" (unnamed
        //      params reset to the defaults: 1 low cut 30 Hz, 2 bell 120, 3 bell 800, 4 bell 3 k,
        //      7 high shelf 10 k, 8 high cut 20 k on and flat; 5 / 6 off; dynamics −24 dB, −6 dB,
        //      10 / 120 ms). "n Type" 0 HP / 1 LS / 2 Bell / 3 Notch / 4 HS / 5 LP. "n Mode" 0 Static /
        //      1 Duck (acts above Thr) / 2 Lift (acts below Thr); "n Rng" signed dB (Duck normally
        //      cuts, Lift boosts — the other sign is upward / downward expansion). "n Key" 1 = the
        //      band listens to the key track (route one with the sidechain source).
        Fx("dyneq", 13, "Init");
        Section("Vocals");
        Fx("dyneq", 13, "De-Ess",             ("6 On", 1f), ("6 Type", 2f), ("6 Freq", 7000f), ("6 Q", 3.5f), ("6 Mode", 1f), ("6 Thr", -28f), ("6 Rng", -8f), ("6 Atk", 1f),  ("6 Rel", 60f));
        Fx("dyneq", 13, "De-Ess Soft",        ("6 On", 1f), ("6 Type", 4f), ("6 Freq", 6500f), ("6 Mode", 1f), ("6 Thr", -30f), ("6 Rng", -5f), ("6 Atk", 2f), ("6 Rel", 80f));
        Fx("dyneq", 13, "De-Harsh Vox",       ("4 Freq", 3000f), ("4 Q", 2.4f), ("4 Mode", 1f), ("4 Thr", -24f), ("4 Rng", -6f), ("4 Atk", 5f), ("4 Rel", 120f));
        Fx("dyneq", 13, "Vocal Tame",         ("1 Freq", 90f), ("2 Type", 1f), ("2 Freq", 180f), ("2 Gain", -1.5f), ("2 Q", 0.71f),
                                              ("3 Freq", 380f), ("3 Gain", -1f), ("3 Q", 1.4f), ("3 Mode", 1f), ("3 Thr", -28f), ("3 Rng", -4f), ("3 Atk", 20f), ("3 Rel", 180f),
                                              ("4 Freq", 2600f), ("4 Gain", 2f), ("4 Q", 0.9f),
                                              ("5 On", 1f), ("5 Freq", 6800f), ("5 Q", 3f), ("5 Mode", 1f), ("5 Thr", -34f), ("5 Rng", -9f), ("5 Atk", 1f), ("5 Rel", 60f),
                                              ("7 Freq", 12000f), ("7 Gain", 2.5f), ("8 On", 0f));
        Fx("dyneq", 13, "Vocal Presence",     ("4 Freq", 3500f), ("4 Q", 1.2f), ("4 Mode", 2f), ("4 Thr", -30f), ("4 Rng", 4f), ("4 Atk", 12f), ("4 Rel", 180f), ("7 Type", 4f), ("7 Freq", 11000f), ("7 Gain", 2f));
        Fx("dyneq", 13, "Proximity Control",  ("1 Freq", 70f), ("2 Type", 1f), ("2 Freq", 200f), ("2 Q", 0.71f), ("2 Mode", 1f), ("2 Thr", -22f), ("2 Rng", -5f), ("2 Atk", 10f), ("2 Rel", 150f));
        Fx("dyneq", 13, "Air Lift Vocal",     ("1 Freq", 80f), ("7 Freq", 11000f), ("7 Gain", 1f), ("7 Mode", 2f), ("7 Thr", -36f), ("7 Rng", 4f), ("7 Atk", 15f), ("7 Rel", 200f));
        Fx("dyneq", 13, "Podcast Voice",      ("1 Freq", 80f), ("2 Freq", 250f), ("2 Q", 1.2f), ("2 Mode", 1f), ("2 Thr", -26f), ("2 Rng", -4f), ("2 Atk", 15f), ("2 Rel", 160f),
                                              ("4 Freq", 3500f), ("4 Gain", 1.5f), ("4 Q", 1f),
                                              ("6 On", 1f), ("6 Freq", 7500f), ("6 Q", 3f), ("6 Mode", 1f), ("6 Thr", -30f), ("6 Rng", -6f), ("6 Atk", 1f), ("6 Rel", 50f));
        Section("Mix & Bus");
        Fx("dyneq", 13, "Mix Bus Air",        ("2 Type", 1f), ("2 Freq", 90f), ("2 Gain", 1f), ("2 Q", 0.71f), ("2 Mode", 1f), ("2 Thr", -20f), ("2 Rng", -3f), ("2 Atk", 5f), ("2 Rel", 90f), ("2 Key", 1f),
                                              ("3 Freq", 778f), ("3 Gain", 1.5f), ("3 Q", 1f), ("3 Mode", 1f), ("3 Thr", -30f), ("3 Rng", -6f), ("3 Atk", 8f), ("3 Rel", 140f),
                                              ("4 Q", 1f), ("7 Freq", 8300f), ("7 Gain", -2f), ("7 Mode", 2f), ("7 Thr", -24f), ("7 Rng", 6f), ("7 Atk", 10f), ("7 Rel", 120f));
        Fx("dyneq", 13, "Mud Control",        ("3 Freq", 300f), ("3 Q", 1.2f), ("3 Mode", 1f), ("3 Thr", -26f), ("3 Rng", -5f), ("3 Atk", 15f), ("3 Rel", 160f));
        Fx("dyneq", 13, "Harshness Guard",    ("4 Freq", 3200f), ("4 Q", 2f), ("4 Mode", 1f), ("4 Thr", -24f), ("4 Rng", -4f), ("4 Atk", 3f), ("4 Rel", 100f),
                                              ("6 On", 1f), ("6 Freq", 5500f), ("6 Q", 2.5f), ("6 Mode", 1f), ("6 Thr", -26f), ("6 Rng", -4f), ("6 Atk", 2f), ("6 Rel", 80f));
        Fx("dyneq", 13, "Cleanup",            ("1 Freq", 80f), ("1 Q", 0.9f), ("2 Freq", 250f), ("2 Gain", -3f), ("2 Q", 2f), ("3 Freq", 1200f), ("3 Gain", -1.5f), ("3 Q", 1f),
                                              ("4 Freq", 4000f), ("4 Gain", 2.5f), ("4 Q", 1.2f), ("5 On", 1f), ("5 Type", 3f), ("5 Freq", 3150f), ("5 Q", 8f),
                                              ("6 On", 1f), ("6 Type", 4f), ("6 Freq", 10000f), ("6 Gain", 3f), ("6 Q", 0.71f), ("7 On", 0f), ("8 On", 0f));
        Section("Mastering");
        Fx("dyneq", 13, "Warm Master",        ("2 Type", 1f), ("2 Freq", 110f), ("2 Gain", 1.8f), ("7 Freq", 10000f), ("7 Mode", 1f), ("7 Thr", -18f), ("7 Rng", -3f), ("7 Atk", 20f), ("7 Rel", 250f));
        Fx("dyneq", 13, "Master Glue EQ",     ("2 Type", 1f), ("2 Freq", 60f), ("2 Mode", 1f), ("2 Thr", -18f), ("2 Rng", -2f), ("2 Atk", 30f), ("2 Rel", 300f),
                                              ("3 Freq", 250f), ("3 Q", 0.8f), ("3 Mode", 1f), ("3 Thr", -24f), ("3 Rng", -2f), ("3 Atk", 20f), ("3 Rel", 250f),
                                              ("4 Freq", 2500f), ("4 Q", 1f), ("4 Mode", 1f), ("4 Thr", -22f), ("4 Rng", -2f), ("4 Atk", 10f), ("4 Rel", 200f),
                                              ("7 Freq", 12000f), ("7 Gain", 1f));
        Fx("dyneq", 13, "Loudness Contour",   ("2 Type", 1f), ("2 Freq", 100f), ("2 Mode", 2f), ("2 Thr", -30f), ("2 Rng", 4f), ("2 Atk", 30f), ("2 Rel", 400f),
                                              ("7 Freq", 9000f), ("7 Mode", 2f), ("7 Thr", -34f), ("7 Rng", 3f), ("7 Atk", 30f), ("7 Rel", 400f));
        Section("Drums");
        Fx("dyneq", 13, "Punch Tighten",      ("3 Freq", 800f), ("3 Q", 1.2f), ("3 Mode", 1f), ("3 Thr", -22f), ("3 Rng", -5f), ("3 Atk", 3f), ("3 Rel", 90f));
        Fx("dyneq", 13, "Kick Box Cut",       ("2 Type", 1f), ("2 Freq", 60f), ("2 Gain", 2f), ("3 Freq", 350f), ("3 Q", 1.6f), ("3 Mode", 1f), ("3 Thr", -28f), ("3 Rng", -6f), ("3 Atk", 5f), ("3 Rel", 120f));
        Fx("dyneq", 13, "Snare Ring Tamer",   ("5 On", 1f), ("5 Freq", 230f), ("5 Q", 6f), ("5 Mode", 1f), ("5 Thr", -30f), ("5 Rng", -8f), ("5 Atk", 2f), ("5 Rel", 180f));
        Fx("dyneq", 13, "Cymbal Smoother",    ("6 On", 1f), ("6 Freq", 4500f), ("6 Q", 2f), ("6 Mode", 1f), ("6 Thr", -30f), ("6 Rng", -3f), ("6 Atk", 2f), ("6 Rel", 100f),
                                              ("7 Freq", 8000f), ("7 Mode", 1f), ("7 Thr", -28f), ("7 Rng", -5f), ("7 Atk", 1f), ("7 Rel", 90f));
        Fx("dyneq", 13, "Room Mic Duck",      ("2 Type", 1f), ("2 Freq", 150f), ("2 Mode", 1f), ("2 Thr", -20f), ("2 Rng", -6f), ("2 Atk", 1f), ("2 Rel", 80f),
                                              ("3 Freq", 600f), ("3 Q", 1f), ("3 Mode", 1f), ("3 Thr", -24f), ("3 Rng", -4f), ("3 Atk", 2f), ("3 Rel", 120f));
        Section("Bass");
        Fx("dyneq", 13, "Bass Control",       ("2 Freq", 90f), ("2 Q", 1.0f), ("2 Mode", 1f), ("2 Thr", -20f), ("2 Rng", -6f), ("2 Atk", 8f), ("2 Rel", 140f));
        Fx("dyneq", 13, "Bass Clarity",       ("1 Freq", 35f), ("3 Freq", 250f), ("3 Q", 1.4f), ("3 Mode", 1f), ("3 Thr", -24f), ("3 Rng", -5f), ("3 Atk", 10f), ("3 Rel", 120f),
                                              ("4 Freq", 800f), ("4 Gain", 2f), ("4 Q", 1.2f));
        Fx("dyneq", 13, "Sub Tamer",          ("1 Freq", 25f), ("2 Type", 1f), ("2 Freq", 60f), ("2 Mode", 1f), ("2 Thr", -18f), ("2 Rng", -6f), ("2 Atk", 20f), ("2 Rel", 200f));
        Section("Sidechain");
        // Keyed from another track (route the key track with the sidechain source)
        Fx("dyneq", 13, "Kick Ducks Bass",    ("2 Freq", 70f), ("2 Q", 1.2f), ("2 Mode", 1f), ("2 Thr", -30f), ("2 Rng", -8f), ("2 Atk", 1f), ("2 Rel", 120f), ("2 Key", 1f));
        Fx("dyneq", 13, "Vocal Pocket",       ("3 Freq", 1000f), ("3 Q", 1f), ("3 Mode", 1f), ("3 Thr", -34f), ("3 Rng", -3f), ("3 Atk", 5f), ("3 Rel", 150f), ("3 Key", 1f),
                                              ("4 Freq", 2500f), ("4 Q", 0.8f), ("4 Mode", 1f), ("4 Thr", -32f), ("4 Rng", -4f), ("4 Atk", 5f), ("4 Rel", 150f), ("4 Key", 1f));
        Fx("dyneq", 13, "Voiceover Space",    ("3 Freq", 1500f), ("3 Q", 0.7f), ("3 Mode", 1f), ("3 Thr", -35f), ("3 Rng", -5f), ("3 Atk", 10f), ("3 Rel", 250f), ("3 Key", 1f));
        Section("Instruments");
        Fx("dyneq", 13, "Guitar Resonance",   ("2 Freq", 180f), ("2 Q", 1f), ("2 Mode", 1f), ("2 Thr", -22f), ("2 Rng", -3f), ("2 Atk", 10f), ("2 Rel", 150f),
                                              ("3 Freq", 1800f), ("3 Q", 4f), ("3 Mode", 1f), ("3 Thr", -26f), ("3 Rng", -6f), ("3 Atk", 2f), ("3 Rel", 100f));
        Fx("dyneq", 13, "Piano Boom Control", ("2 Type", 1f), ("2 Freq", 150f), ("2 Mode", 1f), ("2 Thr", -24f), ("2 Rng", -4f), ("2 Atk", 20f), ("2 Rel", 250f),
                                              ("7 Freq", 9000f), ("7 Gain", 1.5f));
        Fx("dyneq", 13, "Acoustic Body Lift", ("2 Freq", 200f), ("2 Q", 1f), ("2 Mode", 2f), ("2 Thr", -36f), ("2 Rng", 3f), ("2 Atk", 20f), ("2 Rel", 300f),
                                              ("7 Gain", 1.5f));
        Fx("dyneq", 13, "Pad Smoother",       ("4 Freq", 2000f), ("4 Q", 1f), ("4 Mode", 1f), ("4 Thr", -28f), ("4 Rng", -4f), ("4 Atk", 20f), ("4 Rel", 300f),
                                              ("7 Freq", 7000f), ("7 Mode", 1f), ("7 Thr", -30f), ("7 Rng", -3f), ("7 Atk", 20f), ("7 Rel", 300f));
        Section("Expansion");
        Fx("dyneq", 13, "Upward Air",         ("7 Freq", 10000f), ("7 Mode", 1f), ("7 Thr", -30f), ("7 Rng", 4f), ("7 Atk", 5f), ("7 Rel", 150f));
        Fx("dyneq", 13, "Hiss Dip",           ("7 Freq", 6000f), ("7 Mode", 2f), ("7 Thr", -45f), ("7 Rng", -8f), ("7 Atk", 5f), ("7 Rel", 200f));

        // ---- Nota Ceiling (kind 14) — look-ahead limiter, raw units (unnamed params reset to their
        //      defaults: Ceiling −1 dB, Gain 0, Release 120 ms, Look-ahead 3 ms, Link 100 %, SC HP
        //      20 Hz = off, Target −14 LUFS). Character 0 Clean / 1 Punch / 2 Glue; AutoRelease,
        //      True Peak, Delta 1 = on. Target only moves the loudness meters, not the sound.
        Fx("ceiling", 14, "Init");
        Section("Mastering");
        Fx("ceiling", 14, "Master Safe",        ("Ceiling", -1.0f), ("Gain", 0f),   ("Release", 120f), ("Character", 0f), ("Lookahead", 3f),   ("StereoLink", 100f));
        Fx("ceiling", 14, "Transparent Safety", ("Ceiling", 0f),    ("Gain", 0f),   ("Release", 80f),  ("Character", 0f), ("Lookahead", 2f),   ("StereoLink", 100f));
        Fx("ceiling", 14, "Loud Master",        ("Ceiling", -1.0f), ("Gain", 4.5f), ("Release", 100f), ("Character", 0f), ("Lookahead", 3f),   ("StereoLink", 100f));
        Fx("ceiling", 14, "Streaming −1",       ("Ceiling", -1.0f), ("Gain", 2f),   ("Release", 150f), ("Character", 2f), ("Lookahead", 4f),   ("StereoLink", 100f), ("AutoRelease", 1f));
        Fx("ceiling", 14, "Streaming −14",      ("Ceiling", -1.0f), ("Gain", 5f),   ("Release", 600f), ("Character", 2f), ("Lookahead", 5f),   ("True Peak", 1f), ("Target", -14f));
        Fx("ceiling", 14, "Apple Music −16",    ("Ceiling", -1.0f), ("Gain", 3f),   ("Release", 300f), ("Character", 2f), ("Lookahead", 5f),   ("True Peak", 1f), ("AutoRelease", 1f), ("Target", -16f));
        Fx("ceiling", 14, "Podcast −16",        ("Ceiling", -1.0f), ("Gain", 6f),   ("Release", 150f), ("Character", 0f), ("Lookahead", 5f),   ("True Peak", 1f), ("AutoRelease", 1f), ("SC HP", 80f), ("Target", -16f));
        Fx("ceiling", 14, "Broadcast R128 −23", ("Ceiling", -1.0f), ("Gain", 0f),   ("Release", 250f), ("Character", 0f), ("Lookahead", 5f),   ("True Peak", 1f), ("Target", -23f));
        Fx("ceiling", 14, "Club Master −8",     ("Ceiling", -0.3f), ("Gain", 9f),   ("Release", 60f),  ("Character", 0f), ("Lookahead", 2f),   ("True Peak", 1f), ("AutoRelease", 1f), ("SC HP", 40f), ("Target", -8f));
        Fx("ceiling", 14, "CD Brickwall",       ("Ceiling", -0.1f), ("Gain", 6f),   ("Release", 50f),  ("Character", 0f), ("Lookahead", 1.5f), ("Target", -9f));
        Fx("ceiling", 14, "Gentle Master",      ("Ceiling", -1.0f), ("Gain", 1.5f), ("Release", 300f), ("Character", 2f), ("Lookahead", 6f),   ("AutoRelease", 1f), ("True Peak", 1f));
        Fx("ceiling", 14, "Vinyl Pre-Master",   ("Ceiling", -3.0f), ("Gain", 1f),   ("Release", 200f), ("Character", 2f), ("Lookahead", 5f),   ("True Peak", 1f), ("SC HP", 60f), ("Target", -16f));
        Fx("ceiling", 14, "Bass-Heavy Master",  ("Ceiling", -1.0f), ("Gain", 4f),   ("Release", 180f), ("Character", 0f), ("Lookahead", 4f),   ("True Peak", 1f), ("AutoRelease", 1f), ("SC HP", 120f));
        Fx("ceiling", 14, "Wide Mix Unlinked",  ("Ceiling", -1.0f), ("Gain", 3f),   ("Release", 120f), ("Character", 0f), ("Lookahead", 3f),   ("StereoLink", 30f));
        Section("Mix & Bus");
        Fx("ceiling", 14, "Drum Punch",         ("Ceiling", -0.3f), ("Gain", 6f),   ("Release", 60f),  ("Character", 1f), ("Lookahead", 1.5f), ("StereoLink", 60f));
        Fx("ceiling", 14, "Drum Bus",           ("Ceiling", -0.3f), ("Gain", 9f),   ("Release", 60f),  ("Character", 1f), ("Lookahead", 1f),   ("StereoLink", 60f), ("True Peak", 1f), ("AutoRelease", 1f), ("SC HP", 90f));
        Fx("ceiling", 14, "Glue Bus",           ("Ceiling", -0.5f), ("Gain", 3f),   ("Release", 250f), ("Character", 2f), ("Lookahead", 5f),   ("StereoLink", 100f), ("AutoRelease", 1f));
        Fx("ceiling", 14, "Mix Bus Glue",       ("Ceiling", -1.0f), ("Gain", 2f),   ("Release", 400f), ("Character", 2f), ("Lookahead", 6f),   ("AutoRelease", 1f), ("SC HP", 50f));
        Fx("ceiling", 14, "Kick Clipper",       ("Ceiling", -1.0f), ("Gain", 6f),   ("Release", 20f),  ("Character", 1f), ("Lookahead", 0f));
        Fx("ceiling", 14, "Snare Crack",        ("Ceiling", -1.0f), ("Gain", 8f),   ("Release", 30f),  ("Character", 1f), ("Lookahead", 0.5f), ("StereoLink", 80f));
        Fx("ceiling", 14, "808 Safety",         ("Ceiling", -1.0f), ("Gain", 2f),   ("Release", 250f), ("Character", 0f), ("Lookahead", 8f));
        Fx("ceiling", 14, "Vocal Peak Catcher", ("Ceiling", -3.0f), ("Gain", 3f),   ("Release", 80f),  ("Character", 0f), ("Lookahead", 2f),   ("AutoRelease", 1f));
        Fx("ceiling", 14, "Guitar Wall",        ("Ceiling", -1.0f), ("Gain", 6f),   ("Release", 200f), ("Character", 2f), ("Lookahead", 3f),   ("SC HP", 100f));
        Fx("ceiling", 14, "Synth Lead Tamer",   ("Ceiling", -2.0f), ("Gain", 4f),   ("Release", 90f),  ("Character", 0f), ("Lookahead", 2f),   ("StereoLink", 70f));
        Fx("ceiling", 14, "Headroom −6",        ("Ceiling", -6.0f), ("Gain", 0f),   ("Release", 150f), ("Character", 0f), ("Lookahead", 3f),   ("True Peak", 1f));
        Section("Live & FX");
        Fx("ceiling", 14, "Live Zero Latency",  ("Ceiling", -0.5f), ("Gain", 0f),   ("Release", 100f), ("Character", 2f), ("Lookahead", 0f));
        Fx("ceiling", 14, "Soft Clip Warmth",   ("Ceiling", -1.0f), ("Gain", 4f),   ("Release", 50f),  ("Character", 2f), ("Lookahead", 0f));
        Fx("ceiling", 14, "Pumping Smash",      ("Ceiling", -1.0f), ("Gain", 14f),  ("Release", 400f), ("Character", 2f), ("Lookahead", 0f),   ("SC HP", 20f));
        Fx("ceiling", 14, "Brickwall Crush",    ("Ceiling", -1.0f), ("Gain", 20f),  ("Release", 25f),  ("Character", 0f), ("Lookahead", 1f));
        Fx("ceiling", 14, "Lo-Fi Squash",       ("Ceiling", -6.0f), ("Gain", 24f),  ("Release", 10f),  ("Character", 1f), ("Lookahead", 0f),   ("StereoLink", 0f));
        Fx("ceiling", 14, "Hear the Squash",    ("Ceiling", -1.0f), ("Gain", 8f),   ("Release", 120f), ("Character", 0f), ("Lookahead", 3f),   ("Delta", 1f));

        // ---- Nota Strata (kind 15) — looper settings only (recorded audio isn't a preset).
        //      Quantize 0 Off / 1 Bar / 2 1-4.
        Fx("strata", 15, "Live Set",     ("Feedback", 100f), ("InputGain", 0f), ("Speed", 1f),   ("Quantize", 1f), ("CountIn", 0f), ("SetTempo", 0f), ("Reverse", 0f));
        Fx("strata", 15, "Count-In Jam",  ("Feedback", 100f), ("InputGain", 2f), ("Speed", 1f),   ("Quantize", 1f), ("CountIn", 1f), ("SetTempo", 1f), ("Reverse", 0f));
        Fx("strata", 15, "Ambient Decay", ("Feedback", 70f),  ("InputGain", 0f), ("Speed", 1f),   ("Quantize", 1f), ("CountIn", 0f), ("SetTempo", 0f), ("Reverse", 0f));
        Fx("strata", 15, "Octave Down",   ("Feedback", 100f), ("InputGain", 0f), ("Speed", 0.5f), ("Quantize", 1f), ("CountIn", 0f), ("SetTempo", 0f), ("Reverse", 0f));
        Fx("strata", 15, "Reverse Tape",  ("Feedback", 90f),  ("InputGain", 0f), ("Speed", 1f),   ("Quantize", 1f), ("CountIn", 0f), ("SetTempo", 0f), ("Reverse", 1f));
        Fx("strata", 15, "Free Overdub",  ("Feedback", 100f), ("InputGain", 0f), ("Speed", 1f),   ("Quantize", 0f), ("CountIn", 0f), ("SetTempo", 0f), ("Reverse", 0f));

        // ---- Nota Arp (MIDI, kind 0) — Rate idx 0 1/1 … 3 1/8, 4 1/8T, 5 1/16, 6 1/16T, 7 1/32;
        //      Order 0 Up/1 Down/2 Up·Down/3 Converge/4 As played/5 Chord/6 Random/7 Down·Up/
        //      8 Diverge; Retrig 0 Off/1 Note/2 Beat (bar); OctMode/LoopMode 0..3; Gate 0..2;
        //      FreeRate in Hz. Groove lanes per step: vel/chn 0..1, len 0..2, rat 1..8, trn ±24,
        //      steps = "x" on / "." muted. Unlisted params reset to their defaults.
        Section("Classic");
        Arp("Up 1/16",            new() { ["Rate"] = 5, ["Order"] = 0, ["Octaves"] = 1, ["Gate"] = 0.9f });
        Arp("Down 1/8",           new() { ["Rate"] = 3, ["Order"] = 1, ["Octaves"] = 2, ["Gate"] = 0.8f });
        Arp("Octave Up-Down",     new() { ["Rate"] = 5, ["Order"] = 2, ["Octaves"] = 2, ["Gate"] = 0.85f });
        Arp("Down-Up Cascade",    new() { ["Rate"] = 5, ["Order"] = 7, ["Octaves"] = 3, ["Gate"] = 0.7f });
        Arp("Converge",           new() { ["Rate"] = 5, ["Order"] = 3, ["Octaves"] = 2, ["Gate"] = 0.8f });
        Arp("Diverge Bloom",      new() { ["Rate"] = 6, ["Order"] = 8, ["Octaves"] = 2, ["Gate"] = 1.2f });
        Arp("As Played Hook",     new() { ["Rate"] = 5, ["Order"] = 4, ["Octaves"] = 1, ["Gate"] = 0.6f, ["Retrig"] = 1 });
        Arp("Triplet Roll",       new() { ["Rate"] = 6, ["Order"] = 0, ["Octaves"] = 1, ["Gate"] = 0.8f });
        Arp("Free Run 150 ms",    new() { ["Sync"] = 0, ["FreeRate"] = 6.667f, ["Order"] = 0, ["Octaves"] = 2, ["Gate"] = 0.8f });
        Arp("Four-Octave Rise",   new() { ["Rate"] = 6, ["Order"] = 0, ["Octaves"] = 4, ["Gate"] = 0.6f });
        Section("Grooves");
        Arp("Trance Gate",        new() { ["Rate"] = 5, ["Order"] = 5, ["Gate"] = 0.5f }, steps: "x.x.x.x.x.x.x.x.");
        Arp("House Offbeat Stab", new() { ["Rate"] = 3, ["Order"] = 5, ["Gate"] = 0.35f, ["Loop"] = 8 }, steps: ".x.x.x.x");
        Arp("Swing Groove",       new() { ["Rate"] = 5, ["Order"] = 0, ["Octaves"] = 2, ["Gate"] = 0.7f, ["Swing"] = 0.6f },
                                  vel: new[] { 1f, .55f, .75f, .55f, 1f, .55f, .75f, .6f, 1f, .55f, .75f, .55f, 1f, .6f, .8f, .65f });
        Arp("Velocity Accents",   new() { ["Rate"] = 5, ["Order"] = 2, ["Octaves"] = 2, ["Gate"] = 0.75f, ["VelAmt"] = 1 },
                                  vel: new[] { 1f, .35f, .5f, .35f, .85f, .35f, .5f, .35f, 1f, .35f, .5f, .35f, .85f, .35f, .6f, .45f });
        Arp("Bar Retrig Riff",    new() { ["Rate"] = 5, ["Order"] = 2, ["Octaves"] = 2, ["Gate"] = 0.7f, ["Retrig"] = 2, ["Loop"] = 12 });
        Arp("Ghost Notes",        new() { ["Rate"] = 5, ["Order"] = 0, ["Octaves"] = 1, ["Gate"] = 0.6f },
                                  vel: new[] { 1f, .2f, .2f, .7f, .2f, .2f, .9f, .2f, 1f, .2f, .2f, .7f, .2f, .2f, .8f, .25f },
                                  chn: new[] { 1f, .6f, .6f, 1f, .6f, .6f, 1f, .6f, 1f, .6f, .6f, 1f, .6f, .6f, 1f, .6f });
        Arp("Minimal Techno",     new() { ["Rate"] = 5, ["Order"] = 1, ["Octaves"] = 1, ["Gate"] = 0.4f }, steps: "x..x..x.x..x..x.",
                                  len: new[] { .5f, 1f, 1f, .4f, 1f, 1f, .6f, 1f, .5f, 1f, 1f, .4f, 1f, 1f, .7f, 1f });
        Section("Ratchets & Rolls");
        Arp("Ratchet Build",      new() { ["Rate"] = 5, ["Order"] = 0, ["Octaves"] = 1, ["Gate"] = 0.9f, ["Loop"] = 8 },
                                  rat: new[] { 1, 1, 2, 2, 3, 3, 4, 4 });
        Arp("Ratchet Rolls",      new() { ["Rate"] = 5, ["Order"] = 0, ["Octaves"] = 2, ["Gate"] = 0.8f },
                                  rat: new[] { 1, 1, 1, 2, 1, 1, 1, 2, 1, 1, 1, 2, 1, 1, 3, 4 });
        Arp("Stutter 1/32",       new() { ["Rate"] = 7, ["Order"] = 0, ["Octaves"] = 1, ["Gate"] = 0.5f, ["Loop"] = 4 });
        Arp("Trap Roll",          new() { ["Rate"] = 5, ["Order"] = 0, ["Octaves"] = 1, ["Gate"] = 0.6f },
                                  rat: new[] { 1, 1, 2, 1, 1, 1, 3, 1, 1, 2, 1, 1, 4, 1, 2, 3 },
                                  vel: new[] { 1f, .6f, .7f, .6f, .9f, .6f, .7f, .6f, 1f, .7f, .6f, .6f, .9f, .6f, .75f, .8f });
        Section("Melodic");
        Arp("Staccato Pluck",     new() { ["Rate"] = 5, ["Order"] = 0, ["Octaves"] = 2, ["Gate"] = 0.25f });
        Arp("Legato Glide",       new() { ["Rate"] = 4, ["Order"] = 2, ["Octaves"] = 2, ["Gate"] = 1.6f });
        Arp("Octave Jumper",      new() { ["Rate"] = 5, ["Order"] = 0, ["Octaves"] = 1, ["Gate"] = 0.6f },
                                  trn: new[] { 0, 12, 0, 12, 0, 12, 0, 12, 0, 12, 0, 12, 0, 12, 0, 12 });
        Arp("Fifth Echo",         new() { ["Rate"] = 5, ["Order"] = 0, ["Octaves"] = 1, ["Gate"] = 0.7f, ["Loop"] = 8 },
                                  trn: new[] { 0, 0, 7, 0, 12, 0, 7, 0 }, vel: new[] { 1f, .6f, .8f, .6f, .9f, .6f, .8f, .5f });
        Arp("Ping-Pong Steps",    new() { ["Rate"] = 5, ["Order"] = 0, ["Octaves"] = 2, ["Gate"] = 0.9f, ["Loop"] = 8, ["LoopMode"] = 2 },
                                  len: new[] { 1f, .3f, .6f, .3f, 1f, .3f, .8f, .4f });
        Section("Ambient & Generative");
        Arp("Random Walk",        new() { ["Rate"] = 5, ["Order"] = 6, ["Octaves"] = 2, ["OctMode"] = 3, ["LoopMode"] = 3, ["Gate"] = 0.8f });
        Arp("Chance Sparkle",     new() { ["Rate"] = 7, ["Order"] = 6, ["Octaves"] = 3, ["Gate"] = 0.5f },
                                  chn: new[] { 1f, .4f, .7f, .4f, .9f, .3f, .6f, .5f, 1f, .4f, .7f, .3f, .8f, .5f, .6f, .4f });
        Arp("Slow Chord Pad",     new() { ["Rate"] = 1, ["Order"] = 5, ["Octaves"] = 1, ["Gate"] = 1.9f });
        Arp("Hold Drone",         new() { ["Rate"] = 4, ["Order"] = 3, ["Octaves"] = 2, ["Gate"] = 0.9f, ["Hold"] = 1 });

        // ---- Nota Chord (MIDI, kind 1) — up to six shifts (−12..+12 st, each switched on), optional
        //      velocity offsets (MIDI units), Strum ms 0..100, Spread % (⅓ = every other shift up an
        //      octave, ⅔ = all of them), Keep Root, Fold into a key (0 C … 11 B, major / minor).
        Section("Triads");
        Chord("Major Triad",        new[] { 4, 7 });
        Chord("Minor Triad",        new[] { 3, 7 });
        Chord("Sus2",               new[] { 2, 7 });
        Chord("Sus4",               new[] { 5, 7 });
        Chord("Power Chord",        new[] { 7, 12 });
        Chord("Augmented",          new[] { 4, 8 });
        Section("Sevenths");
        Chord("Maj7",               new[] { 4, 7, 11 }, strum: 30);
        Chord("Min7",               new[] { 3, 7, 10 }, strum: 30);
        Chord("Dominant 7",         new[] { 4, 7, 10 });
        Chord("Sixth",              new[] { 4, 7, 9 });
        Chord("Minor 6",            new[] { 3, 7, 9 });
        Chord("Diminished 7",       new[] { 3, 6, 9 });
        Chord("Half-Diminished",    new[] { 3, 6, 10 });
        Section("Extended & Jazz");
        Chord("Maj7 Wide",          new[] { 4, 7, 11, 12 }, spread: 40);
        Chord("Add9 Open",          new[] { 4, 7, 2 }, spread: 40);
        Chord("Min9 Open",          new[] { 10, 3, 7, 2 }, spread: 40, strum: 20);
        Chord("Neo-Soul m11",       new[] { 3, 7, 10, 5 }, spread: 40, strum: 45, vel: new[] { -6, -10, -14, -18 });
        Chord("Rootless Maj9",      new[] { -10, 4, 7, 11 }, keepRoot: false);
        Chord("Rootless Dom9",      new[] { -10, 4, 7, 10 }, keepRoot: false);
        Chord("Quartal",            new[] { -7, 5, 10 });
        Chord("Stacked Fifths",     new[] { -12, -5, 7 });
        Section("Voicings & Strums");
        Chord("Organ Drawbars",     new[] { -12, 7, 12 }, vel: new[] { -10, -20, -15 });
        Chord("Strummed Guitar",    new[] { 7, 12, -12, 4 }, strum: 25, vel: new[] { -4, -8, -12, -16 });
        Chord("Harp Roll",          new[] { 4, 7, 11, 12, -12 }, strum: 90, spread: 70, vel: new[] { -20, -15, -10, -5, -25 });
        Chord("Slow Strum Pad",     new[] { 3, 7, 10, 12 }, strum: 65, vel: new[] { -8, -12, -16, -20 });
        Chord("Tone Cluster",       new[] { 1, 2, 3 }, vel: new[] { -10, -15, -20 });
        Section("Diatonic");
        Chord("Diatonic Triads C",  new[] { 4, 7 }, fold: true);
        Chord("Diatonic 7ths C",    new[] { 4, 7, 11 }, fold: true, strum: 20);
        Chord("Diatonic Triads Am", new[] { 4, 7 }, fold: true, key: 9, minor: true);
        Chord("Diatonic 9ths Am",   new[] { 4, 7, 11, 2 }, fold: true, key: 9, minor: true, spread: 40);
        Section("Octaves & Layers");
        Chord("Octaves",            new[] { 12, -12 });
        Chord("Octave Doubler",     new[] { 12 });
        Chord("Sub Octave",         new[] { -12 });
        Chord("Soft Fifth + Oct",   new[] { 7, 12 }, vel: new[] { -20, -35 });
        // ---- Nota Scale (MIDI, kind 2) — almanac rework. Root 0 C … 11 B; Scale 0 Major / 1 Minor /
        //      2 Harm Minor / 3 Dorian / 4 Phrygian / 5 Lydian / 6 Mixolydian / 7 Penta / 8 Penta Minor /
        //      9 Chromatic, or a Custom set of degrees (semitones above the root); Fold 0 Nearest /
        //      1 Down / 2 Up; Range as MIDI notes (outside passes through); Transpose ±24 st.
        Scl("Init",                 root: 0, scale: 1);
        Section("Major & Minor");
        Scl("C Major",              root: 0, scale: 0);
        Scl("A Minor",              root: 9, scale: 1);
        Scl("E Minor Down",         root: 4, scale: 1, fold: 1);
        Scl("G Major Up",           root: 7, scale: 0, fold: 2);
        Scl("A Harmonic Minor",     root: 9, scale: 2);
        Scl("White Keys Only",      root: 0, scale: 0, fold: 1);
        Scl("C Melodic Minor",      root: 0, degrees: new[] { 0, 2, 3, 5, 7, 9, 11 });
        Section("Modes");
        Scl("D Dorian",             root: 2, scale: 3);
        Scl("E Phrygian",           root: 4, scale: 4);
        Scl("F Lydian",             root: 5, scale: 5);
        Scl("G Mixolydian",         root: 7, scale: 6);
        Scl("B Locrian",            root: 11, degrees: new[] { 0, 1, 3, 5, 6, 8, 10 });
        Section("Pentatonic & Blues");
        Scl("C Penta",              root: 0, scale: 7);
        Scl("A Penta Minor",        root: 9, scale: 8, fold: 1);
        Scl("Black Keys (F# Penta)", root: 6, scale: 7);
        Scl("A Blues",              root: 9, degrees: new[] { 0, 3, 5, 6, 7, 10 });
        Section("Exotic");
        Scl("E Phrygian Dominant",  root: 4, degrees: new[] { 0, 1, 4, 5, 7, 8, 10 });
        Scl("D Hijaz",              root: 2, degrees: new[] { 0, 1, 4, 5, 7, 8, 10 }, fold: 1);
        Scl("C Double Harmonic",    root: 0, degrees: new[] { 0, 1, 4, 5, 7, 8, 11 });
        Scl("A Hirajoshi",          root: 9, degrees: new[] { 0, 2, 3, 7, 8 });
        Scl("E In Sen",             root: 4, degrees: new[] { 0, 1, 5, 7, 10 });
        Scl("C Whole Tone",         root: 0, degrees: new[] { 0, 2, 4, 6, 8, 10 });
        Scl("C Diminished",         root: 0, degrees: new[] { 0, 2, 3, 5, 6, 8, 9, 11 });
        Section("Chord Tones");
        Scl("C Major Triad",        root: 0, degrees: new[] { 0, 4, 7 });
        Scl("A Minor Triad",        root: 9, degrees: new[] { 0, 3, 7 }, fold: 1);
        Scl("Root + Fifth",         root: 0, degrees: new[] { 0, 7 }, fold: 1);
        Scl("Octaves Only",         root: 0, degrees: new[] { 0 }, fold: 1);
        Section("Ranges & Tools");
        Scl("Bass Line C Minor",    root: 0, scale: 1, fold: 1, lo: 24, hi: 59);
        Scl("Lead Above C4",        root: 0, scale: 0, lo: 60, hi: 127);
        Scl("Up a Fifth, Major",    root: 0, scale: 0, transpose: 7);
        Scl("Octave Down, Minor",   root: 0, scale: 1, transpose: -12);
        Scl("Follow Key Major",     root: 0, scale: 0, follow: true);
        Scl("Follow Key Minor",     root: 9, scale: 1, follow: true);
        Scl("Chromatic Pass",       root: 0, scale: 9);
        // ---- Nota Length (MIDI, kind 3) — almanac rework. Mode 0 Sync / 1 ms / 2 Gate %;
        // Division 0 1/32 · 1 1/16 · 2 1/8 · 3 1/4 · 4 1/2 · 5 1/1 · 6 1/8. · 7 1/4T; Trigger 0 from
        // note-on / 1 from note-off; Vel / Key to Len −1..+1 (+ = loud / low notes longer).
        Section("Note Values");
        Len("Staccato",          mode: 0, div: 1);
        Len("Eighths",           mode: 0, div: 2);
        Len("Tenuto 1/4",        mode: 0, div: 3);
        Len("Half Notes",        mode: 0, div: 4);
        Len("Whole Bar",         mode: 0, div: 5, clip: true);
        Len("Dotted Eighth",     mode: 0, div: 6);
        Len("Quarter Triplet",   mode: 0, div: 7);
        Len("32nd Blips",        mode: 0, div: 0);
        Section("Fixed Time");
        Len("Blip 40ms",         mode: 1, ms: 40);
        Len("Fixed 120ms",       mode: 1, ms: 120);
        Len("Fixed 250ms",       mode: 1, ms: 250);
        Len("Fixed 500ms",       mode: 1, ms: 500);
        Len("One Second",        mode: 1, ms: 1000, clip: true);
        Section("Gate");
        Len("Half Gate",         mode: 2, pct: 50);
        Len("Tight Quarter Gate", mode: 2, pct: 25);
        Len("Almost Legato",     mode: 2, pct: 90);
        Len("Stretch 150%",      mode: 2, pct: 150);
        Len("Double Gate",       mode: 2, pct: 200, clip: true);
        Section("On Release");
        Len("Release Echo",      mode: 0, div: 1, trig: 1);
        Len("Off-Beat Ghost",    mode: 1, ms: 80, trig: 1, vel: -0.3f);
        Len("Release Swell",     mode: 2, pct: 100, trig: 1, clip: true);
        Section("Expressive");
        Len("Dynamic Length",    mode: 0, div: 2, vel: 0.8f);
        Len("Soft Tails",        mode: 0, div: 3, vel: -0.6f);
        Len("Bass Heavy",        mode: 0, div: 2, key: 0.7f);
        Len("Bright Tops",       mode: 0, div: 3, key: -0.6f);
        Len("Humanized",         mode: 0, div: 2, rnd: 0.3f);
        Len("Loose Hands",       mode: 2, pct: 90, vel: 0.3f, rnd: 0.2f);
        Len("Chaos Gate",        mode: 1, ms: 300, rnd: 0.8f);
        Section("Styles");
        Len("Pluck Machine",     mode: 1, ms: 40, vel: 0.5f, key: 0.3f);
        Len("Legato Glide",      mode: 0, div: 3, legato: true);
        Len("Legato Bar Pad",    mode: 0, div: 5, legato: true, clip: true);
        Len("Clip-Safe Quarter", mode: 0, div: 3, clip: true, rnd: 0.1f);
        // ---- Nota Velocity (MIDI, kind 4) — almanac rework. Mode 0 Curve / 1 Compand / 2 Fixed;
        // drive 0.25..4 (1 = linear; Curve > 1 lifts soft notes, Compand > 1 stretches to the edges);
        // value / Out range as MIDI velocities 1..127; Random ±0..64, dir 0 Both / 1 Up / 2 Down,
        // off unless rnd is given.
        Vel("Init");
        Section("Humanize");
        Vel("Humanize",            rnd: 16);
        Vel("Humanize Subtle",     rnd: 6);
        Vel("Humanize Loose",      rnd: 28);
        Vel("Loose Soft Hands",    drive: 1.5f, rnd: 12);
        Vel("Tight Groove",        mode: 1, drive: 0.5f, lo: 70, hi: 115, rnd: 5);
        Vel("Chaos",               rnd: 64);
        Section("Touch Curves");
        Vel("Soft Hands",          drive: 1.4f);
        Vel("Light Touch",         drive: 2f);
        Vel("Feather",             drive: 3f, lo: 30, hi: 110);
        Vel("Heavy Hands",         drive: 0.6f);
        Vel("Hard Hitter",         drive: 0.35f);
        Vel("Stiff Keyboard Fix",  drive: 1.8f, lo: 20);
        Vel("Soft Pedal",          drive: 1.2f, hi: 90);
        Vel("Push Up",             rnd: 20, dir: 1);
        Vel("Pull Down",           rnd: 20, dir: 2);
        Section("Compress & Expand");
        Vel("Gentle Compress",     mode: 1, drive: 0.7f);
        Vel("Tight Compress",      mode: 1, drive: 0.45f);
        Vel("Squash",              mode: 1, drive: 0.3f, lo: 60, hi: 110);
        Vel("Expand Dynamics",     mode: 1, drive: 1.6f);
        Vel("Accent Maker",        mode: 1, drive: 2.5f);
        Vel("Mid Band",            mode: 1, lo: 50, hi: 90);
        Section("Fixed");
        Vel("Fixed 127",           mode: 2, value: 127);
        Vel("Fixed 100",           mode: 2, value: 100);
        Vel("Fixed 64",            mode: 2, value: 64);
        Vel("Ghost 30",            mode: 2, value: 30);
        Vel("Drum Machine",        mode: 2, value: 100, rnd: 6);
        Vel("Accent Lottery",      mode: 2, value: 90, rnd: 30, dir: 1);
        Section("Ranges & Layers");
        Vel("Pad Floor",           lo: 40, hi: 100);
        Vel("Quiet Layer",         hi: 60);
        Vel("Loud Only",           lo: 90);
        Vel("Ghost Notes",         drive: 0.5f, lo: 10, hi: 70, rnd: 8);
        // ---- Nota Random (MIDI, kind 5) — almanac rework. Note ±0..12 st; Vel / Time / Skip / Oct
        // amounts 0..1 (±64 velocity, ≤100 ms late, 0..100 % dropped, ±2 octaves); Dist 0 Gauss /
        // 1 Even / 2 Walk; Rate 0 per note / 1 per bar. A locked preset carries its seed, so the
        // same roll repeats every bar.
        Rnd("Init",               chance: 0.5f, note: 7);
        Section("Humanize");
        Rnd("Human Touch",        chance: 1f,   vel: 0.2f, time: 0.1f);
        Rnd("Loose Drummer",      chance: 1f,   vel: 0.35f, time: 0.2f, skip: 0.05f);
        Rnd("Tight Humanize",     chance: 1f,   vel: 0.12f, time: 0.05f);
        Rnd("Lazy Behind",        chance: 0.8f, time: 0.45f, dist: 2);
        Rnd("Velocity Shimmer",   chance: 1f,   vel: 0.5f, dist: 1);
        Section("Drums & Groove");
        Rnd("Accent Lottery",     chance: 0.3f, vel: 0.8f, dist: 1);
        Rnd("Ghost Notes",        chance: 1f,   vel: 0.4f, skip: 0.35f);
        Rnd("Sparse Hats",        chance: 1f,   skip: 0.5f, vel: 0.25f, dist: 1);
        Rnd("Thin Out",           chance: 1f,   skip: 0.2f);
        Rnd("Stutter Drop",       chance: 0.6f, skip: 0.6f, time: 0.15f, dist: 1);
        Section("Melodic");
        Rnd("Pitch Roulette",     chance: 0.5f, note: 12, dist: 1, scale: true);
        Rnd("Gentle Wander",      chance: 0.6f, note: 2, scale: true);
        Rnd("Melodic Drift",      chance: 0.8f, note: 5, dist: 2, scale: true);
        Rnd("Wide Leaps",         chance: 0.5f, note: 12, dist: 1);
        Rnd("Chromatic Smear",    chance: 0.4f, note: 1, dist: 1);
        Rnd("Neighbour Tones",    chance: 0.35f, note: 2, scale: true, dist: 1);
        Rnd("Bar Transposer",     chance: 1f,   note: 5, rate: 1, dist: 1, scale: true);
        Rnd("Bar Mood",           chance: 1f,   vel: 0.4f, time: 0.2f, rate: 1, dist: 2);
        Rnd("Generative Keys",    chance: 0.7f, note: 7, vel: 0.3f, time: 0.1f, skip: 0.15f, dist: 2, scale: true);
        Section("Octaves & Bass");
        Rnd("Octave Jumps",       chance: 0.4f, oct: 0.5f, rate: 1);
        Rnd("Octave Scatter",     chance: 0.6f, oct: 1f, dist: 1);
        Rnd("Sub Drops",          chance: 0.3f, oct: 0.5f, vel: 0.2f);
        Rnd("Random Walk Bass",   chance: 1f,   note: 4, dist: 2, scale: true);
        Rnd("Walking Octaves",    chance: 0.7f, note: 3, oct: 0.5f, dist: 2, scale: true);
        Section("Chaos");
        Rnd("Glitch Machine",     chance: 0.8f, note: 12, vel: 0.6f, time: 0.3f, skip: 0.3f, oct: 0.5f, dist: 1);
        Rnd("Chaos",              chance: 1f,   note: 12, vel: 1f, time: 0.6f, skip: 0.4f, oct: 1f, dist: 1);
        Rnd("Subtle Chaos",       chance: 0.25f, note: 3, vel: 0.2f, time: 0.1f, skip: 0.1f);
        Section("Frozen (Locked Seed)");
        Rnd("Frozen Variation",   chance: 0.6f, note: 5, vel: 0.3f, skip: 0.15f, scale: true, seed: 7);
        Rnd("Frozen Groove",      chance: 1f,   vel: 0.4f, time: 0.25f, skip: 0.2f, seed: 42);
        Rnd("Frozen Arp Shuffle", chance: 0.7f, note: 7, oct: 0.5f, dist: 1, scale: true, seed: 128);
        Rnd("Frozen Melody",      chance: 0.9f, note: 5, dist: 2, scale: true, seed: 311);
    }

    public IReadOnlyList<FactoryPresetInfo> All()
    {
        var list = new List<FactoryPresetInfo>(_all.Count);
        foreach (var (info, _) in _all) list.Add(info);
        return list;
    }

    /// <summary>The preset's document (named params), or null — for validation and tests.</summary>
    public PresetDocument? Document(string id) => _byId.TryGetValue(id, out var doc) ? doc : null;

    /// <summary>The preset's browser description (device, category), or null.</summary>
    public FactoryPresetInfo? Info(string id) => _infoById.TryGetValue(id, out var info) ? info : null;

    public string Apply(TrackCollection tracks, EditHistory history, SampleProvenance samples, string id, Track? targetTrack = null)
        => _byId.TryGetValue(id, out var doc)
            ? PresetService.Apply(doc, tracks, history, samples, targetTrack)
            : "Unknown factory preset.";

    public string ApplyInPlace(Track track, EditHistory history, SampleProvenance samples, string id, int deviceIndex)
        => _byId.TryGetValue(id, out var doc)
            ? PresetService.ApplyInPlace(doc, track, history, samples, deviceIndex)
            : "Unknown factory preset.";

    public string ApplyMosaicInPlace(Nota.Engine.Track track, string id)
        => _byId.TryGetValue(id, out var doc) ? PresetService.ApplyMosaicInPlace(doc, track) : "Unknown factory preset.";

    public string ResetMosaic(Nota.Engine.Track track)
    {
        string warning = PresetService.ApplyMosaicInPlace(new PresetDocument
        {
            Type = "builtin-instrument",
            BuiltinKind = MosaicModel.Kind,
        }, track);
        if (warning.Length == 0 && track.GetMosaicProgram().Length > 0) track.SetMosaicProgram("");
        return warning;
    }

    public string ApplyRackInstrumentInPlace(Nota.Engine.ChainInstrument instrument, Nota.Engine.EditHistory history,
        Nota.Application.Samples.SampleProvenance samples, string id, Action<Nota.Engine.ChainInstrument>? onReplaced = null)
        => _byId.TryGetValue(id, out var doc)
            ? PresetService.ApplyRackInstrumentInPlace(doc, instrument, history, samples, onReplaced)
            : "Unknown factory preset.";

    public string ApplyRackMidiInPlace(Nota.Engine.DeviceEditTarget target, string id)
        => _byId.TryGetValue(id, out var doc)
            ? PresetService.ApplyRackMidiInPlace(doc, target)
            : "Unknown factory preset.";

    public string ApplyRackEffectInPlace(Nota.Engine.DeviceEditTarget target, string id)
        => _byId.TryGetValue(id, out var doc)
            ? PresetService.ApplyRackEffectInPlace(doc, target)
            : "Unknown factory preset.";

    public string ResetInPlace(Track track, EditHistory history, SampleProvenance samples, int deviceIndex, bool midiEffect)
        => PresetService.ResetInPlace(track, history, samples, deviceIndex, midiEffect);

    public IReadOnlyDictionary<string, float>? InstrumentParams(string id)
        => _byId.TryGetValue(id, out var doc) && doc.NamedParams is { Count: > 0 } named ? named : null;

    // Nota Consort preset helpers (see the Consort block above).
    private static (string, float)[] P(params (string, float)[] ps) => ps;
    private static (string, float)[] Cat(params (string, float)[][] parts)
    {
        var l = new List<(string, float)>();
        foreach (var p in parts) l.AddRange(p);
        return l.ToArray();
    }
    private static (string, float)[] ConsortSeq(string types, params int[] pitches)
    {
        var l = new List<(string, float)>();
        for (int s = 0; s < 16; s++)
        {
            char c = s < types.Length ? types[s] : 'n';
            l.Add(($"st{s + 1}", c switch { 'r' => 1f / 3f, 't' => 2f / 3f, '.' => 1f, _ => 0f }));
            l.Add(($"sp{s + 1}", 0.5f + (s < pitches.Length ? pitches[s] : 0) / 48f));
        }
        return l.ToArray();
    }
    private static (string, float)[] Cab(int slot, int src, int dst, float depth)
        => new[] { ($"c{slot}src", src / 63f), ($"c{slot}dst", dst / 63f), ($"c{slot}amt", 0.5f + depth / 2f) };

    private void AddFossilPresets()
    {
        Section("Pads");
        Inst("fossil", 21, "Amber choir", ("blend", .68f), ("age", .24f), ("motion", .38f));
        Inst("fossil", 21, "Glass strings", ("attack", .48f), ("blend", .9f), ("cutoff", .98f), ("age", .05f),
            ("harmonicsband5", .76f), ("strikelevel", .18f), ("width", .95f), ("release", .82f));
        Inst("fossil", 21, "Slow tide",
            ("attack", .94f), ("sustain", .92f), ("release", .9f), ("strikelevel", .03f),
            ("drift", .78f), ("motion", .93f), ("rate", .025f), ("width", 1f),
            ("taillevel", .8f), ("tailnoise", .19f), ("harmonicsband4", .8f), ("harmonicsband6", .43f),
            ("cutoff", .83f));
        Inst("fossil", 21, "Hollow choir",
            ("attack", .67f), ("release", .78f), ("blend", .5f), ("strikelevel", .06f),
            ("bodyband2", 0f), ("bodyband3", .85f), ("bodyband4", 0f), ("harmonicsband2", .08f),
            ("harmonicsband5", .95f), ("harmonicsband7", .48f), ("harmonicsnoise", .16f), ("drift", .46f),
            ("rate", .14f));

        Section("Keys");
        Inst("fossil", 21, "Dust piano", ("blend", .24f), ("age", .72f), ("motion", .12f), ("attack", .01f),
            ("decay", .28f), ("sustain", .14f), ("release", .2f), ("taillevel", .22f));
        Inst("fossil", 21, "Felt upright",
            ("blend", .19f), ("motion", .05f), ("age", .54f), ("attack", 0f),
            ("decay", .68f), ("sustain", .09f), ("release", .13f), ("strikelevel", .29f),
            ("strikelength", .06f), ("bodyband3", .14f), ("bodyband5", .02f), ("harmonicsband4", .55f),
            ("taillevel", .1f), ("cutoff", .73f));
        Inst("fossil", 21, "Reed suitcase",
            ("blend", .45f), ("attack", .01f), ("sustain", .37f), ("decay", .78f),
            ("release", .12f), ("depth", .95f), ("rate", .82f), ("shape", 0f),
            ("bodyband2", .85f), ("bodyband3", .05f), ("bodynoise", 0f), ("strikelevel", .09f),
            ("taillevel", .04f), ("cutoff", .68f));
        Inst("fossil", 21, "Ice celesta",
            ("tune", .75f), ("blend", .82f), ("attack", 0f), ("decay", .49f),
            ("sustain", .025f), ("release", .39f), ("strikenoise", .08f), ("strikelength", .05f),
            ("harmonicsband2", .08f), ("harmonicsband5", .9f), ("harmonicsband8", .69f), ("motion", .04f),
            ("cutoff", .99f), ("drift", .37f), ("taillevel", .15f));

        Section("Plucks");
        Inst("fossil", 21, "Bamboo tap",
            ("blend", .27f), ("attack", 0f), ("decay", .13f), ("sustain", 0f),
            ("release", .08f), ("strikelevel", .96f), ("strikelength", .035f), ("strikenoise", .39f),
            ("strikeband3", .99f), ("bodyband3", .86f), ("taillevel", 0f), ("motion", 0f),
            ("cutoff", .76f));
        Inst("fossil", 21, "Wire harp",
            ("blend", .74f), ("attack", 0f), ("decay", .75f), ("sustain", .02f),
            ("release", .41f), ("strikelevel", .41f), ("strikelength", .025f), ("harmonicsband6", .88f),
            ("harmonicsband8", .61f), ("cutoff", .95f), ("drift", .61f), ("tailnoise", .12f));
        Inst("fossil", 21, "Muted kalimba",
            ("blend", .36f), ("attack", .012f), ("decay", .32f), ("sustain", .03f),
            ("release", .09f), ("strikelevel", .55f), ("strikenoise", .12f), ("strikeband5", 1f),
            ("bodyband2", .03f), ("bodyband3", .1f), ("bodyband5", .89f), ("cutoff", .88f),
            ("taillevel", 0f));
        Inst("fossil", 21, "Clockwork",
            ("blend", .95f), ("attack", 0f), ("decay", .075f), ("sustain", 0f),
            ("release", .04f), ("strikenoise", .97f), ("strikelength", .02f), ("harmonicsband7", 1f),
            ("resonance", .72f), ("cutoff", .86f), ("taillevel", 0f), ("depth", .1f));

        Section("Bass");
        Inst("fossil", 21, "Velvet sub",
            ("mode", .5f), ("tune", .25f), ("blend", 0f), ("motion", 0f),
            ("width", 0f), ("drift", 0f), ("attack", .06f), ("release", .055f),
            ("cutoff", .48f), ("bodyband2", .12f), ("bodyband3", .03f), ("bodynoise", 0f),
            ("strikelevel", 0f), ("taillevel", 0f), ("volume", .91f));
        Inst("fossil", 21, "Rubber bass",
            ("mode", 1f), ("tune", .25f), ("glide", .085f), ("blend", .28f),
            ("motion", .28f), ("rate", .63f), ("attack", 0f), ("decay", .19f),
            ("sustain", .46f), ("release", .035f), ("resonance", .65f), ("cutoff", .58f),
            ("bodyband2", .89f), ("bodyband4", .58f), ("strikelevel", .21f), ("taillevel", 0f),
            ("width", .04f));
        Inst("fossil", 21, "Pick bass",
            ("mode", .5f), ("tune", .25f), ("attack", 0f), ("decay", .38f),
            ("sustain", .18f), ("release", .055f), ("strikelength", .055f), ("strikenoise", .29f),
            ("strikeband7", .91f), ("bodyband2", .59f), ("harmonicsband5", .9f), ("blend", .32f),
            ("cutoff", .8f), ("motion", .03f), ("taillevel", .04f), ("width", .12f));
        Inst("fossil", 21, "Bow pressure",
            ("tune", .25f), ("attack", .39f), ("release", .23f), ("blend", .42f),
            ("motion", .48f), ("rate", .19f), ("bodynoise", .11f), ("bodyband3", .86f),
            ("harmonicsband4", .78f), ("harmonicsband6", .56f), ("drift", .72f), ("cutoff", .65f),
            ("strikelevel", .12f), ("width", .36f));

        Section("Leads");
        Inst("fossil", 21, "Silk whistle",
            ("mode", 1f), ("glide", .17f), ("attack", .19f), ("blend", .05f),
            ("motion", .035f), ("bodyband2", .06f), ("bodyband3", .02f), ("bodyband5", .01f),
            ("bodyband4", 0f), ("strikelevel", .14f), ("taillevel", .11f), ("cutoff", .68f),
            ("width", .08f), ("release", .13f));
        Inst("fossil", 21, "Brass flare",
            ("mode", .5f), ("attack", .12f), ("decay", .24f), ("sustain", .61f),
            ("release", .15f), ("blend", .59f), ("harmonicslevel", .9f), ("harmonicsband4", .72f),
            ("harmonicsband6", .57f), ("harmonicsband8", .55f), ("cutoff", .91f), ("resonance", .32f),
            ("strikelevel", .18f), ("motion", .13f), ("width", .18f));
        Inst("fossil", 21, "Bent reed",
            ("mode", 1f), ("glide", .28f), ("blend", .61f), ("bodyband2", .04f),
            ("bodyband3", .93f), ("harmonicsband2", .06f), ("harmonicsband5", .85f), ("harmonicsband7", .74f),
            ("rate", .93f), ("drift", .62f), ("motion", .13f), ("strikelevel", .09f),
            ("taillevel", .18f), ("cutoff", .85f));
        Inst("fossil", 21, "Pulse beacon",
            ("mode", .5f), ("attack", .015f), ("release", .08f), ("blend", .52f),
            ("rate", .98f), ("depth", 1f), ("shape", 1f), ("motion", 1f),
            ("cutoff", .82f), ("harmonicsband8", .75f), ("bodyband2", .86f), ("taillevel", 0f),
            ("strikelevel", .05f));

        Section("Textures");
        Inst("fossil", 21, "Radio snow",
            ("attack", .49f), ("release", .72f), ("bodynoise", .91f), ("harmonicsnoise", .77f),
            ("tailnoise", 1f), ("taillevel", 1f), ("motion", .86f), ("rate", .09f),
            ("width", 1f), ("resonance", .66f), ("cutoff", .74f), ("depth", .8f));
        Inst("fossil", 21, "Sunken tape",
            ("age", .93f), ("attack", .58f), ("release", .89f), ("blend", .22f),
            ("motion", .71f), ("drift", 1f), ("depth", .64f), ("rate", .22f),
            ("taillevel", .98f), ("tailnoise", .29f), ("bodyband2", .7f), ("strikelevel", .08f),
            ("cutoff", .72f));
        Inst("fossil", 21, "Ember rain",
            ("blend", .82f), ("attack", 0f), ("decay", .27f), ("sustain", .08f),
            ("release", .8f), ("strikenoise", .98f), ("strikelength", .09f), ("taillevel", 1f),
            ("tailnoise", .9f), ("taillength", .03f), ("harmonicsband8", 1f), ("width", 1f),
            ("cutoff", .97f));
        Inst("fossil", 21, "Afterimage",
            ("attack", .26f), ("release", 1f), ("sustain", .9f), ("strikelevel", 0f),
            ("bodylevel", .25f), ("harmonicslevel", .21f), ("taillevel", 1f), ("tailnoise", .035f),
            ("tailband2", .13f), ("tailband5", .96f), ("tailband7", .73f), ("taillength", 1f),
            ("drift", .81f), ("rate", .07f), ("width", 1f), ("cutoff", .94f));
    }

    private void Inst(string group, int kind, string name, params (string Id, float Value)[] ps)
        => Add(group, name, "builtin-instrument", kind, isInstrument: true, isMidi: false, ps);

    // A Nota Grain preset that loads its own factory source (GrainSources id) with its params.
    private void Grain(string name, string source, params (string Id, float Value)[] ps)
    {
        Inst("grain", 10, name, ps);
        _byId["grain/" + name].GrainSource = source;
    }

    // A Nota Mosaic preset that loads one of the factory multisamples (MosaicSources id).
    private void Mos(string name, string source, params (string Id, float Value)[] ps)
    {
        Inst("mosaic", MosaicModel.Kind, name, ps);
        _byId["mosaic/" + name].MosaicSource = source;
    }

    // A Nota Twin matrix route in slot `slot` (7..64; 1–6 hold Init's expression routes) for
    // Tw(): the source by name and the destination as "Morph" / "Pitch" / "Vibrato" / … or a side
    // param id ("ldcut"), depth −1..1 on side A (side B copies it unless Tw's `b` sets "mNamt").
    private static (string Id, float Value)[] Rt(int slot, string source, string destination, float depth)
    {
        int src = System.Array.IndexOf(Nota.Application.Twin.TwinMatrix.Sources, source);
        int dst = destination switch { "Morph" => 1, "Pitch" => 2, "Osc 1 pitch" => 3, "Osc 2 pitch" => 4, "Vibrato" => 5,
            _ => Nota.Application.Twin.TwinMatrix.DestinationOfSide(destination) };
        if (src <= 0 || dst <= 0) throw new System.ArgumentException($"Twin route {source} → {destination}");
        return new[] { ($"lo.m{slot}.src", src / 63f), ($"lo.m{slot}.dst", dst / 255f), ($"m{slot}amt", 0.5f + 0.5f * depth) };
    }

    // Nota Twin's patch-wide params (no part, no side), and the sequencer's ("seq.*", "arp.*").
    private static readonly HashSet<string> TwinGlobals = new() { "mode", "splitkey", "share", "voices", "padx", "pady", "padz", "bendrange" };

    // A Nota Twin preset that plays its own pattern (pattern 1, the sequencer on): `rows` in
    // TwinPatterns' text form; `motion` puts a lane on a param (its index, one value per row).
    private void TwSeq(string name, (string Id, float Value)[] a, (string Id, float Value)[] b, string[] rows,
        (int Param, bool Smooth, float[] Values)? motion = null)
    {
        Tw(name, Cat(P(("seq.on", 1f)), a), b);
        var set = new Nota.Application.Twin.TwinPatterns.Pattern[Nota.Application.Twin.TwinPatterns.Patterns];
        for (int i = 0; i < set.Length; i++) set[i] = new Nota.Application.Twin.TwinPatterns.Pattern();
        set[0].Length = rows.Length;
        for (int k = 0; k < rows.Length; k++)
            set[0].Steps[k] = Nota.Application.Twin.TwinPatterns.ParseStep(rows[k], out var err)
                ?? throw new System.ArgumentException($"Twin preset {name}, row {k + 1}: {err}");
        if (motion is { } m)
        {
            set[0].Lanes[0].Target = m.Param;
            set[0].Lanes[0].Smooth = m.Smooth;
            for (int k = 0; k < m.Values.Length && k < rows.Length; k++) set[0].Lanes[0].Values[k] = (ushort)System.Math.Round(m.Values[k] * 65534);
        }
        _byId["twin/" + name].StateBase64 = System.Convert.ToBase64String(Nota.Application.Twin.TwinPatterns.StateWithPatterns(set));
    }

    // A Nota Twin preset for the Lower part: side A, and side B = A with `b` laid over it.
    // Bare ids are side params; "lo.*" ids are the part's side-less params (specs/055).
    private void Tw(string name, (string Id, float Value)[] a, (string Id, float Value)[] b)
        => Inst("twin", 18, name, TwPart("lo.", a, b).ToArray());

    // One part's params for Tw / TwParts: `a` is side A, side B = A with `b` laid over it; "lo.*"
    // ids are the part's side-less params (renamed to `part`), other dotted ids and the patch-wide
    // ones pass through.
    private static List<(string Id, float Value)> TwPart(string part, (string Id, float Value)[] a, (string Id, float Value)[] b)
    {
        var all = new List<(string Id, float Value)>();
        var side = new Dictionary<string, float>();
        foreach (var (id, v) in a)
            if (id.StartsWith("lo.", System.StringComparison.Ordinal)) all.Add((part + id[3..], v));
            else if (id.Contains('.') || TwinGlobals.Contains(id)) all.Add((id, v));
            else { all.Add((part + "a." + id, v)); side[id] = v; }
        foreach (var (id, v) in b) side[id] = v;
        foreach (var (id, v) in side) all.Add((part + "b." + id, v));
        return all;
    }

    // A two-part Nota Twin preset (US9): `globals` sets the layout ("mode", "splitkey", "share", …),
    // then each part as Tw() writes the Lower — side A, and B = A with its overlay. In the Upper's
    // lists "lo.*" ids name the Upper's own side-less params.
    private void TwParts(string name, (string Id, float Value)[] globals,
        (string Id, float Value)[] lowerA, (string Id, float Value)[] lowerB, (string Id, float Value)[] upperA, (string Id, float Value)[] upperB)
    {
        var all = new List<(string Id, float Value)>(globals);
        all.AddRange(TwPart("lo.", lowerA, lowerB));
        all.AddRange(TwPart("up.", upperA, upperB));
        Inst("twin", 18, name, all.ToArray());
    }

    private void Fx(string group, int kind, string name, params (string Name, float Value)[] ps)
        => Add(group, name, "builtin-effect", kind, isInstrument: false, isMidi: false, ps);

    // Nota Shutter pattern preset: `steps` in eighths ('0'..'8'), 8 / 16 / 32 of them; Volume target,
    // 1 Bar, Sync, full depth and no lookahead unless `ps` says otherwise.
    private void Pat(string name, string steps, params (string Name, float Value)[] ps)
    {
        var all = new List<(string Name, float Value)>
        {
            ("Pattern Target", 0.5f), ("Pattern Rate", 0.5f), ("Pattern Sync", 1f), ("Pattern Depth", 1f), ("Lookahead", 0f),
            ("Pattern Steps", steps.Length switch { 8 => 0f, 32 => 1f, _ => 0.5f }),
        };
        for (int k = 0; k < steps.Length; k++) all.Add(($"Step {k + 1}", (steps[k] - '0') / 8f));
        foreach (var p in ps) { all.RemoveAll(a => a.Name == p.Name); all.Add(p); }
        Fx("shutter", 19, name, all.ToArray());
    }

    // Nota Level in units → normalized pairs (see the Level block above).
    private void Lv(string name, float targetLufs, int scale, bool fast = false, float window = 6, float maxG = 12, bool safe = true,
        float ceil = -1, float trim = 0, float? manual = null)
    {
        var ps = new List<(string, float)>
        {
            ("Target", Math.Clamp((targetLufs + 36f) / 36f, 0f, 1f)), ("Scale", scale / 2f), ("Response", fast ? 0f : 1f),
            ("Window", (float)(Math.Log(Math.Clamp(window, 0.4f, 10f) / 0.4) / Math.Log(25))), ("Max Gain", maxG / 24f),
            ("Safe", safe ? 1f : 0f), ("Ceiling", (ceil + 6f) / 6f), ("Trim", 0.5f + trim / 24f),
            ("Auto", manual is null ? 1f : 0f), ("Gain", 0.5f + (manual ?? 0f) / 48f),
        };
        Fx("autogain", 18, name, ps.ToArray());
    }

    // Nota Flanger waveforms and Sync divisions (Flanger::kDivNames), and its presets in units.
    private const int FSine = 0, FTri = 1, FSaw = 2;
    private static readonly string[] FlDivs = { "2/1", "1/1", "1/2", "1/4D", "1/4", "1/4T", "1/8", "1/8T", "1/16" };

    private void Fl(string name, int wave, float delayMs, float depth, float fb, float mix, float stereoDeg, float hz = 0.2f, string? div = null)
    {
        int d = div is null ? 1 : Array.IndexOf(FlDivs, div);
        if (d < 0) throw new ArgumentException($"unknown Flanger division {div}");
        Fx("flanger", 23, name,
            ("Rate", (float)(Math.Log(Math.Clamp(hz, 0.02f, 8f) / 0.02) / Math.Log(400))),
            ("Delay", (float)(Math.Log(Math.Clamp(delayMs, 0.1f, 8f) / 0.1) / Math.Log(80))),
            ("Depth", depth), ("Feedback", 0.5f + Math.Clamp(fb, -0.95f, 0.95f) / 1.9f), ("Mix", mix),
            ("Waveform", wave / 2f), ("Sync", div is null ? 0f : 1f), ("Division", d / 8f), ("Stereo", stereoDeg / 180f));
    }

    // Nota Phaser Sync divisions (Phaser::kDivNames) and stage counts, and its presets in units.
    private static readonly string[] PhDivs = { "4/1", "2/1", "1/1", "1/2", "1/4D", "1/4", "1/4T", "1/8", "1/16" };
    private static readonly int[] PhStages = { 2, 4, 6, 8, 12 };

    private void Ph(string name, int stages, int wave, float centerHz, float depth, float fb, float mix, float stereoDeg, float hz = 0.4f, string? div = null)
    {
        int d = div is null ? 2 : Array.IndexOf(PhDivs, div);
        if (d < 0) throw new ArgumentException($"unknown Phaser division {div}");
        int st = Array.IndexOf(PhStages, stages);
        if (st < 0) throw new ArgumentException($"Phaser stages must be 2, 4, 6, 8 or 12 ({stages})");
        Fx("phaser", 24, name,
            ("Rate", (float)(Math.Log(Math.Clamp(hz, 0.02f, 8f) / 0.02) / Math.Log(400))),
            ("Center", (float)(Math.Log(Math.Clamp(centerHz, 50f, 5000f) / 50.0) / Math.Log(100))),
            ("Depth", depth), ("Feedback", 0.5f + Math.Clamp(fb, -0.95f, 0.95f) / 1.9f), ("Mix", mix),
            ("Waveform", wave / 2f), ("Sync", div is null ? 0f : 1f), ("Division", d / 8f), ("Stereo", stereoDeg / 180f),
            ("Stages", st / 4f));
    }

    // Nota Chorus modes and Sync divisions (Chorus::kModeNames / kDivNames), and its presets in units.
    private const int CClassic = 0, CEnsemble = 1, CVibrato = 2;
    private static readonly string[] ChDivs = { "4/1", "2/1", "1/1", "1/2", "1/4", "1/4T", "1/8", "1/8T", "1/16" };

    private void Ch(string name, int mode, float amount, float fb, float widthPct, float mix, float offsetDeg, float hz = 0.8f,
        string? div = null, float hpHz = 0, float warmth = 0)
    {
        int d = div is null ? 2 : Array.IndexOf(ChDivs, div);
        if (d < 0) throw new ArgumentException($"unknown Chorus division {div}");
        Fx("chorus", 25, name,
            ("Rate", (float)(Math.Log(Math.Clamp(hz, 0.02f, 8f) / 0.02) / Math.Log(400))),
            ("Mode", mode / 2f), ("Sync", div is null ? 0f : 1f), ("Division", d / 8f), ("Offset", offsetDeg / 180f),
            ("HPF", hpHz <= 0 ? 0f : (float)(Math.Log(Math.Clamp(hpHz, 20f, 2000f) / 20.0) / Math.Log(100))),
            ("Amount", amount), ("Feedback", 0.5f + Math.Clamp(fb, -0.9f, 0.9f) / 1.8f), ("Width", widthPct / 200f),
            ("Warmth", warmth), ("Mix", mix));
    }

    // Nota Vocoder carriers (Vocoder::CarrierInput / Saw / Noise) and its presets in units.
    private const int VSaw = 0, VNoise = 1, VTrack = 2;

    private void Vo(string name, int bands = 16, float lowHz = 80, float highHz = 8000, float q = 5f, int formant = 0,
        float attack = 2f, float release = 40f, int carrier = VSaw, float tilt = 3f, int pitch = 36,
        float unvoiced = 0.35f, float mix = 1f)
    {
        static float Exp(float v, double lo, double hi) => (float)(Math.Log(Math.Clamp(v, lo, hi) / lo) / Math.Log(hi / lo));
        Fx("vocoder", 26, name,
            ("Bands", (Math.Clamp(bands, 8, 32) - 8) / 24f), ("Low", Exp(lowHz, 20, 1000)), ("High", Exp(highHz, 2000, 20000)),
            ("Q", (Math.Clamp(q, 1f, 10f) - 1f) / 9f), ("Formant", 0.5f + Math.Clamp(formant, -12, 12) / 24f),
            ("Attack", Exp(attack, 0.5, 100)), ("Release", Exp(release, 5, 1000)), ("Mod gain", 0.5f),
            ("Carrier", carrier / 2f), ("Tilt", 0.5f + Math.Clamp(tilt, -12f, 12f) / 24f), ("Pitch", Math.Clamp(pitch, 0, 84) / 84f),
            ("Unvoiced", unvoiced), ("Mix", mix), ("Gain", 0.5f), ("Hold", 0f));
    }

    // Nota Forge stage types (the S* Type step, × 1/5).
    private const int FTube = 0, FDiode = 1, FTape = 2, FFuzz = 3, FDigital = 4, FFold = 5;

    // Nota Forge globals in units → normalized pairs (see the Forge block above).
    private static (string Name, float Value)[] FgG(float amountDb, int routing = 0, float wet = 100, float outDb = 0, float lfo = 0,
        float env = 0, int div = 3, float freeHz = 0, int os = 0)
    {
        var ps = new List<(string, float)>
        {
            ("Amount", amountDb / 30f), ("Routing", routing / 3f), ("Wet", wet / 100f), ("Output", 0.5f + outDb / 48f),
            ("LFO Drive", lfo / 100f), ("Env Tone", env / 100f), ("Oversampling", os / 3f),
            ("Tone", 0.5f), ("Bias", 0.5f), ("Width", 0.5f),
        };
        if (freeHz > 0) { ps.Add(("LFO Sync", 0f)); ps.Add(("LFO Rate", MathF.Log(freeHz / 0.05f) / MathF.Log(400f))); }
        else { ps.Add(("LFO Sync", 1f)); ps.Add(("LFO Rate", div / 7f)); }
        return ps.ToArray();
    }

    // A Nota Forge stage for Forge(…): number 1..3, type, drive %, out dB, feedback %, bias %, tone dB, width %.
    private static (int N, int Type, float Drive, float OutDb, float Fb, float Bias, float Tone, float Width) FgS(int n, int type, float drive,
        float outDb = 0, float fb = 0, float bias = 0, float tone = 0, float width = 100) => (n, type, drive, outDb, fb, bias, tone, width);

    // Every stage is spelled out: the ones named are on as given, the rest are off — so a preset
    // never inherits the default stages.
    private void Forge(string name, (string Name, float Value)[] globals, params (int N, int Type, float Drive, float OutDb, float Fb, float Bias, float Tone, float Width)[] stages)
    {
        var ps = new List<(string, float)>(globals);
        var used = new bool[4];
        foreach (var st in stages)
        {
            used[st.N] = true;
            string p = "S" + st.N + " ";
            ps.Add((p + "On", 1f)); ps.Add((p + "Type", st.Type / 5f)); ps.Add((p + "Drive", st.Drive / 100f));
            ps.Add((p + "Out", 0.5f + st.OutDb / 24f)); ps.Add((p + "FB", st.Fb / 100f)); ps.Add((p + "Bias", 0.5f + st.Bias / 200f));
            ps.Add((p + "Tone", 0.5f + st.Tone / 24f)); ps.Add((p + "Width", st.Width / 200f));
        }
        for (int n = 1; n <= 3; n++) if (!used[n]) ps.Add(("S" + n + " On", 0f));
        Fx("forge", 17, name, ps.ToArray());
    }

    // Nota EQ-3 in the Isolator law — names Range, so it isn't read as a pre-Range preset.
    private void Eq3(string name, params (string Name, float Value)[] ps)
        => Fx("eq3", 16, name, [("Range", 1f), .. ps]);

    // A Nota EQ-8 band for Eq8(…): number 1..8, type, Hz, dB, Q, slope (cuts), channel.
    private static (int N, int Type, float Hz, float Db, float Q, int Slope, int Ch) B(int n, int type, float hz, float db, float q,
        int slope = 0, int ch = 0) => (n, type, hz, db, q, slope, ch);

    private void Eq8(string name, params (int N, int Type, float Hz, float Db, float Q, int Slope, int Ch)[] bands)
        => Eq8(name, [], bands);

    // Every band is spelled out: the ones named are on as given, the rest are switched off — so a
    // preset never inherits the default bands. Globals (Scale, Output, Auto Gain) are extra pairs.
    private void Eq8(string name, (string Name, float Value)[] globals, params (int N, int Type, float Hz, float Db, float Q, int Slope, int Ch)[] bands)
    {
        var ps = new List<(string, float)>(globals);
        var used = new bool[9];
        foreach (var b in bands)
        {
            used[b.N] = true;
            ps.Add(($"{b.N} On", 1f)); ps.Add(($"{b.N} Type", b.Type)); ps.Add(($"{b.N} Freq", b.Hz));
            ps.Add(($"{b.N} Gain", b.Db)); ps.Add(($"{b.N} Q", b.Q)); ps.Add(($"{b.N} Slope", b.Slope)); ps.Add(($"{b.N} Channel", b.Ch));
        }
        for (int n = 1; n <= 8; n++) if (!used[n]) ps.Add(($"{n} On", 0f));
        Fx("eq", 0, name, ps.ToArray());
    }

    // A Nota Scale preset: a preset scale (0..9) or a Custom set of degrees above the root.
    private void Scl(string name, int root, int scale = 10, int[]? degrees = null, int fold = 0, int lo = 0, int hi = 127,
                     int transpose = 0, bool follow = false)
    {
        var ps = new List<(string, float)> { ("Root", root), ("Scale", degrees is null ? scale : 10), ("Fold", fold),
            ("Range Low", lo), ("Range High", hi), ("Transpose", transpose), ("Follow Key", follow ? 1 : 0) };
        // The Custom notes: the listed degrees, or (for a preset scale) the major default.
        int[] mask = degrees ?? new[] { 0, 2, 4, 5, 7, 9, 11 };
        for (int d = 0; d < 12; d++) ps.Add(($"Mask {d}", System.Array.IndexOf(mask, d) >= 0 ? 1 : 0));
        Midi("scale", 2, name, ps.ToArray());
    }

    // A Nota Chord preset: every slot is written (shifts listed in order are switched on, the rest off).
    private void Chord(string name, int[] shifts, float strum = 0, float spread = 0, bool keepRoot = true, bool fold = false,
                       int key = 0, bool minor = false, int[]? vel = null)
    {
        var ps = new List<(string, float)>();
        for (int v = 0; v < 6; v++)
        {
            bool on = v < shifts.Length;
            ps.Add(($"Voice {v + 1}", on ? shifts[v] : 0));
            ps.Add(($"On {v + 1}", on ? 1 : 0));
            ps.Add(($"Vel {v + 1}", vel is not null && v < vel.Length ? vel[v] : 0));
        }
        ps.Add(("Strum", strum)); ps.Add(("Spread", spread));
        ps.Add(("Keep Root", keepRoot ? 1 : 0)); ps.Add(("Fold", fold ? 1 : 0));
        ps.Add(("Fold Key", key)); ps.Add(("Fold Mode", minor ? 1 : 0));
        Midi("chord", 1, name, ps.ToArray());
    }

    // A Nota Arp preset: globals by name + optional per-step Groove lanes ("Vel N", "Len N", …).
    private void Arp(string name, Dictionary<string, float> g, float[]? vel = null, float[]? len = null, float[]? chn = null,
                     int[]? rat = null, int[]? trn = null, string? steps = null)
    {
        var ps = g.Select(kv => (kv.Key, kv.Value)).ToList();
        void Lane(string prefix, IEnumerable<float>? vals) { if (vals is null) return; int i = 1; foreach (var v in vals) ps.Add(($"{prefix} {i++}", v)); }
        Lane("Vel", vel); Lane("Len", len); Lane("Chn", chn);
        Lane("Rat", rat?.Select(v => (float)v)); Lane("Trn", trn?.Select(v => (float)v));
        Lane("On", steps?.Select(c => c == 'x' ? 1f : 0f));
        Midi("arp", 0, name, ps.ToArray());
    }

    // A Nota Length preset (MIDI kind 3); every sound param is named so switching presets is exact.
    private void Len(string name, int mode, int div = 2, float ms = 250, float pct = 100, int trig = 0,
        float vel = 0, float key = 0, float rnd = 0, bool legato = false, bool clip = false)
        => Midi("notelength", 3, name, ("Mode", mode), ("Division", div), ("Ms", ms), ("Percent", pct), ("Trigger", trig),
            ("Vel to Len", vel), ("Key to Len", key), ("Random", rnd), ("Legato", legato ? 1 : 0), ("Clip Limit", clip ? 1 : 0), ("Gate", 1));

    // A Nota Velocity preset (MIDI kind 4) in musical units; every sound param is named so switching
    // presets is exact.
    private void Vel(string name, int mode = 0, float drive = 1f, int value = 100, int lo = 1, int hi = 127, int rnd = 0, int dir = 0)
        => Midi("velocity", 4, name, ("Mode", mode), ("Drive", drive), ("Fixed", value / 127f), ("Out Low", lo / 127f), ("Out High", hi / 127f),
            ("Random", rnd > 0 ? rnd / 64f : 0.25f), ("Random Dir", dir), ("Random On", rnd > 0 ? 1 : 0));

    // A Nota Random preset (MIDI kind 5); every sound param is named so switching presets is exact.
    // seed > 0 locks the roll on that seed (bar 0's roll repeats every bar).
    private void Rnd(string name, float chance, float note = 0, float vel = 0, float time = 0, float skip = 0, float oct = 0,
        int dist = 0, int rate = 0, bool scale = false, int seed = 0)
    {
        var ps = new List<(string, float)>
        {
            ("Chance", chance), ("Note Range", note), ("Vel Amt", vel), ("Time Amt", time), ("Skip", skip), ("Oct Amt", oct),
            ("Dist", dist), ("Rate", rate), ("Stay In Scale", scale ? 1 : 0), ("Locked", seed > 0 ? 1 : 0),
        };
        if (seed > 0) { ps.Add(("Seed", seed)); ps.Add(("Lock Bar", 0)); }
        Midi("random", 5, name, ps.ToArray());
    }

    private void Midi(string group, int kind, string name, params (string Name, float Value)[] ps)
        => Add(group, name, "builtin-midi-effect", kind, isInstrument: false, isMidi: true, ps);

    /// <summary>Files the presets that follow into a browser folder inside their device.</summary>
    private void Section(string name) { _section = name; _sectionPending = true; }

    // Volt folders for the ported patches, and new names where Volt already has one.
    private static readonly Dictionary<string, string> PortFolder = new()
    {
        ["synth/Pads"] = "Pads", ["synth/Bass"] = "Bass", ["synth/Leads"] = "Leads",
        ["synth/Keys & Plucks"] = "Keys & Plucks", ["synth/Bells & Mallets"] = "Bells & Mallets",
        ["synth/Textures & FX"] = "Textures & FX",
        ["bass/Sub"] = "Sub Bass", ["bass/Analog"] = "Analog Bass", ["bass/Acid"] = "Acid",
        ["bass/Growl & Wobble"] = "Growl & Wobble", ["bass/Electric"] = "Electric Bass",
    };
    private static readonly Dictionary<string, string> PortName = new()
    {
        ["synth/Warm Pad"] = "Velvet Pad", ["synth/Glass Pad"] = "Crystal Pad", ["synth/Choir Pad"] = "Vox Pad",
        ["synth/Rubber Bass"] = "Bouncy Bass", ["synth/Acid Bass"] = "Saw Acid", ["synth/Growl Bass"] = "Unison Growl",
        ["synth/Bright Lead"] = "Bright Saw Lead", ["synth/Super Saw"] = "Super Saw 7", ["synth/Solo Lead"] = "Mono Lead",
        ["synth/Soft Pluck"] = "Tri Pluck",
        ["bass/Reese Bass"] = "Deep Reese", ["bass/Growl Bass"] = "Pulse Growl", ["bass/Wobble Bass"] = "LFO Wobble",
    };

    private void PortToVolt()
    {
        var sources = _all.Where(e => e.Info.IsInstrument && (e.Info.BuiltinKind == 0 || e.Info.BuiltinKind == 7)).ToList();
        foreach (var (info, doc) in sources)
        {
            if (info.Category.Length == 0) continue;                 // Init: Volt has its own
            string group = info.BuiltinKind == 0 ? "synth" : "bass";
            string name = PortName.TryGetValue(group + "/" + info.DisplayName, out var n) ? n : info.DisplayName;
            if (_byId.ContainsKey("volt/" + name))
                throw new System.InvalidOperationException($"Ported preset name '{name}' is already a Volt preset.");
            Section(PortFolder[group + "/" + info.Category]);
            Inst("volt", 6, name, info.BuiltinKind == 0 ? VoltPort.FromSynth(doc.NamedParams!) : VoltPort.FromBass(doc.NamedParams!));
        }
    }

    private void Add(string group, string name, string type, int kind, bool isInstrument, bool isMidi, (string Key, float Value)[] ps)
    {
        // A new device starts unfiled unless a Section was declared right before it.
        if (group != _sectionGroup && !_sectionPending) _section = "";
        _sectionGroup = group;
        _sectionPending = false;
        string id = group + "/" + name;
        var map = new Dictionary<string, float>(ps.Length);
        foreach (var (key, value) in ps) map[key] = value;
        var doc = new PresetDocument { DisplayName = name, Type = type, BuiltinKind = kind, NamedParams = map };
        var info = new FactoryPresetInfo(id, name, isInstrument, kind, isMidi, _section);
        _all.Add((info, doc));
        _byId[id] = doc;
        _infoById[id] = info;
    }
}
