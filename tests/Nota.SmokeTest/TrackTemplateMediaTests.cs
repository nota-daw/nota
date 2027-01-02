// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Scripting.Devices;
using Nota.Scripting.Trust;

namespace Nota.SmokeTest;

internal static class TrackTemplateMediaTests
{
    private static T Value<T>(Task<TemplateResult<T>> task) =>
        task.GetAwaiter().GetResult() is TemplateResult<T>.Success ok ? ok.Value :
            throw new InvalidOperationException(task.Result.ToString());

    internal static bool Audible(Nota.Engine.Engine engine)
    {
        engine.RenderOffline(new float[2], 1, 44100);
        engine.Transport.Play();
        var buffer = new float[8192];
        engine.RenderOffline(buffer);
        engine.Transport.Stop();
        return buffer.Any(s => Math.Abs(s) > 0.0001f);
    }

    private static IEnumerable<(bool, string)> UnsavedTake(string root)
    {
        using var source = new Nota.Engine.Engine();
        var track = source.Tracks.AddAudio();
        // Keep only the engine's audio, as for a recording without a saved project or source file.
        string path = Path.Combine(root, "temporary-take.wav");
        WavWriter.WriteSine(path, 0.25, 440, 44100);
        track.RestoreTake(path, 1, 1, 0, 0, 11025);
        if (!track.TryGetTakeInfo(0, out var original) || original.SampleId <= 0)
            throw new InvalidOperationException("Missing unsaved take fixture");
        File.Delete(path);

        string directory = Path.Combine(root, "unsaved-take-library");
        var store = new TrackTemplateStore(source.Project(), directory);
        var request = new SaveTrackTemplate([track.Id], Guid.Empty, "Take", IncludeContent: false, CopyMedia: false);
        var setup = Value(store.SaveAsync(request, default));
        var replacement = request with { IncludeContent = true, Replace = setup.Key };
        var refused = store.SaveAsync(replacement, default).GetAwaiter().GetResult();
        yield return (refused is TemplateResult<TrackTemplateEntry>.Failure failure &&
            failure.Error.Kind == TemplateFailure.MissingDependency &&
            failure.Error.Resource?.Contains("Copy media into template", StringComparison.OrdinalIgnoreCase) == true &&
            Value(store.ListAsync(default)).Entries.Single().Key == setup.Key,
            "templates: a take without a persistent source requires copy mode and preserves the prior revision");

        var copied = Value(store.SaveAsync(replacement with { CopyMedia = true }, default));
        using var destination = new Nota.Engine.Engine();
        var library = new TrackTemplateStore(destination.Project(), directory);
        var inserted = Value(library.InsertAsync(copied.Key, new TemplatePlacement.Append(), default));
        var restored = destination.Tracks.FindById(inserted.TrackIds.Single())!;
        yield return (restored.TakeCount == 1 && restored.TryGetTakeInfo(0, out var take) &&
            take.SampleId > 0 && destination.Audio.TryGetSampleInfo(take.SampleId, out var sample) &&
            sample.Frames == 11025,
            "templates: retrying with copy mode restores the unsaved take in a fresh project");
    }

    private static IEnumerable<(bool, string)> MissingRecording(string root)
    {
        string song = Path.Combine(root, "missing-recording.nota");
        string path = Path.Combine(root, "guide.wav");
        WavWriter.WriteSine(path, 1, 330, 44100);
        using var engine = new Nota.Engine.Engine();
        var project = engine.Project();
        engine.Tracks.AddAudio().Clips.AddAudio(path, 0);
        ProjectService.Save(ProjectService.Capture(project, new TransportState(120, 0, false, false), []), song, engine.Audio);
        string sample = Directory.GetFiles(Path.Combine(song, "samples")).Single();
        File.Move(sample, sample + ".away");
        ProjectService.Apply(ProjectService.Load(song), project, song);
        var store = new TrackTemplateStore(project, Path.Combine(root, "missing-library"));
        var request = new SaveTrackTemplate([engine.Tracks.At(0)!.Id], Guid.Empty, "Guide");
        var setup = Value(store.SaveAsync(request, default));
        var result = store.SaveAsync(request with { Replace = setup.Key, IncludeContent = true }, default)
            .GetAwaiter().GetResult();
        yield return (result is TemplateResult<TrackTemplateEntry>.Failure { Error.Kind: TemplateFailure.MissingDependency } failure &&
            failure.Error.Resource?.Contains(Path.GetFileName(sample)) == true &&
            Value(store.ListAsync(default)).Entries.Single().Key == setup.Key,
            "templates: a missing recording cannot replace a saved template with silence");
        File.Move(sample + ".away", sample);
        var stillMissing = store.SaveAsync(request with { Replace = setup.Key, IncludeContent = true }, default)
            .GetAwaiter().GetResult();
        yield return (stillMissing is TemplateResult<TrackTemplateEntry>.Failure { Error.Kind: TemplateFailure.MissingDependency },
            "templates: a returning file cannot turn the loaded stand-in into a recording before reopen");
        ProjectService.Apply(ProjectService.Load(song), project, song);
        var retry = request with { TrackIds = [engine.Tracks.At(0)!.Id], Replace = setup.Key, IncludeContent = true };
        var saved = Value(store.SaveAsync(retry, default));
        using var dest = new Nota.Engine.Engine();
        Value(new TrackTemplateStore(dest.Project(), store.LibraryDirectory)
            .InsertAsync(saved.Key, new TemplatePlacement.Append(), default));
        yield return (Audible(dest), "templates: reopening with the missing recording restored copies audible audio");
    }

    private static IEnumerable<(bool, string)> MissingRackPlugin(string root)
    {
        const string id = "VST3-Gone-Synth-1a2b-3c4d";
        using var engine = new Nota.Engine.Engine();
        var track = engine.Tracks.AddMissingPluginInstrument(id);
        track.Devices.AddAudioEffectIndex(1);
        track.Devices.GroupDevices(0, 0, true, 0, 1);
        if (track.Rack.GetChainInstrumentPluginId(0) != id) throw new InvalidOperationException("Rack fixture failed");
        var store = new TrackTemplateStore(engine.Project(), Path.Combine(root, "rack-plugin"));
        var saved = Value(store.SaveAsync(new([track.Id], Guid.Empty, "Missing rack instrument"), default));
        ulong revision = engine.Tracks.GraphRevision;
        var inserted = store.InsertAsync(saved.Key, new TemplatePlacement.Append(), default).GetAwaiter().GetResult();
        yield return (inserted is TemplateResult<TemplateInsertion>.Failure { Error.Kind: TemplateFailure.MissingDependency } failure &&
            failure.Error.Resource?.Contains(id) == true && engine.Tracks.GraphRevision == revision && engine.Tracks.Count == 1,
            "templates: a missing rack instrument reports its ID and leaves the destination unchanged");
    }

    private static IEnumerable<(bool, string)> CustomSound(string root)
    {
        string library = Path.Combine(root, "custom-templates");
        string trust = Path.Combine(root, "custom-trust");
        string path = Path.Combine(root, "custom-tone.wav");
        WavWriter.WriteSine(path, 0.25, 440, 48000);
        const string script = """
            const s = sample();
            export default device({
              kind: "instrument", voices: 8, params: {},
              voice: { process() { return note.gate * s.play(1, 1); }, },
            });
            """;
        TemplateRevision key;
        string program, sample, effect;
        byte[] state, effectState;
        using (var engine = new Nota.Engine.Engine())
        {
            var custom = new CustomDeviceService(engine.CustomDevices, engine.Tracks, new TrustStore(trust));
            var track = engine.Tracks.AddInstrument(InstrumentKind.Custom);
            var other = engine.Tracks.AddInstrument(InstrumentKind.Custom);
            if (!custom.Apply(other.Id, -1, CustomDeviceService.InstrumentStarterScript).Ok)
                throw new InvalidOperationException("Custom device fixture failed");
            custom.Apply(track.Id, -1, script);
            if (custom.LoadSample(track.Id, 0, path) is { } error) throw new InvalidOperationException(error);
            int slot = track.Devices.AddAudioEffectIndex(CustomDeviceKinds.Audio);
            if (!custom.Apply(track.Id, slot, CustomDeviceService.StarterScript).Ok)
                throw new InvalidOperationException("Custom effect fixture failed");
            effectState = track.Devices.GetPluginState(slot);
            effect = engine.CustomDevices.GetFingerprint(track.Id, slot);
            state = track.Devices.GetPluginState(-1);
            program = engine.CustomDevices.GetFingerprint(track.Id, -1);
            sample = engine.CustomDevices.GetSampleFingerprint(track.Id, -1, 0);
            var store = new TrackTemplateStore(engine.Project(), library, customDevices: () => custom);
            key = Value(store.SaveAsync(new([track.Id], Guid.Empty, "Custom"), default)).Key;
            var files = Directory.GetFiles(Value(store.LocateAsync(key)), "*.js", SearchOption.AllDirectories);
            yield return (files.Select(Path.GetFileNameWithoutExtension).ToHashSet().SetEquals([program, effect]),
                "templates: only the selected Custom programs are bundled");
        }
        File.Delete(path);
        foreach (bool trusted in new[] { true, false })
        {
            using var engine = new Nota.Engine.Engine();
            var custom = new CustomDeviceService(engine.CustomDevices, engine.Tracks,
                new TrustStore(trusted ? trust : Path.Combine(root, "other-trust")));
            var store = new TrackTemplateStore(engine.Project(), library, customDevices: () => custom);
            // A project can name the same program and sample without carrying either file.
            var existing = engine.Tracks.AddInstrument(InstrumentKind.Custom);
            existing.Devices.SetPluginState(-1, state);
            int slot = existing.Devices.AddAudioEffectIndex(CustomDeviceKinds.Audio);
            existing.Devices.SetPluginState(slot, effectState);
            custom.Sync();
            bool StillMissing() => engine.CustomDevices.GetFingerprint(existing.Id, -1) == program &&
                engine.CustomDevices.GetFingerprint(existing.Id, -1, running: true) != program &&
                engine.CustomDevices.GetFingerprint(existing.Id, slot) == effect &&
                engine.CustomDevices.GetFingerprint(existing.Id, slot, running: true) != effect &&
                engine.CustomDevices.GetSampleFingerprint(existing.Id, -1, 0, loaded: true) != sample;
            if (!StillMissing()) throw new InvalidOperationException("Expected unresolved Custom resources");
            engine.History.Clear();
            var result = Value(store.InsertAsync(key, new TemplatePlacement.Append(), default));
            yield return (StillMissing(), "templates: inserting a Custom sound leaves the existing device unresolved");
            bool undone = engine.History.Undo();
            custom.Sync();
            yield return (undone && StillMissing(), "templates: undo and global sync leave the existing device unchanged");
            bool redone = engine.History.Redo();
            custom.Sync();
            yield return (redone && StillMissing(), "templates: redo restores only the inserted Custom sound");
            var track = engine.Tracks.FindById(result.TrackIds.Single())!;
            track.Clips.SetNotes(track.Clips.AddMidi(0, 4), [new MidiNote(60, 0, 2, 0.8f)]);
            yield return (engine.CustomDevices.GetFingerprint(track.Id, -1, running: true) == program &&
                engine.CustomDevices.GetFingerprint(track.Id, slot, running: true) == effect &&
                engine.CustomDevices.GetSampleFingerprint(track.Id, -1, 0, loaded: true) == sample &&
                custom.NeedsTrust(track.Id, -1) == !trusted && Audible(engine) == trusted,
                $"templates: fresh Custom instrument restores its sample and respects trust (trusted={trusted})");
        }
    }

    internal static IEnumerable<(bool, string)> Run(string root)
    {
        foreach (var check in MissingRackPlugin(root)) yield return check;
        foreach (var check in CustomSound(root)) yield return check;
        foreach (var check in UnsavedTake(root)) yield return check;
        foreach (var check in MissingRecording(root)) yield return check;
        string path = Path.Combine(root, "nested-kit.wav");
        WavWriter.WriteSine(path, 1, 220, 44100);
        using var source = new Nota.Engine.Engine();
        var rack = source.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        int pad = rack.Rack.AddSamplerChain(path, 60, false);
        int clip = rack.Clips.AddMidi(0, 4);
        rack.Clips.SetNotes(clip, [new MidiNote(60, 0, 1, 1f)]);
        var store = new TrackTemplateStore(source.Project(), root);
        var request = new SaveTrackTemplate([rack.Id], Guid.Empty, "Kit", IncludeContent: true);
        var saved = Value(store.SaveAsync(request, default));
        File.Move(path, path + ".away");
        using var dest = new Nota.Engine.Engine();
        var project = dest.Project();
        var library = new TrackTemplateStore(project, root);
        var ids = Value(library.InsertAsync(saved.Key, new TemplatePlacement.Append(), default)).TrackIds;
        var restored = dest.Tracks.FindById(ids.Single())!;
        yield return (restored.Rack.TryGetChainSamplerInfo(pad, out var info) && info.SampleId > 0 && Audible(dest),
            "templates: nested sampler plays after moving the source");
        var directory = Value(library.LocateAsync(saved.Key));
        var payload = ProjectService.Load(directory);
        var state = Path.Combine(directory, payload.Tracks.Single().Instrument!.State!);
        var expected = new TemplateDocument(1, [], new(), true, true)
        {
            RackContents = TemplateRack.Describe(rack, 0).ToArray()
        };
        ulong prior = dest.Tracks.GraphRevision;
        var originalState = File.ReadAllBytes(state);
        bool rejectedRack = false;
        try
        {
            File.WriteAllBytes(state, [0, 1, 2, 3]);
            TemplateRestore.Insert(project, payload, expected, directory, new TemplatePlacement.Append());
        }
        catch (InvalidDataException) { rejectedRack = true; }
        finally { File.WriteAllBytes(state, originalState); }
        yield return (expected.RackContents.Length > 0 && rejectedRack && dest.Tracks.GraphRevision == prior,
            "templates: malformed sampler rack cannot become an empty rack");
        var tooLarge = new ProjectDocument();
        tooLarge.Tracks.Add(new TrackDto { Type = 0, SessionSlots = [new SessionSlotDto { Scene = dest.Session.SceneCount }] });
        bool capacity = false;
        try { TemplateRestore.Insert(project, tooLarge, expected, directory, new TemplatePlacement.Append()); }
        catch (TemplateCapacityException) { capacity = true; }
        yield return (capacity && dest.Tracks.GraphRevision == prior, "templates: out-of-range scene rejected before publication");
        string song = Path.Combine(root, "kit.nota");
        var warnings = new List<string>();
        ProjectService.Save(ProjectService.Capture(project, new TransportState(120, 0, false, false), warnings), song, project.Audio);
        var other = source.Tracks.AddAudio();
        Value(store.SaveAsync(request with { TrackIds = [other.Id], Replace = saved.Key }, default));
        var reopened = ProjectService.Apply(ProjectService.Load(song), project, song);
        yield return (warnings.Count == 0 && reopened.Count == 0 && Audible(dest),
            "templates: nested sampler remains audible after replacement and project reopen");

        File.Move(path + ".away", path);
        var audio = source.Tracks.AddAudio();
        int audioClip = audio.Clips.AddAudio(path, 0);
        if (!audio.Clips.TryGetAudioClipInfo(audioClip, out var sample)) throw new InvalidOperationException();
        using var reader = source.Audio.OpenSampleReader(sample.SampleId);
        source.Reset();
        long frames = 0;
        var block = new float[1024 * reader.Info.Channels];
        while (reader.ReadFrames(block) is int n && n > 0) frames += n;
        yield return (frames == reader.Info.Frames && frames > 1024, "templates: bounded sample reader survives source reset");

        var guide = dest.Tracks.At(0)!;
        dest.Tracks.Copy(guide);
        dest.Tracks.AddAudio();
        dest.History.Undo();
        int before = dest.Tracks.Count;
        ulong revision = dest.Tracks.GraphRevision;
        var doc = new ProjectDocument();
        doc.Tracks.Add(new TrackDto { Type = 1, Instrument = new InstrumentDto
            { Kind = 1, Sampler = new SamplerDto { Sample = "test.wav" } } });
        doc.Tracks.Add(new TrackDto { Type = 0, Devices = [new DeviceDto { BuiltinKind = int.MaxValue }] });
        bool failed = false;
        try
        {
            TemplateRestore.Insert(project, doc, new TemplateDocument(1, [], new() { ["test.wav"] = path }, false, false),
                root, new TemplatePlacement.Append());
        }
        catch (InvalidDataException) { failed = true; }
        yield return (failed && dest.Tracks.GraphRevision == revision && dest.Tracks.Count == before && dest.Tracks.Contains(guide) &&
            dest.Tracks.HasClipboard && dest.History.CanRedo && dest.History.Redo() && dest.Tracks.Count == before + 1,
            "templates: late device failure rolls back a loaded sampler and preserves redo and clipboard");

        var loop = new ProjectDocument();
        loop.Tracks.Add(new TrackDto { Type = (int)TrackKind.Group, MainOutput = 1 });
        loop.Tracks.Add(new TrackDto { Type = 0, GroupId = 0 });
        bool rejected = false;
        try { TemplateValidation.Validate(loop, new TemplateDocument(1, [], new(), false, false)); }
        catch (InvalidDataException) { rejected = true; }
        yield return (rejected, "templates: group output routed back through its child is rejected");
        loop.Tracks[1].MainOutput = -2;
        TemplateValidation.Validate(loop, new TemplateDocument(1, [], new(), false, false));
        foreach (var kind in new[] { int.MaxValue, -1, 1 })
        {
            var damaged = new ProjectDocument();
            damaged.Tracks.Add(new TrackDto { Type = 1, Instrument = new InstrumentDto { Kind = kind } });
            bool invalid = false;
            try { TemplateValidation.Validate(damaged, new TemplateDocument(1, [], new(), false, false)); }
            catch (InvalidDataException) { invalid = true; }
            yield return (invalid, $"templates: incomplete or unsupported instrument {kind} rejected before restore");
        }

        string longPath = Path.Combine(root, "recording.wav");
        using (var wav = new Nota.Infrastructure.WavWriter(longPath, 44100, 2, WavBitDepth.Float32))
        {
            var second = new float[44100 * 2];
            for (int i = 0; i < 120; i++) wav.WriteFrames(second, 44100);
        }
        var recording = source.Tracks.AddAudio();
        recording.Clips.AddAudio(longPath, 0);
        var original = Value(store.ListAsync(default)).Entries.Single(e => e.Name == request.Name);
        var replace = request with { TrackIds = [recording.Id], IncludeContent = true, Replace = original.Key };
        using var cancel = new CancellationTokenSource();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var pending = store.SaveAsync(replace, cancel.Token);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        bool yielded = !pending.IsCompleted;
        cancel.Cancel();
        var cancelled = pending.GetAwaiter().GetResult();
        yield return (yielded && bytes < 4 * 1024 * 1024 &&
            cancelled is TemplateResult<TrackTemplateEntry>.Failure { Error.Kind: TemplateFailure.Cancelled },
            $"templates: cancelling two minutes of audio after yielding ({bytes} caller bytes)");
        var saving = store.SaveAsync(replace, default);
        source.Reset();
        source.Tracks.AddAudio();
        yield return (saving.GetAwaiter().GetResult() is TemplateResult<TrackTemplateEntry>.Failure { Error.Kind: TemplateFailure.Stale } &&
            Value(store.ListAsync(default)).Entries.Any(e => e.Key == original.Key),
            "templates: project reset during media copy cannot publish a replacement");
    }
}
