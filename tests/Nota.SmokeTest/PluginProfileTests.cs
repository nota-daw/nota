// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Text.Json;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Mcp.Devices;
using Nota.Mcp.Tools;

namespace Nota.SmokeTest;

internal static class PluginProfileTests
{
    // Explicit opt-in only. Use a copy of the scanned catalog and a fresh track.
    public static void RunSerum(string catalog, Action<bool, string> check)
    {
        var temp = Directory.CreateTempSubdirectory("nota-profile-");
        File.Copy(catalog, Path.Combine(temp.FullName, "plugins.xml"));
        Nota.Engine.Engine.SetDataDirectory(temp.FullName);
        try
        {
            var slots = Enumerable.Range(0, PluginHost.Count)
                .Where(i => AdapterProfiles.Match(PluginHost.GetId(i) ?? "") != null).ToArray();
            if (slots.Length != 1)
            {
                check(false, $"Expected one Serum 2 instrument in the supplied catalog, found {slots.Length}.");
                return;
            }
            using var engine = new Nota.Engine.Engine();
            var track = engine.Tracks.AddPluginInstrument(slots[0])!;
            if (engine.WaitForPluginLoads(60000) != 0) throw new TimeoutException("Serum 2 load timed out.");
            var tools = new PluginTools(engine.Tracks, engine.Mixer, engine.History,
                new SyncDispatch(), new NoRefresh(), new PluginCatalog());
            var devices = track.Devices;
            var before = devices.GetPluginState(-1);
            var all = tools.GetPluginParams(track.Id, -1, details: true).GetAwaiter().GetResult();
            var mapped = all.Where(p => p.Details?.NamedEdit == true).ToArray();
            check(mapped.Length == 30, $"Serum 2: {mapped.Length} named controls in {all.Length} parameters");
            var page = tools.GetPluginParams(track.Id, -1, "macros", 2, 3, true).GetAwaiter().GetResult();
            check(page.Length == 3 && page.SequenceEqual(mapped.Where(p => p.Details?.Category == "macros").Skip(2).Take(3)),
                "Serum 2: pagination follows filtering and retains live indexes");
            check(before.Length > 0 && before.SequenceEqual(devices.GetPluginState(-1)),
                "Serum 2: inspection leaves the patch intact");
            foreach (var p in mapped)
            {
                float target = p.Value < .5f ? 1f : 0f;
                tools.SetParameter(track.Id, -1, target, control: p.Name).GetAwaiter().GetResult();
                float actual = devices.GetPluginParameter(-1, p.Index);
                bool undone = engine.History.Undo();
                float restored = devices.GetPluginParameter(-1, p.Index);
                check(Math.Abs(actual - target) < .001f && undone && Math.Abs(restored - p.Value) < .001f,
                    $"Serum 2: {p.Name} write and undo ({p.Value} -> {actual} -> {restored})");
            }
        }
        finally
        {
            Nota.Engine.Engine.SetDataDirectory(null);
            temp.Delete(recursive: true);
        }
    }

    public static IEnumerable<(bool, string)> Run()
    {
        using var engine = new Nota.Engine.Engine();
        var tools = new PluginTools(engine.Tracks, engine.Mixer, engine.History,
            new SyncDispatch(), new NoRefresh(), new PluginCatalog());
        static bool Invalid(Func<Task> call)
        {
            try { call().GetAwaiter().GetResult(); }
            catch (ArgumentException) { return true; }
            return false;
        }
        yield return (Invalid(() => tools.GetPluginParams(1, -1, offset: -1)) &&
            Invalid(() => tools.GetPluginParams(1, -1, limit: 0)) &&
            Invalid(() => tools.GetPluginParams(1, -1, limit: 257)),
            "MCP profiles: invalid page bounds are rejected");
        yield return (Invalid(() => tools.SetParameter(1, -1, 0.5f)) &&
            Invalid(() => tools.SetParameter(1, -1, 0.5f, 0, "A Level")) &&
            Invalid(() => tools.SetParameter(1, -1, float.NaN, control: "A Level")) &&
            Invalid(() => tools.SetParameter(1, -1, 1.1f, control: "A Level")),
            "MCP profiles: require a single selector and a finite normalized named edit");
        var profile = AdapterProfiles.Match("VST3-Serum 2-abcdef01-c441d38e");
        yield return (profile != null && AdapterProfiles.Match("VST3-Serum 2-3dfe7ae4-c441d38e") == profile &&
            AdapterProfiles.Match("VST3-Serum 2 FX-abcdef01-c441d38e") == null &&
            AdapterProfiles.Match("VST3-Serum 2-abcdef01-deadbeef") == null &&
            AdapterProfiles.Match("VST3-Serum 2-nothex-c441d38e") == null,
            "MCP profiles: match the instrument class across installation paths, excluding FX and unknown IDs");
        if (profile is null) yield break;
        var controls = profile.Controls.Reverse().ToArray();
        yield return (controls.Length == 30 && controls.Select((c, i) =>
            profile.Resolve(c.Name, controls.Length, j => controls[j].Id, j => controls[j].Name) == i).All(ok => ok),
            "MCP profiles: all 30 controls resolve by live ID and label after reordering");
        bool Reject(string[] ids, string label)
        {
            try { profile.Resolve("A Level", ids.Length, i => ids[i], _ => label); }
            catch (InvalidOperationException) { return true; }
            return false;
        }
        yield return (Reject(["1000001"], "B Level") && Reject(["1000002"], "A Level") &&
            Reject(["1000001", "1000001"], "A Level"),
            "MCP profiles: reject renamed, missing and duplicate parameter IDs");
        var level = controls.Single(c => c.Name == "A Level");
        PluginTools.Param[] Read(string[] ids, string[] names, int? limit = null) =>
            PluginTools.ReadParameters(profile, ids.Length, level.Category, 0, limit, true,
                i => ids[i], i => names[i], _ => 0.5f, _ => "50%");
        var duplicate = Read([level.Id, level.Id], [level.Name, level.Name]);
        var filtered = Read([level.Id, level.Id], [level.Name, "Unmapped"], 1);
        var unique = Read([level.Id], [level.Name]);
        yield return (duplicate.Length == 2 && duplicate.All(p => p.Details?.NamedEdit == false)
            && filtered.Length == 1 && filtered[0].Index == 0 && filtered[0].Details?.NamedEdit == false
            && unique.Single().Details?.NamedEdit == true,
            "MCP profiles: reads suppress named edits for duplicate IDs, including outside the filtered page");
        var legacy = new PluginTools.Param(2, "3", "Porta Time", 0.5f);
        yield return (JsonSerializer.SerializeToElement(legacy).EnumerateObject().Count() == 4 &&
            profile.Find(legacy.Id, legacy.Name)?.Category == "global" && profile.Find(legacy.Id, "Other") == null,
            "MCP profiles: legacy parameters keep four fields and renamed controls have no mapping");
    }
}
