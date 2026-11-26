// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// Global routing authoring commands must reject bad edits before touching state or history.

using Nota.Infrastructure;
using Nota.Application;

namespace Nota.SmokeTest;

internal static class GlobalRoutingTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        using var engine = new NotaEngine();
        int a = engine.AddInstrumentTrack(), b = engine.AddInstrumentTrack(), receiver = engine.AddInstrumentTrack();
        int audio = engine.AddAudioTrack();
        int bus = engine.AddAudioTrack(), group = engine.AddGroupTrack(), ret = engine.AddReturnTrack();
        engine.SetTrackGroup(audio, group);
        engine.ClearUndoHistory();
        yield return (engine.GetTrackMainOutput(audio) == -2 && engine.GetTrackMainOutput(engine.MasterTrackId) == -3,
            "main-output authoring starts in legacy Group/Master mode and excludes Master as a source");
        yield return (engine.SetTrackMainOutput(audio, bus) == MainOutputResult.Ok && engine.GetTrackMainOutput(audio) == bus,
            "main destination stores an independent audio-track target (authoring contract)");
        yield return (engine.SetTrackMainOutput(bus, audio) == MainOutputResult.Cycle
            && engine.SetTrackMainOutput(bus, bus) == MainOutputResult.Cycle
            && engine.SetTrackMainOutput(audio, a) == MainOutputResult.IncompatibleDestination
            && engine.SetTrackMainOutput(audio, int.MaxValue) == MainOutputResult.InvalidDestination
            && engine.SetTrackMainOutput(engine.MasterTrackId, bus) == MainOutputResult.InvalidSource,
            "main destination rejects feedback, instrument audio input and stale/Master sources distinctly");
        yield return (engine.Undo() && engine.GetTrackMainOutput(audio) == -2 && !engine.CanUndo,
            "main-output replacement is one undo step and rejected routes leave no history");
        yield return (engine.Redo() && engine.GetTrackMainOutput(audio) == bus,
            "redo restores the explicit main destination");
        engine.SetTrackSend(audio, 0, 0.4f);
        yield return (engine.SetTrackMainOutput(ret, audio) == MainOutputResult.Cycle,
            "main-output feedback check includes active parallel return sends");
        yield return (engine.SetTrackMainOutput(group, audio) == MainOutputResult.Ok
            && engine.SetTrackMainOutput(audio, -2) == MainOutputResult.Cycle,
            "restoring a legacy Group output is checked against explicit main routes");
        engine.SetTrackMainOutput(group, engine.MasterTrackId);
        yield return (engine.SetTrackMainOutput(audio, -1) == MainOutputResult.Ok
            && engine.GetTrackSend(audio, 0) == 0.4f,
            "disconnecting the main output preserves its parallel sends");
        engine.AddBuiltinDevice(audio, 1);
        yield return (engine.GetTrackMainOutput(audio) == -1, "structural device edits retain main-output configuration");
        engine.SetTrackSend(audio, 0, 0);
        engine.SetTrackMainOutput(ret, audio);
        engine.ClearUndoHistory();
        engine.SetTrackSend(audio, 0, 0.5f);
        yield return (engine.GetTrackSend(audio, 0) == 0 && !engine.CanUndo,
            "the existing send fader cannot activate a feedback loop through an explicit main route");
        engine.SetTrackMainOutput(group, audio);
        engine.SetTrackMainOutput(audio, -2);
        engine.SetTrackGroup(audio, -1);
        engine.SetTrackMainOutput(audio, -2);
        engine.ClearUndoHistory();
        engine.SetTrackGroup(audio, group);
        var audioInfo = Enumerable.Range(0, engine.TrackCount).Select(i => { engine.TryGetTrackInfo(i, out var ti); return ti; }).First(t => t.Id == audio);
        yield return (audioInfo.GroupId == -1 && !engine.CanUndo,
            "moving a legacy-output track into a group rejects an audio cycle without adding history");
        engine.ClearUndoHistory();
        yield return (engine.SetTrackMidiSources(receiver, [a, b]) && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }),
            "Global MIDI source list reads back both internal sources (authoring contract)");
        yield return (!engine.SetTrackMidiSources(receiver, [a, a]) && !engine.SetTrackMidiSources(receiver, [receiver])
            && !engine.SetTrackMidiSources(receiver, [audio]) && !engine.SetTrackMidiSources(receiver, [int.MaxValue]),
            "duplicate, self, audio and missing MIDI sources are rejected");
        yield return (engine.Undo() && engine.GetTrackMidiSources(receiver).Length == 0 && !engine.CanUndo,
            "one undo removes the complete MIDI list; rejected commands add no history entries");
        yield return (engine.Redo() && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }),
            "one redo restores the complete MIDI list");
        yield return (engine.SetTrackMidiSources(a, [receiver]) && engine.GetTrackMidiSources(a).SequenceEqual(new[] { receiver }),
            "mutual internal MIDI links retain the existing nonrecursive one-hop model");
        engine.Undo();
        yield return (engine.GetTrackMidiSources(a).Length == 0 && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }),
            "undoing a mutual link leaves the receiver's independent source list unchanged");
        engine.SetTrackMidiSource(receiver, b);
        yield return (engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { b }) && engine.GetTrackMidiSource(receiver) == b,
            "legacy MIDI In setter replaces the internal source list");
        yield return (engine.Undo() && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }),
            "undoing a legacy source pick restores all previous sources");
        engine.AddBuiltinDevice(receiver, 1);
        yield return (engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }),
            "structural device edits preserve the internal source list");
        int fx = engine.AddMidiEffect(receiver, 2);
        ulong identity = engine.RoutingObjectId(receiver, -1, -1, 2, fx);
        engine.AddMidiEffect(receiver, 0); engine.MoveMidiEffect(receiver, fx, 1);
        yield return (identity != 0 && engine.RoutingObjectId(receiver, -1, -1, 2, 1) == identity
            && engine.RoutingObjectId(receiver, -1, -1, 2, 9999) == 0,
            "Global MIDI device identity survives reorder; stale slots do not resolve to another device");
        foreach (var result in Persistence()) yield return result;
    }

    private static IEnumerable<(bool, string)> Persistence()
    {
        using var engine = new NotaEngine();
        int deleted = engine.AddAudioTrack(); engine.RemoveTrack(deleted);
        int group = engine.AddGroupTrack(), audio = engine.AddAudioTrack(), bus = engine.AddAudioTrack();
        int a = engine.AddInstrumentTrack(), b = engine.AddInstrumentTrack(), receiver = engine.AddInstrumentTrack();
        engine.SetTrackGroup(audio, group);
        engine.SetTrackMainOutput(audio, bus);
        engine.SetTrackMainOutput(group, audio);
        engine.SetTrackMainOutput(bus, engine.MasterTrackId);
        engine.SetTrackMainOutput(b, -1);
        engine.SetTrackMidiSources(receiver, [a, b]); engine.SetTrackMidiSources(a, [receiver]);
        string bundle = Path.Combine(Path.GetTempPath(), "nota-routing-save-" + Guid.NewGuid().ToString("N"));
        try
        {
            var warnings = new List<string>();
            var doc = ProjectService.Capture(engine, new TransportState(120, 0, false, false), warnings);
            ProjectService.Save(doc, bundle, engine);
            var saved = ProjectService.Load(bundle);
            yield return (warnings.Count == 0 && saved.Tracks[0].MainOutput == 1 && saved.Tracks[1].MainOutput == 2
                && saved.Tracks[2].MainOutput == -2 && saved.Tracks[4].MainOutput == -1
                && saved.Tracks[5].MidiFromTracks!.SequenceEqual(new[] { 3, 4 }),
                "project JSON stores explicit main destinations and all internal MIDI sources by document index");
            using var restored = new NotaEngine();
            var loadWarnings = ProjectService.Apply(saved, restored, bundle);
            int Id(int index) { restored.TryGetTrackInfo(index, out var ti); return ti.Id; }
            yield return (loadWarnings.Count == 0 && Id(0) != group && restored.GetTrackMainOutput(Id(0)) == Id(1)
                && restored.GetTrackMainOutput(Id(1)) == Id(2) && restored.GetTrackMainOutput(Id(2)) == restored.MasterTrackId
                && restored.GetTrackMainOutput(Id(4)) == -1 && restored.GetTrackMidiSources(Id(5)).SequenceEqual(new[] { Id(3), Id(4) })
                && restored.GetTrackMidiSources(Id(3)).SequenceEqual(new[] { Id(5) }),
                "save/reopen remaps main/MIDI destinations to new ids and restores forward/group and mutual one-hop MIDI links");
            foreach (var t in saved.Tracks) { t.MainOutput = null; t.MidiFromTracks = null; }
            saved.FormatVersion = 36;
            ProjectService.Save(saved, bundle, engine);
            using var legacy = new NotaEngine();
            var legacyWarnings = ProjectService.Apply(ProjectService.Load(bundle), legacy, bundle);
            legacy.TryGetTrackInfo(5, out var legacyReceiver);
            legacy.TryGetTrackInfo(3, out var legacySource);
            yield return (legacyWarnings.Count == 0 && legacy.GetTrackMainOutput(legacyReceiver.Id) == -2
                && legacy.GetTrackMidiSources(legacyReceiver.Id).SequenceEqual(new[] { legacySource.Id }),
                "older documents without routing additions retain legacy Group/Master output and scalar MIDI In");
        }
        finally { if (Directory.Exists(bundle)) Directory.Delete(bundle, true); }
    }
}
