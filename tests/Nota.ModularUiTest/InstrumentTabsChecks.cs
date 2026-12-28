// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Engine;

internal static class InstrumentTabsChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        Verify(InstrumentKind.GrainSynth, new GrainInstrumentCard(), 5, "Grain", "Pitch", "root");
        Verify(InstrumentKind.BassSynth, new BassInstrumentCard(), 2, "Signal", "Mod", "amp · flt");

        void Verify(InstrumentKind kind, IInstrumentCard card, int pageCount, string first, string next, string hint)
        {
            var track = engine.Tracks.AddInstrument(kind);
            var context = new DeviceCardContext(track.Id, _ => { }, () => { }, (_, _, _, _) => { }, _ => { }, _ => { },
                () => 0, _ => { }, _ => { }, () => { }, () => { }, _ => { }, () => { },
                targetTrack: track, tracks: engine.Tracks, audio: engine.Audio, history: engine.History, midi: engine.Midi);
            var root = card.Build(context);
            var window = new Window { Width = 740, Height = 260, Content = root };
            window.Show();
            pump();
            try
            {
                Border Tab(string text) => root.GetVisualDescendants().OfType<Border>()
                    .Single(b => b.Child is TextBlock t && t.Text == text && b.BorderThickness.Bottom == 2);
                var pages = root.GetVisualDescendants().OfType<Panel>()
                    .Single(p => p.GetType() == typeof(Panel) && p.Children.Count == pageCount).Children;
                bool Active(string text, int index) => Tab(text).BorderBrush == DeviceCardKit.Brass
                    && pages.Where(p => p.IsEffectivelyVisible).SequenceEqual([pages[index]]);
                bool HasHint() => root.GetVisualDescendants().OfType<TextBlock>()
                    .Any(t => t.IsEffectivelyVisible && t.Text?.Contains(hint, StringComparison.Ordinal) == true);
                void Press(string text, MouseButton button)
                {
                    var tab = Tab(text);
                    var point = tab.TranslatePoint(new Point(tab.Bounds.Width / 2, tab.Bounds.Height / 2), window)!.Value;
                    window.MouseDown(point, button);
                    window.MouseUp(point, button);
                    pump();
                }
                engine.History.Clear();
                check(Active(first, 0) && !HasHint(), $"{kind} opens with just its first page visible");
                Press(next, MouseButton.Right);
                check(Active(first, 0) && !HasHint(), $"{kind} ignores a secondary click");
                Press(next, MouseButton.Left);
                check(Active(next, 1) && HasHint(), $"{kind} selects the requested page and hint");
                Press(first, MouseButton.Right);
                check(Active(next, 1) && HasHint(), $"{kind} keeps just the second page after a secondary click");
                Press(first, MouseButton.Left);
                check(Active(first, 0) && !HasHint() && !engine.History.CanUndo, $"{kind} returns without editing");
            }
            finally { window.Close(); pump(); }
        }
    }
}
