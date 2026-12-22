// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

internal static class InstrumentsChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        var factory = new InstrumentCardFactory();
        (int Kind, Type Editor, bool NeedsParameters)[] cases =
        [
            (0, typeof(SynthInstrumentCard), true),
            (1, typeof(SamplerInstrumentCard), false),
            (2, typeof(PhysicalInstrumentCard), true),
            (5, typeof(AuroraInstrumentCard), true),
            (6, typeof(VoltInstrumentCard), true),
            (7, typeof(BassInstrumentCard), true),
            (8, typeof(PendulumInstrumentCard), true),
            (9, typeof(OperatorInstrumentCard), true),
            (10, typeof(GrainInstrumentCard), true),
            (11, typeof(FluxInstrumentCard), true),
            (12, typeof(RhythmInstrumentCard), true),
            (13, typeof(MonolithInstrumentCard), true),
            (14, typeof(PentadInstrumentCard), true),
            (15, typeof(ConsortInstrumentCard), true),
            (16, typeof(KeysInstrumentCard), true),
            (17, typeof(MosaicInstrumentCard), true),
            (18, typeof(TwinInstrumentCard), true),
            (19, typeof(ExternalMidiInstrumentCard), false),
            (20, typeof(Nota.App.CustomDevices.CustomInstrumentCard), false),
            (21, typeof(FossilInstrumentCard), true),
        ];
        foreach (var (kind, editor, needsParameters) in cases)
            check(factory.Resolve(kind, true).GetType() == editor
                && factory.Resolve(kind, false).GetType() == (needsParameters ? typeof(GenericInstrumentCard) : editor),
                $"Instrument {kind} keeps the {editor.Name} parameter policy");

        using var engine = new Engine();
        var track = engine.Tracks.AddInstrument(InstrumentKind.Consort);
        DeviceCardContext Context() => new(track.Id, _ => { }, () => { }, (_, _, _, _) => { }, _ => { }, _ => { },
            () => 0, _ => { }, _ => { }, () => { }, () => { }, _ => { }, () => { },
            targetTrack: track, tracks: engine.Tracks, audio: engine.Audio, history: engine.History, midi: engine.Midi);
        var devices = track.Devices;
        var card = factory.Resolve(15, true);
        var window = new Window { Width = 940, Height = 300, Content = card.Build(Context()) };
        window.Show();
        pump();
        try
        {
            (string, float)[] Snapshot() => Enumerable.Range(0, devices.GetPluginParameterCount(-1))
                .Select(i => (devices.GetPluginParameterId(-1, i), devices.GetPluginParameter(-1, i))).ToArray();
            var before = Snapshot();
            engine.History.Clear();
            Border Tab(string name) => window.GetVisualDescendants().OfType<Border>()
                .Single(b => b.Child is TextBlock t && t.Text == name && b.BorderThickness.Bottom == 2);
            void Click(Border button)
            {
                var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                pump();
            }
            bool SequenceVisible()
            {
                var visible = window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).ToArray();
                return visible.OfType<ConsortStepGrid>().Any() && visible.OfType<ConsortPitchLane>().Any()
                    && visible.Any(c => Equals(ToolTip.GetTip(c),
                        Nota.Application.Localization.Loc.T("device.consort.off_seq_steps_transposed_by")));
            }
            Click(Tab("Seq"));
            check(SequenceVisible(), "Consort shows the step grid, pitch lane and sequence controls");
            Click(Tab("Patch"));
            check(Tab("Patch").BorderBrush == DeviceCardKit.Brass && !SequenceVisible(), "Consort selects Patch");
            Click(window.GetVisualDescendants().OfType<Border>().Single(b => Equals(ToolTip.GetTip(b),
                Nota.Application.Localization.Loc.T("device.consort.open_the_full_patch_bay"))));
            check(Tab("Seq").BorderBrush == DeviceCardKit.Brass && SequenceVisible(), "Closing Patch restores the previous tab");
            window.Content = card.Build(Context());
            pump();
            check(Tab("Seq").BorderBrush == DeviceCardKit.Brass && SequenceVisible(), "Consort keeps the selected page after rebuild");
            foreach (int kind in new[] { -1, 3, 4, 999 })
            {
                var fallback = factory.Resolve(kind, true);
                window.Content = fallback.Build(Context());
                pump();
                check(fallback is GenericInstrumentCard && !window.GetVisualDescendants().OfType<Knob>().Any()
                    && before.Length > 0 && before.SequenceEqual(Snapshot()) && !engine.History.CanUndo,
                    $"Fallback {kind} leaves all parameter identities and values alone");
            }
        }
        finally { window.Close(); pump(); }
    }
}
