// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation;

namespace Nota.App;

internal sealed partial class TrackTemplateController
{
    internal BrowserItem? TemplateRoot { get; set; }
    internal event Action<int[]>? SaveTemplateRequested;
    internal event Action<TemplateRevision, int>? InsertTemplateRequested;

    internal void AddSaveItem(List<Control> items, int trackId, bool eligible)
    {
        if (eligible) items.Add(SaveTemplateItem([trackId]));
    }

    internal MenuItem SaveTemplateItem(IReadOnlyList<int> ids) =>
        MenuKit.Item(Loc.T("track_templates.save"), GlyphKind.Folder, () => SaveTemplateRequested?.Invoke(ids.ToArray()));

    internal MenuItem TemplateMenu(int anchor)
    {
        MenuItem Build(string name, BrowserItem? node)
        {
            var menu = MenuKit.Item(name, GlyphKind.Folder);
            if (node is not null)
                foreach (var child in node.Children)
                    menu.Items.Add(child.Template is { } key
                        ? MenuKit.Item(child.Name, GlyphKind.Plus, () => InsertTemplateRequested?.Invoke(key, anchor))
                        : Build(child.Name, child));
            menu.IsEnabled = menu.Items.Count > 0;
            return menu;
        }
        return Build(anchor < 0 ? Loc.T("track_templates.add") : Loc.T("track_templates.from"), TemplateRoot);
    }

    internal void ShowEmptyMenu(Control anchor, Action<NewTrackKind, int>? add, bool hasClipboard, Action onPaste)
    {
        var flyout = new MenuFlyout();
        foreach (var mi in AddTrackItems(add)) flyout.Items.Add(mi);
        flyout.Items.Add(TemplateMenu(-1));
        flyout.Items.Add(new Separator());
        var paste = new MenuItem { Header = Loc.T("arrangement.paste_track"), IsEnabled = hasClipboard, Icon = MenuKit.Icon(GlyphKind.Paste), InputGesture = MenuKit.PasteKey };
        paste.Click += (_, _) => onPaste();
        flyout.Items.Add(paste);
        flyout.ShowAt(anchor, showAtPointer: true);
    }

    // "Add …" entries shared by the arrangement's track-level menus. Return is left enabled
    // when the buses are full, like the toolbar's + Return — MainWindow says so in the status
    // line rather than the menu going quietly dead.
    // Inside the "Add track" submenu the kinds read short ("Instrument", "Audio", "Return").
    internal static IEnumerable<MenuItem> AddTrackItems(Action<NewTrackKind, int>? add, int anchorTrackId = -1, bool inSubmenu = false)
    {
        MenuItem Item(string full, string brief, NewTrackKind kind)
            => MenuKit.Item(inSubmenu ? brief : full, GlyphKind.Plus, () => add?.Invoke(kind, anchorTrackId));
        yield return Item(Loc.T("arrangement.add_instrument_track"), Loc.T("common.instrument"), NewTrackKind.Instrument);
        yield return Item(Loc.T("arrangement.add_audio_track"), Loc.T("common.audio"), NewTrackKind.Audio);
        yield return Item(Loc.T("arrangement.add_return_track"), Loc.T("common.return"), NewTrackKind.Return);
    }

}

public sealed partial class ArrangementView
{
    internal TrackTemplateController Templates { get; } = new();

    internal void FinishTrackInsertion(int[] ids)
    {
        Refresh();
        SelectNewTracks(ids);
        AfterTrackEdit();
    }
}
