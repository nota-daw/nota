// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// MIDI file import (.mid from the browser's Files tab or dragged in from Finder / Explorer).
// In the arrangement each note-bearing part of the file becomes a clip: the first lands on
// the dropped-on instrument track, the rest each get a new track below — the same spread the
// multi-file audio drop uses. A session slot takes the whole file merged into one clip.

using Microsoft.Extensions.DependencyInjection;
using System;
using System.IO;
using Nota.Application;
using Nota.Application.Midi;
using Nota.Presentation;
using Nota.Application.Localization;

namespace Nota.App;

public partial class MainWindow
{
    private int ImportMidiFileToArrangement(BrowserItem item, int trackId, double beat)
    {
        if (!_imports.Accepting || _vm is null || ReadMidiFile(item) is not { } file) return -1;
        string baseName = Path.GetFileNameWithoutExtension(item.Path);
        bool multi = file.Parts.Count > 1;
        int firstTrack = -1;
        Engine.History.BeginGroup();   // tracks + clips + notes undo as one step
        try
        {
            for (int i = 0; i < file.Parts.Count; i++)
            {
                var part = file.Parts[i];
                bool reuse = i == 0 && IsPlainInstrumentTrack(trackId);
                int t = reuse ? trackId : AddTrackForMidiPart(part, multi ? PartName(part, i) : baseName);
                if (t <= 0 || Engine.Tracks.FindById(t) is not { } tr) continue;
                int clip = tr.Clips.AddMidi(beat, file.LengthBeats);
                if (clip < 0) continue;
                tr.Clips.SetNotes(clip, part.Notes.ToArray());
                tr.Clips.SetName(clip, multi ? $"{baseName} · {PartName(part, i)}" : baseName);
                if (firstTrack < 0) firstTrack = t;
            }
        }
        finally { Engine.History.EndGroup(); }
        if (firstTrack > 0) _lastInstrumentTrackId = firstTrack;
        _vm.StatusText = multi ? Loc.F("main.midi_import.imported_parts", item.Name, file.Parts.Count) : Loc.F("main.imported", item.Name);
        return firstTrack;
    }

    private void ImportMidiFileToSlot(BrowserItem item, int trackId, int scene, bool instrumentTrack)
    {
        if (!_imports.Accepting || _vm is null) return;
        if (!instrumentTrack) { _vm.StatusText = Loc.T("main.midi_import.drop_midi_files_onto_instrument"); return; }
        if (ReadMidiFile(item) is not { } file) return;
        if (Engine.Tracks.FindById(trackId) is not { } st) return;
        Engine.History.BeginGroup();
        try
        {
            Engine.Session.AddMidiClip(st, scene, file.LengthBeats);
            Engine.Session.SetNotes(st, scene, file.AllNotes().ToArray());
        }
        finally { Engine.History.EndGroup(); }
        _vm.StatusText = Loc.F("main.added_to_slot", item.Name);
    }

    // Parses the file, reporting a bad / empty one in the status bar instead of throwing.
    private MidiFileData? ReadMidiFile(BrowserItem item)
    {
        try
        {
            var file = MidiFileReader.Read(item.Path);
            if (file.Parts.Count > 0) return file;
            _vm!.StatusText = Loc.F("main.midi_import.has_no_notes", item.Name);
        }
        catch (Exception ex) { _vm!.StatusText = Loc.F("main.midi_import.couldnt_read", item.Name, ex.Message); }
        return null;
    }

    private static string PartName(MidiFilePart part, int index)
        => part.Name.Length > 0 ? part.Name : $"Part {index + 1}";

    // A drum part (GM channel 10) gets a Rhythm on its factory kit, anything else the default synth.
    private int AddTrackForMidiPart(MidiFilePart part, string name)
    {
        var tr = Engine.Tracks.AddInstrument(
            part.IsDrums ? Nota.Engine.InstrumentKind.RhythmMachine : Nota.Engine.InstrumentKind.VoltSynth);
        if (tr is null) return -1;
        if (part.IsDrums)
        {
            _kits.LoadInto(tr, Engine.History,
                App.Services.GetRequiredService<Nota.Application.Samples.SampleProvenance>(), _kits.DefaultRhythmKit, out _);
        }
        if (name.Length > 0) tr.Name = name;
        return tr.Id;
    }

    private bool IsPlainInstrumentTrack(int trackId)
        => trackId > 0 && Engine.Tracks.FindById(trackId) is { } tr
           && tr.TryGetSnapshot(out var ti) && ti.Kind == Nota.Engine.TrackKind.Instrument;
}
