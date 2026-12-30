// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Patch editor's state over a stand-in library: undo steps, saving, drafts, text written
// elsewhere, and where a run stopped (specs/128, package 068).

using Nota.Application.Patches;
using Nota.Application.Scripts;
using Nota.Presentation.Scripts;
using Xunit;

namespace Nota.UnitTests.Scripts;

public sealed class PatchModelTests
{
    private readonly FakeScriptLibrary _library = new() { Blocks = new Catalog() };
    private readonly ScriptItem _item;
    private int _drawn;

    public PatchModelTests()
    {
        _item = _library.Add("Patch");
        _item.Kind = ScriptKind.ToolPatch;
        _item.Source = Source("Patch");
    }

    private static string Source(string name, params string[] boxes)
    {
        var doc = new PatchDocument("tool", name);
        foreach (var b in boxes) doc.AddBlock(b, 0, 0);
        return doc.ToJson();
    }

    private PatchModel Model()
    {
        var model = new PatchModel(_library, _item, (_, _, _) => Task.FromResult(true), action => action());
        model.Changed += () => _drawn++;
        return model;
    }

    private static int Boxes(PatchModel model) => model.Document.Blocks.Count;

    [Fact]
    public void Every_change_is_saved_once_and_is_one_undo_step()
    {
        var model = Model();
        model.Edit(_ => { });
        Assert.Equal((0, 0), (_drawn, _library.Saved.Count));

        model.Edit(d => d.AddBlock("a", 0, 0));
        model.Edit(d => d.AddBlock("b", 0, 0));
        Assert.Equal((2, 2), (_drawn, _library.Saved.Count));
        Assert.Equal(model.Document.ToJson(), _item.Source);

        model.Undo();
        Assert.Equal(1, Boxes(model));
        Assert.True(model.CanUndo && model.CanRedo);
        model.Redo();
        Assert.Equal(2, Boxes(model));
        model.Undo();
        model.Edit(d => d.AddBlock("c", 0, 0));
        Assert.False(model.CanRedo);
        model.Redo();
        Assert.Equal(2, Boxes(model));
        Assert.Equal(model.Document.ToJson(), _item.Source);
    }

    [Fact]
    public void A_name_is_trimmed_and_an_empty_or_equal_one_changes_nothing()
    {
        var model = Model();
        Assert.False(model.Rename("  "));
        Assert.False(model.Rename("Patch"));
        Assert.True(model.Rename(" Louder "));
        Assert.Equal(("Louder", "Louder"), (model.Document.Name, _item.Name));
        Assert.Single(_library.Saved);
    }

    [Fact]
    public void A_draft_is_looked_at_without_edits_and_allowing_it_starts_undo_again()
    {
        var model = Model();
        model.Edit(d => d.AddBlock("a", 0, 0));
        _item.Draft = new Draft(Source("Patch", "a", "b", "c"), "assistant", "more", DateTimeOffset.Now);

        model.ToggleDraft();
        Assert.True(model.ShowingDraft);
        Assert.Equal(3, Boxes(model));
        model.Edit(d => d.AddBlock("d", 0, 0));
        model.Undo();
        Assert.False(model.Rename("Other"));
        Assert.Equal(3, Boxes(model));

        model.ToggleDraft();
        Assert.Equal(1, Boxes(model));

        _library.Clash = "taken";
        string? problem = null;
        model.Problem += p => problem = p;
        model.AllowDraft();
        Assert.Equal("taken", problem);
        Assert.True(model.CanUndo);

        _library.Clash = null;
        model.AllowDraft();
        Assert.Equal(3, Boxes(model));
        Assert.False(model.CanUndo || model.ShowingDraft);
    }

    [Fact]
    public void A_discarded_draft_brings_the_users_patch_back()
    {
        var model = Model();
        _item.Draft = new Draft(Source("Patch", "a"), "mcp", "", DateTimeOffset.Now);
        model.ToggleDraft();
        model.DiscardDraft();
        Assert.False(model.ShowingDraft);
        Assert.Equal(0, Boxes(model));
        model.ToggleDraft();
        Assert.False(model.ShowingDraft);
    }

    [Fact]
    public void Text_written_elsewhere_is_shown_and_a_deleted_item_is_told()
    {
        var model = Model();
        int blocks = 0, gone = 0;
        model.BlocksChanged += () => blocks++;
        model.Gone += () => gone++;
        _item.Source = Source("Patch", "a", "b");
        _library.Raise();
        Assert.Equal((2, 1, 1), (Boxes(model), blocks, _drawn));

        _library.RaiseListeners();
        Assert.Equal(2, _drawn);

        _library.Delete(_item);
        _library.Raise();
        Assert.Equal((1, 1), (gone, blocks));

        model.Dispose();
        _library.Raise();
        _library.RaiseListeners();
        Assert.Equal((1, 2), (gone, _drawn));
    }

    [Fact]
    public async Task A_failed_run_marks_its_box_until_the_next_change()
    {
        var model = Model();
        model.Edit(d => d.AddBlock("a", 0, 0, id: "a1"));
        _library.StoppedAt = "a1";
        var run = model.RunAsync();
        Assert.True(await _library.Confirm!("everything"));
        _library.Finish(new RunResult(false, null, "too loud", 3, TimeSpan.Zero, false, true));
        await run;
        var check = model.Check();
        Assert.Equal("too loud", check.Errors["a1"]);
        Assert.Contains("too loud", check.Problem);

        model.Edit(d => d.AddBlock("bad", 0, 0, id: "b1"));
        check = model.Check();
        Assert.Equal(["b1"], check.Errors.Keys);
        Assert.Equal("b1: no such box", check.Problem);
        Assert.False(model.CanRun(check.Compiled));
    }

    // Knows every box except "bad".
    private sealed class Catalog : IPatchCatalog
    {
        public IReadOnlyList<BlockDef> All => [];
        public BlockDef? Def(PatchDocument doc, PatchBlock block) => null;
        public string? CheckWire(PatchDocument doc, PatchWire wire) => null;
        public CompiledPatch Compile(PatchDocument doc) =>
            new("", doc.Blocks.Where(b => b.Type == "bad").Select(b => new PatchError("no such box", b.Id)).ToList(), []);
    }
}
