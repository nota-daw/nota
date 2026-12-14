// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Automatic section names (specs/058-section-automatic-names): an empty name is automatic and
// reads "Section N" for its position, custom names counted; typed names are trimmed and a blank
// one is automatic; a reset is one step whose undo brings the custom name back; the mode
// survives save / load; MCP lists the shown name and the mode and round-trips them.
// Runs with `dotnet run --project tests/Nota.SmokeTest -- --paramundo` and the full run.

using Nota.Application;
using Nota.Infrastructure;
using McpSection = Nota.Mcp.Tools.ProjectTools.Section;

namespace Nota.SmokeTest;

internal static class SectionNamingTests
{
    public static IEnumerable<(bool ok, string label)> Run()
    {
        foreach (var r in Rules()) yield return r;
        foreach (var r in ResetUndo()) yield return r;
        foreach (var r in Files()) yield return r;
        foreach (var r in Mcp()) yield return r;
    }

    private static IEnumerable<(bool, string)> Rules()
    {
        var list = new[] { new Nota.Engine.ArrangementSection(0, 8, ""), new Nota.Engine.ArrangementSection(8, 8, "Chorus"), new Nota.Engine.ArrangementSection(16, 8, "") };
        yield return (SectionNames.Displayed(list).SequenceEqual(new[] { "Section 1", "Chorus", "Section 3" }),
            "section names: automatic ones count custom-named sections too (Section 1 · Chorus · Section 3)");

        var inserted = new[] { new Nota.Engine.ArrangementSection(0, 4, "") }.Concat(list.Select(s => s with { StartBeat = s.StartBeat + 4 })).ToArray();
        yield return (SectionNames.Displayed(inserted).SequenceEqual(new[] { "Section 1", "Section 2", "Chorus", "Section 4" }),
            "section names: a section added in front renumbers the automatic ones, the custom one stays");

        yield return (SectionNames.Normalize("  Drop ") == "Drop" && SectionNames.Normalize("   ") == "" && SectionNames.Normalize(null) == ""
                      && SectionNames.IsAutomatic("  ") && !SectionNames.IsAutomatic("Section 3"),
            "section names: typed names are trimmed, a blank one is automatic, typed \"Section 3\" is custom");
    }

    private static IEnumerable<(bool, string)> ResetUndo()
    {
        using var eng = new Nota.Engine.Engine();
        eng.Transport.SetSections(new[] { new Nota.Engine.ArrangementSection(0, 8, ""), new Nota.Engine.ArrangementSection(8, 8, "Chorus") }, checkpoint: false);
        eng.History.Clear();

        eng.Transport.SetSections(new[] { new Nota.Engine.ArrangementSection(0, 8, ""), new Nota.Engine.ArrangementSection(8, 8, "") });
        bool reset = SectionNames.Displayed(eng.Transport.GetSections())[1] == "Section 2" && eng.History.CanUndo;
        eng.History.Undo();
        bool back = eng.Transport.GetSections()[1].Name == "Chorus" && !eng.History.CanUndo;
        eng.History.Redo();
        yield return (reset && back && SectionNames.IsAutomatic(eng.Transport.GetSections()[1].Name),
            "section names: a reset is one step; undo restores the custom name, redo the automatic one");

        eng.History.Clear();
        eng.Transport.SetSections(new[] { new Nota.Engine.ArrangementSection(0, 8, ""), new Nota.Engine.ArrangementSection(8, 8, "") });
        yield return (!eng.History.CanUndo, "section names: resetting an automatic section records no step");
    }

    private static IEnumerable<(bool, string)> Files()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-section-names-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var eng = new Nota.Engine.Engine();
            ProjectTemplate.ApplyDefault(eng.Tracks, eng.Mixer, eng.History);
            var want = new[] { new Nota.Engine.ArrangementSection(0, 16, ""), new Nota.Engine.ArrangementSection(16, 16, "Verse"), new Nota.Engine.ArrangementSection(32, 16, "") };
            eng.Transport.SetSections(want);
            eng.ProjectStore().Save(new TransportState(120, 1, false, false), dir);
            using var e2 = new Nota.Engine.Engine();
            e2.ProjectStore().Load(dir);
            yield return (e2.Transport.GetSections().SequenceEqual(want)
                          && SectionNames.Displayed(e2.Transport.GetSections()).SequenceEqual(new[] { "Section 1", "Verse", "Section 3" }),
                "section names: automatic and custom names survive save / load");
        }
        finally { try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch (IOException) { } }
    }

    private static IEnumerable<(bool, string)> Mcp()
    {
        using var eng = new Nota.Engine.Engine();
        var proj = new Nota.Mcp.Tools.ProjectTools(eng.Tracks, eng.Transport, eng.History, new SyncDispatch(), new NoRefresh());
        eng.History.Clear();
        var stored = proj.SetSections(new[]
        {
            new McpSection(16, 8, "Drop"),
            new McpSection(0, 8, "ignored", Automatic: true),
            new McpSection(24, 8, "  "),
        }).GetAwaiter().GetResult();
        bool listed = stored.SequenceEqual(new[]
        {
            new McpSection(0, 8, "Section 1", true),
            new McpSection(16, 8, "Drop", false),
            new McpSection(24, 8, "Section 3", true),
        });
        bool raw = eng.Transport.GetSections().Select(s => s.Name).SequenceEqual(new[] { "", "Drop", "" });

        proj.SetSections(proj.ListSections().GetAwaiter().GetResult()).GetAwaiter().GetResult();
        bool roundTrip = eng.Transport.GetSections().Select(s => s.Name).SequenceEqual(new[] { "", "Drop", "" });
        eng.History.Undo();
        yield return (listed && raw && roundTrip && eng.Transport.GetSections().Count == 0 && !eng.History.CanUndo,
            "section names: MCP lists shown names with the automatic flag and a list → set round-trip changes nothing");

        // A legacy custom name can carry surrounding spaces. Listing it and setting that list
        // back must not trim it, and must not record a step.
        eng.Transport.SetSections(new[] { new Nota.Engine.ArrangementSection(0, 8, " Chorus ") }, checkpoint: false);
        eng.History.Clear();
        proj.SetSections(proj.ListSections().GetAwaiter().GetResult()).GetAwaiter().GetResult();
        yield return (!eng.History.CanUndo && eng.Transport.GetSections().Count == 1 && eng.Transport.GetSections()[0].Name == " Chorus ",
            "section names: MCP list → set keeps a padded custom name and records no step");
    }
}
