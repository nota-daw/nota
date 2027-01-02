// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Infrastructure;
using Nota.Presentation;

namespace Nota.SmokeTest;

internal static class TrackTemplateTests
{
    private static T Value<T>(Task<TemplateResult<T>> operation) =>
        operation.GetAwaiter().GetResult() switch
        {
            TemplateResult<T>.Success ok => ok.Value,
            TemplateResult<T>.Failure error => throw new InvalidOperationException(error.Error.ToString()),
            _ => throw new InvalidOperationException()
        };

    private static IEnumerable<(bool, string)> Media(string root)
    {
        using var engine = new Nota.Engine.Engine();
        string drums = Path.Combine(root, "drums.wav"), vocals = Path.Combine(root, "vocals.wav");
        WavWriter.WriteSine(drums, 0.25, 110, 44100);
        WavWriter.WriteSine(vocals, 0.5, 330, 44100);
        var target = engine.Project();
        var sampler = target.Tracks.AddSampler(drums);
        var audio = target.Tracks.AddAudio();
        int clip = audio.Clips.AddAudio(vocals, 0);
        if (!sampler.TryGetSamplerInfo(out var sample) || !audio.Clips.TryGetAudioClipInfo(clip, out var info))
            throw new InvalidOperationException("Template sample fixture failed");
        target.Samples.SetSource(sample.SampleId, drums);
        target.Samples.SetSource(info.SampleId, vocals);
        target.Session.AddMidiClip(sampler, 0);
        audio.RestoreTake(vocals, 1, 1, 0, 0, 11025);
        if (!audio.TryGetTakeInfo(0, out var take)) throw new InvalidOperationException("Missing take");
        target.Samples.SetSource(take.SampleId, vocals);
        var store = new TrackTemplateStore(target, root);
        foreach (bool copy in new[] { true, false })
        foreach (bool content in new[] { false, true })
        {
            var saved = Value(store.SaveAsync(new([sampler.Id, audio.Id], Guid.Empty,
                $"Media-{copy}-{content}", content, copy), default));
            using var dest = new Nota.Engine.Engine();
            var destTarget = dest.Project();
            var loader = new TrackTemplateStore(destTarget, root);
            var append = new TemplatePlacement.Append();
            var result = Value(loader.InsertAsync(saved.Key, append, default));
            var inserted = dest.Tracks.FindById(result.TrackIds[1])!;
            yield return (inserted.TryGetSnapshot(out var row) && row.ClipCount == (content ? 1 : 0) &&
                dest.Tracks.FindById(result.TrackIds[0])!.TryGetSamplerInfo(out var sound) && sound.SampleId > 0,
                $"templates: sampler and vocal content={content}, copy={copy}");
            var drumTrack = dest.Tracks.FindById(result.TrackIds[0])!;
            yield return (inserted.TakeCount == (content ? 1 : 0) &&
                (dest.Session.GetSlotState(drumTrack, 0) == Nota.Engine.SlotState.Filled) == content,
                $"templates: Session clips and take lanes content={content}, copy={copy}");
            yield return (TrackTemplateMediaTests.Audible(dest) == content,
                $"templates: vocal playback content={content}, copy={copy}");
            inserted.SetMute(true);
            dest.Transport.Seek(0);
            int trigger = drumTrack.Clips.AddMidi(0, 4);
            drumTrack.Clips.SetNotes(trigger, [new Nota.Engine.MidiNote(60, 0, 1, 1f)]);
            yield return (TrackTemplateMediaTests.Audible(dest),
                $"templates: sampler playback content={content}, copy={copy}");
            File.Move(vocals, vocals + ".away");
            if (!copy && content)
            {
                ulong moved = 0;
                var stale = loader.InsertAsync(saved.Key, new TemplatePlacement.Header(inserted.Id), default, _ =>
                {
                    dest.Tracks.Move(inserted, 0);
                    moved = dest.Tracks.GraphRevision;
                    return Task.FromResult(true);
                }).GetAwaiter().GetResult();
                yield return (stale is TemplateResult<TemplateInsertion>.Failure { Error.Kind: TemplateFailure.Stale } &&
                    dest.Tracks.GraphRevision == moved && dest.Tracks.Count == 2 && dest.Tracks.At(0)?.Id == inserted.Id,
                    "templates: moving the anchor during confirmation preserves the move and rejects insertion");
                var partial = Value(loader.InsertAsync(saved.Key, append, default,
                    paths => Task.FromResult(paths.SequenceEqual(new[] { vocals }))));
                var retained = dest.Tracks.FindById(partial.TrackIds[0])!;
                yield return (retained.TryGetSamplerInfo(out var live) && live.SampleId > 0 &&
                    dest.Session.GetSlotState(retained, 0) == Nota.Engine.SlotState.Filled &&
                    dest.Tracks.FindById(partial.TrackIds[1])!.TakeCount == 0,
                    "templates: missing vocal leaves sampler and MIDI Session content intact");
            }
            File.Move(drums, drums + ".away");
            int count = dest.Tracks.Count;
            var missing = loader.InsertAsync(saved.Key, append, default).GetAwaiter().GetResult();
            yield return ((missing is TemplateResult<TemplateInsertion>.Success) == copy &&
                dest.Tracks.Count == count + (copy ? 2 : 0), $"templates: missing originals content={content}, copy={copy}");
            if (!copy)
            {
                int prompts = 0;
                var cancelled = loader.InsertAsync(saved.Key, append, default, paths =>
                {
                    prompts++;
                    return Task.FromResult(false);
                }).GetAwaiter().GetResult();
                yield return (prompts == 1 && dest.Tracks.Count == count &&
                    cancelled is TemplateResult<TemplateInsertion>.Failure { Error.Kind: TemplateFailure.Cancelled },
                    $"templates: cancelling missing media leaves project unchanged content={content}");
                var recovered = Value(loader.InsertAsync(saved.Key, append, default, paths =>
                    Task.FromResult(paths.Count == (content ? 2 : 1) && paths.Contains(drums) && paths.Contains(vocals) == content)));
                var empty = dest.Tracks.FindById(recovered.TrackIds[1])!;
                yield return (recovered.TrackIds.Count == 2 && empty.TakeCount == 0 &&
                    empty.TryGetSnapshot(out var silent) && silent.ClipCount == 0 &&
                    dest.History.Undo() && dest.Tracks.Count == count,
                    $"templates: continue without samples inserts both tracks in one undo content={content}");
            }
            File.Move(drums + ".away", drums);
            File.Move(vocals + ".away", vocals);
            if (copy && !content)
            {
                // The fixture lives under Temp, where provenance ignores ordinary
                // sources. Record the path as it would be in a user library.
                if (!drumTrack.TryGetSamplerInfo(out var loaded)) throw new InvalidOperationException();
                string revision = Value(loader.LocateAsync(saved.Key));
                destTarget.Samples.SetSource(loaded.SampleId,
                    Directory.GetFiles(revision, "*.wav", SearchOption.AllDirectories).Single());
                var replaced = loader.SaveAsync(new([drumTrack.Id], Guid.Empty, saved.Name,
                    CopyMedia: false, Replace: saved.Key), default).GetAwaiter().GetResult();
                yield return (replaced is TemplateResult<TrackTemplateEntry>.Success,
                    "templates: reference-mode replacement publishes successfully");
                yield return (replaced is TemplateResult<TrackTemplateEntry>.Success ok &&
                    loader.InsertAsync(ok.Value.Key, append, default).GetAwaiter().GetResult()
                        is TemplateResult<TemplateInsertion>.Success,
                    "templates: replacing a copied sampler in reference mode preserves its audio");
            }
            if (!copy)
            {
                var retry = Value(loader.InsertAsync(saved.Key, append, default));
                yield return (dest.Tracks.FindById(retry.TrackIds[0])!.TryGetSamplerInfo(out var again) &&
                    again.SampleId > 0 && dest.Tracks.FindById(retry.TrackIds[1])!.TakeCount == (content ? 1 : 0),
                    $"templates: returning originals restores saved media content={content}");
            }
        }
    }

    private static IEnumerable<(bool, string)> Roles(string root)
    {
        using var source = new Nota.Engine.Engine();
        string role = Nota.Application.Midi.MidiOutputRoles.Create(source.Midi, "Stage", "test:X", "X");
        var synth = source.Tracks.AddInstrument(Nota.Engine.InstrumentKind.ExternalMidi);
        synth.SetExternalMidi("", 3, "", "");
        Nota.Application.Midi.MidiOutputRoles.Assign(source.Midi, synth, role);
        var store = new TrackTemplateStore(source.Project(), root);
        var request = new SaveTrackTemplate([synth.Id], Guid.Empty, "Stage", ProjectGeneration: store.ProjectGeneration);
        var entry = Value(store.SaveAsync(request, default));
        source.Reset();
        source.Tracks.AddAudio();
        var stale = store.SaveAsync(request with { Replace = entry.Key }, default).GetAwaiter().GetResult();
        yield return (stale is TemplateResult<TrackTemplateEntry>.Failure { Error.Kind: TemplateFailure.Stale } &&
            Value(store.ListAsync(default)).Entries.Any(e => e.Key == entry.Key), "templates: stale save preserves revision after reset");
        using var dest = new Nota.Engine.Engine();
        var library = new TrackTemplateStore(dest.Project(), root);
        var append = new TemplatePlacement.Append();
        var missing = Value(library.InsertAsync(entry.Key, append, default));
        yield return (missing.Warnings.Count == 1 && dest.Midi.GetRoles().Count == 0 &&
            dest.Tracks.FindById(missing.TrackIds.Single())!.GetExternalMidi()?.OutputUid == "",
            "templates: missing output role disconnects without importing a port");
        string local = Nota.Application.Midi.MidiOutputRoles.Create(dest.Midi, "Stage", "test:Y", "Y");
        var matched = Value(library.InsertAsync(entry.Key, append, default));
        yield return (matched.Warnings.Count == 0 && dest.Midi.GetRoles().Count == 1 &&
            dest.Tracks.FindById(matched.TrackIds.Single())!.GetExternalMidi() is { Channel: 3, OutputUid: "test:Y" } port &&
            port.RoleId == local, "templates: same-name role uses destination port and saved channel");
    }

    private static IEnumerable<(bool, string)> Band(string root)
    {
        using var source = new Nota.Engine.Engine();
        var guitars = source.Tracks.AddGroup();
        var instruments = new[] { source.Tracks.AddAudio(), source.Tracks.AddAudio(),
            source.Tracks.AddAudio(), source.Tracks.AddInstrument(), source.Tracks.AddAudio() };
        string[] names = ["Rhythm L", "Rhythm R", "Bass", "Drums", "Vocals"];
        for (int i = 0; i < names.Length; i++)
        {
            instruments[i].Name = names[i];
            instruments[i].SetVolume(0.5f + i * 0.05f);
        }
        source.Tracks.SetGroup(instruments[0], guitars);
        source.Tracks.SetGroup(instruments[1], guitars);
        var store = new TrackTemplateStore(source.Project(), root);
        var request = new SaveTrackTemplate(instruments.Select(t => t.Id).ToArray(), Guid.Empty, "Standard band");
        var saved = Value(store.SaveAsync(request, default));
        using var destination = new Nota.Engine.Engine();
        var guide = destination.Tracks.AddAudio();
        var project = destination.Project();
        var library = new TrackTemplateStore(project, root);
        using var browser = new BrowserViewModel(new EmptyPluginCatalog(), new EmptyPresetLibrary(), new FactoryPresetCatalog());
        var tree = browser.SetTemplates(Value(library.ListAsync(default)), library.LibraryDirectory);
        yield return (tree.TemplateLibraryDirectory == root && tree.CanOpenPresetFolder && !tree.IsSavedPreset,
            "templates: root opens the library without a delete action");
        browser.ToggleExpand(tree);
        var item = browser.Presets.Single(row => row.Template == saved.Key);
        yield return (item.Name == request.Name && tree.Children.Contains(item),
            "templates: Browser and context menus share the saved band entry");
        var inserted = Value(library.InsertAsync(saved.Key, new TemplatePlacement.Header(guide.Id), default));
        yield return (inserted.TrackIds.Count == 5 && inserted.TrackIds.Select((id, i) =>
            destination.Tracks.FindById(id) is { } track && track.Name == names[i] &&
            track.TryGetSnapshot(out var snapshot) && snapshot.GroupId < 0 &&
            Math.Abs(snapshot.Volume - (0.5f + i * 0.05f)) < 0.0001f).All(ok => ok),
            "templates: five tracks retain order and levels and detach from omitted parents");
        string song = Path.Combine(root, "band.nota");
        var warnings = new List<string>();
        var captured = ProjectService.Capture(project, new TransportState(120, 0, false, false), warnings);
        ProjectService.Save(captured, song, project.Audio);
        Value(store.SaveAsync(request with { TrackIds = [instruments[0].Id], Replace = saved.Key }, default));
        var reopened = ProjectService.Apply(ProjectService.Load(song), project, song);
        yield return (warnings.Count == 0 && reopened.Count == 0 && destination.Tracks.Count == 6,
            "templates: saved project is independent of later template replacement");
    }

    public static IEnumerable<(bool, string)> Run()
    {
        var root = Directory.CreateTempSubdirectory("nota-templates-");
        try
        {
            using var source = new Nota.Engine.Engine();
            var tracks = source.Tracks;
            var group = tracks.AddGroup();
            group.Name = "Guitars";
            var left = tracks.AddAudio();
            var right = tracks.AddAudio();
            left.Name = "Left";
            right.Name = "Right";
            tracks.SetGroup(left, group);
            tracks.SetGroup(right, group);
            var bus = tracks.AddReturn()!;
            bus.Name = "Room";
            left.SetSend(tracks.GetReturnIndex(bus.Id), 0.35f);
            right.SetSend(tracks.GetReturnIndex(bus.Id), 0.65f);
            var store = new TrackTemplateStore(source.Project(), root.FullName);
            int volumeLane = left.Automation.Add(Nota.Engine.AutomationTarget.Volume, -1);
            left.Automation.SetPoints(volumeLane, [new Nota.Engine.AutomationPoint(0, 0.35f)]);
            left.Automation.SetPoints(left.Automation.AddSend(bus.Id), [new Nota.Engine.AutomationPoint(0, 0.4f)]);
            var folder = Value(store.CreateFolderAsync(Guid.Empty, "Band", default));
            var nested = Value(store.CreateFolderAsync(folder.Id, "Rock", default));
            var entry = Value(store.SaveAsync(new([group.Id, left.Id], nested.Id, "Rhythm", IncludeContent: true), default));
            Value(store.SaveAsync(new([right.Id], folder.Id, "Rhythm"), default));
            using var destination = new Nota.Engine.Engine();
            store = new TrackTemplateStore(destination.Project(), root.FullName);
            yield return (Value(store.ListAsync(default)).Entries.Count == 2, "templates: names are scoped to folders");
            var guide = destination.Tracks.AddAudio();
            guide.Name = "Room"; // Same name as the source return, wrong track kind.
            destination.Tracks.AddReturn()!.Name = "Delay";
            var afterGuide = new TemplatePlacement.Header(guide.Id);
            var first = Value(store.InsertAsync(entry.Key, afterGuide, default));
            yield return (first.TrackIds.Count == 3 && first.Warnings.Count == 2 &&
                first.Warnings.All(w => w.Contains("Room")) &&
                destination.Tracks.FindById(first.TrackIds[1])?.Name == "Left",
                "templates: group expands once, missing bus warns and names survive");
            yield return (first.TrackIds.Skip(1).All(id => destination.Tracks.FindById(id)!.GetSend(0) == 0),
                "templates: a same-name audio track never resolves a send");
            var room = destination.Tracks.AddReturn()!;
            room.Name = "Room";
            int before = destination.Tracks.Count;
            var second = Value(store.InsertAsync(entry.Key, afterGuide, default));
            var restoredLeft = destination.Tracks.FindById(second.TrackIds[1])!;
            yield return (Math.Abs(destination.Tracks.FindById(second.TrackIds[2])!.GetSend(1) - 0.65f) < 0.0001f &&
                Math.Abs(restoredLeft.GetSend(1) - 0.35f) < 0.0001f && restoredLeft.GetSend(0) == 0,
                "templates: send level follows the named bus from slot zero to slot one");
            yield return (restoredLeft.Automation.Count == 2 && restoredLeft.Automation.GetReturnId(1) == room.Id,
                "templates: send automation follows the matched return across bus slots");
            yield return (restoredLeft.Automation.TryGetInfo(0, out var lane) &&
                lane.Target == Nota.Engine.AutomationTarget.Volume &&
                destination.Tracks.FindById(first.TrackIds[1])!.Automation.Count == 1,
                "templates: volume automation survives both resolved and unresolved sends");
            var order = Enumerable.Range(0, destination.Tracks.Count)
                .Select(i => destination.Tracks.At(i)!.Id).ToList();
            yield return (order.Skip(order.IndexOf(guide.Id) + 1).Take(3).SequenceEqual(second.TrackIds),
                "templates: inserted group stays contiguous before the earlier copy");
            yield return (second.Warnings.Count == 0 && !first.TrackIds.Intersect(second.TrackIds).Any() &&
                destination.History.Undo() && destination.Tracks.Count == before &&
                destination.History.Redo() && destination.Tracks.Count == before + 3,
                "templates: unique return matches and one undo removes one copy");
            destination.Tracks.AddReturn()!.Name = "Room";
            var third = Value(store.InsertAsync(entry.Key, afterGuide, default));
            yield return (third.Warnings.Count == 2 && !third.Warnings.Intersect(first.Warnings).Any() &&
                third.TrackIds.Skip(1).All(id => destination.Tracks.FindById(id)!.GetSend(1) == 0),
                "templates: ambiguous returns stay disconnected with a distinct warning");
            right.SetSend(tracks.GetReturnIndex(bus.Id), 0);
            var outside = tracks.AddAudio();
            outside.Name = "Absent bus";
            right.RouteOutputTo(outside);
            var routed = Value(new TrackTemplateStore(source.Project(), root.FullName)
                .SaveAsync(new([right.Id], Guid.Empty, "Output"), default));
            var fallback = Value(store.InsertAsync(routed.Key, afterGuide, default));
            yield return (fallback.Warnings.Count == 1 &&
                destination.Tracks.FindById(fallback.TrackIds.Single())!.GetMainOutput() == destination.Tracks.Master.Id,
                "templates: absent main output falls back to Master");
            var replacement = new SaveTrackTemplate([guide.Id], nested.Id, "Rhythm", Replace: entry.Key);
            string oldDirectory = Value(store.LocateAsync(entry.Key));
            Task<TemplateResult<TrackTemplateEntry>> publishing;
            using (new FileStream(Path.Combine(root.FullName, "catalogue.lock"), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                publishing = store.SaveAsync(replacement, default);
                publishing.Wait(150);
            }
            var updated = Value(publishing);
            yield return (!Directory.Exists(oldDirectory), "templates: successful replacement reclaims the previous revision");
            Task<TemplateResult<TrackTemplateCatalogue>> pendingList;
            using (new FileStream(Path.Combine(root.FullName, "catalogue.lock"), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                pendingList = store.ListAsync(default);
                pendingList.Wait(150);
                using var cancelRefresh = new CancellationTokenSource();
                var refresh = store.ListAsync(cancelRefresh.Token);
                cancelRefresh.CancelAfter(50);
                yield return (refresh.GetAwaiter().GetResult() is TemplateResult<TrackTemplateCatalogue>.Failure
                    { Error.Kind: TemplateFailure.Cancelled }, "templates: waiting for a library lease can be cancelled");
            }
            yield return (pendingList.GetAwaiter().GetResult() is TemplateResult<TrackTemplateCatalogue>.Success,
                "templates: a library refresh waits for an overlapping reader");
            var stale = store.SaveAsync(replacement, default).GetAwaiter().GetResult();
            yield return (updated.Key.Entry == entry.Key.Entry && updated.Key.Revision != entry.Key.Revision &&
                stale is TemplateResult<TrackTemplateEntry>.Failure { Error.Kind: TemplateFailure.Stale } &&
                Value(store.ListAsync(default)).Entries.Count == 3, "templates: stale overwrite preserves both folders");
            var cancelled = store.SaveAsync(replacement with { Replace = updated.Key },
                new CancellationToken(true)).GetAwaiter().GetResult();
            yield return (cancelled is TemplateResult<TrackTemplateEntry>.Failure { Error.Kind: TemplateFailure.Cancelled }
                && Value(store.ListAsync(default)).Entries.Any(e => e.Key == updated.Key),
                "templates: cancelling replacement leaves the saved revision intact");

            int current = destination.Tracks.Count;
            var damaged = Path.Combine(Value(store.LocateAsync(updated.Key)), ProjectService.ManifestName);
            File.AppendAllText(damaged, " ");
            var rejected = store.InsertAsync(updated.Key, afterGuide, default).GetAwaiter().GetResult();
            yield return (rejected is TemplateResult<TemplateInsertion>.Failure &&
                destination.Tracks.Count == current, "templates: changed manifest rejected before insertion");
            var staleDelete = store.DeleteAsync(entry.Key, _ => throw new InvalidOperationException())
                .GetAwaiter().GetResult();
            string folderPath = Value(store.LocateAsync(updated.Key));
            yield return (staleDelete is TemplateResult<bool>.Failure { Error.Kind: TemplateFailure.Stale }
                && Path.GetDirectoryName(damaged) == folderPath && !Value(store.DeleteAsync(updated.Key, _ => false))
                && Value(store.LocateAsync(updated.Key)) == folderPath,
                "templates: reveal locates the current revision, failed or stale delete preserves it");
            bool removed = Value(store.DeleteAsync(updated.Key, path =>
            {
                if (path != folderPath) return false;
                Directory.Delete(path, true);
                return true;
            }));
            var remaining = Value(store.ListAsync(default));
            yield return (removed && !Directory.Exists(folderPath) && remaining.Entries.Count == 2 &&
                remaining.Entries.Any(e => e.Name == "Rhythm" && e.Folder == folder.Id) &&
                remaining.Entries.All(e => e.Key != updated.Key) && destination.Tracks.Count == current,
                "templates: deletion removes only the chosen revision and keeps inserted tracks");
            var snapshot = Value(store.ListAsync(default));
            var child = Value(store.SaveAsync(new([guide.Id], nested.Id, "Child"), default));
            var moved = Path.Combine(root.FullName, child.Key.Revision.ToString("N"));
            Directory.Move(Value(store.LocateAsync(child.Key)), moved);
            var migrated = Value(store.ListAsync(default));
            var parentPath = Value(store.LocateFolderAsync(folder.Id));
            var childPath = Value(store.LocateFolderAsync(nested.Id));
            yield return (Path.GetDirectoryName(childPath) == parentPath &&
                Path.GetDirectoryName(Value(store.LocateAsync(child.Key))) == childPath &&
                Value(store.InsertAsync(child.Key, afterGuide, default)).TrackIds.Count == 1,
                "templates: legacy flat revisions move into nested folders and still load");
            var blocked = store.DeleteFolderAsync(folder.Id, snapshot, _ => true).GetAwaiter().GetResult();
            var denied = store.DeleteFolderAsync(Guid.Empty, migrated, _ => true).GetAwaiter().GetResult();
            yield return (blocked is TemplateResult<bool>.Failure && denied is TemplateResult<bool>.Failure &&
                !Value(store.DeleteFolderAsync(folder.Id, migrated, _ => false)) &&
                Value(store.ListAsync(default)).Entries.Count == migrated.Entries.Count,
                "templates: stale, root and failed folder deletes preserve the library");
            string note = Path.Combine(childPath, "unrelated.txt");
            File.WriteAllText(note, "keep");
            yield return (!Value(store.DeleteFolderAsync(folder.Id, migrated, _ => true)) && File.Exists(note),
                "templates: recursive deletion refuses unrelated files in a subfolder");
            File.Delete(note);
            bool deleted = Value(store.DeleteFolderAsync(folder.Id, migrated, path =>
            {
                if (path != parentPath) return false;
                Directory.Delete(path, true);
                return true;
            }));
            var afterDelete = Value(store.ListAsync(default));
            yield return (deleted && !Directory.Exists(parentPath) && afterDelete.Folders.Count == 0 &&
                afterDelete.Entries.Single().Key == routed.Key && Directory.Exists(Value(store.LocateAsync(routed.Key))),
                "templates: deleting a folder removes only its subtree");
            var empty = destination.Tracks.AddEmptyInstrument();
            var preset = Value(store.SaveAsync(new([empty.Id], Guid.Empty, "Empty"), default));
            var copy = Value(store.InsertAsync(preset.Key, new TemplatePlacement.Append(), default));
            yield return (destination.Tracks.FindById(copy.TrackIds.Single())!.Devices.InstrumentKind == -2,
                "templates: empty instrument tracks round-trip without a plugin");
            foreach (var result in Media(root.FullName)) yield return result;
            foreach (var result in Band(root.FullName)) yield return result;
            foreach (var result in Roles(root.FullName)) yield return result;
            foreach (var result in TemplateRoutingTests.Run(root.FullName)) yield return result;
            foreach (var result in TrackTemplateMediaTests.Run(root.FullName)) yield return result;
        }
        finally { root.Delete(true); }
    }
}
