// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// What the Pattern tab remembers per track (specs/123): a non-rack track's rows, custom names
// on Drum Rack rows, and each row's resolution. It is view state — never part of undo, never
// in the engine — saved in the bundle as pattern-rows.json, keyed by track index the way the
// other sidecars are (track ids only last a session). A failure here never fails a save.

using System.Text.Json;
using Nota.Application.Midi;
using System.Text.Json.Serialization;

namespace Nota.Presentation.Pattern;

public sealed class TrackPatternState
{
    /// <summary>Rows of a non-rack track, top to bottom; null until the grid first opens on it.</summary>
    public List<StoredRow>? Rows { get; set; }
    /// <summary>True while <see cref="Rows"/> is only the seed the grid made on opening (the
    /// clip's pitches or the GM set): seeding is not a change the user has to save.</summary>
    public bool RowsSeeded { get; set; }
    /// <summary>Custom names of Drum Rack rows, by pitch.</summary>
    public Dictionary<int, string> Names { get; } = new();
    /// <summary>The remembered resolution of each row, by pitch.</summary>
    public Dictionary<int, StepResolution> Resolutions { get; } = new();
    /// <summary>The scale the grid folds a non-rack track's rows to (null = off, every row shows).</summary>
    public PatternScale? Scale { get; set; }
}

/// <summary>A key and one of <c>MidiScales</c>' modes; rows off it are folded away, not deleted.</summary>
public sealed record PatternScale(int Root, int Mode)
{
    public ushort Mask => MidiScales.MaskAt(Mode);
    public bool Contains(int pitch) => MidiScales.Contains(Mask, Root, pitch);
}

public sealed class PatternRowStore
{
    public const string SidecarName = "pattern-rows.json";

    private readonly Dictionary<int, TrackPatternState> _tracks = new();

    /// <summary>The resolution the user picked last, anywhere: a new empty row starts on it.</summary>
    public StepResolution? LastPicked { get; set; }

    public TrackPatternState For(int trackId)
        => _tracks.TryGetValue(trackId, out var s) ? s : _tracks[trackId] = new TrackPatternState();

    public bool Has(int trackId) => _tracks.ContainsKey(trackId);

    public void Reset() { _tracks.Clear(); LastPicked = null; }

    // ---- row metadata ----------------------------------------------------------

    /// <summary>Add a row on a non-rack track; refused (false) when the pitch is already a row.</summary>
    public bool AddRow(int trackId, int pitch, string? name = null)
    {
        if (pitch is < 0 or > 127) return false;
        var s = For(trackId);
        var rows = s.Rows ??= new List<StoredRow>();
        if (rows.Any(r => r.Pitch == pitch)) return false;
        rows.Add(new StoredRow(pitch, PatternRows.CleanName(name)));
        s.RowsSeeded = false;
        return true;
    }

    /// <summary>The next free pitch above the last row (wrapping down from 127), or -1 when all are taken.</summary>
    public int NextFreePitch(int trackId)
    {
        var s = For(trackId);
        var rows = s.Rows ?? new List<StoredRow>();
        var used = rows.Select(r => r.Pitch).ToHashSet();
        int start = rows.Count > 0 ? rows[^1].Pitch + 1 : 36;
        for (int k = 0; k < 128; k++)
        {
            int p = (start + k) % 128;
            // With a scale set, a new row lands on its next note: one off it would fold away.
            if (!used.Contains(p) && (s.Scale is null || s.Scale.Contains(p))) return p;
        }
        return -1;
    }

    public void RemoveRow(int trackId, int pitch)
    {
        var s = For(trackId);
        if (s.Rows?.RemoveAll(r => r.Pitch == pitch) > 0) s.RowsSeeded = false;
        s.Resolutions.Remove(pitch);
    }

    /// <summary>Rename a row. On a Drum Rack (<paramref name="padRow"/>) the name is kept apart from the pad's.</summary>
    public void Rename(int trackId, int pitch, string? name, bool padRow)
    {
        var s = For(trackId);
        var clean = PatternRows.CleanName(name);
        if (padRow)
        {
            if (clean is null) s.Names.Remove(pitch); else s.Names[pitch] = clean;
            return;
        }
        if (s.Rows is null) return;
        int i = s.Rows.FindIndex(r => r.Pitch == pitch);
        if (i >= 0 && s.Rows[i].Name != clean) { s.Rows[i] = s.Rows[i] with { Name = clean }; s.RowsSeeded = false; }
    }

    /// <summary>Move a non-rack row to another pitch, keeping its name and resolution. Refused
    /// (false) when <paramref name="to"/> is already a row or out of range.</summary>
    public bool Repitch(int trackId, int from, int to)
    {
        var s = For(trackId);
        if (s.Rows is null || to is < 0 or > 127 || from == to) return false;
        if (s.Rows.Any(r => r.Pitch == to)) return false;
        int i = s.Rows.FindIndex(r => r.Pitch == from);
        if (i < 0) return false;
        s.Rows[i] = s.Rows[i] with { Pitch = to };
        s.RowsSeeded = false;
        if (s.Resolutions.Remove(from, out var res)) s.Resolutions[to] = res;
        return true;
    }

    public void SetResolution(int trackId, int pitch, StepResolution res)
    {
        For(trackId).Resolutions[pitch] = res;
        LastPicked = res;
    }

    /// <summary>A text that changes whenever something the user set here changes (rows, names,
    /// step sizes), so the project's unsaved-changes check sees edits that only live in the
    /// sidecar. Seeded rows and empty track states count as nothing.</summary>
    public string Fingerprint()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var (id, s) in _tracks.OrderBy(kv => kv.Key))
        {
            bool rows = s.Rows is { } r && !s.RowsSeeded;
            if (!rows && s.Names.Count == 0 && s.Resolutions.Count == 0 && s.Scale is null) continue;
            sb.Append('#').Append(id);
            if (s.Scale is { } sc) sb.Append("|s").Append(sc.Root).Append(':').Append(sc.Mode);
            if (rows) foreach (var row in s.Rows!) sb.Append('|').Append(row.Pitch).Append('=').Append(row.Name);
            foreach (var (p, n) in s.Names.OrderBy(kv => kv.Key)) sb.Append("|n").Append(p).Append('=').Append(n);
            foreach (var (p, res) in s.Resolutions.OrderBy(kv => kv.Key)) sb.Append("|r").Append(p).Append('=').Append(res.Id);
        }
        return sb.ToString();
    }

    /// <summary>The scale last set on any track: turning Scale on elsewhere starts from it.</summary>
    public PatternScale? LastScale { get; private set; }

    public void SetScale(int trackId, PatternScale? scale)
    {
        For(trackId).Scale = scale;
        if (scale is not null) LastScale = scale;
    }

    public StepResolution? Remembered(int trackId, int pitch)
        => _tracks.TryGetValue(trackId, out var s) && s.Resolutions.TryGetValue(pitch, out var r) ? r : null;

    // ---- sidecar --------------------------------------------------------------

    private sealed class FileDto
    {
        [JsonPropertyName("version")] public int Version { get; set; } = 1;
        [JsonPropertyName("lastPicked")] public string? LastPicked { get; set; }
        [JsonPropertyName("tracks")] public List<TrackDto> Tracks { get; set; } = new();
    }

    private sealed class TrackDto
    {
        [JsonPropertyName("index")] public int Index { get; set; }
        [JsonPropertyName("rows")] public List<RowDto>? Rows { get; set; }
        [JsonPropertyName("names")] public Dictionary<string, string>? Names { get; set; }
        [JsonPropertyName("resolutions")] public Dictionary<string, string>? Resolutions { get; set; }
        [JsonPropertyName("scale")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ScaleDto? Scale { get; set; }
    }

    private sealed class ScaleDto
    {
        [JsonPropertyName("root")] public int Root { get; set; }
        [JsonPropertyName("mode")] public int Mode { get; set; }
    }

    private sealed class RowDto
    {
        [JsonPropertyName("pitch")] public int Pitch { get; set; }
        [JsonPropertyName("name")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Name { get; set; }
    }

    /// <summary>Write the remembered rows into a bundle. <paramref name="indexOf"/> maps a track
    /// id to its index (−1 = gone). Absent when there is nothing to keep. Never throws.</summary>
    public void Save(string bundleDir, Func<int, int> indexOf)
    {
        var path = Path.Combine(bundleDir, SidecarName);
        try
        {
            var dto = new FileDto { LastPicked = LastPicked?.Id };
            foreach (var (id, s) in _tracks.OrderBy(kv => indexOf(kv.Key)))
            {
                int index = indexOf(id);
                if (index < 0) continue;
                if (s.Rows is null && s.Names.Count == 0 && s.Resolutions.Count == 0 && s.Scale is null) continue;
                dto.Tracks.Add(new TrackDto
                {
                    Index = index,
                    Rows = s.Rows?.Select(r => new RowDto { Pitch = r.Pitch, Name = r.Name }).ToList(),
                    Names = s.Names.Count > 0 ? s.Names.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value) : null,
                    Resolutions = s.Resolutions.Count > 0 ? s.Resolutions.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value.Id) : null,
                    Scale = s.Scale is { } sc ? new ScaleDto { Root = sc.Root, Mode = sc.Mode } : null,
                });
            }
            if (dto.Tracks.Count == 0 && dto.LastPicked is null)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }
            File.WriteAllText(path, JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* view state — never block a save */ }
    }

    /// <summary>Read the rows back (absent / corrupt / newer → nothing). <paramref name="idAt"/>
    /// maps a track index to its id in the loaded project (−1 = no such track).</summary>
    public void Load(string bundleDir, Func<int, int> idAt)
    {
        Reset();
        var path = Path.Combine(bundleDir, SidecarName);
        if (!File.Exists(path)) return;
        try
        {
            var dto = JsonSerializer.Deserialize<FileDto>(File.ReadAllText(path));
            if (dto is null || dto.Version > 1) return;
            LastPicked = StepResolution.Parse(dto.LastPicked);
            foreach (var t in dto.Tracks)
            {
                int id = t.Index >= 0 ? idAt(t.Index) : -1;
                if (id < 0) continue;
                var s = For(id);
                if (t.Rows is { } rows)
                {
                    var seen = new HashSet<int>();
                    s.Rows = rows.Where(r => r.Pitch is >= 0 and <= 127 && seen.Add(r.Pitch))
                                 .Select(r => new StoredRow(r.Pitch, PatternRows.CleanName(r.Name))).ToList();
                }
                if (t.Names is { } names)
                    foreach (var (k, v) in names)
                        if (int.TryParse(k, out int p) && PatternRows.CleanName(v) is { } n) s.Names[p] = n;
                if (t.Scale is { } sc && sc.Root is >= 0 and < 12 && sc.Mode >= 0 && sc.Mode < MidiScales.Masks.Length)
                    s.Scale = new PatternScale(sc.Root, sc.Mode);
                if (t.Resolutions is { } res)
                    foreach (var (k, v) in res)
                        if (int.TryParse(k, out int p) && StepResolution.Parse(v) is { } r) s.Resolutions[p] = r;
            }
        }
        catch { Reset(); /* a corrupt sidecar just means nothing remembered */ }
    }
}
