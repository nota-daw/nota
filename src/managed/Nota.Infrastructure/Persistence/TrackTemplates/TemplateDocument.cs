// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Application.Browser;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.Infrastructure;

internal sealed record ExternalTrack(string Name, TrackKind Kind, int Bus);
internal sealed record TemplateDocument(int Version, ExternalTrack[] External, Dictionary<string, string> References,
    bool IncludeContent, bool CopyMedia)
{
    public Dictionary<string, string> Digests { get; init; } = new();
    public TemplateRack[]? RackContents { get; init; }
}

internal static class TemplateCapture
{
    internal static List<(Track Track, TrackSnapshot Info)> Snapshot(TrackCollection tracks)
    {
        var rows = new List<(Track, TrackSnapshot)>();
        for (int i = 0; i < tracks.Count; i++)
        {
            if (tracks.At(i) is not { } track || !track.TryGetSnapshot(out var info))
                throw new StaleTemplateException();
            rows.Add((track, info));
        }
        return rows;
    }

    internal static (ProjectDocument, TemplateDocument) Capture(ProjectTarget target, SaveTrackTemplate request,
        string? projectDirectory, string libraryRoot, IProjectCustomDevices? custom)
    {
        var rows = Snapshot(target.Tracks);
        var selected = request.TrackIds.ToHashSet();
        if (selected.Count == 0 || selected.Except(rows.Where(r => r.Info.Kind != TrackKind.Return)
            .Select(r => r.Info.Id)).Any()) throw new StaleTemplateException();
        int previous;
        do
        {
            previous = selected.Count;
            foreach (var row in rows)
                if (selected.Contains(row.Info.GroupId)) selected.Add(row.Info.Id);
        } while (selected.Count != previous);

        var included = rows.Where(r => selected.Contains(r.Info.Id)).ToList();
        var outside = rows.Where(r => !selected.Contains(r.Info.Id)).ToList();
        var indices = included.Concat(outside).Select((row, index) => (row.Info.Id, index))
            .ToDictionary(r => r.Id, r => r.index);
        var doc = new ProjectDocument { DeferSampleHash = true };
        var warnings = new List<string>();
        ProjectService.CaptureTracks(target, doc, warnings, included, indices, false, request.IncludeContent);
        if (warnings.Count > 0) throw new InvalidDataException(string.Join(Environment.NewLine, warnings));
        if (custom is not null)
        {
            var resources = custom.CaptureTracks(selected);
            ProjectStore.WriteCustomDevices(doc, resources.Scripts, resources.Samples);
        }
        else if (doc.Tracks.Any(row => row.Instrument?.Kind == CustomDeviceKinds.Instrument ||
            row.Devices.Any(d => d.BuiltinKind == CustomDeviceKinds.Audio) ||
            row.MidiEffects.Any(d => d.Kind == CustomDeviceKinds.Midi)))
            throw new FileNotFoundException(Loc.T("track_templates.custom_unavailable"));
        foreach (var track in doc.Tracks)
        {
            if (track.GroupId >= included.Count) track.GroupId = -1;
            foreach (var clip in track.AudioClips) clip.ClipSourceId = null;
            foreach (var clip in track.MidiClips) clip.ClipSourceId = null;
        }
        var roleIds = doc.Tracks.Select(t => t.Instrument?.ExternalMidi?.RoleId).OfType<string>().ToHashSet();
        if (roleIds.Count > 0)
            doc.MidiOutputRoles = target.Midi.GetRoles().Where(r => roleIds.Contains(r.Id))
                .Select(r => new MidiOutputRoleDto { Id = r.Id, Name = r.Name }).ToList();
        var endpoints = outside.Select(r => new ExternalTrack(r.Track.Name, r.Info.Kind,
            target.Tracks.GetReturnIndex(r.Info.Id))).ToArray();
        var references = new Dictionary<string, string>();
        if (!request.CopyMedia)
        {
            foreach (var (path, id) in doc.SampleRefs)
            {
                string source = ClipFiles.Source(target.Samples, id) ??
                    ClipFiles.BundleCopy(target.Audio, id, projectDirectory) ??
                    throw new FileNotFoundException(Loc.T("track_templates.no_source"), path);
                // A template revision can disappear on replacement or deletion.
                // Keep its samples in the copy queue even in reference mode.
                string? revision = Path.GetDirectoryName(Path.GetDirectoryName(source));
                if (revision is not null && Guid.TryParseExact(Path.GetFileName(revision), "N", out _) &&
                    SampleFolderRules.IsSameOrInside(revision, libraryRoot)) continue;
                references.Add(path, source);
            }
            foreach (string path in references.Keys) doc.SampleRefs.Remove(path);
        }
        return (doc, new TemplateDocument(1, endpoints, references, request.IncludeContent, request.CopyMedia)
        {
            RackContents = included.SelectMany((row, i) => TemplateRack.Describe(row.Track, i)).ToArray()
        });
    }
}
