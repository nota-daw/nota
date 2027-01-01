// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nota.App;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Tests.Browser;

internal static class TrackTemplateChecks
{
    internal static void Run(Action<bool, string> check, Action pump, string scratch)
    {
        TemplateResult<T> Complete<T>(Task<TemplateResult<T>> task)
        {
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (!task.IsCompleted && DateTime.UtcNow < deadline) pump();
            if (!task.IsCompleted) throw new TimeoutException("Template operation did not complete");
            return task.GetAwaiter().GetResult();
        }

        T Wait<T>(Task<TemplateResult<T>> task) => Complete(task) is TemplateResult<T>.Success ok
            ? ok.Value : throw new InvalidOperationException(task.Result.ToString());

        string root = Path.Combine(scratch, "templates");
        using (var source = new Engine())
        {
            var store = new TrackTemplateStore(source.Project(), root);
            var guitars = Wait(store.CreateFolderAsync(Guid.Empty, "Guitars", default));
            foreach (string name in new[] { "Electric", "Acoustic" })
            {
                var folder = Wait(store.CreateFolderAsync(guitars.Id, name, default));
                var track = source.Tracks.AddAudio();
                track.Name = name;
                Wait(store.SaveAsync(new([track.Id], folder.Id, "Rhythm"), default));
            }
        }

        using var destination = new Engine();
        using var browser = new BrowserFixture();
        var library = new TrackTemplateStore(destination.Project(), root);
        var catalogue = Wait(library.ListAsync(default));
        var controller = new TrackTemplateController();
        check(!controller.TemplateMenu(-1).IsEnabled, "empty template menu is disabled");
        var tree = browser.Model.SetTemplates(catalogue, root);
        controller.TemplateRoot = tree;
        var group = destination.Tracks.AddGroup();
        var guide = destination.Tracks.AddAudio();
        destination.Tracks.SetGroup(guide, group);
        var arrangement = new ArrangementView(destination);
        arrangement.Refresh();
        arrangement.FinishTrackInsertion([guide.Id]);
        var selected = arrangement.SelectedTrackIds();
        var stale = catalogue.Entries[0].Key with { Revision = Guid.NewGuid() };
        var rejected = library.InsertAsync(stale, new TemplatePlacement.Header(guide.Id), default);
        check(Complete(rejected) is TemplateResult<TemplateInsertion>.Failure &&
            selected.SequenceEqual(new[] { guide.Id }) && arrangement.SelectedTrackIds().SequenceEqual(selected),
            "templates: a failed insertion leaves the guide selected");
        (TemplateRevision Key, int Anchor)? requested = null;
        controller.InsertTemplateRequested += (key, anchor) => requested = (key, anchor);
        try
        {
            foreach (var theme in NotaThemes.BuiltIn)
            {
                NotaThemeService.TryOn(theme);
                var folders = tree.Children.Single().Children;
                var menuHost = new Menu();
                menuHost.Items.Add(controller.TemplateMenu(guide.Id));
                var window = new Window { Content = menuHost, Width = 640, Height = 360 };
                try
                {
                    requested = null;
                    window.Show();
                    pump();
                    menuHost.Open();
                    pump();
                    foreach (var key in new[] { PhysicalKey.ArrowDown, PhysicalKey.ArrowRight,
                        PhysicalKey.ArrowDown, PhysicalKey.ArrowRight, PhysicalKey.Enter })
                    {
                        window.KeyPressQwerty(key, RawInputModifiers.None);
                        window.KeyReleaseQwerty(key, RawInputModifiers.None);
                        pump();
                    }
                    check(requested == (folders[1].Children.Single().Template!.Value, guide.Id),
                        $"templates: keyboard opens Guitars/Electric/Rhythm in {theme.Id}");
                }
                finally { window.Close(); }
                check(folders.Select(f => f.Name).SequenceEqual(new[] { "Acoustic", "Electric" }),
                    $"templates: both Rhythm paths survive library reopen in {theme.Id}");
                for (int i = 0; i < folders.Count; i++)
                {
                    var folder = folders[i];
                    var leaf = folder.Children.Single();
                    foreach (int anchor in new[] { guide.Id, -1 })
                    {
                        var menu = controller.TemplateMenu(anchor);
                        var guitars = (MenuItem)menu.Items[0]!;
                        var path = (MenuItem)guitars.Items[i]!;
                        var item = (MenuItem)path.Items[0]!;
                        requested = null;
                        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        check(requested == (leaf.Template!.Value, anchor) && Equals(path.Header, folder.Name) &&
                            Equals(item.Header, "Rhythm"), $"templates: {theme.Id} menu matches Browser for {folder.Name}, anchor {anchor}");
                    }
                    foreach (TemplatePlacement placement in new TemplatePlacement[] {
                        new TemplatePlacement.Header(guide.Id), new TemplatePlacement.Append() })
                    {
                        var result = Wait(library.InsertAsync(leaf.Template!.Value, placement, default));
                        int index = placement is TemplatePlacement.Header ? 2 : destination.Tracks.Count - 1;
                        var added = destination.Tracks.At(index)!;
                        check(added.Id == result.TrackIds.Single() && added.Name == folder.Name &&
                            added.TryGetSnapshot(out var info) && info.GroupId == (index == 2 ? group.Id : -1),
                            $"templates: {theme.Id} places {folder.Name}/Rhythm at the requested depth");
                    }
                }
            }
        }
        finally { NotaThemeService.RevertTryOn(); }
    }
}
