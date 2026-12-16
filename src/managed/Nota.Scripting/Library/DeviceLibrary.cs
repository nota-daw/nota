// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The custom devices the user saved (specs/127 T137, contracts/device-file.md): one
// <id>.notadevice file each in scripting/devices/library/, listed in the browser's Patch
// section. Save replaces the copy of the same kind and name; Save as writes a new one. The
// file is also what Export writes and Import reads. Message thread.

using System.Text.Json;
using System.Text.Json.Nodes;
using Nota.Application.Localization;
using Nota.Scripting.Devices;
using Nota.Scripting.Dsp;

namespace Nota.Scripting.Library;

/// <summary>One saved custom device: its kind (0 audio effect, 1 MIDI effect, 2 instrument),
/// name, sharing metadata and source. An instrument's <paramref name="Samples"/> name the
/// sample in each slot by fingerprint ("" for an empty slot); the audio is kept in the data
/// folder's scripting/devices/samples/, and an exported file carries it.</summary>
public sealed record LibraryDevice(Guid Id, int Kind, string Name, string Source,
    string Author = "", string Version = "1", string Description = "", IReadOnlyList<string>? Samples = null);

public sealed class DeviceLibrary
{
    public const string Extension = ".notadevice";
    public const int FormatVersion = 1;
    private const string Format = "nota.device";

    private readonly string _dir;

    /// <param name="devicesDir">The data folder's scripting/devices/; the library is its library/ folder.</param>
    public DeviceLibrary(string devicesDir) => _dir = Path.Combine(devicesDir, "library");

    /// <summary>A device was saved, imported or deleted.</summary>
    public event Action? Changed;

    /// <summary>Every saved device that reads, by name.</summary>
    public IReadOnlyList<LibraryDevice> Load()
    {
        var list = new List<LibraryDevice>();
        if (!Directory.Exists(_dir)) return list;
        foreach (string path in Directory.EnumerateFiles(_dir, "*" + Extension))
        {
            try
            {
                if (Read(File.ReadAllText(path)) is { Device: { } d }) list.Add(d);
            }
            catch (IOException) { }                 // a file that cannot be read is skipped
            catch (UnauthorizedAccessException) { }
        }
        return list.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public LibraryDevice? Find(Guid id) => Load().FirstOrDefault(d => d.Id == id);

    /// <summary>The saved device of this kind with this name (names compare case-blind).</summary>
    public LibraryDevice? Named(int kind, string name) =>
        Load().FirstOrDefault(d => d.Kind == kind && string.Equals(d.Name, DeviceNames.Clean(name), StringComparison.CurrentCultureIgnoreCase));

    /// <summary>Save: the source under its own name, replacing the saved device of the same
    /// kind and name (it keeps that one's id and metadata).</summary>
    /// <exception cref="IOException">The file could not be written (callers say so).</exception>
    public LibraryDevice Save(string source, IReadOnlyList<string>? samples = null)
    {
        int kind = DspCompiler.KindOf(source);
        string name = NameOrDefault(source);
        var known = Named(kind, name);
        var device = known is null ? new LibraryDevice(Guid.NewGuid(), kind, name, source, Samples: samples)
            : known with { Name = name, Source = source, Samples = samples };
        Write(device);
        return device;
    }

    /// <summary>Save as: the source renamed to <paramref name="name"/>, as a new saved device
    /// (or over the one that already has that name). Returns it; its Source is the renamed source.</summary>
    public LibraryDevice SaveAs(string source, string name) => Save(DeviceNames.With(source, FreeName(DspCompiler.KindOf(source), name)));

    /// <summary><paramref name="name"/>, or with the first number after it no saved device of
    /// this kind has ("Drive 2"), so Save as never replaces another copy.</summary>
    public string FreeName(int kind, string name)
    {
        string clean = DeviceNames.Clean(name), stem = clean[..Math.Min(clean.Length, 58)], free = clean;
        for (int n = 2; Named(kind, free) is not null; n++) free = stem + " " + n;
        return free;
    }

    public void Delete(Guid id)
    {
        string path = PathOf(id);
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }                     // still listed: the user sees it stayed
        catch (UnauthorizedAccessException) { }
        Changed?.Invoke();
    }

    /// <summary>Write a saved device's file to <paramref name="path"/> (Export), with the audio
    /// of its samples (<paramref name="sampleBytes"/> gives a sample's WAV by fingerprint).</summary>
    public static void Export(LibraryDevice device, string path, Func<string, byte[]?>? sampleBytes = null)
    {
        var o = JsonNode.Parse(ToJson(device))!.AsObject();
        var data = new JsonObject();
        foreach (string fp in device.Samples ?? [])
            if (fp.Length > 0 && !data.ContainsKey(fp) && sampleBytes?.Invoke(fp) is { } wav) data[fp] = Convert.ToBase64String(wav);
        if (data.Count > 0) o["sampleData"] = data;
        File.WriteAllText(path, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Import: a device file into the library, as a new device when the library already
    /// has its id. Returns the device, or the reason the file is refused.</summary>
    public (LibraryDevice? Device, string? Error) Import(string path)
    {
        string text;
        try { text = File.ReadAllText(path); }
        catch (IOException e) { return (null, e.Message); }
        catch (UnauthorizedAccessException e) { return (null, e.Message); }
        var (device, error) = Read(text);
        if (device is null) return (null, error);
        if (File.Exists(PathOf(device.Id))) device = device with { Id = Guid.NewGuid() };
        try
        {
            KeepSamples(text);
            Write(device);
        }
        catch (IOException e) { return (null, e.Message); }
        catch (UnauthorizedAccessException e) { return (null, e.Message); }
        return (device, null);
    }

    /// <summary>A device file's device, or why it is not one (contracts/device-file.md).</summary>
    public static (LibraryDevice? Device, string? Error) Read(string json)
    {
        JsonObject? o;
        try { o = JsonNode.Parse(json) as JsonObject; }
        catch (JsonException) { return (null, Loc.T("library.device.not_device")); }
        if (o is null || JsonText.Of(o, "format") != Format) return (null, Loc.T("library.device.not_device"));
        int version = o["formatVersion"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : 0;
        if (version < 1 || version > FormatVersion) return (null, Loc.F("library.device.version", version, FormatVersion));
        if (!Guid.TryParse(JsonText.Of(o, "id"), out var id) || id == Guid.Empty) return (null, Loc.T("library.device.not_device"));
        if (KindOf(JsonText.Of(o, "kind")) is not { } kind) return (null, Loc.T("library.device.not_device"));
        string source = JsonText.Of(o, "source") ?? "";
        if (source.Length == 0) return (null, Loc.T("library.device.no_source"));
        if (DspCompiler.KindOf(source) != kind) return (null, Loc.T("library.device.kind_mismatch"));
        string name = DeviceNames.Clean(JsonText.Of(o, "name") ?? "");
        if (name.Length == 0) name = NameOrDefault(source);
        string[]? samples = null;
        if (o["samples"] is JsonArray slots)
        {
            if (kind != 2) return (null, Loc.T("library.device.not_device"));   // only an instrument has samples
            var read = slots.Select(s => s is JsonValue v && v.TryGetValue<string>(out var fp) && (fp.Length == 0 || IsFingerprint(fp)) ? fp : null).ToList();
            if (read.Any(s => s is null) || read.Count > DspCompiler.MaxSamples) return (null, Loc.T("library.device.not_device"));
            samples = read.Select(s => s!).ToArray();
        }
        return (new LibraryDevice(id, kind, name, source, JsonText.Of(o, "author") ?? "", JsonText.Of(o, "version") ?? "1",
            JsonText.Of(o, "description") ?? "", samples), null);
    }

    public static string ToJson(LibraryDevice d)
    {
        var o = new JsonObject
    {
        ["format"] = Format,
        ["formatVersion"] = FormatVersion,
        ["id"] = d.Id.ToString(),
        ["kind"] = KindName(d.Kind),
        ["name"] = d.Name,
        ["author"] = d.Author,
        ["version"] = d.Version,
        ["description"] = d.Description,
        ["source"] = d.Source,
    };
        if (d.Samples is { Count: > 0 } s) o["samples"] = new JsonArray(s.Select(fp => (JsonNode?)fp).ToArray());
        return o.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static bool IsFingerprint(string fp) => fp.Length == 64 && fp.All(Uri.IsHexDigit);

    // An imported file's sample audio goes where this Nota keeps samples, each under the
    // fingerprint of its own bytes (a sample whose bytes don't match its name is skipped).
    private void KeepSamples(string json)
    {
        if (JsonNode.Parse(json)?["sampleData"] is not JsonObject data) return;
        string dir = Path.Combine(Path.GetDirectoryName(_dir)!, "samples");
        foreach (var (fp, node) in data)
        {
            if (!IsFingerprint(fp) || node is not JsonValue v || !v.TryGetValue<string>(out var b64)) continue;
            byte[] wav;
            try { wav = Convert.FromBase64String(b64); }
            catch (FormatException) { continue; }
            if (SampleWav.FingerprintOf(wav) != fp) continue;
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, fp + ".wav");
            if (!File.Exists(path)) File.WriteAllBytes(path, wav);
        }
    }

    public static string KindName(int kind) => kind switch { 1 => "midiEffect", 2 => "instrument", _ => "audioEffect" };

    private static int? KindOf(string? name) => name switch { "audioEffect" => 0, "midiEffect" => 1, "instrument" => 2, _ => null };

    private static string NameOrDefault(string source) =>
        DeviceNames.Of(source) is { Length: > 0 } n ? DeviceNames.Clean(n) : Loc.T("library.device.unnamed");

    private string PathOf(Guid id) => Path.Combine(_dir, id + Extension);

    /// <summary>The file a saved device is kept in; null when there is none.</summary>
    public string? FileOf(Guid id) => File.Exists(PathOf(id)) ? PathOf(id) : null;

    private void Write(LibraryDevice device)
    {
        Directory.CreateDirectory(_dir);
        string path = PathOf(device.Id), temp = path + ".tmp";
        File.WriteAllText(temp, ToJson(device));
        File.Move(temp, path, overwrite: true);
        Changed?.Invoke();
    }
}
