// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// New-device choices use these preferences. Saved devices resolve through the full catalog.

using Nota.Engine;

namespace Nota.Application;

public sealed record PluginDuplicate(PluginEntry Disabled, PluginEntry Preferred);

public sealed class PluginAvailability(IPluginCatalog catalog, ISettingsService? settings)
{
    private static readonly string[] DefaultPriority = ["VST3", "CLAP", "LV2", "VST2"];

    public event Action? Changed;

    public bool IsEnabled(string id) => settings?.Current.DisabledPluginIds?.Contains(id) != true;

    public bool IsFormatEnabled(string format) => settings?.Current.DisabledPluginFormats?.Contains(format) != true;

    public int EnabledIndex(string id)
    {
        if (!IsEnabled(id)) return -1;
        int index = catalog.IndexOfId(id);
        // The catalog can resolve an older identifier after a plug-in moves.
        return index >= 0 && CanInsert(index) ? index : -1;
    }

    public bool CanInsert(int index) => catalog.Entry(index) is { Id.Length: > 0 } entry && CanAdd(entry);

    public IEnumerable<PluginEntry> Entries(bool includeDisabled = false)
    {
        int count = catalog.Count;
        for (int i = 0; i < count; i++)
            if (catalog.Entry(i) is { } entry && (includeDisabled || CanAdd(entry)))
                yield return entry;
    }

    public void SetEnabled(string id, bool enabled)
    {
        if (settings is null || id.Length == 0 || IsEnabled(id) == enabled) return;
        var disabled = CopyDisabledIds();
        if (enabled) disabled.Remove(id);
        else disabled.Add(id);
        SaveDisabledIds(disabled);
    }

    /// <summary>Turns a whole format on or off (#306). Each plug-in keeps its own choice for when it is on.</summary>
    public void SetFormatEnabled(string format, bool enabled)
    {
        if (settings is null || format.Length == 0 || IsFormatEnabled(format) == enabled) return;
        var disabled = new HashSet<string>(settings.Current.DisabledPluginFormats ?? [], StringComparer.Ordinal);
        if (enabled) disabled.Remove(format);
        else disabled.Add(format);
        settings.Current.DisabledPluginFormats = disabled;
        settings.Save();
        Changed?.Invoke();
    }

    /// <summary>The formats a rescan searches, or null for every one.</summary>
    public IReadOnlyList<string>? FormatsToScan()
    {
        var formats = catalog.Formats;
        return formats.All(f => IsFormatEnabled(f.Id)) ? null : [.. formats.Where(f => IsFormatEnabled(f.Id)).Select(f => f.Id)];
    }

    private bool CanAdd(PluginEntry entry) => IsEnabled(entry.Id) && IsFormatEnabled(entry.Format);

    public IReadOnlyList<PluginFormat> FormatPriority()
    {
        var formats = catalog.Formats.ToDictionary(f => f.Id, StringComparer.Ordinal);
        return (settings?.Current.PluginFormatPriority ?? [])
            .Concat(DefaultPriority)
            .Concat(formats.Keys)
            .Distinct(StringComparer.Ordinal)
            .Where(id => id is not null && formats.ContainsKey(id))
            .Select(id => formats[id])
            .ToArray();
    }

    public void MoveFormat(int index, int destination)
    {
        if (settings is null) return;
        var ids = FormatPriority().Select(f => f.Id).ToList();
        if (index < 0 || index >= ids.Count || destination < 0 || destination >= ids.Count || index == destination) return;
        string id = ids[index];
        ids.RemoveAt(index);
        ids.Insert(destination, id);
        settings.Current.PluginFormatPriority = ids;
        settings.Save();
    }

    public IReadOnlyList<PluginDuplicate> ReviewDuplicates()
    {
        var ranks = FormatPriority().Select((format, rank) => (format.Id, rank))
            .ToDictionary(f => f.Id, f => f.rank, StringComparer.Ordinal);
        var groups = Entries(includeDisabled: true)
            .Where(e => IsFormatEnabled(e.Format))   // never keep one that can't be added
            .Where(e => !string.IsNullOrWhiteSpace(e.Name) && !string.IsNullOrWhiteSpace(e.Vendor) && e.Vendor.Trim() != "?")
            .GroupBy(e => (e.Name.Trim().ToUpperInvariant(), e.Vendor.Trim().ToUpperInvariant(), e.IsInstrument));

        var result = new List<PluginDuplicate>();
        foreach (var group in groups)
        {
            // A second entry in the same format makes the whole group ambiguous,
            // even when the second entry was disabled manually.
            if (group.Any(e => !ranks.ContainsKey(e.Format)) || group.GroupBy(e => e.Format).Any(g => g.Count() > 1))
                continue;

            var enabled = group.Where(e => IsEnabled(e.Id)).OrderBy(e => ranks[e.Format]).ToArray();
            for (int i = 1; i < enabled.Length; i++)
                result.Add(new(enabled[i], enabled[0]));
        }

        return result.OrderBy(e => e.Disabled.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.Disabled.Id, StringComparer.Ordinal).ToArray();
    }

    public bool ApplyDuplicates(IReadOnlyList<PluginDuplicate> reviewed)
    {
        if (settings is null || reviewed.Count == 0 || !ReviewDuplicates().SequenceEqual(reviewed)) return false;
        var disabled = CopyDisabledIds();
        disabled.UnionWith(reviewed.Select(e => e.Disabled.Id));
        SaveDisabledIds(disabled);
        return true;
    }

    private HashSet<string> CopyDisabledIds() => new(settings?.Current.DisabledPluginIds ?? [], StringComparer.Ordinal);

    private void SaveDisabledIds(HashSet<string> ids)
    {
        settings!.Current.DisabledPluginIds = ids;
        settings.Save();
        Changed?.Invoke();
    }
}
