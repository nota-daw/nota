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
        foreach (var result in CvRoutingTests.Run()) yield return result;
        foreach (var result in SidechainRoutingTests.Run()) yield return result;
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
        int replacement = engine.AddInstrumentTrack();
        engine.RemoveTrack(b);
        yield return (engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b })
            && engine.SetTrackMidiSources(receiver, [b]) && engine.SetTrackMidiSources(receiver, [b, replacement])
            && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { b, replacement }),
            "MIDI edits can remove and add live cables alongside a deleted source");
        yield return (engine.SetTrackMidiSources(receiver, [replacement])
            && !engine.SetTrackMidiSources(receiver, [b, replacement])
            && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { replacement }),
            "removing a dangling MIDI cable does not allow it to be added again");
        foreach (var result in Persistence()) yield return result;
        foreach (var result in SendConnections()) yield return result;
        foreach (var result in FeedbackHistory()) yield return result;
        foreach (var result in StructuralRouting()) yield return result;
        foreach (var result in MidiFanInTests.Run()) yield return result;
        foreach (var result in AudioRendering()) yield return result;
        foreach (var result in MainRoutingParallelTests.Run()) yield return result;
        foreach (var result in RoutingFreezeTests.Run()) yield return result;
        foreach (var result in MainRoutingHybridTests.Run()) yield return result;
        using var identities = new NotaEngine();
        int original = identities.AddAudioTrack();
        ulong trackIdentity = identities.RoutingObjectId(original, -1, -1, 4, -1);
        identities.AddBuiltinDevice(original, 1);
        yield return (trackIdentity != 0 && identities.RoutingObjectId(original, -1, -1, 4, -1) == trackIdentity
            && identities.Undo() && identities.RoutingObjectId(original, -1, -1, 4, -1) == trackIdentity,
            "track-boundary identity survives structural edits and undo");
        int duplicate = identities.DuplicateTrack(original);
        yield return (identities.RoutingObjectId(duplicate, -1, -1, 4, -1) != trackIdentity,
            "duplicating a track creates an independent boundary identity");
        identities.Reset(); int reusedId = identities.AddAudioTrack();
        yield return (reusedId == original && identities.RoutingObjectId(reusedId, -1, -1, 4, -1) != trackIdentity
            && identities.RoutingObjectId(int.MaxValue, -1, -1, 4, -1) == 0,
            "reset/reused numeric track ids cannot alias an old Global boundary");
    }

    private static IEnumerable<(bool, string)> StructuralRouting()
    {
        static int GroupOf(NotaEngine e, int id) => Enumerable.Range(0, e.TrackCount)
            .Select(i => { e.TryGetTrackInfo(i, out var t); return t; }).First(t => t.Id == id).GroupId;
        using (var e = new NotaEngine())
        {
            int parent = e.AddGroupTrack(), child = e.AddAudioTrack(), outside = e.AddAudioTrack();
            e.SetTrackGroup(child, parent); e.SetTrackMainOutput(parent, outside); e.ClearUndoHistory();
            int count = e.TrackCount;
            yield return (e.CreateGroup([child, outside]) == -1 && e.TrackCount == count
                && GroupOf(e, child) == parent && GroupOf(e, outside) == -1 && !e.CanUndo,
                "group creation rejects a main-output cycle through its prospective parent atomically");
            e.SetTrackMainOutput(parent, -1); e.SetTrackMainOutput(child, -1); e.ClearUndoHistory();
            yield return (e.CreateGroup([child, parent]) == -1 && e.TrackCount == count && !e.CanUndo,
                "group creation rejects hierarchy feedback even when disconnected main outputs hide the audio cycle");
        }
        using (var e = new NotaEngine())
        {
            int parent = e.AddGroupTrack(), group = e.AddGroupTrack(), child = e.AddAudioTrack();
            e.SetTrackGroup(group, parent); e.SetTrackGroup(child, group);
            e.SetTrackMainOutput(group, -1); e.SetTrackMainOutput(parent, child); e.ClearUndoHistory();
            e.Ungroup(group);
            yield return (e.TrackCount == 3 && GroupOf(e, child) == group && !e.CanUndo,
                "ungroup rejects a cycle introduced by reparenting a Legacy-output child without adding history");
            e.SetTrackMainOutput(parent, e.MasterTrackId); e.ClearUndoHistory(); e.Ungroup(group);
            yield return (e.TrackCount == 2 && GroupOf(e, child) == parent && e.Undo()
                && GroupOf(e, child) == group && e.Redo() && GroupOf(e, child) == parent && !e.CanRedo,
                "valid ungroup reassigns Legacy output through its parent and remains one reversible step");
        }
        using (var e = new NotaEngine())
        {
            int a = e.AddAudioTrack(), b = e.AddAudioTrack(), external = e.AddAudioTrack();
            e.SetTrackMainOutput(a, b); e.SetTrackMainOutput(b, external); e.ClearUndoHistory();
            var copies = e.DuplicateTracks([a, b]);
            bool mapped = copies.Length == 2 && e.GetTrackMainOutput(copies[0]) == copies[1]
                && e.GetTrackMainOutput(copies[1]) == external && e.GetTrackMainOutput(a) == b;
            yield return (mapped && e.Undo() && e.TrackCount == 3 && !e.CanUndo && e.Redo()
                && e.GetTrackMainOutput(copies[0]) == copies[1],
                "duplicating a track set remaps internal main cables, retains external outputs and restores them through history");
            e.CopyTracks([a, b]); var pasted = e.PasteTracks(external);
            yield return (pasted.Length == 2 && e.GetTrackMainOutput(pasted[0]) == pasted[1]
                && e.GetTrackMainOutput(pasted[1]) == external,
                "pasting a track set connects its internal main cables to the pasted endpoints");
            int ret = e.AddReturnTrack(); e.ClearUndoHistory();
            yield return (e.DuplicateTrack(ret) == -1 && e.DuplicateTrack(e.MasterTrackId) == -1 && !e.CanUndo,
                "single-track duplication cannot duplicate Return bus or Master identity");
        }
        using (var e = new NotaEngine())
        {
            int source = e.AddInstrumentTrack(), external = e.AddInstrumentTrack(), receiver = e.AddInstrumentTrack();
            e.SetTrackMidiSources(receiver, [source, external]); e.SetTrackMidiSources(source, [receiver]);
            e.CopyTracks([source, receiver]); var pasted = e.PasteTracks(-1);
            yield return (pasted.Length == 2 && e.GetTrackMidiSources(pasted[1]).SequenceEqual(new[] { pasted[0], external })
                && e.GetTrackMidiSources(pasted[0]).SequenceEqual(new[] { pasted[1] })
                && e.GetTrackMidiSources(receiver).SequenceEqual(new[] { source, external }),
                "copy/paste remaps all internal MIDI sources including mutual links while retaining external sources");
        }
        using (var e = new NotaEngine())
        {
            int source = e.AddAudioTrack(), target = e.AddAudioTrack();
            e.SetTrackMainOutput(source, target); e.ClearUndoHistory(); e.RemoveTrack(target);
            int replacement = e.AddAudioTrack();
            var warnings = new List<string>();
            var doc = ProjectService.Capture(e, new TransportState(120, 0, false, false), warnings);
            yield return (replacement != target && e.GetTrackMainOutput(source) == target && doc.Tracks[0].MainOutput == -1
                && warnings.Any(w => w.Contains("missing", StringComparison.OrdinalIgnoreCase))
                && e.Undo() && e.Undo() && e.GetTrackMainOutput(source) == target && e.TrackCount == 2,
                "deleted main endpoints never retarget a new track, save disconnected with a warning, and restore on undo");
        }
    }

    private static IEnumerable<(bool, string)> FeedbackHistory()
    {
        string wav = Path.Combine(Path.GetTempPath(), "nota-routing-history-" + Guid.NewGuid().ToString("N") + ".wav");
        WavWriter.WriteStereo(wav, 1, 48000, frame => (0.08 * Math.Sin(2 * Math.PI * 337 * frame / 48000), 0));
        try
        {
            foreach (bool grouped in new[] { false, true })
            {
                using var e = new NotaEngine();
                int source = e.AddAudioTrack(), ret = e.AddReturnTrack(), unrelated = e.AddReturnTrack();
                foreach (int t in new[] { source, ret, unrelated }) e.SetTrackPan(t, -1);
                e.AddAudioClip(source, wav, 0); e.SetTrackMainOutput(ret, source);
                e.RenderOffline(new float[128], 64, 48000); e.Seek(0); e.Play(); e.ClearUndoHistory();
                if (grouped) { e.BeginUndoGroup(); e.AddBuiltinDevice(source, 4); }
                e.SetTrackMainOutput(ret, e.MasterTrackId);
                if (grouped) e.EndUndoGroup();
                e.SetTrackSend(source, 0, 0.5f); e.SetTrackSend(source, 1, 0.25f);
                bool undid = e.Undo();
                var audio = new float[1024]; e.RenderOffline(audio, 512);
                yield return (undid && !e.CanUndo && e.GetTrackMainOutput(ret) == source && e.GetTrackSend(source, 0) == 0
                    && e.GetTrackSend(source, 1) == 0.25f && e.TrackDeviceCount(source) == 0 && audio.Max(Math.Abs) > 0.001,
                    $"{(grouped ? "grouped" : "single")} main undo removes only a later feedback send, preserves an unrelated send and keeps real audio alive");
                yield return (e.Redo() && e.GetTrackMainOutput(ret) == e.MasterTrackId && e.GetTrackSend(source, 0) == 0.5f
                    && e.GetTrackSend(source, 1) == 0.25f && e.TrackDeviceCount(source) == (grouped ? 1 : 0),
                    "redo restores the repaired send together with the main route and grouped device state");
                e.SetTrackSend(source, 1, 0.75f);
                yield return (e.Undo() && e.GetTrackSend(source, 0) == 0 && e.GetTrackSend(source, 1) == 0.75f
                    && e.Redo() && e.GetTrackSend(source, 0) == 0.5f && e.GetTrackSend(source, 1) == 0.75f,
                    "repeated repaired undo/redo retains subsequent unrelated fader moves");
            }
            using (var e = new NotaEngine())
            {
                int a = e.AddReturnTrack(), b = e.AddReturnTrack();
                e.SetTrackSendConnection(a, b, 0.5f); e.ClearUndoHistory();
                e.SetTrackSendConnection(a, b, 0); e.SetTrackSend(b, e.TrackReturnIndex(a), 0.6f);
                yield return (e.Undo() && !e.CanUndo && e.GetTrackSend(a, e.TrackReturnIndex(b)) == 0.5f && e.GetTrackSend(b, e.TrackReturnIndex(a)) == 0,
                    "undoing a Return-send disconnect safely removes a later reverse feedback activation");
                yield return (e.Redo() && e.GetTrackSend(a, e.TrackReturnIndex(b)) == 0 && e.GetTrackSend(b, e.TrackReturnIndex(a)) == 0.6f,
                    "redo reverses both the explicit send edit and its feedback repair");
            }
            using (var e = new NotaEngine())
            {
                int source = e.AddAudioTrack(), r0 = e.AddReturnTrack(), r1 = e.AddReturnTrack(), other = e.AddReturnTrack();
                e.SetTrackMainOutput(r0, source); e.SetTrackMainOutput(r1, source); e.ClearUndoHistory();
                e.BeginUndoGroup(); e.SetTrackMainOutput(r0, e.MasterTrackId); e.SetTrackMainOutput(r1, e.MasterTrackId); e.EndUndoGroup();
                e.SetTrackSend(source, 0, 0.2f); e.SetTrackSend(source, 1, 0.3f); e.SetTrackSend(source, 2, 0.4f);
                yield return (e.Undo() && e.GetTrackSend(source, 0) == 0 && e.GetTrackSend(source, 1) == 0 && e.GetTrackSend(source, 2) == 0.4f
                    && e.Redo() && e.GetTrackSend(source, 0) == 0.2f && e.GetTrackSend(source, 1) == 0.3f && e.GetTrackSend(source, 2) == 0.4f,
                    "history repairs multiple independent feedback cycles without dropping a noncyclic new send");
            }
        }
        finally { File.Delete(wav); }
    }

    private static IEnumerable<(bool, string)> SendConnections()
    {
        using var e = new NotaEngine();
        int source = e.AddAudioTrack(), r0 = e.AddReturnTrack(), r1 = e.AddReturnTrack(), r2 = e.AddReturnTrack();
        e.ClearUndoHistory();
        yield return (e.SetTrackSendConnections(source, [r0, r1], [0.25f, 0.5f]) && e.GetTrackMainOutput(source) == -2
            && e.GetTrackSend(source, 0) == 0.25f && e.GetTrackSend(source, 1) == 0.5f,
            "checked send batch adds independent parallel cables without replacing main output");
        yield return (!e.SetTrackSendConnections(source, [r0, r0], [0.1f, 0.2f])
            && !e.SetTrackSendConnection(source, source, 1) && !e.SetTrackSendConnection(source, int.MaxValue, 1)
            && !e.SetTrackSendConnection(source, r0, float.NegativeInfinity) && !e.SetTrackSendConnection(source, r0, float.NaN)
            && !e.SetTrackSendConnection(e.MasterTrackId, r0, 1)
            && !e.SetTrackSendConnections(source, Enumerable.Repeat(r0, 5).ToArray(), Enumerable.Repeat(1f, 5).ToArray())
            && !e.SetTrackSendConnections(source, [r0], []),
            "invalid, duplicate, non-finite, mismatched and over-capacity send edits are rejected");
        yield return (e.Undo() && e.GetTrackSend(source, 0) == 0 && e.GetTrackSend(source, 1) == 0 && !e.CanUndo,
            "one undo removes the whole send batch; rejected edits add no history");
        e.Redo();
        e.SetTrackSend(source, 0, 0.8f); e.SetTrackSend(source, 2, 0.7f);
        bool undid = e.Undo();
        bool retained = e.GetTrackSend(source, 2) == 0.7f;
        bool redid = e.Redo();
        yield return (undid && retained && redid && e.GetTrackSend(source, 0) == 0.8f && e.GetTrackSend(source, 1) == 0.5f
            && e.GetTrackSend(source, 2) == 0.7f,
            "send cable undo preserves unrelated fader levels, and redo retains the latest connected level");
        e.ClearUndoHistory();
        e.SetTrackSendConnections(source, [r0, r1], [0, 0.4f]); e.SetTrackSend(source, 2, 0.9f);
        yield return (e.Undo() && !e.CanUndo && e.GetTrackSend(source, 0) == 0.8f && e.GetTrackSend(source, 1) == 0.5f
            && e.GetTrackSend(source, 2) == 0.9f && e.Redo() && e.GetTrackSend(source, 0) == 0 && e.GetTrackSend(source, 1) == 0.4f,
            "atomic send reconnect restores both old and new cable settings in one history step");
        e.ClearUndoHistory(); e.BeginUndoGroup();
        e.SetTrackSendConnections(source, [r0, r1], [0.2f, 0.6f]);
        e.AddBuiltinDevice(source, 4);
        e.SetTrackSendConnection(source, r0, 0.3f); e.EndUndoGroup();
        yield return (e.Undo() && !e.CanUndo && e.TrackDeviceCount(source) == 0 && e.GetTrackSend(source, 0) == 0
            && e.GetTrackSend(source, 1) == 0.4f && e.Redo() && e.TrackDeviceCount(source) == 1
            && e.GetTrackSend(source, 0) == 0.3f && e.GetTrackSend(source, 1) == 0.6f,
            "grouped send/device edits preserve the first before and last after cable values");
        e.SetTrackSendConnection(source, r0, 0); e.SetTrackMainOutput(source, -1); e.SetTrackMainOutput(r0, source);
        e.ClearUndoHistory();
        yield return (!e.SetTrackSendConnections(source, [r1, r0], [0, 0.5f]) && e.GetTrackSend(source, 0) == 0
            && e.GetTrackSend(source, 1) == 0.6f && !e.CanUndo,
            "a cyclic send reconnect rejects the entire batch and preserves the old cable");
        using var compact = new NotaEngine();
        int track = compact.AddAudioTrack(), unused = compact.AddReturnTrack(), target = compact.AddReturnTrack();
        compact.ClearUndoHistory(); compact.SetTrackSendConnection(track, target, 0.45f); compact.RemoveTrack(unused);
        bool removed = compact.TrackReturnIndex(target) == 0 && compact.GetTrackSend(track, 0) == 0.45f;
        bool restoredDelete = compact.Undo(), restoredCable = compact.Undo();
        yield return (removed && restoredDelete && restoredCable && compact.GetTrackSend(track, 1) == 0
            && compact.Redo() && compact.Redo() && compact.GetTrackSend(track, compact.TrackReturnIndex(target)) == 0.45f,
            "send connection history addresses the Return identity across bus compaction and undo/redo");
        using var returns = new NotaEngine();
        int sender = returns.AddReturnTrack(), destination = returns.AddReturnTrack();
        returns.SetTrackSendConnection(sender, destination, 0.5f); returns.ClearUndoHistory();
        returns.AddAudioTrack(); returns.SetTrackSend(sender, returns.TrackReturnIndex(destination), 0);
        yield return (returns.Undo() && !returns.CanUndo && returns.GetTrackSend(sender, returns.TrackReturnIndex(destination)) == 0
            && returns.Redo() && returns.GetTrackSend(sender, returns.TrackReturnIndex(destination)) == 0,
            "ordinary Return send faders remain undo-free across an unrelated structural undo/redo");
        using var capacity = new NotaEngine();
        int allSource = capacity.AddAudioTrack();
        int[] allReturns = Enumerable.Range(0, 4).Select(_ => capacity.AddReturnTrack()).ToArray();
        capacity.ClearUndoHistory();
        bool fullBatch = capacity.SetTrackSendConnections(allSource, allReturns.Reverse().ToArray(), [0.4f, 0.3f, 0.2f, 0.1f]);
        yield return (fullBatch && Enumerable.Range(0, 4).All(bus => Math.Abs(capacity.GetTrackSend(allSource, bus) - (bus + 1) * 0.1f) < 1e-5)
            && capacity.Undo() && !capacity.CanUndo && Enumerable.Range(0, 4).All(bus => capacity.GetTrackSend(allSource, bus) == 0),
            "one checked command supports all four Return targets, independently of argument order");
    }

    private static IEnumerable<(bool, string)> AudioRendering()
    {
        string wav = Path.Combine(Path.GetTempPath(), "nota-routing-audio-" + Guid.NewGuid().ToString("N") + ".wav");
        string inverse = wav + ".inverse.wav";
        WavWriter.WriteStereo(wav, 2, 48000, t => (0.08 * Math.Sin(2 * Math.PI * 337 * t / 48000), 0));
        WavWriter.WriteStereo(inverse, 2, 48000, t => (-0.08 * Math.Sin(2 * Math.PI * 337 * t / 48000), 0));
        try
        {
            float[] Render(Action<NotaEngine, int, int> configure, bool device = false)
            {
                using var e = new NotaEngine();
                // Receiver precedes its source in track order: the render must follow audio
                // dependencies rather than accidentally using a lucky track-list order.
                int receiver = e.AddAudioTrack(), source = e.AddAudioTrack();
                e.SetTrackPan(source, -1); e.SetTrackPan(receiver, -1);
                e.AddAudioClip(source, wav, 0);
                configure(e, source, receiver);
                e.RenderOffline(new float[128], 64, 48000);
                e.Seek(0); e.Play();
                var output = new float[4096 * 2];
                for (int i = 0; i < 8; i++)
                {
                    var block = new float[1024];
                    if (device) e.RenderDeviceBlock(block, 512); else e.RenderOffline(block, 512);
                    Array.Copy(block, 0, output, i * 1024, 1024);
                }
                return output;
            }
            double Difference(float[] a, float[] b, double gain = 1) => a.Zip(b, (x, y) => Math.Abs(x - y * gain)).Max();
            var baseline = Render((_, _, _) => { });
            var routed = Render((e, source, receiver) => { e.SetTrackMainOutput(source, receiver); e.SetTrackVolume(receiver, 0.25f); });
            yield return (baseline.Max(Math.Abs) > 0.001 && Difference(routed, baseline, 0.25) < 1e-7,
                "main audio reaches an earlier receiving track before its fader, with no duplicate direct-to-Master path");
            var disconnected = Render((e, source, receiver) => e.SetTrackMainOutput(source, -1));
            yield return (disconnected.All(x => x == 0), "None really disconnects the main audio output");
            var sent = Render((e, source, receiver) => {
                int ret = e.AddReturnTrack(); e.SetTrackPan(ret, -1);
                e.SetTrackMainOutput(source, -1); e.SetTrackSend(source, 0, 0.5f);
            });
            yield return (Difference(sent, baseline, 0.5) < 1e-7, "disconnecting main audio preserves the independent parallel return send");
            var checkedSends = Render((e, source, receiver) => {
                int r0 = e.AddReturnTrack(), r1 = e.AddReturnTrack(); e.SetTrackPan(r0, -1); e.SetTrackPan(r1, -1);
                e.SetTrackSendConnections(source, [r0, r1], [0.25f, 0.5f]);
            });
            yield return (Difference(checkedSends, baseline, 1.75) < 1e-7,
                "checked sends fan out real audio to two Returns while retaining the original main path");
            var invertedSend = Render((e, source, receiver) => {
                int ret = e.AddReturnTrack(); e.SetTrackPan(ret, -1); e.SetTrackSendConnection(source, ret, -0.5f);
            });
            yield return (Difference(invertedSend, baseline, 0.5) < 1e-7,
                "checked cable edits retain the existing signed send-gain behavior");
            var groupSend = Render((e, source, receiver) => {
                int group = e.AddGroupTrack(), ret = e.AddReturnTrack(); e.SetTrackPan(ret, -1);
                e.SetTrackGroup(source, group); e.SetTrackSendConnection(group, ret, 0.5f);
            });
            yield return (Difference(groupSend, baseline, 1.5) < 1e-7,
                "Group sends process post-fader audio even when every main output remains in legacy mode");
            var returnSend = Render((e, source, receiver) => {
                int r0 = e.AddReturnTrack(), r1 = e.AddReturnTrack(); e.SetTrackPan(r0, -1); e.SetTrackPan(r1, -1);
                e.SetTrackSendConnection(source, r0, 1); e.SetTrackSendConnection(r0, r1, 0.5f);
            });
            yield return (Difference(returnSend, baseline, 2.5) < 1e-7,
                "Return-to-Return sends execute in dependency order without replacing either main output");
            var ownAndIncoming = Render((e, source, receiver) => {
                e.AddAudioClip(receiver, wav, 0); e.SetTrackVolume(receiver, 0.25f); e.SetTrackMainOutput(source, receiver);
            });
            yield return (Difference(ownAndIncoming, baseline, 0.5) < 1e-7,
                "a receiving audio track sums its own clips with incoming main audio before its fader");
            var chain = Render((e, source, receiver) => {
                int last = e.AddAudioTrack(); e.SetTrackPan(last, -1); e.SetTrackVolume(last, 0.5f);
                e.SetTrackVolume(receiver, 0.25f); e.SetTrackMainOutput(source, receiver); e.SetTrackMainOutput(receiver, last);
            });
            yield return (Difference(chain, baseline, 0.125) < 1e-7, "main audio traverses multiple receiving device/fader chains in dependency order");
            var returnToTrack = Render((e, source, receiver) => {
                int ret = e.AddReturnTrack(); e.SetTrackPan(ret, -1); e.SetTrackVolume(receiver, 0.25f);
                e.SetTrackMainOutput(source, -1); e.SetTrackSend(source, 0, 0.5f); e.SetTrackMainOutput(ret, receiver);
            });
            yield return (Difference(returnToTrack, baseline, 0.125) < 1e-7,
                "a Return can feed an earlier audio track without a previous-block delay or extra Master copy");
            var solo = Render((e, source, receiver) => {
                e.SetTrackMainOutput(source, receiver); e.SetTrackVolume(receiver, 0.25f); e.SetTrackSolo(source, true);
                e.AddAudioClip(receiver, wav, 0);
            });
            yield return (Difference(solo, baseline, 0.25) < 1e-7,
                "soloing a source keeps its receiving bus audible without un-soloing that bus's own clips");
            var soloBus = Render((e, source, receiver) => {
                e.SetTrackMainOutput(source, receiver); e.SetTrackVolume(receiver, 0.25f); e.SetTrackSolo(receiver, true);
            });
            yield return (Difference(soloBus, baseline, 0.25) < 1e-7, "soloing a receiving audio bus keeps its upstream source audible");
            var live = Render((e, source, receiver) => { e.SetTrackMainOutput(source, receiver); e.SetTrackVolume(receiver, 0.25f); }, true);
            yield return (Difference(live, routed) == 0, "custom main audio is sample-identical through device and offline block paths");
            var keyListen = Render((e, source, receiver) => {
                int comp = e.AddBuiltinDevice(receiver, 1);
                e.DeviceSetParam(receiver, comp, 15, 1);
                e.SetDeviceSidechainSource(receiver, comp, source);
                e.SetTrackMainOutput(source, -1);
            });
            yield return (keyListen.Take(1024).Max(Math.Abs) > 0.001,
                "custom main routing schedules a later sidechain source before its consumer in the same block");
            void SelfKey(NotaEngine e, int source, int receiver)
            {
                int comp = e.AddBuiltinDevice(source, 1);
                e.DeviceSetParam(source, comp, 7, 0); e.DeviceSetParam(source, comp, 15, 1);
                e.SetDeviceSidechainSource(source, comp, source); e.SetDeviceSidechainTapPre(source, comp, true);
            }
            var legacySelfKey = Render(SelfKey);
            var customSelfKey = Render((e, source, receiver) => { SelfKey(e, source, receiver); e.SetTrackMainOutput(source, e.MasterTrackId); });
            yield return (customSelfKey.Take(1024).All(x => x == 0) && customSelfKey.Skip(1024).Max(Math.Abs) > 0.01f
                && Difference(customSelfKey, legacySelfKey) < 1e-7,
                "custom main routing publishes previous-block pre taps for self-key detectors, matching legacy audio");
            foreach (bool reverse in new[] { false, true })
            foreach (bool nested in new[] { false, true })
            {
                void CyclicKeys(NotaEngine e, int source, int receiver)
                {
                    e.AddAudioClip(receiver, wav, 0);
                    foreach (var pair in new[] { (source, receiver), (receiver, source) })
                    {
                        if (nested && pair.Item1 == receiver)
                        {
                            int rack = e.AddBuiltinDevice(receiver, 5), chain = e.RackDevAddChain(receiver, rack, 0);
                            // A newly inserted rack already has a passthrough chain.
                            // Isolate the detector branch rather than summing that dry audio.
                            for (int c = 0; c < e.RackDevChainCount(receiver, rack); ++c)
                                if (c != chain) e.RackDevSetChainMute(receiver, rack, c, true);
                            int comp = e.RackDevAddChainDevice(receiver, rack, chain, 1);
                            e.RackDevChainDeviceParamSet(receiver, rack, chain, comp, 7, 0);
                            e.RackDevChainDeviceParamSet(receiver, rack, chain, comp, 15, 1);
                            e.SetRoutingSidechain(receiver, rack, chain, 1, comp, new(pair.Item2, -1, true, 0, 1));
                        }
                        else
                        {
                            int comp = e.AddBuiltinDevice(pair.Item1, 1);
                            e.DeviceSetParam(pair.Item1, comp, 7, 0); e.DeviceSetParam(pair.Item1, comp, 15, 1);
                            e.SetDeviceSidechainSource(pair.Item1, comp, pair.Item2); e.SetDeviceSidechainTapPre(pair.Item1, comp, true);
                        }
                    }
                    if (reverse) e.MoveTrack(source, 0);
                }
                var legacyCycle = Render(CyclicKeys);
                var customCycle = Render((e, source, receiver) => { CyclicKeys(e, source, receiver); e.SetTrackMainOutput(source, e.MasterTrackId); });
                yield return (customCycle.Take(1024).All(x => x == 0) && customCycle.Skip(1024).Max(Math.Abs) > 0.01f
                    && Difference(customCycle, legacyCycle) < 1e-7,
                    $"both sides of a cyclic audio sidechain read previous-block taps independently of track order (reverse={reverse}, nested={nested}, first={customCycle.Take(1024).Max(Math.Abs):G3}, late={customCycle.Skip(1024).Max(Math.Abs):G3}, diff={Difference(customCycle, legacyCycle):G3})");
            }
            var legacyPan = Render((e, source, receiver) => e.SetPanLaw(PanLaw.Stereo));
            var customPan = Render((e, source, receiver) => { e.SetTrackMainOutput(source, e.MasterTrackId); e.SetPanLaw(PanLaw.Stereo); });
            yield return (Difference(customPan, legacyPan) < 1e-7,
                "custom main routing advances the pan-law crossfade across successive segments exactly like the shared executor");
            using (var record = new NotaEngine())
            {
                record.SetBpm(120); record.SetMetronome(false); record.SetCountIn(0);
                int source = record.AddAudioTrack(), capture = record.AddAudioTrack();
                record.AddAudioClip(source, wav, 0); record.SetTrackMainOutput(source, record.MasterTrackId);
                record.SetTrackRecordInput(capture, -1); record.SetTrackArmed(capture, true);
                var block = new float[1024]; record.RenderOffline(block, 512, 48000);
                record.SetRecording(true);
                for (int i = 0; i < 16; ++i) { record.RenderOffline(block, 512); record.Poll(); }
                record.SetRecording(false); record.Poll();
                var peaks = new float[128]; int bins = record.GetClipPeaks(capture, 0, peaks, 64);
                yield return (bins > 0 && peaks.Max(Math.Abs) > 0.01f,
                    "Master internal recording captures actual custom-main audio through the shared segment finalizer");
            }
            (double Peak, int Latency) Pdc(bool ownAtMerge, bool changeLatency, bool editDuringPlayback = false)
            {
                using var e = new NotaEngine();
                int source = e.AddAudioTrack(), receiver = e.AddAudioTrack(), last = e.AddAudioTrack();
                foreach (int t in new[] { source, receiver, last }) e.SetTrackPan(t, -1);
                e.AddAudioClip(source, wav, 0);
                if (ownAtMerge) e.AddAudioClip(receiver, inverse, 0);
                else { int dry = e.AddAudioTrack(); e.SetTrackPan(dry, -1); e.AddAudioClip(dry, inverse, 0); }
                int UnityDelay(int track)
                {
                    int fx = e.AddBuiltinDevice(track, 1);
                    e.DeviceSetParam(track, fx, 0, 0); e.DeviceSetParam(track, fx, 1, 1);
                    e.DeviceSetParam(track, fx, 4, 0); e.DeviceSetParam(track, fx, 10, 0);
                    e.DeviceSetParam(track, fx, 7, 5);
                    return fx;
                }
                UnityDelay(source); int lastFx = UnityDelay(last);
                e.SetTrackMainOutput(source, receiver); e.SetTrackMainOutput(receiver, last);
                e.RenderOffline(new float[128], 64, 48000);
                if (changeLatency) e.DeviceSetParam(last, lastFx, 7, 10);
                e.Seek(0); e.Play();
                var output = new float[8192 * 2];
                if (editDuringPlayback)
                {
                    var block = new float[4096 * 2]; e.RenderOffline(block, 4096); Array.Copy(block, output, block.Length);
                    e.AddAudioTrack();
                    e.RenderOffline(block, 4096); Array.Copy(block, 0, output, block.Length, block.Length);
                }
                else e.RenderOffline(output, 8192);
                return (output.Max(x => Math.Abs((double)x)), e.TrackLatencySamples(source) + e.TrackLatencySamples(last));
            }
            var ownMergePdc = Pdc(true, false);
            yield return (ownMergePdc.Latency == 480 && ownMergePdc.Peak < 1e-6,
                $"PDC aligns a receiving track's own clips with incoming delayed audio before its effects (null peak {ownMergePdc.Peak:G3})");
            var parallelPdc = Pdc(false, false);
            yield return (parallelPdc.Latency == 480 && parallelPdc.Peak < 1e-6,
                $"PDC accumulates latency through two tracks and aligns a parallel dry path at Master (null peak {parallelPdc.Peak:G3})");
            var changedPdc = Pdc(false, true);
            yield return (changedPdc.Latency == 720 && changedPdc.Peak < 1e-6,
                $"changing device look-ahead rebuilds cumulative routing PDC (null peak {changedPdc.Peak:G3})");
            var retainedPdc = Pdc(false, false, true);
            yield return (retainedPdc.Peak < 1e-6,
                $"adding an unrelated track during playback retains active routing delay history (null peak {retainedPdc.Peak:G3})");
            using (var e = new NotaEngine())
            {
                int receiver = e.AddAudioTrack(), source = e.AddInstrumentTrack();
                e.SetTrackMainOutput(source, receiver); e.SetTrackVolume(receiver, 0.25f);
                e.RenderOffline(new float[128], 64, 48000);
                e.TrackNoteOn(source, 60, 0.8f);
                var output = new float[2048]; e.RenderOffline(output, 1024);
                yield return (output.Max(Math.Abs) > 0.001, "main audio from a live instrument reaches an audio bus while transport is stopped");
                e.SetTrackVolume(receiver, 0);
                e.RenderOffline(output, 1024);
                yield return (output.All(x => x == 0), "the receiving track's fader controls stopped-but-live routed audio");
            }
            using (var e = new NotaEngine())
            {
                int receiver = e.AddAudioTrack(), source = e.AddAudioTrack();
                e.AddAudioClip(source, wav, 0); e.SetTrackPan(source, -1); e.SetTrackPan(receiver, -1);
                e.SetTrackMainOutput(source, receiver); e.SetTrackVolume(receiver, 0.25f);
                e.RenderOffline(new float[128], 64, 48000); e.Seek(0); e.Play(); e.ClearUndoHistory();
                var output = new float[1024]; e.RenderOffline(output, 512);
                e.SetTrackMainOutput(source, -1); e.RenderOffline(output, 512);
                bool disconnectedLive = output.All(x => x == 0);
                bool undone = e.Undo(); e.RenderOffline(output, 512);
                double restoredError = Difference(output, baseline.Skip(2048).Take(1024).ToArray(), 0.25);
                bool redone = e.Redo(); e.RenderOffline(output, 512);
                yield return (disconnectedLive && undone && restoredError < 1e-7 && redone && output.All(x => x == 0),
                    "disconnect/undo/redo during playback changes actual audio at the next block without rewinding the source");
            }
            using (var e = new NotaEngine())
            {
                int source = e.AddAudioTrack(), ret = e.AddReturnTrack(); e.SetTrackPan(source, -1); e.SetTrackPan(ret, -1);
                e.AddAudioClip(source, wav, 0); e.RenderOffline(new float[128], 64, 48000); e.Seek(0); e.Play(); e.ClearUndoHistory();
                var block = new float[1024]; e.RenderOffline(block, 512);
                e.SetTrackSendConnection(source, ret, 0.5f); e.RenderOffline(block, 512);
                double connected = Difference(block, baseline.Skip(1024).Take(1024).ToArray(), 1.5);
                bool undid = e.Undo(); e.RenderOffline(block, 512);
                double undone = Difference(block, baseline.Skip(2048).Take(1024).ToArray());
                bool redid = e.Redo(); e.RenderOffline(block, 512);
                double redone = Difference(block, baseline.Skip(3072).Take(1024).ToArray(), 1.5);
                yield return (connected < 1e-7 && undid && undone < 1e-7 && redid && redone < 1e-7 && e.GetTrackMainOutput(source) == -2,
                    "send connect/undo/redo changes next-block audio without interrupting main or rewinding playback");
            }
            foreach (bool explicitOutside in new[] { false, true }) using (var e = new NotaEngine())
            {
                int source = e.AddAudioTrack(), group = e.AddGroupTrack(), outside = e.AddAudioTrack();
                e.SetTrackGroup(source, group); e.SetTrackPan(source, -1); e.SetTrackPan(outside, -1);
                e.SetTrackMute(group, true); e.SetTrackCue(group, true);
                e.AddAudioClip(source, wav, 0);
                if (explicitOutside) e.SetTrackMainOutput(source, outside);
                else e.SetTrackMainOutput(outside, -1); // exercise custom scheduler with legacy group destination
                e.RenderOffline(new float[128], 64, 48000); e.Seek(0); e.Play();
                var main = new float[1024]; var cue = new float[1024]; e.RenderDeviceBlockCue(main, cue, 512);
                yield return (main.All(x => x == 0) && (explicitOutside || cue.Max(Math.Abs) > 0.001), explicitOutside
                    ? "a track in a muted, cued group cannot leak main audio through an explicit destination outside that group"
                    : "custom routing preserves a muted group's Cue feed while keeping its main output silent");
            }
        }
        finally { File.Delete(wav); File.Delete(inverse); }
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
