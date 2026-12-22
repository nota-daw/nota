// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Application.Localization;

internal static class MidiToolbarChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        const string longName = "Concert grand piano with an unusually long track and clip name";
        var roll = new PianoRollView { ClipNameOf = (_, i) => i == 0 ? longName : "Cello" };
        var clips = new ClipSet([new(1, 0, 0, 4), new(1, 1, 4, 4)], 1, 0);
        roll.SetClips(clips, [new(1, 0, []), new(1, 1, [])], _ => NotaPalette.Accent);
        var editor = new ClipEditorView(roll, longName, 0);
        editor.SetDetachedDevicesState(true);
        var window = new Window { Width = 1440, Height = 510, Content = editor };
        var row = editor.Toolbar;
        ClipToolPrefs.State.SetPrimary(EditTool.Select);
        window.Show();
        pump();
        IEnumerable<Button> Buttons(Control root) => root.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible);
        Button Named(string name) => Buttons(row).Single(b => b.Name == name);
        // An editor without a clip envelope (a Session slot) shows no Notes | Envelopes switch (#461).
        check(!row.GetVisualDescendants().OfType<ToggleButton>().Any(b => b.IsEffectivelyVisible
            && AutomationProperties.GetName(b) == Loc.T("clip_editor.envelopes")),
            "No Envelopes switch without a clip envelope");
        var picker = Named("MidiClipPicker");
        check(picker.Bounds.Width < 200 && ToolTip.GetTip(picker) is string tip && tip.Contains(longName),
            "MIDI clip name truncates with full tooltip");
        check(Buttons(row).All(b => b.Focusable && b.IsTabStop && !string.IsNullOrEmpty(AutomationProperties.GetName(b))
            && ToolTip.GetTip(b) is string), "Toolbar controls support tab navigation and named help");
        check(picker.Focus(NavigationMethod.Tab) && ToolTip.GetIsOpen(picker), "Tab exposes the clip name");
        roll.SetActiveClip(1);
        check(AutomationProperties.GetName(picker)?.Contains("Cello") == true, "Active clip updates the picker");
        var options = Named("MidiToolOptions").Flyout!;
        options.ShowAt(Named("MidiToolOptions"));
        pump();
        var controls = (Control)((Flyout)options).Content!;
        foreach (var shape in new[] { SelectShape.Lasso, SelectShape.Marquee })
        {
            string text = shape == SelectShape.Lasso ? Loc.T("clip_tools.lasso") : Loc.T("clip_tools.marquee");
            var button = Buttons(controls).Single(b => b.Content as string == text);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(ClipToolPrefs.Select.Shape == shape && button.IsTabStop, $"Selection options include {text}");
        }
        options.Hide();
        window.Width = 520;
        pump();
        var more = Named("MidiMore");
        check(more.Bounds.Right <= row.Bounds.Width && !Buttons(row).Any(b => b.Name == "MidiToolOptions"),
            "Narrow editor moves tools into overflow");
        more.Flyout!.ShowAt(more);
        pump();
        var overflow = (Control)((Flyout)more.Flyout).Content!;
        check(Buttons(overflow).Any(b => b.Name == "MidiToolOptions") &&
            Buttons(overflow).Any(b => AutomationProperties.GetName(b) == Loc.T("common.grid")),
            "Overflow keeps tool options and grid controls");
        more.Flyout.Hide();
        window.Width = 1440;
        pump();
        check(Named("MidiToolOptions").Flyout == options && row.Bounds.Height == 40,
            "Expanded editor restores the original tools on one row");
        window.Close();
    }
}
