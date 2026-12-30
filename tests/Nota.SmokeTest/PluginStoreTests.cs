// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Get Plug-ins (IPluginStore): registry index parsing + platform choice, identifier
// matching for missing plugins, and install/uninstall end to end against a local index
// with generated zip / tar.gz / .deb assets — checksum and path-escape refusals included.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --store`.
// Opt-in live check against real releases: `-- --store-live <index.json> <id> [<id> …]`
// (downloads from GitHub; with a scan worker beside the test, loads each bundle too).

using Nota.Engine;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class PluginStoreTests
{
    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        // ---- platform keys --------------------------------------------------------------
        yield return (RegistryIndex.PlatformKeys(OSPlatform.OSX, Architecture.Arm64).SequenceEqual(["macos-arm64", "macos-universal"]),
            "Apple silicon installs arm64 builds, else universal");
        yield return (RegistryIndex.PlatformKeys(OSPlatform.OSX, Architecture.X64).SequenceEqual(["macos-x64", "macos-universal"]),
            "Intel Macs install x64 builds, else universal");
        yield return (RegistryIndex.PlatformKeys(OSPlatform.Windows, Architecture.X64).SequenceEqual(["windows-x64"]),
            "Windows x64 installs only windows-x64 builds");
        yield return (RegistryIndex.PlatformKeys(OSPlatform.Linux, Architecture.Arm64).SequenceEqual(["linux-arm64"]),
            "Linux arm64 never takes an x64 build");

        // ---- identifiers ------------------------------------------------------------------
        yield return (RegistryIndex.ParseIdentifier("VST3-Surge XT-1a2b3c-4d5e6f") == ("VST3", "Surge XT"),
            "a catalog id splits into format and name");
        yield return (RegistryIndex.ParseIdentifier("VST3-GATE-12-ff00-1234") == ("VST3", "GATE-12"),
            "…keeping dashes inside the plugin name");
        yield return (RegistryIndex.ParseIdentifier("CLAP:org.example.a-b-c") == ("CLAP", "org.example.a-b-c")
                      && RegistryIndex.ParseIdentifier("LV2:urn:example:synth-1-2") == ("LV2", "urn:example:synth-1-2"),
            "a CLAP or LV2 catalog id splits into format and the plugin's own id, dashes and colons kept");
        yield return (RegistryIndex.ParseIdentifier("nonsense") is null && RegistryIndex.ParseIdentifier("CLAP:") is null, "…and rejects anything else");

        // ---- index parsing ----------------------------------------------------------------
        var sample = IndexJson(Plugin("dual", "Dual", "effect", "1.0",
            ("macos-universal", "https://github.com/a/b/releases/download/v1/dual-mac.dmg", new string('a', 64), 10, null, ["Dual.vst3"], "Dual.pkg"),
            ("linux-x64", "https://github.com/a/b/releases/download/v1/dual-linux.tar.xz", new string('b', 64), 20, null, ["x/Dual.vst3"], null)));
        var linux = RegistryIndex.Parse(sample, ["linux-x64"]).Single();
        yield return (linux.Asset is { Platform: "linux-x64", Archive: "tar", Size: 20, Inner: null } a && a.Bundles.SequenceEqual(["x/Dual.vst3"]),
            "the index yields the running platform's asset, archive type from the URL");
        var mac = RegistryIndex.Parse(sample, ["macos-arm64", "macos-universal"]).Single();
        yield return (mac.Asset is { Platform: "macos-universal", Archive: "dmg", Inner: "Dual.pkg" },
            "…falling back along the platform keys (arm64 → universal), nested archive kept");
        yield return (mac.Platforms.Order().SequenceEqual(["linux-x64", "macos-universal"]),
            "…and lists every platform the version ships for");
        yield return (RegistryIndex.Parse(sample, ["windows-x64"]).Single().Asset is null,
            "a plugin without a build for this platform stays listed, with no asset");
        var broken = sample.Replace("\"plugins\": [", "\"plugins\": [{\"id\": \"half\"},");
        yield return (RegistryIndex.Parse(broken, ["linux-x64"]).Count == 1, "a malformed entry is skipped, not fatal");
        var future = sample.Replace("\"format\":\"VST3\"", "\"format\":\"VST9\"");
        yield return (future != sample && RegistryIndex.Parse(future, ["linux-x64"]).Count == 0, "an entry in a format this build doesn't know is skipped");
        bool refused = false;
        try { RegistryIndex.Parse(sample.Replace("\"schema\": 1", "\"schema\": 99"), ["linux-x64"]); }
        catch (PluginStoreException) { refused = true; }
        yield return (refused, "a newer index schema asks for a newer Nota");

        // ---- install / uninstall end to end ------------------------------------------------
        var tmp = Directory.CreateTempSubdirectory("nota-store-test-").FullName;
        try
        {
            foreach (var r in InstallFlow(tmp)) yield return r;
            foreach (var r in FormatFlow(Path.Combine(tmp, "formats"))) yield return r;
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    private static IEnumerable<(bool, string)> InstallFlow(string tmp)
    {
        const string plat = "test-platform";
        var assets = Path.Combine(tmp, "assets");
        Directory.CreateDirectory(assets);

        // zip: a bundle two folders deep, plus a Windows-style entry with backslashes.
        var zip = Path.Combine(assets, "synth.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            Entry(z, "synth-1.0/VST3/Fake Synth.vst3/Contents/Resources/moduleinfo.json", "{}");
            Entry(z, "synth-1.0/VST3/Fake Synth.vst3/Contents/x86_64-linux/Fake Synth.so", "binary");
            Entry(z, "synth-1.0\\VST3\\Fake FX.vst3\\Contents\\x86_64-win\\Fake FX.vst3", "dll");
            Entry(z, "synth-1.0/README.txt", "not a bundle");
        }
        // tar.gz and .deb (ar + data.tar.gz) with the bundle under usr/lib/vst3.
        var tgz = Path.Combine(assets, "verb.tar.gz");
        WriteTarGz(tgz, ("verb/Fake Verb.vst3/Contents/Resources/info.txt", "verb"));
        var deb = Path.Combine(assets, "delay.deb");
        var data = Path.Combine(tmp, "data.tar.gz");
        WriteTarGz(data, ("usr/lib/vst3/Fake Delay.vst3/Contents/info.txt", "delay"));
        WriteDeb(deb, File.ReadAllBytes(data));
        // zip-slip: an entry that climbs out of the extraction folder.
        var evil = Path.Combine(assets, "evil.zip");
        using (var z = ZipFile.Open(evil, ZipArchiveMode.Create)) { Entry(z, "../../escaped.txt", "x"); Entry(z, "Evil.vst3/x", "x"); }

        var index = Path.Combine(tmp, "index.json");
        void WriteIndex(string synthSha, string synthVersion) => File.WriteAllText(index, IndexJson(
            Plugin("fake-synth", "Fake Synth", "instrument", synthVersion,
                (plat, zip, synthSha, new FileInfo(zip).Length, null,
                    ["synth-1.0/VST3/Fake Synth.vst3", "synth-1.0/VST3/Fake FX.vst3"], null),
                provides: ["Fake Synth", "Fake FX"]),
            Plugin("fake-verb", "Fake Verb", "effect", "2.0", (plat, tgz, Sha(tgz), new FileInfo(tgz).Length, null, ["verb/Fake Verb.vst3"], null)),
            Plugin("fake-delay", "Fake Delay", "effect", "3.0", (plat, deb, Sha(deb), new FileInfo(deb).Length, null, ["usr/lib/vst3/Fake Delay.vst3"], null)),
            Plugin("fake-evil", "Fake Evil", "effect", "1.0", (plat, evil, Sha(evil), new FileInfo(evil).Length, null, ["Evil.vst3"], null)),
            Plugin("fake-escape", "Fake Escape", "effect", "1.0", (plat, zip, Sha(zip), new FileInfo(zip).Length, null, ["../../../etc.vst3"], null))));
        WriteIndex(Sha(zip), "1.0");

        var root = Path.Combine(tmp, "store");
        var store = new PluginStore(root, index, [plat]);
        yield return (store.PluginsRootDir == root
                      && store.PluginsDirFor("VST3") == Path.Combine(root, "VST3")
                      && store.PluginsDirFor("VST2") == Path.Combine(root, "VST2")
                      && store.PluginsDirFor("../bad") is null,
            "plugin store resolves per-format user plug-in folders cleanly (plugins/VST3, plugins/VST2)");
        var plugins = store.FetchAsync().GetAwaiter().GetResult();
        yield return (plugins.Count == 5 && plugins.All(p => p.Asset is not null), "a local index lists its plugins");
        StorePlugin P(string id) => store.FetchAsync().GetAwaiter().GetResult().Single(p => p.Id == id);

        var reports = new List<StoreProgress>();
        store.InstallAsync(P("fake-synth"), new SyncProgress(reports.Add)).GetAwaiter().GetResult();
        var dir = Path.Combine(store.PluginsDir, "fake-synth");
        yield return (File.Exists(Path.Combine(dir, "Fake Synth.vst3", "Contents", "x86_64-linux", "Fake Synth.so")),
            "a zip installs its bundle into the plugin's own folder");
        yield return (File.Exists(Path.Combine(dir, "Fake FX.vst3", "Contents", "x86_64-win", "Fake FX.vst3")),
            "…backslash-separated zip entries unpack as folders");
        yield return (!File.Exists(Path.Combine(dir, "README.txt")) && Directory.GetFileSystemEntries(dir).Length == 2,
            "…and only the listed bundles are copied");
        yield return (reports.Any(r => r.Fraction >= 0.99) && reports.Any(r => r.Message.StartsWith("Unpacking")),
            "install reports download progress, then the unpack stage");
        yield return (store.Installed.SingleOrDefault(i => i.Id == "fake-synth") is { Version: "1.0" } inst
                      && inst.Bundles.SequenceEqual(["Fake Synth.vst3", "Fake FX.vst3"]),
            "the install is recorded with its version and bundles");
        yield return (new PluginStore(root, index, [plat]).Installed.Any(i => i.Id == "fake-synth"),
            "…and survives a restart (installed.json)");

        store.InstallAsync(P("fake-verb")).GetAwaiter().GetResult();
        yield return (File.Exists(Path.Combine(store.PluginsDir, "fake-verb", "Fake Verb.vst3", "Contents", "Resources", "info.txt")),
            "a tar.gz installs through the system tar");
        store.InstallAsync(P("fake-delay")).GetAwaiter().GetResult();
        yield return (File.Exists(Path.Combine(store.PluginsDir, "fake-delay", "Fake Delay.vst3", "Contents", "info.txt")),
            "a .deb's data.tar installs");

        yield return (store.FindProvider("VST3-Fake FX-9c1d-77aa")?.Id == "fake-synth", "a missing plugin's id finds the registry entry that provides it");
        yield return (store.FindProvider("AudioUnit-Fake FX-9c1d-77aa") is null && store.FindProvider("VST3-Unknown-1-2") is null,
            "…only for VST3 names the registry lists");

        yield return (Throws(() => store.InstallAsync(P("fake-evil")).GetAwaiter().GetResult())
                      && !File.Exists(Path.Combine(Path.GetTempPath(), "escaped.txt")) && !Directory.Exists(Path.Combine(store.PluginsDir, "fake-evil")),
            "an archive entry escaping the unpack folder is refused, nothing installed");
        yield return (Throws(() => store.InstallAsync(P("fake-escape")).GetAwaiter().GetResult())
                      && !Directory.Exists(Path.Combine(store.PluginsDir, "fake-escape")),
            "a bundle path escaping the archive is refused");

        // Update with a checksum that doesn't match: refused, the installed version stays intact.
        WriteIndex(new string('0', 64), "1.1");
        yield return (Throws(() => store.InstallAsync(P("fake-synth")).GetAwaiter().GetResult())
                      && store.Installed.Single(i => i.Id == "fake-synth").Version == "1.0"
                      && File.Exists(Path.Combine(dir, "Fake Synth.vst3", "Contents", "x86_64-linux", "Fake Synth.so")),
            "a checksum mismatch aborts the update and keeps the installed version");
        WriteIndex(Sha(zip), "1.1");
        store.InstallAsync(P("fake-synth")).GetAwaiter().GetResult();
        yield return (store.Installed.Single(i => i.Id == "fake-synth").Version == "1.1" && Directory.GetFileSystemEntries(dir).Length == 2
                      && !Directory.EnumerateDirectories(store.PluginsDir, ".staging-*").Any(),
            "an update replaces the plugin's folder atomically");

        store.Uninstall("fake-synth");
        yield return (!Directory.Exists(dir) && store.Installed.All(i => i.Id != "fake-synth"), "uninstall removes the files and the record");
        yield return (Throws(() => store.Uninstall("../x")), "uninstall refuses ids that aren't registry ids");

        // Offline: an unreachable registry falls back to the last cached index.
        var cache = Path.Combine(tmp, "cache-root");
        Directory.CreateDirectory(cache);
        const string down = "http://127.0.0.1:9/index.json";
        File.Copy(index, Path.Combine(cache, "registry-index.json"));
        var offline = new PluginStore(cache, down, [plat]);
        yield return (Throws(() => offline.FetchAsync().GetAwaiter().GetResult()), "an index cached before caches were kept per source isn't taken for this source's (#1015)");
        File.Copy(index, RegistryClient.CachePath(cache, down));
        File.SetLastWriteTimeUtc(RegistryClient.CachePath(cache, down), DateTime.UtcNow.AddDays(-3));
        yield return (offline.FetchAsync().GetAwaiter().GetResult().Count == 5, "offline, the stale cached index is used");
        var empty = new PluginStore(Path.Combine(tmp, "no-cache"), "http://127.0.0.1:9/index.json", [plat]);
        yield return (Throws(() => empty.FetchAsync().GetAwaiter().GetResult()), "offline with no cache is a clear error");

        foreach (var r in CacheFollowsSource(tmp, plat)) yield return r;
    }

    /// <summary>The four formats side by side (specs/161): each installs, updates and leaves in its own
    /// folder; records from a VST3-only Nota still count; missing plugins match within one format.</summary>
    private static IEnumerable<(bool Ok, string Label)> FormatFlow(string tmp)
    {
        const string plat = "test-platform";
        Directory.CreateDirectory(tmp);
        var zip = Path.Combine(tmp, "all.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            Entry(z, "Multi.vst3/Contents/info.txt", "vst3");
            Entry(z, "Multi.clap", "clap");
            Entry(z, "multi.lv2/manifest.ttl", "lv2");
            Entry(z, "multi.lv2/multi.dll", "a library, not a VST2 plugin");
            Entry(z, "Multi.dll", "vst2");
        }
        (string Format, string Bundle, string File, string? Id)[] formats =
        [
            ("VST3", "Multi.vst3", "Multi.vst3/Contents/info.txt", null),
            ("CLAP", "Multi.clap", "Multi.clap", "org.example.multi"),
            ("LV2", "multi.lv2", "multi.lv2/manifest.ttl", "urn:example:multi"),
            ("VST2", "Multi.dll", "Multi.dll", null),
        ];
        var index = Path.Combine(tmp, "index-2.json");
        void WriteIndex(string version, string movedTo = "CLAP") => File.WriteAllText(index, IndexJson(
        [
            .. formats.Select(f => Plugin("multi-" + f.Format.ToLowerInvariant(), "Multi", "effect", version,
                [(plat, zip, Sha(zip), new FileInfo(zip).Length, null, [f.Bundle], null)], null, f.Format, f.Id)),
            Plugin("moved", "Moved", "effect", version, [(plat, zip, Sha(zip), new FileInfo(zip).Length, null,
                [formats.Single(f => f.Format == movedTo).Bundle], null)], null, movedTo, "org.example.moved"),
            Plugin("mislabelled", "Mislabelled", "effect", version, [(plat, zip, Sha(zip), new FileInfo(zip).Length, null, ["Multi.dll"], null)], null, "CLAP", "org.example.wrong"),
        ]).Replace("\"schema\": 1", "\"schema\": 2"));
        WriteIndex("1.0");

        var root = Path.Combine(tmp, "store");
        // What Nota 0.64 left behind: a VST3 folder and a record that names no format.
        var old = Path.Combine(root, "VST3", "old-synth", "Old Synth.vst3");
        Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(root, "installed.json"), """
            { "plugins": [ { "id": "old-synth", "version": "0.9", "platform": "test-platform", "sha256": "00",
              "bundles": ["Old Synth.vst3"], "installedAt": "2026-01-01T00:00:00+00:00" } ] }
            """);
        var store = new PluginStore(root, index, [plat]);
        yield return (store.Installed.Single() is { Id: "old-synth", Format: "VST3", Version: "0.9" } && Directory.Exists(old),
            "a plugin installed by a VST3-only Nota is still installed, where it was");

        StorePlugin P(string id) => store.FetchAsync().GetAwaiter().GetResult().Single(p => p.Id == id);
        string At(string format, string id, string file) => Path.Combine(root, format, id, file);
        foreach (var f in formats)
        {
            var id = "multi-" + f.Format.ToLowerInvariant();
            WriteIndex("1.0");
            var p = P(id);
            store.InstallAsync(p).GetAwaiter().GetResult();
            bool placed = p.Format == f.Format && File.Exists(At(f.Format, id, f.File))
                && formats.Where(o => o.Format != f.Format).All(o => !Directory.Exists(Path.Combine(root, o.Format, id)));
            bool kept = new PluginStore(root, index, [plat]).Installed.Any(i => i.Id == id && i.Format == f.Format);
            yield return (placed && kept, $"{f.Format}: installs into its own format folder and is remembered there");
            WriteIndex("1.1");
            File.WriteAllText(At(f.Format, id, "leftover.txt"), "from 1.0");
            store.InstallAsync(P(id)).GetAwaiter().GetResult();
            yield return (store.Installed.Single(i => i.Id == id).Version == "1.1" && File.Exists(At(f.Format, id, f.File))
                          && !File.Exists(At(f.Format, id, "leftover.txt")),
                $"{f.Format}: an update replaces the whole folder");
        }

        yield return (store.FindProvider("CLAP:org.example.multi")?.Id == "multi-clap" && store.FindProvider("LV2:urn:example:multi")?.Id == "multi-lv2",
            "missing CLAP and LV2 plugins are found by their id");
        yield return (store.FindProvider("VST2-multi-1a-2b")?.Id == "multi-vst2" && store.FindProvider("VST3-Multi-1a-2b")?.Id == "multi-vst3",
            "missing VST2 and VST3 plugins are found by name, each in its own format");
        yield return (store.FindProvider("CLAP:Multi") is null && store.FindProvider("LV2:org.example.multi") is null
                      && store.FindProvider("VST3-Moved-1a-2b") is null && store.FindProvider("AudioUnit-Multi-1a-2b") is null,
            "…never by a CLAP or LV2 name, nor from another format");

        yield return (Throws(() => store.InstallAsync(P("mislabelled")).GetAwaiter().GetResult())
                      && !Directory.Exists(Path.Combine(root, "CLAP", "mislabelled")) && store.Installed.All(i => i.Id != "mislabelled"),
            "a file of another format than the entry's is refused, nothing installed");

        WriteIndex("1.0", movedTo: "CLAP");
        store.InstallAsync(P("moved")).GetAwaiter().GetResult();
        WriteIndex("2.0", movedTo: "LV2");
        store.InstallAsync(P("moved")).GetAwaiter().GetResult();
        yield return (store.Installed.Single(i => i.Id == "moved") is { Format: "LV2", Version: "2.0" }
                      && File.Exists(At("LV2", "moved", "multi.lv2/manifest.ttl")) && !Directory.Exists(Path.Combine(root, "CLAP", "moved")),
            "a plugin that changed format leaves no copy in the old format's folder");

        // A change of format that can't finish leaves the installed copy, and only it.
        bool Kept() => store.Installed.Single(i => i.Id == "moved") is { Format: "LV2", Version: "2.0" }
            && new PluginStore(root, index, [plat]).Installed.Single(i => i.Id == "moved") is { Format: "LV2", Version: "2.0" }
            && File.Exists(At("LV2", "moved", "multi.lv2/manifest.ttl")) && File.Exists(At("LV2", "moved", "multi.lv2/multi.dll"))
            && !Directory.Exists(Path.Combine(root, "CLAP", "moved")) && !Directory.Exists(Path.Combine(root, ".replaced-moved"));
        WriteIndex("3.0", movedTo: "CLAP");
        var broken = P("moved");
        broken = broken with { Asset = broken.Asset! with { Bundles = ["Missing.clap"] } };
        yield return (Throws(() => store.InstallAsync(broken).GetAwaiter().GetResult()) && Kept(),
            "a change of format whose download lacks the plugin puts the old copy back");
        var record = Path.Combine(root, "installed.json");
        File.Move(record, record + ".kept");
        Directory.CreateDirectory(Path.Combine(record, "in-the-way"));
        bool unsaved = false;
        try { store.InstallAsync(P("moved")).GetAwaiter().GetResult(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or StoreException) { unsaved = true; }
        Directory.Delete(record, recursive: true);
        File.Move(record + ".kept", record);
        yield return (unsaved && Kept(), "a change of format that can't be recorded is undone");
        if (OperatingSystem.IsWindows())
        {
            bool refused;
            using (File.Open(At("LV2", "moved", "multi.lv2/multi.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
                refused = Throws(() => store.InstallAsync(P("moved")).GetAwaiter().GetResult()) && Kept();
            yield return (refused, "a change of format while the old copy is in use is refused, with no second copy left");
        }
        store.InstallAsync(P("moved")).GetAwaiter().GetResult();
        yield return (store.Installed.Single(i => i.Id == "moved") is { Format: "CLAP", Version: "3.0" }
                      && File.Exists(At("CLAP", "moved", "Multi.clap")) && !Directory.Exists(Path.Combine(root, "LV2", "moved"))
                      && !Directory.Exists(Path.Combine(root, ".replaced-moved")),
            "…and goes through once nothing is in the way");

        // Nota quit in the middle of a change of format from CLAP to LV2, at each step of it.
        string swap = Path.Combine(root, ".replaced-moved"), clap = Path.Combine(root, "CLAP", "moved"), lv2 = Path.Combine(root, "LV2", "moved");
        void Unfinished(bool newCopy)
        {
            Directory.CreateDirectory(swap);
            File.WriteAllText(Path.Combine(swap, "new-format"), "LV2");
            if (!newCopy) return;
            Directory.CreateDirectory(lv2);
            File.WriteAllText(Path.Combine(lv2, "new.txt"), "placed, not recorded");
        }
        bool OnlyClap() => new PluginStore(root, index, [plat]).Installed.Any(i => i.Id == "moved" && i.Format == "CLAP")
            && File.Exists(At("CLAP", "moved", "Multi.clap")) && !Directory.Exists(lv2) && !Directory.Exists(swap);
        Unfinished(newCopy: true);
        Directory.Move(clap, Path.Combine(swap, "old"));
        yield return (OnlyClap(), "a change of format cut short by quitting is undone at the next start");
        Unfinished(newCopy: true);
        yield return (OnlyClap(), "…also when quitting cut the undoing short, with the old copy already back");
        Directory.CreateDirectory(Path.Combine(swap, "old"));
        File.WriteAllText(Path.Combine(swap, "new-format"), "CLAP");
        yield return (OnlyClap(), "…and one that was recorded only loses its replaced copy");
        if (OperatingSystem.IsWindows())
        {
            Unfinished(newCopy: true);
            bool waits;
            using (File.Open(Path.Combine(lv2, "new.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
                waits = !OnlyClap() && Directory.Exists(swap) && Throws(() => store.Uninstall("moved")) && store.Installed.Any(i => i.Id == "moved");
            yield return (waits && OnlyClap(), "an extra copy in use is remembered, blocks removal, and goes at a later start");
        }
        Unfinished(newCopy: true);   // left for the removal below

        foreach (var i in store.Installed) store.Uninstall(i.Id);
        yield return (store.Installed.Count == 0 && PluginStoreFormats.All.All(f => !Directory.EnumerateFileSystemEntries(Path.Combine(root, f)).Any()),
            "uninstall empties every format's folder, the old record's included");
    }

    /// <summary>The cached index belongs to the source that fetched it (#1015): one store folder
    /// switched to another registry lists that registry's entries, or none at all, never the
    /// previous one's, and a source Nota comes back to keeps its own cached copy.</summary>
    private static IEnumerable<(bool Ok, string Label)> CacheFollowsSource(string tmp, string plat)
    {
        using var a = new FakeRegistryServer();
        using var b = new FakeRegistryServer();
        string Index(string id) => IndexJson(Plugin(id, id, "effect", "1.0",
            (plat, "https://example.invalid/" + id + ".zip", new string('0', 64), 1, "zip", [id + ".vst3"], null)));
        var root = Path.Combine(tmp, "switched");
        string? Listed(FakeRegistryServer source, bool refresh = false)
            => Try(() => new PluginStore(root, source.Url, [plat]).FetchAsync(refresh).GetAwaiter().GetResult().Single().Id);

        a.Json = Index("only-a");
        yield return (Listed(a) == "only-a" && Listed(b) is null && Listed(b, refresh: true) is null,
            "switched to a source that answers with an error, a store lists nothing rather than the previous source's");
        b.Json = Index("only-b");
        yield return (Listed(b) == "only-b" && Listed(a) == "only-a",
            "each source lists its own entries at once, without a refresh");
        int asked = a.Requests;
        a.Json = null;
        yield return (Listed(a, refresh: true) == "only-a" && a.Requests == asked + 1,
            "a source that answers with an error stands on its own cached copy");
        b.Stop();
        yield return (Listed(b, refresh: true) == "only-b", "…and so does one that can't be reached");
    }

    /// <summary>What <paramref name="a"/> yields, or null when the store refused.</summary>
    private static T? Try<T>(Func<T> a) where T : class
    {
        try { return a(); }
        catch (StoreException) { return null; }
    }

    /// <summary>Installs real registry plugins into a temp store; with a scan worker, checks each bundle loads.</summary>
    public static IEnumerable<(bool Ok, string Label)> RunLive(string index, IReadOnlyList<string> ids)
    {
        var root = Directory.CreateTempSubdirectory("nota-store-live-").FullName;
        var store = new PluginStore(root, index);
        var plugins = store.FetchAsync().GetAwaiter().GetResult();
        var worker = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "nota-scanworker.exe" : "nota-scanworker");
        if (!File.Exists(worker))
            worker = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/native/nota.engine/build/nota-scanworker"));
        foreach (var id in ids)
        {
            var p = plugins.SingleOrDefault(x => x.Id == id);
            if (p?.Asset is null) { yield return (false, $"{id}: in the index with an asset for this platform"); continue; }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            string? err = null;
            try { store.InstallAsync(p).GetAwaiter().GetResult(); }
            catch (StoreException e) { err = e.Message; }
            yield return (err is null, $"{id} {p.Version} ({p.Asset.Platform}, {p.Asset.Archive}{(p.Asset.Inner is null ? "" : " → pkg")}) installs in {sw.Elapsed.TotalSeconds:0.0} s {err}");
            if (err is not null || !File.Exists(worker)) continue;
            foreach (var bundle in Directory.GetFileSystemEntries(Path.Combine(store.PluginsDirFor(p.Format)!, id)))
            {
                var psi = new System.Diagnostics.ProcessStartInfo(worker) { RedirectStandardOutput = true };
                psi.ArgumentList.Add(p.Format);
                psi.ArgumentList.Add(bundle);
                using var proc = System.Diagnostics.Process.Start(psi)!;
                var output = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit();
                var names = System.Text.RegularExpressions.Regex.Matches(output, "<PLUGIN name=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
                yield return (names.Count > 0 && names.All(n => p.Provides.Contains(n)),
                    $"  {Path.GetFileName(bundle)} loads as [{string.Join(", ", names)}], listed in provides");
            }
        }
        Console.WriteLine($"  (installed under {root})");
    }

    /// <summary>Scan behaviour for large plugin folders (nota-daw/nota#220), against the real
    /// worker and empty fake .vst3 bundles (each probes to zero types, i.e. fails): a folder-only
    /// scan, progress while it runs, failures remembered and skipped, re-probed once the file
    /// changes or on retry, forgotten once deleted. Needs NOTA_DATA_DIR under /tmp like
    /// <see cref="RunCatalog"/>.</summary>
    public static IEnumerable<(bool Ok, string Label)> RunScanScale(string worker)
    {
        var home = Environment.GetEnvironmentVariable("NOTA_DATA_DIR") ?? "";
        if (home.Length == 0 || !Path.GetFullPath(home).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.Ordinal)
                                && !home.StartsWith("/tmp/", StringComparison.Ordinal))
        {
            yield return (false, "run with NOTA_DATA_DIR=<scratch dir under /tmp> — this rescans the plugin catalog");
            yield break;
        }
        const int N = 40;
        var dir = Path.Combine(home, "fake-vst3");
        for (int i = 0; i < N; i++) Directory.CreateDirectory(Path.Combine(dir, $"Fake {i:00}.vst3"));
        var log = Path.Combine(home, "logs", "plugin-scan.log");
        // "probing 40 with 4 workers" — how many probes the last scan ran.
        int Probed() => File.ReadLines(log).Select(l => System.Text.RegularExpressions.Regex.Match(l, @"probing (\d+) with"))
            .Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value)).LastOrDefault(-1);

        // Progress, polled the way the app does while the scan runs.
        var seen = new List<PluginScanProgress>();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var scan = Task.Run(() => PluginHost.Scan(worker, dir, retryFailed: false));
        while (!scan.IsCompleted)
        {
            if (PluginHost.GetScanProgress() is { } p) seen.Add(p);
            Thread.Sleep(20);
        }
        scan.GetAwaiter().GetResult();
        var first = sw.Elapsed;
        var lines = File.ReadAllLines(log);
        yield return (Probed() == N && !lines.Any(l => l.Contains("AudioUnit:", StringComparison.Ordinal)),
            $"a folder-only scan probes just that folder's {N} bundles ({Probed()} probed)");
        yield return (lines.Any(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"with [2-9] workers")) || Environment.ProcessorCount < 4,
            "probes run in parallel");
        yield return (seen.Any(p => p.Total == N) && seen.Any(p => p.Done > 0 && p.Done < N) && PluginHost.GetScanProgress() is null,
            $"progress counts up while it runs ({seen.Count} samples) and clears after");
        yield return (PluginHost.FailedScanCount == N && File.Exists(Path.Combine(home, "scan-failed.txt")),
            $"bundles that load nothing are remembered as failed ({PluginHost.FailedScanCount})");

        sw.Restart();
        PluginHost.Scan(worker, dir, retryFailed: false);
        var probed = Probed();
        // The skip-scan must probe nothing (functional) and run fast (budget).
        // The timing half is wall-clock, like every other budget: a shared runner
        // can run the first scan unusually fast and the second slowly, failing a
        // check that skipped all its work. Under CI the budget prints and does
        // not fail (TimingBudget).
        yield return TimingBudget.Check(probed == 0, probed == 0 && sw.Elapsed < first / 2,
            $"the next scan skips them ({probed} probed, {sw.Elapsed.TotalSeconds:0.0} s vs {first.TotalSeconds:0.0} s)");

        Directory.SetLastWriteTimeUtc(Path.Combine(dir, "Fake 07.vst3"), DateTime.UtcNow.AddMinutes(1));
        PluginHost.Scan(worker, dir, retryFailed: false);
        yield return (Probed() == 1, $"a bundle that changed on disk is probed again ({Probed()} probed)");

        PluginHost.Scan(worker, dir, retryFailed: true);
        yield return (Probed() == N, $"Rescan's retry probes every failed bundle again ({Probed()} probed)");

        Directory.Delete(dir, recursive: true);
        PluginHost.Scan(worker, Path.Combine(home, "logs"), retryFailed: false);
        yield return (PluginHost.FailedScanCount == 0, $"deleted bundles are forgotten ({PluginHost.FailedScanCount} left)");
    }

    /// <summary>Catalog behaviour the store relies on, against a real VST3 bundle: a plugin found at a
    /// new path still resolves by its old identifier (path hash ignored), and a bundle deleted from
    /// disk drops out of the catalog on the next scan. Rescans the catalog, so it refuses to run
    /// unless NOTA_DATA_DIR points at a scratch folder (where the catalog + scan paths then live).</summary>
    public static IEnumerable<(bool Ok, string Label)> RunCatalog(string bundle, string worker)
    {
        // The catalog and its scan paths must live in a scratch data dir (NOTA_DATA_DIR), never the user's.
        var home = Environment.GetEnvironmentVariable("NOTA_DATA_DIR") ?? "";
        if (home.Length == 0 || !Path.GetFullPath(home).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.Ordinal)
                                && !home.StartsWith("/tmp/", StringComparison.Ordinal))
        {
            yield return (false, "run with NOTA_DATA_DIR=<scratch dir under /tmp> — this rescans the plugin catalog");
            yield break;
        }
        var a = Path.Combine(home, "plugins-a");
        var b = Path.Combine(home, "plugins-b");
        Directory.CreateDirectory(a);
        Directory.CreateDirectory(b);
        var name = Path.GetFileName(bundle);
        ArchiveUnpacker.CopyBundle(bundle, Path.Combine(a, name));

        List<string> Ids() => Enumerable.Range(0, PluginHost.Count).Select(i => PluginHost.GetId(i)!).ToList();
        PluginHost.Scan(worker);          // baseline: whatever the system folders hold
        var baseline = Ids();
        PluginHost.AddScanPath(a);
        PluginHost.Scan(worker);
        var idsA = Ids();
        var added = idsA.Except(baseline).ToList();
        yield return (added.Count > 0, $"the bundle scans in ({string.Join(", ", added)})");
        if (added.Count == 0) yield break;
        var oldId = added[0];

        // "Another machine": same bundle, different folder → different path hash.
        Directory.Move(Path.Combine(a, name), Path.Combine(b, name));
        PluginHost.RemoveScanPath(0);
        PluginHost.AddScanPath(b);
        PluginHost.Scan(worker);
        var idsB = Ids();
        yield return (!idsB.Contains(oldId) && idsB.Count == idsA.Count,
            "a bundle gone from disk drops out of the catalog on rescan");
        int idx = PluginHost.FindIndex(oldId);
        yield return (idx >= 0 && idsB[idx] != oldId,
            $"the old identifier still resolves to the moved plugin ({(idx >= 0 ? idsB[idx] : "none")})");
        yield return (PluginHost.FindIndex(oldId[..oldId.LastIndexOf('-')] + "-deadbeef") < 0,
            "…but not with a different plugin uid");
    }

    // ---- helpers ----------------------------------------------------------------------------

    internal sealed class SyncProgress(Action<StoreProgress> report) : IProgress<StoreProgress>
    {
        public void Report(StoreProgress value) => report(value);
    }

    internal static bool Throws(Action a)
    {
        try { a(); return false; }
        catch (StoreException) { return true; }
    }

    internal static string Sha(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    internal static void Entry(ZipArchive z, string name, string text)
    {
        using var s = z.CreateEntry(name).Open();
        s.Write(Encoding.UTF8.GetBytes(text));
    }

    internal static void WriteTarGz(string path, params (string Name, string Text)[] files)
    {
        using var fs = File.Create(path);
        using var gz = new GZipStream(fs, CompressionLevel.Fastest);
        using var tar = new TarWriter(gz, TarEntryFormat.Pax);
        foreach (var (name, text) in files)
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(text)) });
    }

    private static void WriteDeb(string path, byte[] dataTarGz)
    {
        using var f = File.Create(path);
        f.Write("!<arch>\n"u8);
        void Member(string name, byte[] body)
        {
            var header = $"{name,-16}{"0",-12}{"0",-6}{"0",-6}{"100644",-8}{body.Length,-10}`\n";
            f.Write(Encoding.ASCII.GetBytes(header));
            f.Write(body);
            if (body.Length % 2 == 1) f.WriteByte((byte)'\n');
        }
        Member("debian-binary", "2.0\n"u8.ToArray());
        Member("control.tar.gz", [0x1f]);   // odd length exercises the ar padding
        Member("data.tar.gz", dataTarGz);
    }

    private static string IndexJson(params string[] plugins)
        => $"{{\n\"schema\": 1,\n\"generated\": \"2026-01-01T00:00:00Z\",\n\"plugins\": [{string.Join(",", plugins)}]\n}}";

    private static string Plugin(string id, string name, string kind, string version,
        (string Platform, string Url, string Sha, long Size, string? Archive, string[] Bundles, string? Inner) asset,
        string[]? provides = null)
        => Plugin(id, name, kind, version, [asset], provides);

    private static string Plugin(string id, string name, string kind, string version,
        (string Platform, string Url, string Sha, long Size, string? Archive, string[] Bundles, string? Inner) a1,
        (string Platform, string Url, string Sha, long Size, string? Archive, string[] Bundles, string? Inner) a2)
        => Plugin(id, name, kind, version, [a1, a2], null);

    private static string Plugin(string id, string name, string kind, string version,
        (string Platform, string Url, string Sha, long Size, string? Archive, string[] Bundles, string? Inner)[] assets,
        string[]? provides, string format = "VST3", string? pluginId = null)
    {
        var assetObj = assets.ToDictionary(a => a.Platform, a => new Dictionary<string, object?>
        {
            ["url"] = a.Url, ["sha256"] = a.Sha, ["size"] = a.Size, ["bundles"] = a.Bundles,
            ["archive"] = a.Archive, ["inner"] = a.Inner,
        }.Where(kv => kv.Value is not null).ToDictionary());
        return JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["id"] = id, ["name"] = name, ["developer"] = "Test", ["description"] = $"{name} for tests.",
            ["repo"] = "https://github.com/nota-daw/test", ["license"] = "MIT", ["kind"] = kind,
            ["provides"] = (provides ?? [name]).Select(n => pluginId is null
                ? new Dictionary<string, string> { ["format"] = format, ["name"] = n }
                : new Dictionary<string, string> { ["format"] = format, ["name"] = n, ["id"] = pluginId }),
            ["versions"] = new[] { new { version, assets = assetObj } },
        });
    }
}
