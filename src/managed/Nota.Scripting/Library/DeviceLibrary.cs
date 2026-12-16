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
/// name, sharing metadata and source.</summary>
public sealed record LibraryDevice(Guid Id, int Kind, string Name, string Source,
    string Author = "", string Version = "1", string Description = "");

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
    public LibraryDevice Save(string source)
    {
        int kind = DspCompiler.KindOf(source);
        string name = NameOrDefault(source);
        var known = Named(kind, name);
        var device = known is null ? new LibraryDevice(Guid.NewGuid(), kind, name, source) : known with { Name = name, Source = source };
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
        if (File.Exists(path)) File.Delete(path);
        Changed?.Invoke();
    }

    /// <summary>Write a saved device's file to <paramref name="path"/> (Export).</summary>
    public static void Export(LibraryDevice device, string path) => File.WriteAllText(path, ToJson(device));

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
        Write(device);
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
        if (!Guid.TryParse(JsonText.Of(o, "id"), out var id)) return (null, Loc.T("library.device.not_device"));
        if (KindOf(JsonText.Of(o, "kind")) is not { } kind) return (null, Loc.T("library.device.not_device"));
        string source = JsonText.Of(o, "source") ?? "";
        if (source.Length == 0) return (null, Loc.T("library.device.no_source"));
        if (DspCompiler.KindOf(source) != kind) return (null, Loc.T("library.device.kind_mismatch"));
        string name = DeviceNames.Clean(JsonText.Of(o, "name") ?? "");
        if (name.Length == 0) name = NameOrDefault(source);
        return (new LibraryDevice(id, kind, name, source, JsonText.Of(o, "author") ?? "", JsonText.Of(o, "version") ?? "1",
            JsonText.Of(o, "description") ?? ""), null);
    }

    public static string ToJson(LibraryDevice d) => new JsonObject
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
    }.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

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
