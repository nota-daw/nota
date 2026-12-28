// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;

internal static partial class DeviceTabsChecks
{
    private static void CheckShifter(DeviceCardContext ctx, int index, List<Action> refreshers,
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
            Set(0, 0); Set(13, 1); Set(17, .2f); Set(33, 0);
            var card = new ShifterDeviceBody();
            var header = card.HeaderAccessory(ctx, index)!;
            var body = card.Build(ctx, index);
            var window = new Window
            {
                Width = card.WidthFor(ctx, index), Height = 260,
                Content = new StackPanel { Children = { header, new Border { Height = 238, Child = body } } },
            };
            bool Has(Control root, string caption) => root.GetVisualDescendants().OfType<TextBlock>()
                .Any(t => t.IsEffectivelyVisible && t.Text == caption);
            CardStage.ShowWithoutTips(window);
            try
            {
                Refresh();
                check(Has(header, "Pitch") && Has(body, "Coarse") && body.GetVisualDescendants().OfType<Knob>()
                    .Any(k => k.IsEffectivelyVisible && k.ArcColor != null), $"{theme} Shifter shows active pitch modulation");
                var wave = body.GetVisualDescendants().OfType<ShifterWave>().Single();
                var point = wave.TranslatePoint(new Point(18, 30), window)!.Value;
                float duty = Get(19), width = Get(23);
                window.MouseDown(point, MouseButton.Left);
                window.MouseMove(point + new Vector(25, width > .5 ? 12 : -12));
                window.MouseUp(point, MouseButton.Left);
                Refresh();
                check(Get(19) == duty && Get(23) != width, $"{theme} Shifter sample and hold edits Width alone");
                Set(17, 0); Set(25, 1); Set(28, .75f);
                Refresh();
                var tuning = body.GetVisualDescendants().OfType<Knob>().First(k => k.IsEffectivelyVisible);
                check(tuning.ArcColor != null, $"{theme} Shifter marks tuning when only the envelope is active");
                if (!mini)
                {
                    var envKnobs = body.GetVisualDescendants().OfType<Knob>()
                        .Where(k => k.IsEffectivelyVisible && k.Bipolar && k.ArcColor != null).ToList();
                    check(envKnobs.Count >= 2, $"{theme} Shifter L marks both tuning and bipolar Envelope Amount knob when active");
                }
                Set(25, 0);
                Refresh();
                check(tuning.ArcColor == null, $"{theme} Shifter removes the mark when both modulation sources are off");
                Set(0, .5f);
                Refresh();
                check(Has(header, "Freq"), $"{theme} Shifter follows a frequency mode edit");
                Set(0, 1); Set(33, 1);
                var before = Parameters(devices, index);
                Refresh();
                check(Has(header, "Ring") && Has(header, "MIDI") && Parameters(devices, index).SequenceEqual(before),
                    $"{theme} Shifter reports Ring and MIDI without writing to automation");
                if (mini)
                {
                    check(Has(body, "Glide") && Has(body, "Pitch bend") && !Has(body, "Coarse"),
                        $"{theme} Shifter S replaces manual tuning with MIDI controls");
                    Set(33, 0);
                    Refresh();
                    check(Has(body, "Coarse") && !Has(body, "Glide"), $"{theme} Shifter S returns to manual tuning");
                }
                else
                {
                    var coarse = body.GetVisualDescendants().OfType<Knob>().First(k => k.IsEffectivelyVisible);
                    check(!coarse.IsEffectivelyEnabled, $"{theme} MIDI locks manual tuning in Shifter L");

                    var midiTab = body.GetVisualDescendants().OfType<TextBlock>()
                        .First(t => t.IsEffectivelyVisible && t.Text == "MIDI").Parent as Control;
                    var tabPoint = midiTab!.TranslatePoint(new Point(8, 8), window)!.Value;
                    window.MouseDown(tabPoint, MouseButton.Left);
                    window.MouseUp(tabPoint, MouseButton.Left);
                    Refresh();
                    var visibleTexts = body.GetVisualDescendants().OfType<TextBlock>()
                        .Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
                    check(visibleTexts.Contains("MIDI from") && !visibleTexts.Any(t => t.Contains("C3") || t.Contains("C4") || t.StartsWith("Source:")),
                        $"{theme} Shifter MIDI tab omits static note/source readout box");
                    Set(0, 0);
                    Refresh();
                    var midiTips = body.GetVisualDescendants().OfType<Control>()
                        .Where(c => c.IsEffectivelyVisible)
                        .Select(c => ToolTip.GetTip(c) as string)
                        .Where(s => !string.IsNullOrEmpty(s)).ToList();
                    check(midiTips.Any(t => t!.Contains("C4") && !t.Contains("C3")),
                        $"{theme} Shifter MIDI tooltip names C4 for unison in Pitch mode");
                    Set(0, 1);
                    Refresh();
                    var ringTips = body.GetVisualDescendants().OfType<Control>()
                        .Where(c => c.IsEffectivelyVisible)
                        .Select(c => ToolTip.GetTip(c) as string)
                        .Where(s => !string.IsNullOrEmpty(s)).ToList();
                    check(ringTips.Any(t => t!.Contains("carrier frequency")),
                        $"{theme} Shifter MIDI tooltip updates for Ring mode");
                    var lfoTab = body.GetVisualDescendants().OfType<TextBlock>()
                        .First(t => t.IsEffectivelyVisible && t.Text == "LFO").Parent as Control;
                    var lfoPoint = lfoTab!.TranslatePoint(new Point(8, 8), window)!.Value;
                    window.MouseDown(lfoPoint, MouseButton.Left);
                    window.MouseUp(lfoPoint, MouseButton.Left);
                    Refresh();
                }
            }
            finally { window.Close(); pump(); }
        }
    }
}
