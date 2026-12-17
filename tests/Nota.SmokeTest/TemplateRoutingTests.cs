// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class TemplateRoutingTests
{
    private static T Value<T>(Task<TemplateResult<T>> task) =>
        task.GetAwaiter().GetResult() is TemplateResult<T>.Success ok ? ok.Value :
            throw new InvalidOperationException(task.Result.ToString());

    internal static IEnumerable<(bool, string)> Run(string root)
    {
        using var source = new Nota.Engine.Engine();
        var group = source.Tracks.AddGroup();
        var sub = source.Tracks.AddGroup();
        var key = source.Tracks.AddInstrument();
        var lead = source.Tracks.AddInstrument();
        source.Tracks.SetGroup(sub, group);
        source.Tracks.SetGroup(key, sub);
        source.Tracks.SetGroup(lead, sub);
        key.Name = "Trigger";
        lead.Name = "Lead";
        lead.SetMidiSources([key.Id]);
        var chain = lead.Devices;
        int compressor = chain.AddAudioEffectIndex(1);
        chain.SetAudioEffectSidechainSource(compressor, key.Id);
        chain.SetPresetTag(PresetSurfaceKind.Effect, compressor, "user:Voice", "Voice");
        chain.SetAudioEffectParameter(compressor, 0, -40f);
        chain.SetAudioEffectParameter(compressor, 1, 10f);
        chain.SetAudioEffectParameter(compressor, 2, 1f);
        var store = new TrackTemplateStore(source.Project(), root);
        var saved = Value(store.SaveAsync(new([group.Id, key.Id], Guid.Empty, "Nested"), default));
        using var dest = new Nota.Engine.Engine();
        var target = dest.Project();
        var library = new TrackTemplateStore(target, root);
        var append = new TemplatePlacement.Append();
        var first = Value(library.InsertAsync(saved.Key, append, default)).TrackIds;
        var second = Value(library.InsertAsync(saved.Key, append, default)).TrackIds;
        bool Wired(IReadOnlyList<int> ids)
        {
            var result = dest.Tracks.FindById(ids[3])!;
            return ids.Count == 4 && result.TryGetSnapshot(out var info) && info.GroupId == ids[1] &&
                dest.Tracks.FindById(ids[1])!.TryGetSnapshot(out var child) && child.GroupId == ids[0] &&
                result.GetMidiSources().SequenceEqual(new[] { ids[2] }) &&
                result.Devices.GetAudioEffectSidechainSource(0) == ids[2];
        }
        yield return (Wired(first) && Wired(second) && !first.Intersect(second).Any(),
            "templates: nested MIDI and compressor sidechains stay inside each copy");
        yield return (dest.History.Undo() && dest.Tracks.Count == 4 && Wired(first) &&
            dest.History.Redo() && Wired(second), "templates: nested routes survive undo and redo");
        var trigger = dest.Tracks.FindById(second[2])!;
        trigger.Clips.SetNotes(trigger.Clips.AddMidi(0, 8), [new MidiNote(36, 0, 8, 1f)]);
        yield return (Isolated(dest, first[3], second[3]),
            "templates: only the edited copy receives MIDI and compressor key after redo");
        dest.Tracks.FindById(second[0])!.SetVolume(0.2f);
        var third = Value(library.InsertAsync(saved.Key, append, default)).TrackIds;
        float Volume(int id) => dest.Tracks.FindById(id)!.TryGetSnapshot(out var info) ? info.Volume : -1;
        yield return (Volume(first[0]) == Volume(third[0]) && Volume(first[0]) != Volume(second[0]),
            "templates: changing a copied group leaves earlier and future copies untouched");
        var fx = dest.Tracks.FindById(first[3])!.Devices;
        yield return (Math.Abs(fx.GetPluginParameter(0, 0) - chain.GetPluginParameter(0, 0)) < 0.0001f &&
            fx.GetPresetTagInfo(fx.GetPresetTag(PresetSurfaceKind.Effect, 0))?.Name == "Voice",
            "templates: effect preset and manual adjustment survive insertion");
        var warnings = new List<string>();
        string song = Path.Combine(root, "nested.nota");
        ProjectService.Save(ProjectService.Capture(target, new TransportState(120, 0, false, false), warnings), song, target.Audio);
        var reopened = ProjectService.Apply(ProjectService.Load(song), target, song);
        var ids = Enumerable.Range(0, dest.Tracks.Count).Select(i => dest.Tracks.At(i)!.Id).ToArray();
        yield return (warnings.Count == 0 && reopened.Count == 0 && ids.Length == 12 && ids.Chunk(4).All(Wired),
            "templates: nested wiring survives destination reopen");
        yield return (Isolated(dest, ids[3], ids[7]),
            "templates: routed MIDI and compressor key remain isolated after reopen");

        var vocal = source.Tracks.AddAudio();
        vocal.Name = "Solo vocal";
        vocal.Devices.AddAudioEffectIndex(0);
        int comp = vocal.Devices.AddAudioEffectIndex(1);
        vocal.Devices.SetPresetTag(PresetSurfaceKind.Effect, comp, "user:Voice", "Voice");
        vocal.Devices.SetPluginParameter(comp, 0, 0.43f);
        var duplicate = source.Tracks.Duplicate(vocal)!.Devices;
        var voice = Value(store.SaveAsync(new([vocal.Id], Guid.Empty, "Vocal chain"), default));
        var copy = Value(library.InsertAsync(voice.Key, append, default));
        var actual = dest.Tracks.FindById(copy.TrackIds.Single())!.Devices;
        yield return (duplicate.AudioEffectCount == 2 && actual.AudioEffectCount == 2 &&
            Enumerable.Range(0, 2).All(i =>
                actual.GetAudioEffectBuiltinKind(i) == duplicate.GetAudioEffectBuiltinKind(i) &&
                actual.GetPluginParameterCount(i) == duplicate.GetPluginParameterCount(i) &&
                Enumerable.Range(0, duplicate.GetPluginParameterCount(i)).All(p =>
                    Math.Abs(actual.GetPluginParameter(i, p) - duplicate.GetPluginParameter(i, p)) < 0.0001f)),
            "templates: solo vocal chain matches Duplicate in order and parameter values");
    }

    private static bool Isolated(Nota.Engine.Engine engine, int idle, int active)
    {
        var silent = engine.Tracks.FindById(idle)!;
        var playing = engine.Tracks.FindById(active)!;
        engine.RenderOffline(new float[2], 1, 44100);
        engine.Transport.Seek(0);
        engine.Transport.Play();
        engine.RenderOffline(new float[64000], 32000, sampleRate: null);
        bool isolated = engine.Mixer.TryReadTrackMeter(active, out var signal) && signal.PeakLeft > 0.0001f &&
            engine.Mixer.TryReadTrackMeter(idle, out var quiet) && quiet.PeakLeft < 0.00001f &&
            playing.Devices.GetAudioEffectGainReduction(0) > 3 && silent.Devices.GetAudioEffectGainReduction(0) < 0.5f;
        engine.Transport.Stop();
        return isolated;
    }

    internal static bool Hosted(int catalog, string root)
    {
        using var engine = new Nota.Engine.Engine();
        var track = engine.Tracks.AddPluginInstrument(catalog);
        engine.WaitForPluginLoads(60000);
        ulong revision = engine.Tracks.GraphRevision;
        Track abandoned;
        using (engine.Tracks.BeginInsertion())
            abandoned = engine.Tracks.AddPluginInstrument(catalog);
        if (engine.WaitForPluginLoads(60000) != 0 || abandoned.IsAvailable ||
            engine.Tracks.GraphRevision != revision || !track.IsAvailable) return false;
        track.Devices.SetPluginParameter(-1, 0, 0.42f);
        float value = track.Devices.GetPluginParameter(-1, 0);
        var store = new TrackTemplateStore(engine.Project(), Path.Combine(root, "templates"));
        var entry = Value(store.SaveAsync(new([track.Id], Guid.Empty, "Probe"), default));
        var copy = Value(store.InsertAsync(entry.Key, new TemplatePlacement.Append(), default));
        engine.WaitForPluginLoads(60000);
        var devices = engine.Tracks.FindById(copy.TrackIds.Single())!.Devices;
        return devices.InstrumentPluginId == track.Devices.InstrumentPluginId &&
            Math.Abs(devices.GetPluginParameter(-1, 0) - value) < 0.0001f;
    }
}
