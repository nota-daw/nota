// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Nota.Application.Localization;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Application.Articulations;
using Nota.Engine;

internal static class ArticulationEditorChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        using var live = new Engine();
        var track = live.Tracks.AddInstrument();
        var map = new ArticulationMap { Name = "Chamber strings", InstrumentName = "Violins I", DefaultArticulationId = 1 };
        map.Groups.Add(new ArticulationGroup { Id = 1, Name = "Long notes" });
        string[] names = ["Legato", "Sustain", "Staccato", "Spiccato", "Pizzicato", "Tremolo", "Trill – half step", "Trill – whole step", "Harmonics"];
        for (int i = 0; i < names.Length; i++)
            map.Articulations.Add(new Articulation { Id = i + 1, Name = names[i], ShortName = names[i][..3],
                Actions = { new MidiAction { Kind = MidiActionKind.Keyswitch, Data1 = 24 + i, Data2 = 100 } } });
        var first = map.Articulations[0];
        first.GroupId = 1;
        first.NoteOffsetMs = -65;
        first.TriggerLeadMs = 20;
        first.Actions.Add(new MidiAction { Kind = MidiActionKind.ControlChange, Channel = 1, Data1 = 32, Data2 = 4 });
        first.Actions.Add(new MidiAction { Kind = MidiActionKind.ControlChange, Channel = 1, Data1 = 1, Data2 = 96 });
        check(ArticulationMapAssignment.Assign(track, map), "Project map assigned");
        var owner = new Window();
        owner.Show();
        ArticulationMapManager.Open(owner, live.Tracks, live.History, () => track.Id);
        pump();
        var window = owner.OwnedWindows.OfType<ArticulationMapManager>().Single();
        void Capture(string name)
        {
            pump();
            if (Environment.GetEnvironmentVariable("NOTA_ART_SHOTS") is not { } folder) return;
            Directory.CreateDirectory(folder);
            using var image = window.CaptureRenderedFrame()!;
            image.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
        }
        foreach (string theme in new[] { "studio-light", "ember-graphite", "ember-paper", "studio-dark" })
        {
            NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
            Capture(theme);
        }
        IEnumerable<T> All<T>() where T : Control => window.GetVisualDescendants().OfType<T>();
        TextBox Field(string value) => All<TextBox>().Single(t => t.Text == value);
        Button Command(string key) => All<Button>().Single(b => b.Content as string == Loc.T(key));
        void Click(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pump();
        }
        void Press(PhysicalKey key)
        {
            window.KeyPressQwerty(key, RawInputModifiers.None);
            window.KeyReleaseQwerty(key, RawInputModifiers.None);
            pump();
        }
        void CheckCancel(TextBox field, string draft)
        {
            var original = field.Text;
            field.Focus(NavigationMethod.Tab);
            check(ToolTip.GetIsOpen(field), $"Tab shows help for {original}");
            field.Text = draft;
            Press(PhysicalKey.Escape);
            check(!ToolTip.GetIsOpen(field) && field.Text == original, $"Escape dismisses help and restores {original}");
        }
        var toggle = All<ToggleButton>().Single(b => b.Name == "MapLibrary");
        var name = Field("Legato");
        var key = Field("C1");
        check(key.Bounds.Width > 100 && name.Bounds.Width > 200, "Selected articulation gets wide edit fields");
        check(ToolTip.GetTip(key) is TextBlock { Text.Length: > 0 }, "The keyswitch field explains its input");
        var maps = All<ListBox>().Single(list => list.ItemCount == 1);
        var arts = All<ListBox>().Single(list => list.ItemCount == names.Length);
        var oldWidth = key.Bounds.Width;
        toggle.IsChecked = false;
        Click(toggle);
        Capture("focus");
        check(!maps.IsEffectivelyVisible && arts.IsEffectivelyVisible && key.Bounds.Width > oldWidth,
            "Hiding the library gives MIDI messages more space");
        window.Width = 920;
        window.Height = 640;
        Capture("compact");
        check(arts.IsEffectivelyVisible && name.IsEffectivelyVisible, "The previous default size keeps the selected technique editable");
        CheckCancel(key, "127");
        CheckCancel(All<TextBox>().Single(t => t.Text?.StartsWith("20") == true), "35");
        name.Focus();
        check(!Command("articulations.manager.revert").IsEnabled, "Leaving cancelled fields keeps the map clean");
        name.Text = "Slurred";
        key.Focus();
        key.Text = "127";
        name.Focus();
        pump();
        check(All<TextBlock>().Any(t => t.Text == Loc.F("articulations.manager.pitch", "G9", 127)),
            "Keyboard preview follows edits at the top of the MIDI range");
        check(!Command("articulations.manager.assign").IsEnabled, "Assignment waits for pending edits");
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Capture("minimum");
        check(Field("Slurred") == name && Command("articulations.manager.revert").IsEnabled, "Resize keeps edits");
        check(toggle.IsTabStop && toggle.Focus(NavigationMethod.Tab), "The compact library switch accepts keyboard focus");
        Press(PhysicalKey.Space);
        check(maps.IsEffectivelyVisible && !arts.IsEffectivelyVisible, "Compact library replaces only the navigator");
        Press(PhysicalKey.Space);
        check(!maps.IsEffectivelyVisible && arts.IsEffectivelyVisible, "Space returns to the articulation list");
        Click(Command("articulations.manager.revert"));
        check(Field("Legato").Text == "Legato" && Field("C1").Text == "C1", "Revert restores the project map");
        var down = All<Button>().First(b => ToolTip.GetTip(b) is TextBlock tip
            && tip.Text == Loc.T("articulations.manager.action_down"));
        Click(down);
        var fields = All<TextBox>().Select(t => t.Text).ToList();
        check(fields.IndexOf("32") >= 0 && fields.IndexOf("32") < fields.IndexOf("C1"), "Move down changes send order");
        var lead = All<TextBox>().Single(t => t.Text?.StartsWith("20") == true);
        lead.Focus();
        lead.Text = "35";
        Field("C1").Focus();
        pump();
        check(lead.Text?.StartsWith("35") == true && All<TextBlock>().Any(t => t.Text?.Contains("65") == true),
            "Trigger lead changes without shifting the note offset");
        Click(Command("articulations.manager.add_action"));
        check(All<TextBox>().Count(t => t.Text == "C1") == 2, "Appending a switch retains the original message");
        Click(Command("articulations.manager.revert"));
        window.Close();
        owner.Close();
    }
}
