// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Engine;

internal static class ChipsChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        var learned = new Dictionary<Control, int>();
        var writes = new List<(int, float)>();
        int refreshes = 0;
        var window = new Window { Width = 220, Height = 110 };
        window.Show();
        try
        {
            foreach (int parameter in new[] { 4, 7 })
            {
                var sync = new List<Action>();
                float value = 0;
                var choices = new DeviceCardKit.EffectChoices(_ => value >= 0.5f, (_, _) => 0,
                    (p, v) => { writes.Add((p, v)); value = v; },
                    () => { refreshes++; foreach (var update in sync) update(); }, sync.Add, learned.Add);
                var toggle = choices.Toggle(parameter, "On");
                var chips = choices.Chips(["One", "Two"], i => value == i, i => value = i, parameter);
                var local = choices.Chips(["View"], _ => true, _ => { }, -1);
                window.Content = new StackPanel { Children = { toggle, chips, local } };
                pump();
                int before = writes.Count;
                var point = toggle.TranslatePoint(new Point(5, 5), window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                pump();
                check(writes.Count == before + 1 && writes[^1] == (parameter, 1f) && refreshes == writes.Count
                    && toggle.GetVisualDescendants().OfType<SwitchTrack>().Single().IsOn,
                    "Switch edits and refreshes its parameter once");
                check(learned[toggle] == parameter && learned[chips] == parameter && !learned.ContainsKey(local),
                    "Rebuilt controls bind to the supplied parameter and view choices stay unbound");
            }
            check(learned.Values.SequenceEqual(new[] { 4, 4, 7, 7 }), "The first bindings survive a second card");
        }
        finally { window.Close(); pump(); }
    }
}
