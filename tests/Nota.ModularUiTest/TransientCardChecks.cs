// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;

// Nota Transient's card (specs/151): L and S build and fit the 260-high card, the Shape graph's
// drag edits Attack, Split is inactive at Focus Full, and the Key tab shows the key and its panel.
internal static partial class DeviceTabsChecks
{
    private const int TAttack = 0, TFocus = 4, TKeyHp = 6;

    private static void CheckTransient(DeviceCardContext ctx, int index, List<Action> refreshers,
        Action<bool, string> check, Action pump, string theme)
    {
        var devices = ctx.Devices!;
        void Set(int slot, float value) => devices.SetAudioEffectParameter(index, slot, value);
        float Get(int slot) => devices.GetAudioEffectParameter(index, slot);
        void Refresh()
        {
            foreach (var refresh in refreshers) refresh();
            pump();
        }

        foreach (bool mini in new[] { false, true })
        {
            refreshers.Clear();
            ctx.SetEffectMini(index, mini);
            Set(TAttack, 0); Set(TFocus, 0); Set(TKeyHp, 20);
            var card = new TransientDeviceBody();
            var header = card.HeaderAccessory(ctx, index)!;
            var body = card.Build(ctx, index);
            var window = new Window
            {
                Width = card.WidthFor(ctx, index), Height = 260,
                Content = new StackPanel { Children = { header, new Border { Height = 238, Child = body } } },
            };
            string size = mini ? "S" : "L";
            List<TextBlock> Texts() => body.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
            bool Has(string caption) => Texts().Any(t => t.Text == caption);
            int Count(string caption) => Texts().Count(t => t.Text == caption);
            bool Fits() => Texts().All(t =>
            {
                var bottom = t.TranslatePoint(new Point(0, t.Bounds.Height), window);
                return bottom is { } p && p.Y <= window.Height + 0.5 && p.X >= -0.5 && p.X <= window.Width + 0.5;
            });
            // A text or box drawn past the bottom of a section it sits in (the right panel's rows
            // over its output knobs) is cut off even when it is still inside the window.
            List<string> CutOff()
            {
                var cut = new List<string>();
                var items = body.GetVisualDescendants().OfType<Control>()
                    .Where(c => c.IsEffectivelyVisible && (c is TextBlock || c is Border { BorderThickness.Bottom: > 0 }));
                foreach (var item in items)
                    foreach (var outer in item.GetVisualAncestors().OfType<Control>().TakeWhile(a => !ReferenceEquals(a, body)))
                    {
                        var top = item.TranslatePoint(default, outer);
                        var bottom = item.TranslatePoint(new Point(0, item.Bounds.Height), outer);
                        if (top is { } t && bottom is { } b && (t.Y < -0.5 || b.Y > outer.Bounds.Height + 0.5))
                        {
                            cut.Add($"{(item as TextBlock)?.Text ?? item.GetType().Name} by {b.Y - outer.Bounds.Height:0.0} px");
                            break;
                        }
                    }
                return cut;
            }
            CardStage.ShowWithoutTips(window);
            try
            {
                Refresh();
                var shape = body.GetVisualDescendants().OfType<TransientShapeView>().SingleOrDefault();
                check(shape is { IsEffectivelyVisible: true } && Count("Attack") == 1 && Count("Sustain") == 1
                      && Count("Gain") == 1 && Count("Dry/wet") == 1,
                    $"{theme} Transient {size} shows the Shape graph and Attack, Sustain, Gain and Dry/wet once each");
                var cutOff = CutOff();
                check(Fits() && cutOff.Count == 0, $"{theme} Transient {size} fits its rows in the 260-high card{(cutOff.Count > 0 ? " (cut off: " + string.Join(", ", cutOff) + ")" : "")}");
                string[] labels = ["Attack", "Sustain", "Speed", "Rise", "Release", "Lookahead", "Focus", "Split", "Gain", "Clip", "Dry/wet"];
                check(labels.All(l => Count(l) <= 1), $"{theme} Transient {size} shows no parameter twice");
                var bounds = body.Bounds;
                devices.SetAudioEffectBypassed(index, true);
                Refresh();
                check(body.Bounds == bounds && Fits(), $"{theme} Transient {size} keeps its layout when bypassed");
                devices.SetAudioEffectBypassed(index, false);
                Refresh();

                // A drag up with no history moves Attack.
                if (shape is null) continue;
                var point = shape.TranslatePoint(new Point(shape.Bounds.Width / 2, shape.Bounds.Height / 2), window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseMove(point - new Vector(0, 30));
                window.MouseUp(point - new Vector(0, 30), MouseButton.Left);
                Refresh();
                check(Get(TAttack) > 20, $"{theme} Transient {size} Shape drag raises Attack");
                // With Shift held the same drag moves it in fine steps: a little, not nothing.
                // (Pressed lower down, so it is not a double-click on the last press, which resets.)
                float coarse = Get(TAttack);
                var low = point + new Vector(0, 40);
                window.MouseDown(low, MouseButton.Left, RawInputModifiers.Shift);
                window.MouseMove(low - new Vector(0, 15), RawInputModifiers.Shift);
                window.MouseMove(low - new Vector(0, 30), RawInputModifiers.Shift);
                window.MouseUp(low - new Vector(0, 30), MouseButton.Left, RawInputModifiers.Shift);
                Refresh();
                float fine = Get(TAttack) - coarse;
                check(fine > 1 && fine < 10, $"{theme} Transient {size} Shift-drag on the Shape graph moves Attack in fine steps (+{fine:0.0})");
                if (mini) continue;

                var lookahead = Texts().FirstOrDefault(t => t.Text == "Lookahead");
                var tip = lookahead?.GetVisualAncestors().OfType<Control>().Select(ToolTip.GetTip).OfType<string>().FirstOrDefault();
                check(Count("Rise") == 1 && Count("Lookahead") == 1 && tip is not null && tip.Contains("20") && tip.Contains("latency"),
                    $"{theme} Transient L Detector shows Rise and the Lookahead switch with its tooltip");

                var split = Texts().FirstOrDefault(t => t.Text == "Split");
                check(split is not null && ReferenceEquals(split.Foreground, NotaPalette.TextDisabled),
                    $"{theme} Transient L greys Split out at Focus Full");
                Set(TFocus, 1);
                Refresh();
                check(split is not null && !ReferenceEquals(split.Foreground, NotaPalette.TextDisabled),
                    $"{theme} Transient L makes Split active at Focus Low");

                var keyTab = Texts().First(t => t.Text == "Key").Parent as Control;
                var tabPoint = keyTab!.TranslatePoint(new Point(8, 8), window)!.Value;
                window.MouseDown(tabPoint, MouseButton.Left);
                window.MouseUp(tabPoint, MouseButton.Left);
                Refresh();
                var key = body.GetVisualDescendants().OfType<TransientKeyView>().SingleOrDefault();
                check(key is { IsEffectivelyVisible: true } && Has("Listen") && Has("Source") && Has("Slope")
                      && !Has("Speed") && Fits(),
                    $"{theme} Transient L Key tab shows the key spectrum, Listen, Source, Key HP and Slope");

                // The open tab is kept per device: the card built again (a size switch) opens on Key.
                body = card.Build(ctx, index);
                window.Content = new Border { Height = 238, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top, Child = body };
                Refresh();
                check(body.GetVisualDescendants().OfType<TransientKeyView>().SingleOrDefault() is { IsEffectivelyVisible: true },
                    $"{theme} Transient L opens on the Key tab again when the card is rebuilt");
                var shapeTab = Texts().First(t => t.Text == "Shape").Parent as Control;
                var shapePoint = shapeTab!.TranslatePoint(new Point(8, 8), window)!.Value;
                window.MouseDown(shapePoint, MouseButton.Left);
                window.MouseUp(shapePoint, MouseButton.Left);
                Refresh();
                check(body.GetVisualDescendants().OfType<TransientShapeView>().SingleOrDefault() is { IsEffectivelyVisible: true },
                    $"{theme} Transient L goes back to the Shape tab");
            }
            finally { window.Close(); pump(); }
        }
        ctx.SetEffectMini(index, false);
    }
}
