// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.Infrastructure;

internal sealed class TemplateCapacityException(string? name) : Exception(name);

internal static class TemplateRestore
{
    public static TemplateInsertion Insert(ProjectTarget target, ProjectDocument doc, TemplateDocument metadata,
        string directory, TemplatePlacement placement, IProjectCustomDevices? custom = null,
        CustomDeviceSources? resources = null)
    {
        if (doc.Tracks.Count == 0 || doc.Tracks.Any(t => t.Type is not (0 or 1 or 3)))
            throw new InvalidDataException();
        var missing = ProjectStore.MissingPlugins(doc);
        if (missing.Count > 0) throw new FileNotFoundException(string.Join(", ", missing));
        var tracks = target.Tracks;
        var warnings = new List<string>();
        var external = TemplateRoutes.Resolve(doc, metadata.External, tracks, warnings);
        TemplateRoutes.ResolveRoles(doc, target.Midi, warnings);
        var (group, index) = Position(tracks, placement);
        var errors = new List<string>();
        foreach (var dto in doc.Tracks)
        {
            if (dto.GroupId >= doc.Tracks.Count) throw new InvalidDataException();
            if (dto.SessionSlots.Any(s => s.Scene >= target.Session.SceneCount) ||
                dto.SessionNoStop?.Any(s => s >= target.Session.SceneCount) == true ||
                dto.SessionTakeLengths?.Any(s => s.Scene >= target.Session.SceneCount) == true)
                throw new TemplateCapacityException(dto.Name);
        }

        using var edit = tracks.BeginInsertion();
        var staged = target with { Samples = new(tracks) };
        var created = ProjectService.RestoreTracks(staged, doc, directory, errors, external, metadata.References);
        if (errors.Count != 0) throw new InvalidDataException(string.Join(Environment.NewLine, errors));
        var ids = new List<int>();
        for (int i = 0; i < created.Count; i++)
        {
            var track = created[i] ?? throw new InvalidDataException();
            var dto = doc.Tracks[i];
            ValidateDevices(track, dto);
            if (!track.TryGetSnapshot(out var row) ||
                row.ClipCount != dto.AudioClips.Count + dto.MidiClips.Count ||
                (dto.GroupId >= 0 && row.GroupId != created[dto.GroupId]?.Id))
                throw new InvalidDataException(dto.Name);
            if (dto.GroupId < 0 && group is not null) tracks.SetGroup(track, group);
            ids.Add(track.Id);
        }
        // A missing instrument stand-in still reports the saved ID. Check the
        // staged racks even for older revisions without a separate inventory.
        var racks = created.SelectMany((track, i) => TemplateRack.Describe(track!, i)).ToArray();
        foreach (var item in racks)
            if (item is { Host: >= -1, Slot: -1, Kind: < 0, Identity.Length: > 0 } &&
                PluginHost.FindIndex(item.Identity) < 0)
                throw new FileNotFoundException(item.Identity);
        if (metadata.RackContents is { } expected && !racks.SequenceEqual(expected))
            throw new InvalidDataException(ProjectService.ManifestName);
        // TrackCollection.Move moves one row. Place every descendant as well as each
        // root at the same gap in reverse order to keep the saved order contiguous.
        if (index >= 0)
            for (int i = created.Count - 1; i >= 0; i--)
                tracks.Move(created[i]!, index);
        if (resources is not null)
        {
            if (custom is null) throw new FileNotFoundException(Loc.T("track_templates.custom_unavailable"));
            custom.ApplySamples(resources.Samples);
            custom.Apply(resources.Scripts);
        }
        edit.Commit();
        target.Samples.MergeFrom(staged.Samples);
        return new(ids, warnings);
    }

    private static (Track? Parent, int Index) Position(TrackCollection tracks, TemplatePlacement placement)
    {
        var rows = TemplateCapture.Snapshot(tracks).Where(r => r.Info.Kind != TrackKind.Return)
            .Select(r => new TemplateTrack(r.Info.Id, r.Track.Name, r.Info.Kind, r.Info.GroupId)).ToArray();
        var (parent, index) = TemplateRouting.Position(rows, placement) ?? throw new StaleTemplateException();
        return (parent < 0 ? null : tracks.FindById(parent) ?? throw new StaleTemplateException(), index);
    }

    // A pending plug-in exposes its scan ID. The loaded instance may use
    // another ID for the same catalog entry, including a different path hash.
    private static bool SamePlugin(string? saved, string actual)
    {
        if (string.IsNullOrEmpty(saved) || string.IsNullOrEmpty(actual)) return false;
        int index = PluginHost.FindIndex(saved);
        return index >= 0 && index == PluginHost.FindIndex(actual);
    }

    private static void ValidateDevices(Track track, TrackDto dto)
    {
        var chain = track.Devices;
        if (dto.Instrument is { } instrument &&
            (chain.InstrumentKind != instrument.Kind ||
             (instrument.Kind == -1 && !SamePlugin(instrument.PluginId, chain.InstrumentPluginId))))
            throw new InvalidDataException(dto.Name);
        if (chain.AudioEffectCount != dto.Devices.Count || chain.MidiEffectCount != dto.MidiEffects.Count)
            throw new InvalidDataException(dto.Name);
        for (int i = 0; i < dto.Devices.Count; i++)
        {
            var effect = dto.Devices[i];
            if (effect.BuiltinKind != chain.GetAudioEffectBuiltinKind(i) ||
                (effect.BuiltinKind < 0 && !SamePlugin(effect.PluginId, chain.GetAudioEffectPluginId(i))))
                throw new InvalidDataException(dto.Name);
        }
        for (int i = 0; i < dto.MidiEffects.Count; i++)
            if (dto.MidiEffects[i].Kind != chain.GetMidiEffectKind(i)) throw new InvalidDataException(dto.Name);
    }
}
