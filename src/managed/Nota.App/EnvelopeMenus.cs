// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The menus of a clip envelope (specs/146): the picker with Reset beside it, and the right-click
// menu over the canvas. A reset never asks: one undo brings everything back.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

/// <summary>The ADSR of an audio clip as an entry of its envelope list (specs/148).</summary>
/// <param name="Show">Edits it, or the envelopes again.</param>
/// <param name="IsOn">It shapes the clip.</param>
internal sealed record AdsrEntry(Action<bool> Show, Func<bool> IsOn, Action Reset)
{
    public const string Name = "ADSR";
    public bool Picked { get; private set; }
    public void Pick(bool on) { Picked = on; Show(on); }
}

internal static class EnvelopeMenus
{
    /// <summary>The header's envelope picker and Reset.</summary>
    public static StackPanel Picker(ClipEnvelopeEditor editor, AdsrEntry adsr)
    {
        var name = new TextBlock { Text = editor.Kind.Name, FontSize = NotaType.Body, Foreground = NotaPalette.TextPrimary };
        var pick = ClipEditorKit.Dropdown(name, anchor => ShowAll(anchor, editor, adsr, name));
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { pick, ResetButton(editor, adsr) } };
    }

    // Everything that shapes an audio clip, each with what is in use.
    private static void ShowAll(Control anchor, ClipEnvelopeEditor editor, AdsrEntry adsr, TextBlock name)
    {
        var menu = new MenuFlyout();
        void Add(string title, string used, bool picked, Action pick)
        {
            var item = MenuKit.Item(title, click: () => { pick(); name.Text = title; });
            (item.ToggleType, item.IsChecked) = (MenuItemToggleType.Radio, picked);
            MenuKit.SetTrailing(item, used);
            menu.Items.Add(item);
        }
        var source = editor.Source!;
        for (int i = 0; i < source.Kinds.Count; i++)
        {
            int kind = i;
            Add(source.Kinds[i].Name, editor.PointsOf(source.Kinds[i]).Length is var n and > 0 ? Loc.Plural("clip_envelope.count", n) : Loc.T("clip_envelope.no_points"),
                !adsr.Picked && i == source.Current, () => { editor.Pick(kind); adsr.Pick(false); });
        }
        Add(AdsrEntry.Name, adsr.IsOn() ? Loc.T("clip_envelope.on") : Loc.T("clip_envelope.off"), adsr.Picked, () => adsr.Pick(true));
        menu.ShowAt(anchor);
    }

    public static void ShowKinds(Control anchor, ClipEnvelopeEditor editor, TextBlock name)
        => ClipEditorKit.ShowMenu(anchor, editor.Source!.Kinds.Select(k => k.Name).ToArray(), editor.Source.Current, i =>
        {
            editor.Pick(i);
            name.Text = editor.Kind.Name;
        });

    /// <summary>Opens the resets: one for each envelope of the clip, and one for all.</summary>
    public static Border ResetButton(ClipEnvelopeEditor editor, AdsrEntry? adsr = null)
    {
        var label = new TextBlock { Text = Loc.T("audio_clip_editor.reset"), FontSize = NotaType.Body, Foreground = NotaPalette.TextSecondary };
        void ResetAll() => editor.Source!.AsOneStep(() =>
        {
            editor.Reset(editor.Source.Kinds);
            if (adsr?.IsOn() == true) editor.Command(adsr.Reset);
        });
        editor.ResetAll = ResetAll;
        return ClipEditorKit.Dropdown(label, anchor =>
        {
            var menu = new MenuFlyout();
            var kinds = editor.Source!.Kinds;
            var resets = kinds.Select(k => ResetItem(editor, k)).ToList();
            bool shaped = adsr?.IsOn() == true;
            if (adsr is not null)
            {
                resets.Add(MenuKit.Item(Loc.T("clip_envelope.reset_adsr"), click: () => editor.Command(adsr.Reset), enabled: shaped));
                MenuKit.SetTrailing(resets[^1], Loc.T("clip_envelope.to_full_level"));
            }
            MenuKit.AddGroups(menu.Items, resets,
                [MenuKit.Item(Loc.T("clip_envelope.reset_all"), click: ResetAll, enabled: shaped || kinds.Any(editor.Source.HasPoints))]);
            menu.ShowAt(anchor);
        });
    }

    /// <summary>The right-click menu, at the pointer; it pastes at <paramref name="at"/>.</summary>
    public static MenuFlyout Commands(ClipEnvelopeEditor editor, double? at = null)
    {
        var menu = new MenuFlyout();
        bool any = editor.HasSelection;
        var resets = new List<MenuItem> { ResetItem(editor, editor.Kind) };
        if (editor.HasRange)
        {
            var range = MenuKit.Item(Loc.T("clip_envelope.reset_range"), click: editor.ResetRange, enabled: !editor.IsEmpty);
            MenuKit.SetTrailing(range, editor.Kind.ResetTo);
            resets.Insert(0, range);
        }
        MenuKit.AddGroups(menu.Items,
            [
                MenuKit.Item(Loc.T("common.cut"), GlyphKind.Cut, () => EnvelopeCopies.Cut(editor), MenuKit.CutKey, any),
                MenuKit.Item(Loc.T("common.copy"), GlyphKind.Copy, () => EnvelopeCopies.Copy(editor), MenuKit.CopyKey, any),
                MenuKit.Item(Loc.T("common.paste"), GlyphKind.Paste, () => EnvelopeCopies.Paste(editor, at: at), MenuKit.PasteKey, EnvelopeCopies.CanPaste),
                MenuKit.Item(Loc.T("clip_envelope.paste_between"), click: () => EnvelopeCopies.Paste(editor, between: true, at), enabled: EnvelopeCopies.CanPaste),
                MenuKit.Item(Loc.T("common.duplicate"), GlyphKind.Duplicate, () => EnvelopeCopies.Duplicate(editor), MenuKit.DuplicateKey, any),
                MenuKit.Item(Loc.T("clip_envelope.delete_points"), GlyphKind.Trash, editor.DeleteSelected, MenuKit.DeleteKey, editor.SelectedCount > 0),
            ],
            [
                MenuKit.Item(Loc.T("clip_envelope.select_all"), click: editor.SelectAll, gesture: MenuKit.Bound("edit.selectAll"), enabled: !editor.IsEmpty),
                MenuKit.Item(Loc.T("clip_envelope.invert_selection"), click: editor.InvertSelection, enabled: !editor.IsEmpty),
                MenuKit.Item(Loc.T("clip_envelope.clear_selection"), click: () => editor.ClearSelection(), gesture: MenuKit.Bound("edit.cancel"), enabled: any),
            ],
            [
                MenuKit.Item(Loc.T("clip_envelope.reverse_time"), click: editor.ReverseTime, enabled: editor.CanTransform),
                MenuKit.Item(Loc.T("clip_envelope.flip_values"), click: editor.FlipValues, enabled: editor.CanTransform),
                MenuKit.Item(Loc.T("clip_envelope.insert_shape"), click: () => editor.OpenSection?.Invoke(ClipPanelSections.Shapes), enabled: editor.OpenSection is not null),
                MenuKit.Item(Loc.T("clip_envelope.clean_up_menu"), click: () => editor.OpenSection?.Invoke(ClipPanelSections.CleanUp), enabled: editor.OpenSection is not null && editor.Items.Length > 2),
            ],
            resets);
        return menu;
    }

    private static MenuItem ResetItem(ClipEnvelopeEditor editor, EnvelopeKind kind)
    {
        var item = MenuKit.Item(kind.Reset, click: () => editor.Reset([kind]), enabled: editor.Source!.HasPoints(kind));
        MenuKit.SetTrailing(item, kind.ResetTo);
        return item;
    }
}
