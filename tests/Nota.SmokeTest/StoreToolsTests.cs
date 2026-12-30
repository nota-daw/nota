// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// specs/143 part C, US4: the plug-in and sample-pack store tools over fake stores and a scripted
// approval — the same entries Downloads lists, one prompt per request, only ticked items
// installed, the plug-in folder rescanned and the new catalog ids returned, refusals for what
// Nota's store does not have (with the vendor link a plug-in skill gives).

using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Engine;
using Nota.Mcp;
using Nota.Mcp.Skills;
using Nota.Mcp.Tools;

namespace Nota.SmokeTest;

internal static class StoreToolsTests
{
    private sealed class FakePlugins : IPluginStore
    {
        public readonly List<InstalledStorePlugin> Have = [];
        public readonly List<StorePlugin> List =
        [
            new("free-synth", "Free Synth", "Dev A", "An open-source synth.", "instrument", "GPL-3.0-only", "https://example.org/free-synth",
                null, ["synth"], ["Free Synth"], "1.2.0", new("windows-x64", "https://example.org/a.zip", new string('a', 64), 1000, "zip", null, ["Free Synth.vst3"])),
            new("free-clap", "Free Clap", "Dev A", "An open-source effect.", "effect", "MIT", "https://example.org/free-clap",
                null, [], ["Free Clap"], "1.0.0", new("windows-x64", "https://example.org/c.zip", new string('c', 64), 500, "zip", null, ["free.clap"]))
                { Format = "CLAP", ProvidesIds = ["org.example.free"] },
            new("mac-only", "Mac Only", "Dev B", "No Windows build.", "effect", "MIT", "https://example.org/mac-only", null, [], ["Mac Only"], "1.0.0", null),
        ];
        public bool IndexMoved;
        public string PluginsDir => "plugins";
        public string? PluginsDirFor(string format) => PluginsDir;
        public Task<IReadOnlyList<StorePlugin>> FetchAsync(bool refresh = false, CancellationToken ct = default) => IndexMoved
            ? Task.FromException<IReadOnlyList<StorePlugin>>(new FileNotFoundException("index.json")) : Task.FromResult<IReadOnlyList<StorePlugin>>(List);
        public IReadOnlyList<InstalledStorePlugin> Installed => Have;
        public Task InstallAsync(StorePlugin plugin, IProgress<StoreProgress>? progress = null, CancellationToken ct = default)
        {
            Have.RemoveAll(h => h.Id == plugin.Id);
            Have.Add(new(plugin.Id, plugin.Version, "windows-x64", plugin.Asset!.Sha256, plugin.Asset.Bundles, DateTimeOffset.UtcNow) { Format = plugin.Format });
            return Task.CompletedTask;
        }
        public void Uninstall(string id) => Have.RemoveAll(h => h.Id == id);
        public StorePlugin? FindProvider(string pluginIdentifier) => null;
    }

    private sealed class FakePacks : ISampleStore
    {
        public readonly List<InstalledStorePack> Have = [];
        public readonly List<StorePack> List =
        [
            new("drum-kit", "Drum Kit", "Author C", "A kit.", "one-shots", "CC-BY-4.0", "https://example.org/drum-kit", ["drums"], "2.0.0",
                new("https://example.org/k.zip", new string('b', 64), 5000, "zip", null, 10, 9000, ["wav"])) { Attribution = "Drum Kit by Author C" },
        ];
        public string InstallDir => "Downloaded";
        public bool DiskFull;
        public Task<IReadOnlyList<StorePack>> FetchAsync(bool refresh = false, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<StorePack>>(List);
        public IReadOnlyList<InstalledStorePack> Installed => Have;
        public Task InstallAsync(StorePack pack, IProgress<StoreProgress>? progress = null, CancellationToken ct = default)
        {
            if (DiskFull && pack.Id == "drum-kit") throw new IOException("There is not enough space on the disk.");
            Have.Add(new(pack.Id, pack.Version, pack.Asset.Sha256, "Downloaded/" + pack.Name, pack.Asset.Files, DateTimeOffset.UtcNow));
            return Task.CompletedTask;
        }
        public void Uninstall(string id) => Have.RemoveAll(h => h.Id == id);
    }

    // After a rescan the catalog holds the store plug-in's bundle.
    private sealed class FakeCatalog : IPluginCatalog
    {
        public readonly List<PluginEntry> Entries = [];
        public int Count => Entries.Count;
        public string? Id(int index) => Entries[index].Id;
        public int IndexOfId(string identifier) => Entries.FindIndex(e => e.Id == identifier);
        public PluginEntry? Entry(int index) => Entries[index];
        public IReadOnlyList<PluginFormat> Formats => [];
    }

    private sealed class FakeRescan(FakeCatalog catalog) : IPluginRescan
    {
        public int Scans;
        public string Last = "";
        public Task<bool> RescanStoreFoldersAsync(IReadOnlyCollection<string> formats)
        {
            Scans++;
            Last = string.Join(",", formats);
            if (formats.Contains("CLAP"))
                catalog.Entries.Add(new(1, "CLAP:org.example.free", "Free (renamed)", "CLAP", "Dev A", "Effect", false));
            if (catalog.Entries.Count == 0)
                catalog.Entries.Add(new(0, "VST3-Free Synth-11111111-22222222", "Free Synth", "VST3", "Dev A", "Instrument", true));
            return Task.FromResult(true);
        }
    }

    private sealed class Approve(Func<IReadOnlyList<InstallItem>, IReadOnlyList<InstallItem>> pick) : IInstallApproval
    {
        public readonly List<IReadOnlyList<InstallItem>> Requests = [];
        public Task<IReadOnlyList<InstallItem>> AskAsync(IReadOnlyList<InstallItem> items, CancellationToken ct)
        {
            Requests.Add(items);
            return Task.FromResult(pick(items));
        }
    }

    public static IEnumerable<(bool, string)> Run()
    {
        var dir = Directory.CreateTempSubdirectory("nota-store-tools-").FullName;
        try
        {
            foreach (var r in Cases(dir)) yield return r;
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }

    private static IEnumerable<(bool, string)> Cases(string dir)
    {
        // An installed plug-in skill names the vendor of a commercial plug-in.
        var skill = Directory.CreateDirectory(Path.Combine(dir, "big-synth")).FullName;
        File.WriteAllText(Path.Combine(skill, "SKILL.md"), """
            ---
            name: big-synth
            description: A commercial synth.
            kind: plugin
            version: 1.0.0
            author: Nota contributors
            license: CC-BY-4.0
            targets:
              plugin: { format: VST3, name: "Big Synth", vendorUrl: "https://vendor.example/big-synth" }
            ---
            # Big Synth
            """);
        using var library = new SkillLibrary(dir);
        var plugins = new FakePlugins();
        var packs = new FakePacks();
        var catalog = new FakeCatalog();
        var rescan = new FakeRescan(catalog);

        StoreTools Tools(IInstallApproval approval)
        {
            var s = new ServiceCollection();
            s.AddSingleton<IPluginStore>(plugins);
            s.AddSingleton<ISampleStore>(packs);
            s.AddSingleton<IPluginCatalog>(catalog);
            s.AddSingleton<IPluginRescan>(rescan);
            s.AddSingleton(approval);
            s.AddSingleton(library);
            return ActivatorUtilities.CreateInstance<StoreTools>(s.BuildServiceProvider());
        }

        var all = new Approve(i => i);
        var listed = Tools(all).ListStoreItems("plugins").GetAwaiter().GetResult();
        yield return (listed.Length == 3 && listed.Single(p => p.Id == "free-clap").Format == "CLAP" && listed.Single(p => p.Id == "free-synth") is { PlatformBuild: true, Installed: null, Developer: "Dev A", License: "GPL-3.0-only", Size: 1000, Format: "VST3" }
            && listed.Single(p => p.Id == "mac-only").PlatformBuild == false,
            "list_downloads (stores): plug-ins with developer, licence, format, size and whether there is a build for this computer");
        var packList = Tools(all).ListStoreItems("packs", query: "drum").GetAwaiter().GetResult();
        yield return (packList.Single() is { Id: "drum-kit", Credit: "Drum Kit by Author C", Kind: "one-shots" },
            "list_downloads (stores): packs, filtered, with the credit line the licence asks for");

        var deny = new Approve(_ => []);
        var denied = Tools(deny).InstallStoreItems("plugins", ["free-synth"]).GetAwaiter().GetResult();
        yield return (denied.Single().Outcome == "denied" && plugins.Have.Count == 0 && rescan.Scans == 0,
            "install_downloads (stores): denied installs nothing and doesn't rescan");

        var mixed = Tools(all).InstallStoreItems("plugins", ["free-synth", "mac-only", "big-synth", "no-such"]).GetAwaiter().GetResult();
        yield return (all.Requests.Count == 1 && all.Requests[0].Single() is { Id: "free-synth", Size: 1000, License: "GPL-3.0-only", Source: "https://example.org/free-synth" }
            && mixed.Single(o => o.Id == "free-synth") is { Outcome: "installed" } ok && ok.PluginIds!.SequenceEqual(["VST3-Free Synth-11111111-22222222"])
            && rescan.Scans == 1,
            "install_downloads (stores): one prompt; the install rescans and answers the new catalog id");
        yield return (mixed.Single(o => o.Id == "mac-only").Reason!.Contains("no build")
            && mixed.Single(o => o.Id == "big-synth") is { Outcome: "failed", Reason: StoreTools.NotInStore, VendorUrl: "https://vendor.example/big-synth" }
            && mixed.Single(o => o.Id == "no-such") is { Outcome: "failed", VendorUrl: null },
            "install_downloads (stores): no build, or not in Nota's store, is refused; a plug-in skill's vendor link comes back");

        var clap = Tools(new Approve(i => i)).InstallStoreItems("plugins", ["free-clap"]).GetAwaiter().GetResult();
        yield return (clap.Single() is { Outcome: "installed" } c && c.PluginIds!.SequenceEqual(["CLAP:org.example.free"]) && rescan.Last == "CLAP",
            "install_downloads (stores): a CLAP plug-in rescans its own folder and answers its catalog id, whatever its name");
        Tools(new Approve(i => i)).RemoveStoreItems("plugins", ["free-clap"]).GetAwaiter().GetResult();
        yield return (plugins.Have.All(h => h.Id != "free-clap") && rescan.Last == "CLAP", "remove_downloads (stores): …and so does its removal");
        rescan.Scans = 1;

        // A file error is that item's outcome; the next approved item still installs.
        packs.List.Add(packs.List[0] with { Id = "loop-kit", Name = "Loop Kit" });
        packs.DiskFull = true;
        var partly = Tools(new Approve(i => i)).InstallStoreItems("packs", ["drum-kit", "loop-kit"]).GetAwaiter().GetResult();
        yield return (partly.Single(o => o.Id == "drum-kit") is { Outcome: "failed", Reason: not null } && partly.Single(o => o.Id == "loop-kit").Outcome == "installed",
            "install_downloads (stores): a file error fails its item and the rest go on");
        packs.DiskFull = false;
        packs.List.RemoveAt(1);
        packs.Have.Clear();

        var some = new Approve(i => [.. i.Where(x => x.Id == "drum-kit")]);
        var packOut = Tools(some).InstallStoreItems("packs", ["drum-kit"]).GetAwaiter().GetResult();
        yield return (packOut.Single().Outcome == "installed" && packs.Have.Single().Id == "drum-kit" && some.Requests[0].Single().License == "CC-BY-4.0",
            "install_downloads (stores): a sample pack installs after approval");

        var removeAll = new Approve(i => i);
        var removed = Tools(removeAll).RemoveStoreItems("plugins", ["free-synth", "mac-only"]).GetAwaiter().GetResult();
        yield return (removed.Single(o => o.Id == "free-synth").Outcome == "removed" && removed.Single(o => o.Id == "mac-only").Outcome == "failed"
            && plugins.Have.Count == 0 && rescan.Scans == 2
            && removeAll.Requests.Single().Single() is { Action: "remove", Name: "Free Synth", License: "GPL-3.0-only", Size: 1000, Store: "plugins" },
            "remove_downloads (stores): asks, removes and rescans; what isn't installed fails");

        // A local index that was moved can't be read: the item is still removable, shown by its id.
        plugins.InstallAsync(plugins.List[0]).GetAwaiter().GetResult();
        plugins.IndexMoved = true;
        var byId = new Approve(i => i);
        var gone = Tools(byId).RemoveStoreItems("plugins", ["free-synth"]).GetAwaiter().GetResult();
        yield return (gone.Single().Outcome == "removed" && plugins.Have.Count == 0 && byId.Requests.Single().Single() is { Name: "free-synth", Action: "remove" },
            "remove_downloads (stores): an unreadable store list doesn't stop a removal");
        plugins.IndexMoved = false;

        bool threw = false;
        try { Tools(all).InstallStoreItems("themes", ["x"]).GetAwaiter().GetResult(); } catch (ArgumentException) { threw = true; }
        yield return (threw, "store tools: an unknown store is refused");

        // The MCP surface: three download tools over the three sources; install and remove ask the musician themselves.
        var s = new ServiceCollection();
        s.AddSingleton<IPluginStore>(plugins);
        s.AddSingleton<ISampleStore>(packs);
        s.AddSingleton<IInstallApproval>(all);
        s.AddSingleton(library);
        var downloads = ActivatorUtilities.CreateInstance<DownloadTools>(s.BuildServiceProvider());
        var viaPacks = downloads.ListDownloads("packs", "kit").GetAwaiter().GetResult();
        var viaPlugins = downloads.InstallDownloads("plugins", ["big-synth"]).GetAwaiter().GetResult();
        Exception? noSkills = null;
        try { downloads.ListDownloads("skills").GetAwaiter().GetResult(); } catch (Exception e) { noSkills = e; }
        bool packsListed = viaPacks is { Total: 1, More: null, Hint: null } && viaPacks.Items.Single() is StoreTools.StoreItemInfo;
        bool vendor = viaPlugins is StoreTools.StoreOutcome[] outs && outs.Single().VendorUrl is not null;
        yield return (packsListed && vendor
            && noSkills is InvalidOperationException
            && ToolSafety.AsksMusician("install_downloads") && ToolSafety.AsksMusician("remove_downloads") && !ToolSafety.AsksMusician("list_downloads"),
            "download tools: sources dispatch to the stores; install and remove ask the musician themselves");
    }
}
