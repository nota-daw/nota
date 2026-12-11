// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;

namespace Nota.Infrastructure;

/// <summary>IProjectStore over ProjectService — hides the on-disk document and the
/// capture/apply mechanics behind the use-case surface.</summary>
public sealed class ProjectStore : IProjectStore
{
    private string? _uid;
    private bool _fresh;   // a new project: saving it over a bundle doesn't take that bundle's uid

    public string? ProjectUid => _uid;

    public void ForgetProject() { _uid = null; _fresh = true; }

    public IReadOnlyList<string> Save(IAudioEngine engine, TransportState transport, string dir)
    {
        var warnings = new List<string>();
        var doc = ProjectService.Capture(engine, transport, warnings);
        // The open project's uid; an opened one without it (an older file, a crash snapshot) takes
        // the uid already in the bundle it is saved to, else a new one.
        doc.Uid = _uid ?? (_fresh ? null : ExistingUid(dir)) ?? Guid.NewGuid().ToString("D");
        ProjectService.Save(doc, dir, engine);
        _uid = doc.Uid;
        _fresh = false;
        return warnings;
    }

    public ProjectLoadResult Load(IAudioEngine engine, string dir)
    {
        var doc = ProjectService.Load(dir);
        var warnings = ProjectService.Apply(doc, engine, dir);
        _uid = string.IsNullOrWhiteSpace(doc.Uid) ? null : doc.Uid;
        _fresh = false;
        var transport = new TransportState(
            doc.Transport.Bpm, doc.Transport.MasterVolume,
            doc.Transport.MetronomeOn, doc.Transport.LoopOn,
            doc.Transport.TimeSigNumerator, doc.Transport.TimeSigDenominator,
            Nota.Application.Samples.MusicalKey.Parse(doc.Transport.Key)?.Code ?? -1,
            PanLawLegacy: doc.Mixer?.PanLawLegacy ?? true);
        return new ProjectLoadResult(transport, warnings) { MissingPlugins = MissingPlugins(doc), TempoClamped = doc.TempoClamped };
    }

    // Every "pluginId" in the document (instruments, effects on any track or bus) that the
    // catalog can't resolve — offered for install from the plugin registry after load.
    private static List<string> MissingPlugins(ProjectDocument doc)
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

    public string Fingerprint(IAudioEngine engine, TransportState transport)
    {
        // Session sample names avoid reading audio; state blobs are already captured and
        // must participate in change detection even when no host-visible parameter changed.
        var doc = ProjectService.Capture(engine, transport, new List<string>(), contentNames: false,
                                         includeEditorPreviews: false);
        var result = new StringBuilder(ProjectService.SerializeManifest(doc));
        foreach (var (name, bytes) in doc.StateBlobs.OrderBy(x => x.Key, StringComparer.Ordinal))
            result.Append('\n').Append(name).Append(':').Append(Convert.ToHexString(SHA256.HashData(bytes)));
        return result.ToString();
    }
}
