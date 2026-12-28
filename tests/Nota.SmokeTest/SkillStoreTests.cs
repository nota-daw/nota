// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// specs/143 part C: skills from the registry, against a local index (the NOTA_SKILL_REGISTRY
// shape). The store's list, install with its checks, update, remove restoring the built-in
// skill, offline answers, adapter profiles from plug-in skills, and the download tools with a
// scripted approval (approve, partial, deny, cancel, a queued second request — SC-006).

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Infrastructure;
using Nota.Mcp;
using Nota.Mcp.Devices;
using Nota.Mcp.Skills;
using Nota.Mcp.Tools;

namespace Nota.SmokeTest;

internal static class SkillStoreTests
{
    private sealed record Archive(string Id, string Kind, string Version, string Title, Dictionary<string, string> Files, string? Sha = null);

    private static string SkillMd(string id, string kind, string version, string targets, string title) => $"""
        ---
        name: {id}
        description: A {kind} skill for the store test.
        kind: {kind}
        version: {version}
        author: Nota contributors
        license: CC-BY-4.0
        tags: [test]
        {targets}
        ---
        # {title}
        Body of {id} {version}.
        """;

    private const string AdapterJson = """
        { "identity": { "format": "VST3", "name": "Test Synth", "uidSuffix": "0badc0de" },
          "controls": [ { "id": "7", "name": "Cutoff", "category": "filters" } ] }
        """;

    private static Archive Genre(string version) => new("demo-genre", "genre", version, "Demo Genre",
        new() { ["SKILL.md"] = SkillMd("demo-genre", "genre", version, "targets:\n  genre: demo-genre", "Demo Genre") });

    private static Archive Phaser() => new("nota-phaser", "device", "2.0.0", "Nota Phaser (downloaded)",
        new() { ["SKILL.md"] = SkillMd("nota-phaser", "device", "2.0.0", "targets:\n  device: { family: audio, kind: 24, version: 1 }", "Nota Phaser (downloaded)") });

    private static Archive Synth() => new("test-synth", "plugin", "1.0.0", "Test Synth",
        new()
        {
            ["SKILL.md"] = SkillMd("test-synth", "plugin", "1.0.0", "targets:\n  plugin: { format: VST3, name: \"Test Synth\" }", "Test Synth"),
            ["adapter.json"] = AdapterJson,
        });

    public static IEnumerable<(bool, string)> Run()
    {
        var dir = Directory.CreateTempSubdirectory("nota-skill-store-").FullName;
        try
        {
            foreach (var r in Store(dir)) yield return r;
            foreach (var r in Safety(dir)) yield return r;
            foreach (var r in Offline(dir)) yield return r;
            foreach (var r in Overlap(dir)) yield return r;
            foreach (var r in Approvals(dir)) yield return r;
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }

    // ---- a local registry ---------------------------------------------------------------

    private static string Zip(string folder, Archive a)
    {
        string path = Path.Combine(folder, $"{a.Id}-{a.Version}.zip");
        if (File.Exists(path)) File.Delete(path);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            foreach (var (name, text) in a.Files)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                w.Write(text);
            }
        return path;
    }

    private static string Index(string folder, params Archive[] archives)
    {
        var skills = archives.Select(a =>
        {
            string zip = Zip(folder, a);
            var bytes = File.ReadAllBytes(zip);
            return new Dictionary<string, object>
            {
                ["id"] = a.Id, ["kind"] = a.Kind, ["version"] = a.Version, ["title"] = a.Title, ["summary"] = "…",
                ["tags"] = new[] { "test" }, ["targets"] = new Dictionary<string, object>(), ["license"] = "CC-BY-4.0",
                ["author"] = "Nota contributors", ["url"] = zip, ["size"] = bytes.Length,
                ["sha256"] = a.Sha ?? Convert.ToHexStringLower(SHA256.HashData(bytes)),
            };
        });
        string path = Path.Combine(folder, "index.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new { schema = 1, generated = "2026-12-22T00:00:00Z", skills }));
        return path;
    }

    private static T Expect<T>(Func<T> f, out Exception? error) where T : class
    {
        error = null;
        try { return f(); } catch (Exception ex) { error = ex; return null!; }
    }

    // ---- the store ------------------------------------------------------------------------

    private static IEnumerable<(bool, string)> Store(string dir)
    {
        string reg = Directory.CreateDirectory(Path.Combine(dir, "registry")).FullName;
        string root = Path.Combine(dir, "skills");
        string index = Index(reg, Genre("1.0.0"), Phaser(), Synth());
        var store = new SkillStore(root, index);
        using var library = new SkillLibrary(root);

        var listing = store.FetchAsync().GetAwaiter().GetResult();
        yield return (listing.Skills.Count == 3 && !listing.Stale && listing.Skills.Any(s => s.Id == "demo-genre" && s.Version == "1.0.0"),
            $"skill store: the local index lists {listing.Skills.Count} skills");

        store.InstallAsync(listing.Skills.First(s => s.Id == "demo-genre")).GetAwaiter().GetResult();
        library.Invalidate();
        yield return (store.Installed.Any(i => i.Id == "demo-genre" && i.Version == "1.0.0")
            && File.Exists(Path.Combine(root, "demo-genre", "SKILL.md")) && library.Find("demo-genre")?.Origin == SkillOrigin.Installed,
            "skill store: install puts the skill where the library reads it");

        // A checksum that does not match: nothing changes.
        string bad = Index(reg, Genre("1.0.0") with { Id = "demo-genre", Version = "9.9.9", Sha = new string('0', 64) });
        var badStore = new SkillStore(root, bad);
        var badSkill = badStore.FetchAsync().GetAwaiter().GetResult().Skills.Single();
        Expect(() => { badStore.InstallAsync(badSkill).GetAwaiter().GetResult(); return ""; }, out var mismatch);
        yield return (mismatch is StoreException && store.Installed.Single(i => i.Id == "demo-genre").Version == "1.0.0"
            && File.ReadAllText(Path.Combine(root, "demo-genre", "SKILL.md")).Contains("1.0.0"),
            "skill store: a checksum mismatch is refused and the installed version stays");

        // An archive with a file type skills can't have, with a valid checksum: refused before writing.
        var exe = Genre("1.0.1") with { Files = new(Genre("1.0.1").Files) { ["run.exe"] = "MZ" } };
        var exeStore = new SkillStore(root, Index(reg, exe));
        Expect(() => { exeStore.InstallAsync(exeStore.FetchAsync().GetAwaiter().GetResult().Skills.Single()).GetAwaiter().GetResult(); return ""; }, out var refused);
        yield return (refused is SkillStoreException && !Directory.EnumerateFiles(root, "run.exe", SearchOption.AllDirectories).Any(),
            "skill store: a file outside the allow-list is refused before anything is written");

        var escape = Genre("1.0.2") with { Files = new(Genre("1.0.2").Files) { ["../escape.md"] = "x" } };
        var escapeStore = new SkillStore(root, Index(reg, escape));
        Expect(() => { escapeStore.InstallAsync(escapeStore.FetchAsync().GetAwaiter().GetResult().Skills.Single()).GetAwaiter().GetResult(); return ""; }, out var escaped);
        yield return (escaped is SkillStoreException && !File.Exists(Path.Combine(dir, "escape.md")), "skill store: a path out of the skill folder is refused");

        var other = Genre("1.0.3") with { Files = new() { ["SKILL.md"] = SkillMd("other-skill", "genre", "1.0.3", "targets:\n  genre: other-skill", "Other") } };
        var otherStore = new SkillStore(root, Index(reg, other));
        Expect(() => { otherStore.InstallAsync(otherStore.FetchAsync().GetAwaiter().GetResult().Skills.Single()).GetAwaiter().GetResult(); return ""; }, out var named);
        yield return (named is SkillStoreException, "skill store: a SKILL.md naming another skill is refused");

        // Update: a newer version in the index replaces the installed one.
        var newer = new SkillStore(root, Index(reg, Genre("1.1.0"), Phaser(), Synth()));
        newer.InstallAsync(newer.FetchAsync().GetAwaiter().GetResult().Skills.First(s => s.Id == "demo-genre")).GetAwaiter().GetResult();
        library.Invalidate();
        yield return (newer.Installed.Single(i => i.Id == "demo-genre").Version == "1.1.0" && library.Find("demo-genre")?.Version == "1.1.0",
            "skill store: update installs the newer version");

        // A downloaded device skill takes the built-in one's place; removing it restores the built-in one.
        newer.InstallAsync(newer.FetchAsync().GetAwaiter().GetResult().Skills.First(s => s.Id == "nota-phaser")).GetAwaiter().GetResult();
        library.Invalidate();
        bool replaced = library.Find("nota-phaser") is { Origin: SkillOrigin.Installed, Version: "2.0.0" };
        newer.Remove("nota-phaser");
        library.Invalidate();
        yield return (replaced && library.Find("nota-phaser")?.Origin == SkillOrigin.Builtin && !Directory.Exists(Path.Combine(root, "nota-phaser"))
            && newer.Installed.All(i => i.Id != "nota-phaser"),
            "skill store: a downloaded device skill replaces the built-in one, and removing it restores that");

        // A plug-in skill's adapter.json names the plug-in's controls (T036).
        newer.InstallAsync(newer.FetchAsync().GetAwaiter().GetResult().Skills.First(s => s.Id == "test-synth")).GetAwaiter().GetResult();
        library.Invalidate();
        var profile = AdapterProfiles.Match("VST3-Test Synth-abcdef01-0badc0de", library);
        yield return (profile is { Source: "skill:test-synth@1.0.0" } && profile.Controls.Single().Name == "Cutoff"
            && AdapterProfiles.Match("VST3-Serum 2-abcdef01-c441d38e", library)?.Source.StartsWith("embedded:") == true,
            "adapter profiles: an installed plug-in skill's adapter.json applies; the embedded ones are the fallback");
    }

    // Failed updates, simultaneous requests, a crash mid-swap and bad adapters.
    private static IEnumerable<(bool, string)> Safety(string dir)
    {
        string reg = Directory.CreateDirectory(Path.Combine(dir, "safety-registry")).FullName;
        string root = Path.Combine(dir, "safety-skills");
        string md = Path.Combine(root, "demo-genre", "SKILL.md"), record = Path.Combine(root, "installed.json");
        var store = new SkillStore(root, Index(reg, Genre("1.0.0"), Synth()));
        var v1 = store.FetchAsync().GetAwaiter().GetResult().Skills.First(s => s.Id == "demo-genre");
        store.InstallAsync(v1).GetAwaiter().GetResult();
        bool NoLeftovers() => !Directory.EnumerateDirectories(root, ".*").Any();

        // The record can't be written (a folder has its name): the new files must not stay without it.
        var newer = new SkillStore(root, Index(reg, Genre("1.1.0"), Synth()));
        var v2 = newer.FetchAsync(refresh: true).GetAwaiter().GetResult().Skills.First(s => s.Id == "demo-genre");
        string saved = File.ReadAllText(record);
        File.Delete(record);
        Directory.CreateDirectory(record);
        Expect(() => { newer.InstallAsync(v2).GetAwaiter().GetResult(); return ""; }, out var failed);
        Directory.Delete(record, recursive: true);
        File.WriteAllText(record, saved);
        yield return (failed is SkillStoreException && File.ReadAllText(md).Contains("version: 1.0.0")
            && newer.Installed.Single(i => i.Id == "demo-genre") is { Version: "1.0.0", Kind: "genre", Title.Length: > 0, Size: > 0 } && NoLeftovers(),
            $"skill store: an update that fails puts the working version back ({failed?.GetType().Name})");

        // The same skill from two sides at once, with removals in between: files and record agree.
        var errors = new List<Exception>();
        Task.WhenAll(Enumerable.Range(0, 24).Select(i => Task.Run(async () =>
        {
            try { if (i % 4 == 3) newer.Remove("demo-genre"); else await newer.InstallAsync(v2); }
            catch (Exception e) { lock (errors) errors.Add(e); }
        }))).GetAwaiter().GetResult();
        yield return (errors.Count == 0 && newer.Installed.Any(i => i.Id == "demo-genre") == File.Exists(md) && NoLeftovers(),
            $"skill store: simultaneous installs and removals keep files and record together ({errors.FirstOrDefault()?.Message ?? "no errors"})");

        // Quit between the two moves of a swap: the next start brings the old version back.
        newer.InstallAsync(v2).GetAwaiter().GetResult();
        Directory.Move(Path.Combine(root, "demo-genre"), Path.Combine(root, ".backup-demo-genre.1"));
        Directory.CreateDirectory(Path.Combine(root, ".staging-demo-genre.1"));
        var restarted = new SkillStore(root, Index(reg, Genre("1.1.0"), Synth()));
        yield return (File.Exists(md) && restarted.Installed.Any(i => i.Id == "demo-genre") && NoLeftovers(),
            "skill store: a swap cut short by a crash is undone at the next start");

        // A broken adapter leaves other plug-ins alone; a corrected one applies without a new version.
        restarted.InstallAsync(restarted.FetchAsync().GetAwaiter().GetResult().Skills.First(s => s.Id == "test-synth")).GetAwaiter().GetResult();
        string adapter = Path.Combine(root, "test-synth", "adapter.json");
        const string synthId = "VST3-Test Synth-abcdef01-0badc0de";
        using var library = new SkillLibrary(root);
        File.WriteAllText(adapter, """{ "identity": { "format": "VST3", "name": "Test Synth", "uidSuffix": "0badc0de" }, "controls": [null] }""");
        library.Invalidate();
        var other = Expect(() => AdapterProfiles.Match("VST3-Serum 2-abcdef01-c441d38e", library)!, out var threw);
        bool ignored = threw is null && other is not null && AdapterProfiles.Match(synthId, library) is null;
        File.WriteAllText(adapter, AdapterJson.Replace("Cutoff", "Resonance"));
        library.Invalidate();
        yield return (ignored && AdapterProfiles.Match(synthId, library)?.Controls.Single().Name == "Resonance",
            "adapter profiles: an invalid adapter.json is skipped, and a corrected one is read again");
    }

    private static IEnumerable<(bool, string)> Offline(string dir)
    {
        // Unreachable registry with a cached index from two days ago: the cache answers, marked stale.
        string root = Directory.CreateDirectory(Path.Combine(dir, "offline")).FullName;
        string reg = Directory.CreateDirectory(Path.Combine(dir, "offline-registry")).FullName;
        string cached = Index(reg, Genre("1.0.0"));
        foreach (var source in new[] { "http://127.0.0.1:9/index.json", "http://registry.invalid/index.json" })
        {
            File.Copy(cached, RegistryClient.CachePath(root, source));
            File.SetLastWriteTimeUtc(RegistryClient.CachePath(root, source), DateTime.UtcNow.AddDays(-2));
        }
        var store = new SkillStore(root, "http://127.0.0.1:9/index.json");
        var listing = Expect(() => store.FetchAsync().GetAwaiter().GetResult(), out var error);
        yield return (error is null && listing is { Stale: true } && listing.Skills.Count == 1,
            $"skill store: offline, the cached index answers and says it is stale{(error is null ? "" : " — " + error.Message)}");

        var none = new SkillStore(Directory.CreateDirectory(Path.Combine(dir, "offline-empty")).FullName, "http://127.0.0.1:9/index.json");
        Expect(() => none.FetchAsync().GetAwaiter().GetResult(), out var noCache);
        yield return (noCache is StoreException, "skill store: offline with no cache, the answer says the registry can't be reached");

        // A registry that never answers: a search Nota can answer itself does not wait for it, and
        // the next one does not ask again.
        var stalled = new Stalled();
        var slow = new SkillStore(root, "http://registry.invalid/index.json", stalled);
        var services = new ServiceCollection().AddSingleton<ISkillStore>(slow).AddSingleton(SkillLibrary.BuiltIn).BuildServiceProvider();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var found = new SkillTools(services).SearchSkills("UK Garage").GetAwaiter().GetResult();
        var both = new SkillTools(services).SearchSkills("Demo Genre", genre: "uk-garage").GetAwaiter().GetResult();
        yield return (clock.ElapsedMilliseconds < 5000 && found[0].Id == "uk-garage" && both.Any(s => s is { Id: "demo-genre", Origin: "registry" }),
            $"search_skills: with a stalled network, Nota's own skills and the saved registry list answer at once ({clock.ElapsedMilliseconds} ms)");
        SpinWait.SpinUntil(() => stalled.Asked > 0, 5000);
        yield return (stalled.Asked == 1, $"skill store: an old list is renewed in the background, once ({stalled.Asked} requests)");

        // Without a saved list, the first search waits a moment for the registry, then answers without it.
        var fresh = new SkillStore(Directory.CreateDirectory(Path.Combine(dir, "stalled-empty")).FullName, "http://registry.invalid/index.json", new Stalled());
        clock.Restart();
        yield return (fresh.SavedAsync().GetAwaiter().GetResult() is null && clock.ElapsedMilliseconds < 8000,
            $"skill store: with no saved list a stalled network costs a moment ({clock.ElapsedMilliseconds} ms)");
    }

    // A background renewal and other fetches at the same moment share one cached list.
    private static IEnumerable<(bool, string)> Overlap(string dir)
    {
        string index = File.ReadAllText(Index(Directory.CreateDirectory(Path.Combine(dir, "overlap-registry")).FullName, Genre("1.0.0")));
        string root = Directory.CreateDirectory(Path.Combine(dir, "overlap")).FullName;
        var store = new SkillStore(root, "http://registry.invalid/index.json", new Answers(index));
        var failed = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 400, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            try
            {
                var l = (i % 4 == 0 ? store.SavedAsync() : store.FetchAsync(refresh: i % 4 != 1)!).GetAwaiter().GetResult();
                if (l?.Skills.Count != 1) failed.Add("no list");
            }
            catch (Exception e) { failed.Add(e.GetType().Name + ": " + e.Message); }
        });
        yield return (failed.IsEmpty, $"skill store: overlapping refreshes and reads all get the list ({failed.Count} failed{(failed.TryPeek(out var f) ? ", " + f : "")})");

        // Another program has the cached copy open, so Windows refuses to replace it. The registry has
        // a newer version than that copy, so an old list can't pass for the downloaded one.
        string newer = File.ReadAllText(Index(Directory.CreateDirectory(Path.Combine(dir, "overlap-newer")).FullName, Genre("2.0.0")));
        var updated = new SkillStore(root, "http://registry.invalid/index.json", new Answers(newer));
        Exception? held;
        SkillRegistryListing? listing;
        using (new FileStream(Directory.GetFiles(root, "registry-index-*.json").Single(), FileMode.Open, FileAccess.Read, FileShare.Read))
            listing = Expect(() => updated.FetchAsync(refresh: true).GetAwaiter().GetResult(), out held);
        yield return (held is null && listing is { Stale: false, Skills: [{ Version: "2.0.0" }] },
            $"skill store: a refresh lists what it downloaded while another program holds the cache ({held?.Message ?? "no error"})");
    }

    private sealed class Answers(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(json) });
    }

    private sealed class Stalled : HttpMessageHandler
    {
        public int Asked;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Asked);
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException();
        }
    }

    // ---- the tools with a scripted approval ---------------------------------------------

    private sealed class ScriptedApproval(Func<IReadOnlyList<InstallItem>, CancellationToken, Task<IReadOnlyList<InstallItem>>> answer) : IInstallApproval
    {
        public int Asked;
        public int MaxOpen, Open;
        public List<IReadOnlyList<InstallItem>> Requests { get; } = [];

        public async Task<IReadOnlyList<InstallItem>> AskAsync(IReadOnlyList<InstallItem> items, CancellationToken ct)
        {
            Interlocked.Increment(ref Asked);
            MaxOpen = Math.Max(MaxOpen, Interlocked.Increment(ref Open));
            lock (Requests) Requests.Add(items);
            try { return await answer(items, ct); }
            finally { Interlocked.Decrement(ref Open); }
        }
    }

    private static SkillStoreTools Tools(ISkillStore store, IInstallApproval approval, SkillLibrary library)
    {
        var services = new ServiceCollection();
        services.AddSingleton(store);
        services.AddSingleton(approval);
        services.AddSingleton(library);
        return ActivatorUtilities.CreateInstance<SkillStoreTools>(services.BuildServiceProvider());
    }

    private static IEnumerable<(bool, string)> Approvals(string dir)
    {
        string reg = Directory.CreateDirectory(Path.Combine(dir, "tools-registry")).FullName;
        string root = Path.Combine(dir, "tools-skills");
        var store = new SkillStore(root, Index(reg, Genre("1.0.0"), Phaser(), Synth()));
        using var library = new SkillLibrary(root);

        var deny = new ScriptedApproval((_, _) => Task.FromResult<IReadOnlyList<InstallItem>>([]));
        var denied = Tools(store, deny, library).InstallSkills(["demo-genre", "test-synth"]).GetAwaiter().GetResult();
        yield return (deny.Asked == 1 && denied.All(o => o.Outcome == "denied") && store.Installed.Count == 0,
            "install_downloads (skills): denied, one prompt for the whole list, nothing downloaded");

        var partial = new ScriptedApproval((items, _) => Task.FromResult<IReadOnlyList<InstallItem>>([.. items.Where(i => i.Id == "demo-genre")]));
        var some = Tools(store, partial, library).InstallSkills(["demo-genre", "test-synth", "no-such-skill"]).GetAwaiter().GetResult();
        yield return (partial.Asked == 1 && partial.Requests[0].Count == 2
            && some.Single(o => o.Id == "demo-genre").Outcome == "installed" && some.Single(o => o.Id == "test-synth").Outcome == "denied"
            && some.Single(o => o.Id == "no-such-skill") is { Outcome: "failed", Reason: not null }
            && partial.Requests[0].All(i => i is { Source: "Nota skill registry", Action: "install", License: "CC-BY-4.0" } && i.Size > 0),
            "install_downloads (skills): partial approval installs only the ticked items; an unknown id fails without a prompt");

        var cts = new CancellationTokenSource();
        var cancel = new ScriptedApproval((_, _) => { cts.Cancel(); return Task.FromResult<IReadOnlyList<InstallItem>>([]); });
        var cancelled = Tools(store, cancel, library).InstallSkills(["test-synth"], ct: cts.Token).GetAwaiter().GetResult();
        yield return (cancelled.Single().Outcome == "cancelled" && store.Installed.All(i => i.Id != "test-synth"),
            "install_downloads (skills): a request withdrawn while the prompt is open answers cancelled");

        var approveAll = new ScriptedApproval((items, _) => Task.FromResult(items));
        var again = Tools(store, approveAll, library).InstallSkills(["demo-genre"]).GetAwaiter().GetResult();
        yield return (approveAll.Asked == 0 && again.Single() is { Outcome: "installed", Reason: not null },
            "install_downloads (skills): an id already installed at the registry version is not asked again");

        var listing = Tools(store, approveAll, library).ListRegistrySkills().GetAwaiter().GetResult();
        yield return (listing.Skills.Single(s => s.Id == "demo-genre").Installed == "1.0.0" && listing.Skills.Single(s => s.Id == "test-synth").Installed is null,
            "list_downloads (skills): installed versions are reported");

        var removed = Tools(store, approveAll, library).RemoveSkills(["demo-genre", "nota-arp"]).GetAwaiter().GetResult();
        yield return (removed.Single(o => o.Id == "demo-genre").Outcome == "removed" && removed.Single(o => o.Id == "nota-arp").Outcome == "failed"
            && approveAll.Requests.Single().All(i => i.Action == "remove"),
            "remove_downloads (skills): removes a downloaded skill; a built-in one can't be removed");

        // SC-006: two requests at once — the second waits for the first prompt to be answered.
        var gate = new TaskCompletionSource();
        var slow = new ScriptedApproval(async (items, _) => { await gate.Task; return items; });
        var queued = new QueuedInstallApproval(slow);
        var first = Tools(store, queued, library).InstallSkills(["test-synth"]);
        var second = Tools(store, queued, library).InstallSkills(["nota-phaser"]);
        SpinWait.SpinUntil(() => slow.Asked > 0, 5000);   // a busy machine takes its time to open the first
        Thread.Sleep(100);
        int askedWhileOpen = slow.Asked;
        gate.SetResult();
        var both = Task.WhenAll(first, second).GetAwaiter().GetResult();
        yield return (askedWhileOpen == 1 && slow.MaxOpen == 1 && both.All(r => r.Single().Outcome == "installed"),
            $"install approval: a second request waits for the open prompt ({askedWhileOpen} open, max {slow.MaxOpen})");

        var noWindow = Tools(store, DenyingInstallApproval.Instance, library).RemoveSkills(["test-synth"]).GetAwaiter().GetResult();
        yield return (noWindow.Single().Outcome == "denied" && store.Installed.Any(i => i.Id == "test-synth"),
            "install approval: with no window to ask, every request is denied");
    }
}
