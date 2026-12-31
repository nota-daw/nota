// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Skills first (#1377): a request that names a genre, a device or a mixing job reaches the model with
// that skill already in front of it; what Nota doesn't have is found in the registry; and what the
// tools answer fits a small model's context. Replays the chat that found none of this: "UK Garage"
// was number 99 of a list cut at 39.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using Nota.Application.Tools;
using Nota.Application;
using Nota.Application.Assistant;
using Nota.Application.Assistant.Model;
using Nota.Mcp.Assistant;
using Nota.Mcp.Skills;
using Nota.Mcp.Tools;
using static Nota.SmokeTest.AssistantChatTests;

namespace Nota.SmokeTest;

internal static class AssistantSkillTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in Names()) yield return r;
        foreach (var r in Listings()) yield return r;
        foreach (var r in Text()) yield return r;
        foreach (var r in Chat()) yield return r;
    }

    private static string Found(string request) => string.Join(",", SkillLibrary.BuiltIn.NamedIn(request).Select(s => s.Id));

    private static IEnumerable<(bool, string)> Names()
    {
        foreach (var (request, ids) in new[]
        {
            ("Write a UK Garage loop", "uk-garage"), ("Напиши луп в стиле UK Garage", "uk-garage"), ("умеешь в гэридж?", "uk-garage"),
            ("make a deep house bassline", "deep-house"), ("сделай бит в стиле хауса", "house"), ("дип хаус, 122 bpm", "deep-house"),
            ("напиши дабстеп", "dubstep"), ("бит в духе Drum & Bass", "drum-and-bass"), ("d&b drums please", "drum-and-bass"),
            ("some R&B chords", "r-and-b"), ("альтернативный R&B", "alt-r-and-b"), ("lo-fi hip-hop beat", "lo-fi-hip-hop"), ("лоу-фай бит", "lo-fi-hip-hop"),
            ("garage rock riff", "garage-rock"), ("джазовый рояль", "jazz"), ("арию для оперы", "opera"), ("сведи трек", "mixing-order"),
            ("Mix this track", "mixing-order"), ("сделай мастеринг для стриминга", "mastering-for-streaming"),
            ("put a phaser on the pads", "nota-phaser"), ("сведи этот техно-трек", "techno,mixing-order"),
            // Words that only look like a name.
            ("сохрани проект на диск", ""), ("транспонируй ноты", ""), ("скажи темп", ""), ("попробуй ещё раз", ""), ("подключи микшер", ""),
            ("set the dry/wet mix to 40%", ""), ("master volume down", ""), ("separate the stems", ""), ("add an audio track", ""), ("опереди бас", ""),
        })
        {
            string found = Found(request);
            yield return (found == ids, $"skills first: \"{request}\" names {(ids.Length > 0 ? ids : "no skill")}{(found == ids ? "" : $" (found {found})")}");
        }
        var genres = SkillLibrary.BuiltInSkills.Where(s => s.Kind == "genre").ToList();
        var lost = genres.Where(s => Found("Write a loop: " + s.Title.Split('/')[0].Trim()).Split(',')[0] != s.Id).Select(s => s.Id).ToList();
        yield return (genres.Count >= 100 && lost.Count == 0, $"skills first: each of {genres.Count} built-in genres is found by its title ({string.Join(", ", lost)})");
        var russian = genres.Where(s => SkillMatcher.Aliases(s.Id).FirstOrDefault(TextNormHasCyrillic) is not { } a || Found("напиши " + a) != s.Id).Select(s => s.Id).ToList();
        yield return (russian.Count == 0, $"skills first: each genre has a Russian name that finds it ({string.Join(", ", russian)})");
        yield return (SkillMatcher.CompareVersions("1.10.0", "1.9.0") > 0 && SkillMatcher.CompareVersions("1.0.0-rc.1", "1.0.0") < 0
            && SkillMatcher.CompareVersions("1.0.0+b", "1.0.0") == 0, "skills first: versions compare by number");
        string[] order = ["1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta", "1.0.0-beta", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0-rc.1", "1.0.0-rc.2", "1.0.0"];
        yield return (Enumerable.Range(1, order.Length - 1).All(i => SkillMatcher.CompareVersions(order[i - 1], order[i]) < 0 && SkillMatcher.CompareVersions(order[i], order[i - 1]) > 0),
            "skills first: pre-releases of one version compare in semantic-version order");
    }

    private static bool TextNormHasCyrillic(string s) => Nota.Application.Palette.TextNorm.HasCyrillic(s);

    // The registry as it is — every skill Nota brings — and one it doesn't have yet.
    private static IServiceProvider Services(bool offline = false)
    {
        var skills = SkillLibrary.BuiltInSkills.Select(s => new RegistrySkill(s.Id, s.Kind, s.Version, s.Title, s.Summary, s.Tags,
            JsonSerializer.SerializeToElement(s.Targets, McpJsonUtilities.DefaultOptions), [], [], s.License, s.Author, "", 3000, new string('a', 64)));
        var extra = new RegistrySkill("future-garage", "genre", "1.0.0", "Future Garage", "Shuffled drums, wide pads and pitched vocals.", ["garage"],
            JsonDocument.Parse("""{"genre":"future-garage"}""").RootElement, [], [], "CC-BY-4.0", "Test", "", 3000, new string('b', 64));
        var s = new ServiceCollection();
        s.AddSingleton<ISkillStore>(new Registry([.. skills, extra], offline));
        s.AddSingleton(SkillLibrary.BuiltIn);
        return s.BuildServiceProvider();
    }

    private sealed class Registry(IReadOnlyList<RegistrySkill> skills, bool offline) : ISkillStore
    {
        public string SkillsDir => "skills";
        public IReadOnlyList<InstalledSkill> Installed => [];
        public Task<SkillRegistryListing> FetchAsync(bool refresh = false, CancellationToken ct = default) => offline
            ? Task.FromException<SkillRegistryListing>(new SkillStoreException("offline"))
            : Task.FromResult(new SkillRegistryListing(skills, false, DateTimeOffset.UnixEpoch));
        public Task InstallAsync(RegistrySkill skill, IProgress<StoreProgress>? progress = null, CancellationToken ct = default) => throw new NotSupportedException();
        public void Remove(string id) { }
        public event Action? Changed { add { } remove { } }
    }

    private static int Size(object o) => JsonSerializer.Serialize(o, McpJsonUtilities.DefaultOptions).Length;

    private static IEnumerable<(bool, string)> Listings()
    {
        var services = Services();
        var downloads = new DownloadTools(services);
        DownloadTools.DownloadListing List(string? filter) => downloads.ListDownloads("skills", filter).GetAwaiter().GetResult();
        static SkillStoreTools.RegistrySkillInfo First(DownloadTools.DownloadListing l) => (SkillStoreTools.RegistrySkillInfo)l.Items[0];

        foreach (var query in new[] { "UK Garage", "uk-garage", "гэридж" })
        {
            var l = List(query);
            yield return (First(l).Id == "uk-garage" && Size(l) <= ModelResponder.ToolResultChars, $"list_downloads: \"{query}\" gives UK Garage first, {l.Total} found, {Size(l)} characters");
        }
        foreach (var filter in new[] { null, "genre" })
        {
            var l = List(filter);
            var ids = l.Items.Cast<SkillStoreTools.RegistrySkillInfo>().Select(i => i.Id).Concat(l.More ?? []).ToList();
            yield return (Size(l) <= ModelResponder.ToolResultChars && ids.Contains("uk-garage") && ids.Count == l.Total && l.Hint is not null,
                $"list_downloads: {filter ?? "everything"} fits a small context and still names all {l.Total} ({Size(l)} characters)");
        }
        var many = DownloadTools.DownloadListing.Of([.. Enumerable.Range(0, 2000).Select(i => "some-longer-skill-id-" + i)], s => s);
        yield return (Size(many) <= ModelResponder.ToolResultChars && many.Total == 2000 && many.Hint!.Contains("not listed"),
            $"list_downloads: 2,000 items still fit, and the rest are counted ({Size(many)} characters)");
        yield return (First(List("UK Garage")).Installed is not null && !First(List("UK Garage")).Update && First(List("Future Garage")).Installed is null,
            "list_downloads: a skill built into Nota shows its version; one it doesn't have shows none");
        var install = (SkillStoreTools.ItemOutcome[])downloads.InstallDownloads("skills", ["uk-garage"]).GetAwaiter().GetResult();
        yield return (install.Single() is { Outcome: "installed", Reason: not null }, "install_downloads: a skill built into Nota needs no download");

        var search = new SkillTools(services);
        IReadOnlyList<Nota.Mcp.Skills.SkillEntry> Search(string? q, string? genre = null, SkillTools? t = null) => (t ?? search).SearchSkills(q, genre: genre).GetAwaiter().GetResult();
        yield return (Search("UK Garage")[0].Id == "uk-garage" && Search("гэридж")[0].Id == "uk-garage" && Size(Search("UK Garage")) <= ModelResponder.ToolResultChars,
            $"search_skills: UK Garage is found by its English and Russian name ({Size(Search("UK Garage"))} characters)");
        yield return (Search("Future Garage")[0] is { Id: "future-garage", Origin: "registry" } && Search(null, "future-garage").Single().Origin == "registry",
            "search_skills: a genre Nota doesn't have comes from the registry, marked so");
        yield return (search.SearchSkills("Future Garage", genre: "uk-garage", limit: 1).GetAwaiter().GetResult().Single().Id == "uk-garage"
            && Search("Future Garage", "uk-garage")[1].Id == "future-garage",
            "search_skills: the exact target comes first, before a registry skill the query names");
        yield return (Search("UK Garage", t: new SkillTools(Services(offline: true)))[0].Id == "uk-garage" && Search("zzqx", t: new SkillTools(Services(offline: true))).Count == 0,
            "search_skills: without the registry it answers from the skills Nota has");
    }

    private static IEnumerable<(bool, string)> Text()
    {
        SkillNote Note(string id) { var s = SkillLibrary.BuiltIn.Find(id)!; return new(s.Id, s.Title, s.Version, s.Body.Trim()); }
        string whole = GroundedPrompt.Skills([Note("uk-garage")], 6000);
        yield return (whole.Contains("## Common mistakes") && !whole.Contains("Read it with get_skill"), "skills first: a usual skill is given whole");
        string cut = GroundedPrompt.Skills([Note("deep-house")], 6000);
        yield return (cut.Length <= 6000 && cut.Contains("Read it with get_skill for: ") && cut.Contains("## "), $"skills first: a long one is cut between sections and names the rest ({cut.Length} characters)");
        string none = GroundedPrompt.Skills([Note("uk-garage")], 0);
        yield return (none.Contains("uk-garage") && none.Contains("Read it with get_skill") && !none.Contains("## Drums"), "skills first: with no room the skill is only named");
        var headings = new SkillNote("many", new string('t', 5000), "1.0.0", "Intro." + string.Concat(Enumerable.Range(0, 4000).Select(i => $"\n## A rather long heading number {i}\nx")));
        var sizes = new[] { 600, 1000, 3000, 6000 }.Select(max => (max, GroundedPrompt.Skills([headings, Note("deep-house")], max).Length)).ToList();
        int least = GroundedPrompt.Skills([headings, Note("deep-house")], 0).Length;
        yield return (sizes.All(x => x.Length <= x.max) && least < 600, $"skills first: titles, headings and hints count in the room given ({string.Join(", ", sizes.Select(x => x.Length))}; least {least})");
        yield return (SkillLibrary.BuiltInSkills.All(s => !s.Body.Contains('\r') && !s.ReadFile("SKILL.md")!.Contains('\r')), "skills first: skill text is the same whatever line ends the checkout has");
        yield return (GroundedPrompt.Skills([], 6000) == "", "skills first: no skill, no section");
    }

    private static IEnumerable<(bool, string)> Chat()
    {
        using var e = new Nota.Engine.Engine();
        var services = new ServiceCollection();
        AssistantToolTests.AddCapabilities(services, e);
        services.AddSingleton<IEngineDispatch>(new SyncDispatch());
        services.AddSingleton<IArrangementRefresh>(new NoRefresh());
        services.AddSingleton(Services().GetRequiredService<ISkillStore>());
        services.AddSingleton(SkillLibrary.BuiltIn);
        using var sp = services.BuildServiceProvider();
        var executor = new ToolExecutor(new ToolSelector(ToolCatalog.Build(sp)), e.Tracks, e.History, new SyncDispatch(), new NoRefresh(), () => false);

        (ScriptedModel, TestSink) Turn(string request, Action<ScriptedModel> script, ChatMessage[]? history = null, int? context = 131072, ToolSupport support = ToolSupport.Yes)
        {
            var model = new ScriptedModel { Tools = support, Context = context };
            var conn = new ModelConnection(new MemorySettings(), (_, _, _) => model, new NoKeys());
            conn.SetSource(ModelSourceKind.Ollama);
            conn.SetAddress("http://127.0.0.1:1/");
            conn.SelectModel("m");
            script(model);
            var sink = new TestSink();
            new ModelResponder(conn, Manual(), null, executor).RunTurnAsync(history ?? [], request, ChatMode.Act, sink, CancellationToken.None).GetAwaiter().GetResult();
            return (model, sink);
        }
        static string System(ScriptedModel m) => m.Requests[0].Messages[0].Content;

        var (m1, s1) = Turn("Напиши луп в стиле UK Garage", m => m.Say("Готово."));
        yield return (System(m1).Contains("<skill id=\"uk-garage\"") && System(m1).Contains("## Bass and harmony") && System(m1).Contains("Work from the skills below"),
            "skills first: the genre's skill is in the first request to the model");
        yield return (s1.Steps.FirstOrDefault() is { Tool: "get_skill", Subject: "UK Garage", Error: null } && s1.Added[0].Step is not null,
            "skills first: the chat shows which skill is used, before the answer");

        var history = new[] { ChatMessage.FromUser("Напиши луп в стиле UK Garage"), s1.Added[0], s1.Added.Last() };
        var (m2, s2) = Turn("делай", m => m.Say("Готово."), history);
        yield return (System(m2).Contains("<skill id=\"uk-garage\"") && !s2.Steps.Any(), "skills first: a follow-up keeps the skill and doesn't show it again");
        var (m3, _) = Turn("теперь в техно", m => m.Say("Готово."), history);
        yield return (System(m3).Contains("<skill id=\"techno\"") && !System(m3).Contains("<skill id=\"uk-garage\""), "skills first: another genre takes its place");

        var (m4, s4) = Turn("add an audio track", m => m.Say("Done."));
        yield return (!System(m4).Contains("<skill ") && System(m4).Contains("call search_skills") && !s4.Steps.Any()
            && m4.Requests[0].Tools.Any(t => t.Name == "search_skills") && m4.Requests[0].Tools.Any(t => t.Name == "get_skill"),
            "skills first: with none named, the model is told to search and has the tools");

        var (m5, s5) = Turn("Write a deep house groove", m => { m.Call(("get_skill", """{"id":"deep-house"}""")); m.Say("Done."); });
        string result = m5.Requests[1].Messages.Last(x => x.Role == WireRole.Tool).Content;
        yield return (s5.Steps.All(s => s.Error is null) && !result.Contains("(cut)"), $"skills first: the longest skill reads whole with a large context ({result.Length} characters)");

        var (m6, _) = Turn("Write a deep house groove", m => m.Say("Done."), context: 8192);
        int tokens = ContextBudget.Tokens(System(m6)) + m6.Requests[0].Tools.Sum(t => 8 + ContextBudget.Tokens(t.Name) + ContextBudget.Tokens(t.Description) + ContextBudget.Tokens(t.ParametersJson));
        yield return (tokens + ContextBudget.ReplyReserve <= 8192 && System(m6).Contains("deep-house"), $"skills first: an 8K context still holds the instructions, tools and skill ({tokens} tokens)");

        var (m7, _) = Turn("How do I start a deep house groove?", m => m.Say("Like this."), support: ToolSupport.No);
        yield return (System(m7).Contains("<skill id=\"deep-house\"") && m7.Requests[0].Tools.Count == 0, "skills first: a model without tools gets the skill too");

        // What it finds in the registry can be installed in the same request.
        var (m8, _) = Turn("find something new", m => { m.Call(("search_skills", """{"query":"Future Garage"}""")); m.Say("Found."); });
        yield return (!m8.Requests[0].Tools.Any(t => t.Name == "install_downloads") && m8.Requests[1].Tools.Any(t => t.Name == "install_downloads"),
            "skills first: finding a skill to download offers the install tool");

        // Words before a tool call are not the answer: no Show me links under them.
        var (_, s9) = Turn("How do I record a take?", m => { m.Say2("Let me check.", "get_overview"); m.Say("Press Record."); });
        var words = s9.Added.First(a => a.Role == ChatRole.Assistant);
        yield return (words.Markdown.Trim() == "Let me check." && words.Walkthroughs.Count == 0, $"Show me: none under words written before a tool call (\"{words.Markdown.Trim()}\")");
        var (_, s10) = Turn("How do I record a take?", m => m.Say("Press Record."));
        yield return (s10.Added.Last().Walkthroughs.Count > 0, "Show me: still offered under the answer itself");
    }
}
