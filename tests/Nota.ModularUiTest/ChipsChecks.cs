// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;

internal static class ChipsChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        var learned = new Dictionary<Control, int>();
        var writes = new List<(int, float)>();
        int refreshes = 0;
        var window = new Window { Width = 220, Height = 150 };
        window.Show();
        void Click(Control target)
        {
            var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            pump();
        }
        try
        {
            foreach (int parameter in new[] { 4, 7 })
            {
                var sync = new List<Action>();
                float value = 0;
                void Set(int p, float v) { writes.Add((p, v)); value = v; }
                var choices = new DeviceCardKit.EffectChoices(_ => value >= 0.5f, (_, count) => (int)(value * (count - 1)), Set,
                    () => { refreshes++; foreach (var update in sync) update(); }, sync.Add, learned.Add);
                var toggle = choices.Toggle(parameter, "On");
                var chips = choices.Chips(["One", "Two"], i => value == i, i => Set(parameter, i), parameter);
                var segments = choices.Seg(parameter, ["Low", "Mid", "High"]);
                var local = choices.Chips(["View"], _ => true, _ => { }, -1);
                window.Content = new StackPanel { Children = { toggle, chips, segments, local } };
                pump();
                int before = writes.Count;
                Click(toggle);
                check(writes.Count == before + 1 && writes[^1] == (parameter, 1f) && refreshes == writes.Count
                    && toggle.GetVisualDescendants().OfType<SwitchTrack>().Single().IsOn,
                    "Switch edits and refreshes its parameter once");
                var chipCells = ((StackPanel)chips).Children.Cast<Border>().ToArray();
                Click(chipCells[0]);
                check(writes.Count == before + 2 && writes[^1] == (parameter, 0f) && refreshes == writes.Count
                    && chipCells.Single(c => c.BorderBrush == DeviceCardKit.Brass) == chipCells[0]
                    && learned[chips] == parameter, "A chip changes the value and its highlight once");

                var cells = ((Panel)((Border)segments).Child!).Children.Cast<Border>().ToArray();
                Click(cells[1]);
                check(writes.Count == before + 3 && writes[^1] == (parameter, 0.5f) && refreshes == writes.Count
                    && cells.Single(c => ((TextBlock)c.Child!).Foreground == DeviceCardKit.AccentBright) == cells[1]
                    && learned[segments] == parameter, "The middle segment writes half scale and highlights only itself");
                check(learned[toggle] == parameter && learned[chips] == parameter && !learned.ContainsKey(local),
                    "Rebuilt controls bind to the supplied parameter and view choices stay unbound");
            }
            check(learned.Values.SequenceEqual(new[] { 4, 4, 4, 7, 7, 7 }), "The first bindings survive a second card");
        }
        finally { window.Close(); pump(); }
    }
}
