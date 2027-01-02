// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Application.Samples;
using Nota.Engine;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;

namespace Nota.Infrastructure;

/// <summary>IProjectStore over ProjectService — hides the on-disk document and the
/// capture/apply mechanics behind the use-case surface.</summary>
public sealed class ProjectStore(
    ProjectReset reset,
    TrackCollection tracks,
    Transport transport,
    Mixer mixer,
    MidiIo midi,
    Session session,
    AudioIo audio,
    SampleProvenance samples,
    ISoundFontLibrary? soundFonts = null,
    SampleStreaming? streaming = null) : IProjectStore
{
    private readonly ProjectTarget _target = new(reset.Run, tracks, transport, mixer, midi, session, audio, samples, soundFonts, streaming);
    private string? _uid;
    private string? _bundleDirectory;
    private bool _fresh;   // a new project: saving it over a bundle doesn't take that bundle's uid

    public ITrackTemplateStore CreateTemplateStore() =>
        new TrackTemplateStore(_target, NotaPaths.SubDir("TrackTemplates"), () => _bundleDirectory, () => CustomDevices);
    public string? ProjectUid => _uid;

    /// <summary>The open project's scripts (specs/127); null = the project carries none.</summary>
    public IProjectScripts? Scripts { get; set; }

    /// <summary>The open project's custom device sources (specs/127 step 4); null = none kept.</summary>
    public IProjectCustomDevices? CustomDevices { get; set; }

    public void ForgetProject()
    {
        _uid = null;
        _bundleDirectory = null;
        _fresh = true;
        Scripts?.Apply([]);   // a new project carries no scripts
        CustomDevices?.Apply(new Dictionary<string, string>());
    }

    public IReadOnlyList<string> Save(TransportState transportState, string dir)
    {
        var warnings = new List<string>();
        var doc = ProjectService.Capture(_target, transportState, warnings);
        CaptureScripts(doc);
        // The open project's uid; an opened one without it (an older file, a crash snapshot) takes
        // the uid already in the bundle it is saved to, else a new one.
        doc.Uid = _uid ?? (_fresh ? null : ExistingUid(dir)) ?? Guid.NewGuid().ToString("D");
        ProjectService.Save(doc, dir, audio, warnings);
        _uid = doc.Uid;
        _bundleDirectory = dir;
        _fresh = false;
        return warnings;
    }

    public ProjectLoadResult Load(string dir)
    {
        var doc = ProjectService.Load(dir);
        var warnings = ProjectService.Apply(doc, _target, dir);
        _bundleDirectory = dir;
        Scripts?.Apply(ReadScripts(doc, dir));
        CustomDevices?.ApplySamples(ReadCustomSamples(doc, dir));
        CustomDevices?.Apply(ReadCustomDevices(doc, dir));
        _uid = string.IsNullOrWhiteSpace(doc.Uid) ? null : doc.Uid;
        _fresh = false;
        var transportState = new TransportState(
            doc.Transport.Bpm, doc.Transport.MasterVolume,
            doc.Transport.MetronomeOn, doc.Transport.LoopOn,
            doc.Transport.TimeSigNumerator, doc.Transport.TimeSigDenominator,
            Nota.Application.Samples.MusicalKey.Parse(doc.Transport.Key)?.Code ?? -1,
            PanLawLegacy: doc.Mixer?.PanLawLegacy ?? true);
        return new ProjectLoadResult(transportState, warnings) { MissingPlugins = MissingPlugins(doc), TempoClamped = doc.TempoClamped };
    }

    // The scripts to embed: one entry in the manifest each, the source in scripting/<id>.js (a
    // tool patch: scripting/<id>.patch.json). Reading follows the manifest's file name.
    private void CaptureScripts(ProjectDocument doc)
    {
        if (CustomDevices is { } custom) WriteCustomDevices(doc, custom.Capture(), custom.CaptureSamples());
        if (Scripts?.Capture() is not { Count: > 0 } items) return;
        doc.Scripting ??= new ScriptingDto();
        foreach (var s in items)
        {
            string rel = s.Kind == "toolPatch" ? $"scripting/{s.Id:D}.patch.json" : $"scripting/{s.Id:D}.js";
            doc.ScriptSources[rel] = s.Source;
            doc.Scripting.Items.Add(new ScriptItemDto
            {
                Id = s.Id.ToString("D"), Kind = s.Kind, Name = s.Name, File = rel,
                Fingerprint = ScriptFingerprint(s.Source),
                Version = s.Version, Enabled = s.Enabled,
                Author = s.Author.Length > 0 ? s.Author : null,
                Description = s.Description.Length > 0 ? s.Description : null,
                Draft = s.DraftSource is { } d ? new ScriptDraftDto { Source = d, By = s.DraftBy ?? "", Request = s.DraftRequest ?? "" } : null,
            });
        }
    }

    // Custom devices' scripts: custom/<program fingerprint>.js, listed under scripting.devices.
    internal static void WriteCustomDevices(ProjectDocument doc, IReadOnlyDictionary<string, string> sources,
        IReadOnlyDictionary<string, byte[]> samples)
    {
        if (samples.Count > 0)
        {
            doc.Scripting ??= new ScriptingDto();
            doc.Scripting.Samples = new List<CustomDeviceSourceDto>();
            foreach (var (fp, bytes) in samples.OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                string rel = $"custom/samples/{fp}.wav";
                doc.ScriptBlobs[rel] = bytes;
                doc.Scripting.Samples.Add(new CustomDeviceSourceDto { Fingerprint = fp, File = rel });
            }
        }
        if (sources.Count == 0) return;
        doc.Scripting ??= new ScriptingDto();
        doc.Scripting.Devices = new List<CustomDeviceSourceDto>();
        foreach (var (fp, source) in sources.OrderBy(s => s.Key, StringComparer.Ordinal))
        {
            string rel = $"custom/{fp}.js";
            doc.ScriptSources[rel] = source;
            doc.Scripting.Devices.Add(new CustomDeviceSourceDto { Fingerprint = fp, File = rel });
        }
    }

    // Only read files produced by the bundle writer. A symlink at either level can escape it.
    private static string? ReadBundleSource(string dir, string relative, string expected)
    {
        if (relative != expected) return null;
        string path = Path.Combine(dir, expected);
        try
        {
            if ((File.GetAttributes(Path.GetDirectoryName(path)!) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return null;
            return File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static Dictionary<string, byte[]> ReadCustomSamples(ProjectDocument doc, string dir)
    {
        var samples = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var d in doc.Scripting?.Samples ?? [])
        {
            if (d.Fingerprint is not { Length: 64 } fp || !fp.All(Uri.IsHexDigit) || d.File != $"custom/samples/{fp}.wav") continue;
            string path = Path.Combine(dir, d.File);
            try
            {
                if ((File.GetAttributes(Path.GetDirectoryName(path)!) & FileAttributes.ReparsePoint) != 0 ||
                    (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) continue;
                samples[fp] = File.ReadAllBytes(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return samples;
    }

    internal static Dictionary<string, string> ReadCustomDevices(ProjectDocument doc, string dir)
    {
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var d in doc.Scripting?.Devices ?? [])
        {
            if (d.Fingerprint is { Length: 64 } fp && fp.All(Uri.IsHexDigit) &&
                ReadBundleSource(dir, d.File, $"custom/{fp}.js") is { } source) sources[fp] = source;
        }
        return sources;
    }

    // Same as Nota.Scripting's Fingerprint: SHA-256 of the text with LF line ends.
    private static string ScriptFingerprint(string source) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source.Replace("\r\n", "\n").Replace('\r', '\n'))));

    // The embedded scripts as the files in the bundle are now (an outside edit included: trust
    // compares the text). A missing or unreadable file is skipped.
    private static List<ProjectScript> ReadScripts(ProjectDocument doc, string dir)
    {
        var list = new List<ProjectScript>();
        foreach (var d in doc.Scripting?.Items ?? [])
        {
            if (!Guid.TryParse(d.Id, out var id)) continue;
            string expected = d.Kind == "toolPatch" ? $"scripting/{id:D}.patch.json" : $"scripting/{id:D}.js";
            if (ReadBundleSource(dir, d.File, expected) is not { } source) continue;
            list.Add(new ProjectScript(id, d.Kind, d.Name, source, d.Version, d.Author ?? "", d.Description ?? "", d.Enabled,
                d.Draft?.Source, d.Draft?.By, d.Draft?.Request));
        }
        return list;
    }

    // Every "pluginId" in the document (instruments, effects on any track or bus) that the
    // catalog can't resolve — offered for install from the plugin registry after load.
    internal static List<string> MissingPlugins(ProjectDocument doc)
    {
        var missing = new List<string>();
        void Walk(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject o:
                    foreach (var (key, value) in o)
                    {
                        if (key == "pluginId" && value is JsonValue v && v.TryGetValue(out string? id)
                            && id.Length > 0 && !missing.Contains(id) && PluginHost.FindIndex(id) < 0)
                            missing.Add(id);
                        else Walk(value);
                    }
                    break;
                case JsonArray a:
                    foreach (var item in a) Walk(item);
                    break;
            }
        }
        Walk(JsonNode.Parse(ProjectService.SerializeManifest(doc)));
        return missing;
    }

    // The uid in a bundle's manifest, or null (no bundle, an older file, unreadable).
    private static string? ExistingUid(string dir)
    {
        try
        {
            string manifest = Path.Combine(dir, ProjectService.ManifestName);
            if (!File.Exists(manifest)) return null;
            return JsonNode.Parse(File.ReadAllText(manifest))?["uid"]?.GetValue<string>() is { Length: > 0 } u ? u : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    internal ProjectDocument CaptureRecovery(TransportState transportState) =>
        ProjectService.Capture(_target, transportState, new List<string>());

    public string Fingerprint(TransportState transportState)
    {
        // Session sample names avoid reading audio; state blobs are already captured and
        // must participate in change detection even when no host-visible parameter changed.
        var doc = ProjectService.Capture(_target, transportState, new List<string>(), contentNames: false,
                                         includeEditorPreviews: false);
        CaptureScripts(doc);
        var result = new StringBuilder(ProjectService.SerializeManifest(doc));
        foreach (var (name, bytes) in doc.StateBlobs.OrderBy(x => x.Key, StringComparer.Ordinal))
            result.Append('\n').Append(name).Append(':').Append(Convert.ToHexString(SHA256.HashData(bytes)));
        return result.ToString();
    }
}
