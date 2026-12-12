// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The fingerprints this Nota has allowed (specs/127 data-model.md § TrustRecord):
// scripting/trust.json { fingerprint → { itemId, allowedAt } } and the allowed text per
// fingerprint in scripting/allowed/, for the review diff. Machine only: never written into a
// project or an export. Saving in this Nota records the new fingerprint.

using System.Text.Json;

namespace Nota.Scripting.Trust;

public sealed class TrustStore
{
    private readonly string _dir;
    private readonly Dictionary<string, TrustRecord> _records;
    private readonly object _gate = new();

    public sealed record TrustRecord(Guid ItemId, DateTimeOffset AllowedAt);

    public TrustStore(string scriptingDir)
    {
        _dir = scriptingDir;
        _records = Load(Path.Combine(_dir, "trust.json"));
    }

    public bool IsAllowed(string fingerprint)
    {
        lock (_gate) return _records.ContainsKey(fingerprint);
    }

    public void Allow(Guid itemId, string source)
    {
        string fp = Fingerprint.Of(source);
        lock (_gate)
        {
            _records[fp] = new TrustRecord(itemId, DateTimeOffset.Now);
            Directory.CreateDirectory(Path.Combine(_dir, "allowed"));
            File.WriteAllText(Path.Combine(_dir, "allowed", fp + ".txt"), source);
            Save();
        }
    }

    /// <summary>The newest text allowed for this item, for the review's diff; null if none.</summary>
    public string? LastAllowed(Guid itemId)
    {
        string? fp;
        lock (_gate)
            fp = _records.Where(r => r.Value.ItemId == itemId).OrderByDescending(r => r.Value.AllowedAt).Select(r => r.Key).FirstOrDefault();
        if (fp is null) return null;
        string path = Path.Combine(_dir, "allowed", fp + ".txt");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    private void Save()
    {
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, "trust.json");
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(_records, Json));
        File.Move(path + ".tmp", path, true);
    }

    private static Dictionary<string, TrustRecord> Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<Dictionary<string, TrustRecord>>(File.ReadAllText(path), Json) is { } d)
                return d;
        }
        catch (Exception) { }   // unreadable: nothing is trusted, everything asks again
        return [];
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
}
