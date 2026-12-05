// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The demo song (nota#124, specs/122-demo-project): "Night Drive", 124 BPM in A minor, 33 bars
// in four sections. Help → Open demo project and the start window open it, so a first launch
// has something to play and take apart. It follows the song the manual's screenshots are
// taken with (nota-docs shots/app/Demo.cs) — its name, tempo and key, a Rhythm group of drums
// and bass, keys, a lead hook, Intro/Verse/Drop scenes — with a pad on Nota Pentad where that
// one has generated audio, so the app and the manual show the same song.
//
// Everything in it ships with Nota: a factory drum kit (synthesized from its recipe) on a Drum
// Rack, factory presets on Nota Volt, Nota Keys and Nota Pentad, and the new-project Reverb and
// Delay returns. Nothing is read from outside the app, so it sounds the same everywhere and
// carries no third-party material. It is built from the same edits as working by hand (like
// ProjectTemplate) and opens untitled, with nothing to undo: saving it asks where, so it never
// writes over itself. The notes are written here; the names are the song's own content and
// stay English (a project never changes with the interface language).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Nota.Application.Localization;
using Nota.Application.Samples;

namespace Nota.Infrastructure;

public static class DemoProject
{
    /// <summary>The song's name: the window title until it is saved, and the suggested file name.</summary>
    public const string Name = "Night Drive";
    public const double Bpm = 124;
    public const int BeatsPerBar = 4;

    /// <summary>The project key (Transport KEY cell): A minor.</summary>
    public static int KeyCode => new MusicalKey(9, KeyMode.Minor).Code;

    /// <summary>The factory kit on the Drum Rack: an 80s drum machine with a gated snare.</summary>
    public const string Kit = "linnwood";

    // The factory presets the parts play (FactoryPresetCatalog ids: instrument folder / name).
    internal const string BassPreset = "volt/Fat Bass", KeysPreset = "keys/Late Night Case",
        PadPreset = "pentad/Warm Pad", LeadPreset = "volt/Solo Lead";

    /// <summary>The arrangement: four sections, the last one ending on a held A minor bar.</summary>
    public static IReadOnlyList<SectionInfo> Sections { get; } = new SectionInfo[]
    {
        new(0, 8 * BeatsPerBar, "Intro"),
        new(8 * BeatsPerBar, 8 * BeatsPerBar, "Verse"),
        new(16 * BeatsPerBar, 8 * BeatsPerBar, "Drop"),
        new(24 * BeatsPerBar, 9 * BeatsPerBar, "Outro"),
    };

    /// <summary>The Session scenes, one per section, each a loop of that section's parts.</summary>
    public static IReadOnlyList<string> Scenes { get; } = new[] { "Intro", "Verse", "Drop", "Outro" };

    // The mix (track volume as a linear gain, sends to return A "Reverb" and B "Delay").
    private const float DrumsLevel = 0.95f, BassLevel = 1f, KeysLevel = 0.33f, PadLevel = 0.15f, LeadLevel = 1f;

    /// <summary>Builds the song on a freshly reset engine and makes it the undo baseline. Returns
    /// "" or the first thing that couldn't be loaded (the rest of the song is still built).</summary>
    public static string Apply(IAudioEngine engine, IFactoryPresets presets, IDrumKits kits)
    {
        var warnings = new List<string>();
        engine.SetBpm(Bpm);
        engine.SetTimeSignature(BeatsPerBar, 4);

        int drums = Drums(engine, kits, warnings);
        int bass = Instrument(engine, presets, engine.AddVoltSynthTrack(), BassPreset, "Bass", warnings);
        int keys = Instrument(engine, presets, engine.AddKeysTrack(), KeysPreset, "Keys", warnings);
        int pad = Instrument(engine, presets, engine.AddPentadTrack(), PadPreset, "Pad", warnings);
        int lead = Instrument(engine, presets, engine.AddVoltSynthTrack(), LeadPreset, "Lead", warnings);
        ProjectTemplate.AddReturns(engine);

        // Intro: keys, the pad fading in, hats from bar 5. Verse: the beat and the bass, a tom
        // fill into the Drop. Drop: the full beat, the bass in octaves, the hook. Outro: the
        // hook again over hats, then keys, pad and lead resolve on A minor.
        if (drums > 0)
        {
            engine.SetTrackName(drums, "Drums");
            Clip(engine, drums, 4, 4, Hats(4), "Hats");
            Clip(engine, drums, 8, 8, Beat(8, fill: true), "Beat");
            Clip(engine, drums, 16, 8, FullBeat(8), "Full beat");
            Clip(engine, drums, 24, 4, Hats(4), "Hats");
            engine.SetTrackVolume(drums, DrumsLevel);
        }
        Clip(engine, bass, 8, 8, BassRoots(8), "Bass");
        Clip(engine, bass, 16, 8, BassOctaves(8), "Bass");
        Clip(engine, bass, 24, 9, BassHeld(8, ending: true), "Bass");
        for (int section = 0; section < 4; section++)
        {
            bool last = section == 3;
            int bars = last ? 9 : 8;
            Clip(engine, keys, section * 8, bars, Chords(8, KeysVelocity, 3.9, ending: last), "Chords");
            Clip(engine, pad, section * 8, bars, Chords(8, PadVelocity, 4.0, ending: last), "Pad");
        }
        Clip(engine, lead, 16, 8, Hook(0.8f, ending: false), "Hook");
        Clip(engine, lead, 24, 9, Hook(0.62f, ending: true), "Hook");

        engine.SetTrackVolume(bass, BassLevel);
        engine.SetTrackVolume(keys, KeysLevel);
        engine.SetTrackVolume(pad, PadLevel);
        engine.SetTrackVolume(lead, LeadLevel);
        engine.SetTrackSend(keys, 0, 0.25f);
        engine.SetTrackSend(pad, 0, 0.35f);
        engine.SetTrackSend(lead, 0, 0.2f);
        engine.SetTrackSend(lead, 1, 0.3f);

        // The pad's Volume lane: it swells in over the first four bars, then holds its level.
        int lane = engine.AddAutomationLane(pad, AutomationTarget.Volume, -1, -1);
        if (lane >= 0)
            engine.SetAutomationPoints(pad, lane, new[]
            {
                new AutomationPoint(0, 0f, 0.6f), new AutomationPoint(4 * BeatsPerBar, PadLevel),
            });

        // The rhythm section as a group (drums and bass), as a mix would have it.
        if (drums > 0)
        {
            int group = engine.CreateGroup(new[] { drums, bass });
            if (group > 0) engine.SetTrackName(group, "Rhythm");
        }

        engine.SetSections(Sections, checkpoint: false);
        BuildScenes(engine, drums, bass, keys, pad, lead);

        engine.SetPanLaw(PanLaw.Stereo, checkpoint: false);
        engine.ClearUndoHistory();
        return warnings.Count == 0 ? "" : warnings[0];
    }

    // The Drum Rack with the factory kit. A kit's samples are written to disk the first time it
    // is used, and that can fail (a full disk, a data folder that can't be written): render it
    // before the track exists, so a failure leaves no empty rack and the song is built without
    // drums. Returns the track id, or -1.
    private static int Drums(IAudioEngine engine, IDrumKits kits, List<string> warnings)
    {
        try
        {
            kits.EnsureRendered(Kit);
            int track = kits.CreateTrack(engine, Kit, out var warning);
            if (warning.Length > 0) warnings.Add(warning);
            return track;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or AggregateException)
        {
            string name = kits.All().Where(k => k.Id == Kit).Select(k => k.Name).FirstOrDefault() ?? Kit;
            warnings.Add(Loc.F("common.couldnt_load", name));
            return -1;
        }
    }

    // A built-in instrument with a factory preset, named on the device as the browser names it.
    private static int Instrument(IAudioEngine engine, IFactoryPresets presets, int track, string presetId, string name, List<string> warnings)
    {
        engine.SetTrackName(track, name);
        string warning = presets.ApplyInPlace(engine, presetId, track, -1);
        if (warning.Length > 0) warnings.Add(warning);
        else engine.SetDevicePresetTag(track, PresetSurface.Instrument, -1, presetId, presetId[(presetId.IndexOf('/') + 1)..]);
        return track;
    }

    private static void Clip(IAudioEngine engine, int track, int bar, int bars, NotaNote[] notes, string name)
    {
        int clip = engine.AddMidiClip(track, bar * BeatsPerBar, bars * BeatsPerBar);
        if (clip < 0) return;
        engine.SetClipNotes(track, clip, notes);
        engine.SetClipName(track, clip, name);
    }

    // Four scenes, one per section, holding that section's parts as four-bar loops (the hook
    // as its eight bars): launch them in order and the Session plays the song.
    private static void BuildScenes(IAudioEngine engine, int drums, int bass, int keys, int pad, int lead)
    {
        while (engine.SceneCount < Scenes.Count) engine.AddScene();
        for (int s = 0; s < Scenes.Count; s++) engine.SetSceneName(s, Scenes[s]);
        void Slot(int track, int scene, NotaNote[] notes, string name, int bars)
        {
            if (track <= 0) return;
            engine.AddSessionMidiClip(track, scene, bars * BeatsPerBar);
            engine.SetSessionNotes(track, scene, notes);
            engine.SetSessionClipName(track, scene, name);
        }
        for (int s = 0; s < Scenes.Count; s++)
        {
            Slot(keys, s, Chords(4, KeysVelocity, 3.9, ending: false), "Chords", 4);
            Slot(pad, s, Chords(4, PadVelocity, 4.0, ending: false), "Pad", 4);
        }
        Slot(drums, 1, Beat(4, fill: false), "Beat", 4);
        Slot(bass, 1, BassRoots(4), "Bass", 4);
        Slot(drums, 2, FullBeat(4), "Full beat", 4);
        Slot(bass, 2, BassOctaves(4), "Bass", 4);
        Slot(lead, 2, Hook(0.8f, ending: false), "Hook", 8);
        Slot(drums, 3, Hats(4), "Hats", 4);
        Slot(lead, 3, Hook(0.62f, ending: false), "Hook", 8);
    }

    // ── the notes ───────────────────────────────────────────────────────────────────────────

    private const float KeysVelocity = 0.62f, PadVelocity = 0.7f;

    // Am · F · C · G, a bar each, voiced close around middle C so the chords move by step.
    private static readonly int[][] Progression =
    {
        new[] { 57, 60, 64 },   // A minor: A3 C4 E4
        new[] { 57, 60, 65 },   // F major: A3 C4 F4
        new[] { 55, 60, 64 },   // C major: G3 C4 E4
        new[] { 55, 59, 62 },   // G major: G3 B3 D4
    };

    // The chords' roots for Fat Bass, which plays an octave down (A1 · F1 · C2 · G1).
    private static readonly int[] Roots = { 45, 41, 48, 43 };

    private static NotaNote N(int pitch, double start, double length, float velocity) => new(pitch, start, length, velocity);

    private static NotaNote[] Chords(int bars, float velocity, double length, bool ending)
    {
        var notes = new List<NotaNote>();
        for (int bar = 0; bar < bars; bar++)
            foreach (int pitch in Progression[bar % 4]) notes.Add(N(pitch, bar * BeatsPerBar, length, velocity));
        if (ending)
            foreach (int pitch in Progression[0]) notes.Add(N(pitch, bars * BeatsPerBar, BeatsPerBar, velocity));
        return notes.ToArray();
    }

    // Straight eighths on the root, the downbeats leaning in.
    private static NotaNote[] BassRoots(int bars)
    {
        var notes = new List<NotaNote>();
        for (int bar = 0; bar < bars; bar++)
            for (int e = 0; e < 8; e++)
                notes.Add(N(Roots[bar % 4], bar * BeatsPerBar + e * 0.5, 0.45, e % 2 == 0 ? 0.85f : 0.7f));
        return notes.ToArray();
    }

    // Eighths jumping between the root and its octave.
    private static NotaNote[] BassOctaves(int bars)
    {
        var notes = new List<NotaNote>();
        for (int bar = 0; bar < bars; bar++)
            for (int e = 0; e < 8; e++)
                notes.Add(N(Roots[bar % 4] + (e % 2 == 0 ? 0 : 12), bar * BeatsPerBar + e * 0.5, 0.45, e % 2 == 0 ? 0.85f : 0.72f));
        return notes.ToArray();
    }

    // One held root a bar, then the closing A.
    private static NotaNote[] BassHeld(int bars, bool ending)
    {
        var notes = new List<NotaNote>();
        for (int bar = 0; bar < bars; bar++) notes.Add(N(Roots[bar % 4], bar * BeatsPerBar, 3.9, 0.75f));
        if (ending) notes.Add(N(Roots[0], bars * BeatsPerBar, BeatsPerBar, 0.75f));
        return notes.ToArray();
    }

    // The Linnwood kit's pads (General MIDI notes).
    private const int Kick = 36, Clap = 39, GatedSnare = 40, TomLow = 41, ClosedHat = 42, TomMid = 43, TomHigh = 45,
        OpenHat = 46, Crash = 49;

    private static void HatEighths(List<NotaNote> notes, double barStart, float strong, float weak)
    {
        for (int e = 0; e < 8; e++) notes.Add(N(ClosedHat, barStart + e * 0.5, 0.25, e % 2 == 0 ? strong : weak));
    }

    private static NotaNote[] Hats(int bars)
    {
        var notes = new List<NotaNote>();
        for (int bar = 0; bar < bars; bar++) HatEighths(notes, bar * BeatsPerBar, 0.6f, 0.4f);
        return notes.ToArray();
    }

    // Kick on 1 and 3, the gated snare on 2 and 4, eighth hats; with a fill, the last bar's
    // fourth beat is a run down the toms.
    private static NotaNote[] Beat(int bars, bool fill)
    {
        var notes = new List<NotaNote>();
        for (int bar = 0; bar < bars; bar++)
        {
            double o = bar * BeatsPerBar;
            bool fillBar = fill && bar == bars - 1;
            notes.Add(N(Kick, o, 0.25, 0.9f));
            notes.Add(N(Kick, o + 2, 0.25, 0.85f));
            notes.Add(N(GatedSnare, o + 1, 0.25, 0.8f));
            if (!fillBar)
            {
                notes.Add(N(GatedSnare, o + 3, 0.25, 0.8f));
                HatEighths(notes, o, 0.7f, 0.45f);
                continue;
            }
            for (int e = 0; e < 6; e++) notes.Add(N(ClosedHat, o + e * 0.5, 0.25, e % 2 == 0 ? 0.7f : 0.45f));
            int[] toms = { TomHigh, TomHigh, TomMid, TomLow };
            for (int i = 0; i < toms.Length; i++) notes.Add(N(toms[i], o + 3 + i * 0.25, 0.25, 0.7f + i * 0.05f));
        }
        return notes.ToArray();
    }

    // The Drop's beat: a crash on the downbeat, an extra kick before 3, clap on the snare and
    // an open hat closing each bar.
    private static NotaNote[] FullBeat(int bars)
    {
        var notes = new List<NotaNote> { N(Crash, 0, 0.5, 0.75f) };
        for (int bar = 0; bar < bars; bar++)
        {
            double o = bar * BeatsPerBar;
            notes.Add(N(Kick, o, 0.25, 0.95f));
            notes.Add(N(Kick, o + 1.5, 0.25, 0.7f));
            notes.Add(N(Kick, o + 2, 0.25, 0.9f));
            foreach (double beat in new[] { 1.0, 3.0 })
            {
                notes.Add(N(GatedSnare, o + beat, 0.25, 0.85f));
                notes.Add(N(Clap, o + beat, 0.25, 0.6f));
            }
            for (int e = 0; e < 7; e++) notes.Add(N(ClosedHat, o + e * 0.5, 0.25, e % 2 == 0 ? 0.7f : 0.5f));
            notes.Add(N(OpenHat, o + 3.5, 0.5, 0.6f));
        }
        return notes.ToArray();
    }

    // The hook: eight bars over the progression twice, every long note a chord tone. With an
    // ending it lands on A over the closing chord.
    private static readonly (int Pitch, double Start, double Length)[] HookNotes =
    {
        (69, 0, 0.5), (72, 0.5, 0.5), (76, 1, 1.5), (74, 2.5, 0.5), (72, 3, 1),          // Am
        (69, 4, 2.5), (72, 7, 0.5), (69, 7.5, 0.5),                                       // F
        (67, 8, 0.5), (72, 8.5, 0.5), (76, 9, 1.5), (77, 10.5, 0.5), (76, 11, 1),         // C
        (74, 12, 3), (71, 15, 1),                                                         // G
        (69, 16, 0.5), (72, 16.5, 0.5), (76, 17, 1.5), (74, 18.5, 0.5), (72, 19, 1),      // Am
        (77, 20, 1.5), (76, 21.5, 0.5), (72, 22, 2),                                      // F
        (76, 24, 1), (74, 25, 1), (72, 26, 1), (71, 27, 0.5), (72, 27.5, 0.5),            // C
        (74, 28, 2), (71, 30, 2),                                                         // G
    };

    private static NotaNote[] Hook(float velocity, bool ending)
    {
        var notes = HookNotes.Select(n => N(n.Pitch, n.Start, n.Length, velocity)).ToList();
        if (ending) notes.Add(N(69, 8 * BeatsPerBar, BeatsPerBar, velocity));
        return notes.ToArray();
    }
}
