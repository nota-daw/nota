// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// src/managed/Nota.Mcp/Devices/Profiles/<skill id>.json: the names each built-in device has, for the
// skill registry (specs/143 R6). scripts/publish-device-skills.py copies them next to the device
// skills, so the registry can check the names other skills use without building Nota. The smoke test
// fails when a file no longer matches its device; `--device-profiles` rewrites them.

using System.Text.Encodings.Web;
using System.Text.Json;
using Nota.Engine;
using Nota.Mcp.Devices;
using Nota.Mcp.Skills;

namespace Nota.SmokeTest;

internal static class DeviceProfileFiles
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static IEnumerable<(bool, string)> Run()
    {
        var expected = Build();
        // An installed build has no source tree to compare with.
        if (Folder() is not { } folder) yield break;
        var stale = expected.Where(p => !File.Exists(PathOf(folder, p.Key)) || File.ReadAllText(PathOf(folder, p.Key)).ReplaceLineEndings("\n") != p.Value)
            .Select(p => p.Key)
            .Concat(Directory.GetFiles(folder, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)).Where(id => !expected.ContainsKey(id)))
            .ToArray();
        yield return (stale.Length == 0,
            $"device profiles: {expected.Count} files match the devices (else run the smoke test with --device-profiles, and raise the skill's version: {string.Join(", ", stale)})");
        yield return (expected.Values.All(t => !t.Any(c => c < ' ' && c != '\n') && !t.Contains("\\u00")),
            "device profiles: names hold no control characters");
    }

    /// <summary>Rewrites the files; returns how many there are.</summary>
    public static int Write()
    {
        var folder = Folder() ?? throw new DirectoryNotFoundException("Run from a Nota source tree.");
        var files = Build();
        foreach (var old in Directory.GetFiles(folder, "*.json")) File.Delete(old);
        foreach (var (id, text) in files) File.WriteAllText(PathOf(folder, id), text);
        return files.Count;
    }

    private static string PathOf(string folder, string id) => Path.Combine(folder, id + ".json");

    private static string? Folder()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (Path.Combine(d.FullName, "src", "managed", "Nota.Mcp", "Devices") is var devices && Directory.Exists(devices))
                return Directory.CreateDirectory(Path.Combine(devices, "Profiles")).FullName;
        return null;
    }

    private static SortedDictionary<string, string> Build()
    {
        using var e = new Nota.Engine.Engine();
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var skill in SkillLibrary.BuiltInSkills.Where(s => s.Kind == "device"))
        {
            var target = skill.Targets.Device!;
            var family = Enum.Parse<ProfileFamily>(target.Family, ignoreCase: true);
            // Four devices (Reverb, Delay, Chamber, Fusion) have raw parameters only.
            var p = DeviceProfiles.Find(family, target.Kind);
            var parameters = DeviceParameters.For(e.Tracks, Add(e, family, target.Kind));
            files[skill.Id] = JsonSerializer.Serialize(new
            {
                id = skill.Id,
                family = target.Family,
                kind = target.Kind,
                version = p?.Version,
                values = p?.Values.Select(v => v.Name) ?? [],
                parts = p?.PartSpecs.ToDictionary(x => x.Name, x => x.Values.Select(v => v.Name)) ?? [],
                readouts = p?.Readouts.Select(r => r.Name) ?? [],
                actions = p?.ActionSpecs.Select(a => a.Name) ?? [],
                options = p?.ReadOptions.Select(o => o.Name) ?? [],
                raw = parameters is null ? [] : Enumerable.Range(0, parameters.Count).Select(parameters.Name),
            }, Json) + "\n";
        }
        return files;
    }

    private static DeviceRef Add(Nota.Engine.Engine e, ProfileFamily family, int kind)
    {
        if (family == ProfileFamily.Audio)
        {
            var audio = e.Tracks.AddAudio();
            return new(audio.Id, "audio", audio.Devices.AddAudioEffectIndex(kind));
        }
        var track = e.Tracks.AddInstrument(family == ProfileFamily.Midi ? InstrumentKind.Synth : (InstrumentKind)kind);
        return family == ProfileFamily.Midi ? new(track.Id, "midi", track.Devices.AddMidiEffect(kind)) : new(track.Id, "instrument");
    }
}
