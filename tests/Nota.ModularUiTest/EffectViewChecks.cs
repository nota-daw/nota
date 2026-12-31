// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Engine;

/// <summary>The graphs on the effect cards, on the real cards: a change draws its own card and no other, a removed
/// device's card draws nothing more, Esc takes back a drag, and a card remembers its own view only.</summary>
internal static class EffectViewChecks
{
    private static readonly (int Kind, string Name)[] Kinds =
    [
        (2, "Reverb"), (3, "Delay"), (4, "Utility"), (6, "Valve"), (8, "Vintage"), (9, "Auto Pan"), (11, "Beat Repeat"), (12, "Crush"), (15, "Strata"),
        (17, "Forge"), (19, "Shutter"), (20, "Chamber"), (21, "Prism"), (22, "Lens"), (23, "Flanger"), (24, "Phaser"), (25, "Chorus"), (27, "Color"),
        (29, "Fusion"), (30, "Shifter"), (31, "Transient"),
    ];
    private static readonly string[] Tabs =
    [
        "", "Time", "Filter", "Space", "Tone · Mod", "Field", "Mono", "Levels", "Amp", "Cab", "Harmonics", "Curve", "Wear", "Output", "Quantiser", "Spectrum",
        "Transfer", "Signal", "Envelope", "Sidechain", "Pattern", "Convolution", "Algorithm", "EQ · Mod", "Dynamics", "Band detail", "Scope", "Slices", "Transients", "Key",
    ];
    private static readonly string[] Dragged =
    [
        "DelayTaps", "DelayBandCurve", "BrSlicesView", "BrFilterView", "ChamberIrView", "ChamberDecayGraph", "ChamberEqCurve", "ChorusVoicesView",
        "CrQuantView", "CrSpectrumView", "CrTransferView", "FlangerCombView", "FgTransferView", "LensScopeView", "OrbitGainView", "PhaserResponseView",
        "PrismSpectrum", "PrismTransfer", "PrismDynamicsPlot", "ReverbTailView", "ShSignalView", "ShEnvelopeView", "ShKeyView", "ShPatternView",
        "UtFieldView", "UtWidthView", "UtLevelView", "VlResponseView", "VtCurveView", "VtWearView", "VtHarmView",
        "FusionPadControl", "ShifterWave", "ColorSpectrumView", "TransientShapeView", "TransientKeyView",
    ];

    public static void Run(Action<bool, string> check, Action pump)
    {
        Handles(check, pump);
        Afterglow(check);
        Cancelled(check, pump);
        if (Environment.GetCommandLineArgs().Contains("--drags")) return;
        Alone(check, pump);
        if (CardStage.Pixels) Shown(check, pump);
        Remembered(check, pump);
    }

    private static Engine Quiet()
    {
        var engine = new Engine();
        engine.Audio.Stop();
        return engine;
    }

    private static CardStage Effect(Engine engine, int kind, Action pump)
    {
        var track = engine.Tracks.AddInstrument();
        track.Devices.AddAudioEffect(kind)!.TryGetIndex(out int index);
        // What some graphs need before they show a handle.
        for (int p = 0; p < track.Devices.GetAudioEffectParameterCount(index); p++)
            if (track.Devices.GetAudioEffectParameterName(index, p) is "Cursor On" or "Filter On" or "Filter") track.Devices.SetAudioEffectParameter(index, p, 1);
        return new CardStage(engine, track, pump, ctx => new DeviceCardFactory().Resolve(kind).Build(ctx, index));
    }

    // A trace that stood still for longer than the afterglow lasts still fades when it goes.
    private static void Afterglow(Action<bool, string> check)
    {
        const double Life = 0.5;
        var lens = new LensData();
        void Pass(int times) { for (int i = 0; i < times; i++) { lens.AgeGhosts(0.1); lens.PushGhost(Life, 5); } }
        Array.Fill(lens.Trace, 0.5f);
        Pass(20);
        int still = lens.Ghosts.Count;
        Array.Fill(lens.Trace, -0.5f);
        Pass(1);
        check(still == 0 && lens.Ghosts.Count == 2 && lens.Ghosts[1] is { Age: < Life / 2 } old && old.Pts[0] == 0.5f,
            $"Lens: a trace that stood still fades when it changes ({still} while still, then {string.Join(", ", lens.Ghosts.Select(g => NotaNum.F($"{g.Pts[0]} at {g.Age:0.0} s")))})");
        Pass(8);
        check(lens.Ghosts.Count == 0, $"Lens: and is gone after it ({lens.Ghosts.Count})");
    }

    // Each handle of the scope, moved several times: one step, of its own value.
    private static void Handles(Action<bool, string> check, Action pump)
    {
        using var engine = Quiet();
        using var card = Effect(engine, Kinds.First(k => k.Item2 == "Lens").Item1, pump);
        _ = Tabs.Any(t => Open(card, t) && Graphs(card, "LensScopeView").Any());
        var graph = Graphs(card, "LensScopeView").First();
        double Now(string name) => Values(card)[Enumerable.Range(0, Values(card).Length).First(p => card.Track.Devices.GetAudioEffectParameterName(0, p) == name)];
        foreach (string name in new[] { "Scope Level", "Cursor A", "Cursor B" })
        {
            bool level = name == "Scope Level";
            var was = Values(card);
            engine.History.Clear();
            var at = level ? card.At(graph, 0.08, 1 - Now(name)) : card.At(graph, Now(name), 0.15);
            card.Press(at);
            for (int i = 1; i <= 6; i++) card.Move(at + (level ? new Vector(0, -4 * i) : new Vector(5 * i, 0)));
            card.Release(at + (level ? new Vector(0, -24) : new Vector(30, 0)));
            string kept = Changes(card, was);
            int steps = 0;
            while (engine.History.CanUndo) { engine.History.Undo(); steps++; }
            check(kept.StartsWith(name + " ", StringComparison.Ordinal) && !kept.Contains(", ") && steps == 1 && Changes(card, was).Length == 0,
                $"Lens: {name} dragged in six moves is one undo step ({kept}; {steps} steps; left: {Changes(card, was)}; {card.Heard})");
            Restore(card, was);
        }
    }

    private static float[] Values(CardStage card) =>
        [.. Enumerable.Range(0, card.Track.Devices.GetAudioEffectParameterCount(0)).Select(p => card.Track.Devices.GetAudioEffectParameter(0, p))];
    private static string Changes(CardStage card, float[] from)
    {
        var now = Values(card);
        return string.Join(", ", Enumerable.Range(0, now.Length).Where(p => now[p] != from[p]).Select(p => $"{card.Track.Devices.GetAudioEffectParameterName(0, p)} {from[p]:0.###} -> {now[p]:0.###}"));
    }

    private static IEnumerable<Control> Graphs(CardStage card, string name) => card.Body.GetVisualDescendants().OfType<Control>()
        .Where(c => c.GetType().Name == name && c.IsEffectivelyVisible && c.Bounds is { Width: > 30, Height: > 14 });

    private static bool Open(CardStage card, string tab)
    {
        if (tab.Length == 0) return true;
        if (!card.Body.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == tab && t.IsEffectivelyVisible)) return false;
        card.Click(tab);
        return true;
    }

    private static void Cancelled(Action<bool, string> check, Action pump)
    {
        var seen = new HashSet<string>();
        foreach (var (kind, effect) in Kinds)
        {
            using var engine = Quiet();
            using var card = Effect(engine, kind, pump);
            Still(card);
            foreach (string tab in Tabs)
            {
                if (!Open(card, tab)) continue;
                foreach (string name in Dragged)
                {
                    if (seen.Contains($"{effect} {name}") || Graphs(card, name).FirstOrDefault() is null) continue;
                    var was = Values(card);
                    // Where its handle is differs, so look for a place that moves something.
                    foreach (var (x, y) in from y in new[] { 0.5, 0.2, 0.8, 0.35, 0.65 } from x in name is "ColorSpectrumView" or "LensScopeView" or "CrSpectrumView" or "PrismSpectrum" or "ShEnvelopeView" ? Enumerable.Range(1, 60).Select(i => i / 61.0) : [0.5, 0.2, 0.8, 0.35, 0.65, 0.05, 0.95] select (x, y))
                    {
                        if (Graphs(card, name).FirstOrDefault() is not { } graph) break;
                        engine.History.Clear();
                        var at = card.At(graph, x, y);
                        var by = new Vector(x < 0.5 ? 26 : -26, y < 0.5 ? 14 : -14);
                        card.Press(at);
                        card.Move(at + by);
                        string during = Changes(card, was);
                        if (during.Length == 0) { card.Release(at + by); if (Changes(card, was).Length > 0) Restore(card, was); continue; }
                        seen.Add($"{effect} {name}");
                        card.Esc();
                        string after = Changes(card, was);
                        if (CardStage.Pixels) CardStage.Frame(card.Window);   // drawn before the card's next tick
                        card.Move(at + by * 1.4);
                        string later = Changes(card, was);
                        card.Release(at + by * 1.4);
                        bool step = engine.History.CanUndo;
                        check(after.Length == 0 && later.Length == 0 && Changes(card, was).Length == 0, $"{effect} {name}: Esc puts everything back ({during}; left: {after}; moved after: {later})");
                        check(!step, $"{effect} {name}: and leaves no undo step");
                        // The hand may still be over it, so nothing else asks for a drawing.
                        if (CardStage.Pixels)
                        {
                            string? stale = CardStage.Stale(card.Window, pump);
                            check(stale is null, $"{effect} {name}: and the picture goes back with it (stale at {stale})");
                        }
                        Restore(card, was);
                        engine.History.Clear();
                        if (Graphs(card, name).FirstOrDefault() is not { } again) break;
                        at = card.At(again, x, y);
                        card.Press(at);
                        foreach (double part in new[] { 0.3, 0.6, 0.8, 1 }) card.Move(at + by * part);
                        card.Release(at + by);
                        string kept = Changes(card, was), heard = card.Heard;
                        int steps = 0;
                        while (engine.History.CanUndo) { engine.History.Undo(); steps++; }
                        check(kept.Length > 0 && steps > 0 && steps <= kept.Split(", ").Length && Changes(card, was).Length == 0, $"{effect} {name}: kept, Undo takes it back ({kept}; {steps} steps; left: {Changes(card, was)}; {heard})");
                        Restore(card, was);
                        break;
                    }
                }
            }
        }
        string[] missing = [.. Dragged.Where(d => !seen.Any(s => s.EndsWith(" " + d, StringComparison.Ordinal)))];
        // Chamber's response window has brackets only with a file loaded.
        check(missing.Length == 0 || missing is ["ChamberIrView"], $"Every graph with a handle was dragged (not: {string.Join(", ", missing)})");
    }

    private static void Restore(CardStage card, float[] was)
    {
        for (int p = 0; p < was.Length; p++) card.Track.Devices.SetAudioEffectParameter(0, p, was[p]);
        card.Tick();
    }

    // Cases 1 and 2.
    private static void Alone(Action<bool, string> check, Action pump)
    {
        using var engine = Quiet();
        foreach (var (kind, effect) in Kinds)
        {
            using var one = Effect(engine, kind, pump);
            using var other = Effect(engine, kind, pump);
            Still(one); Still(other);
            foreach (string tab in Tabs)
            {
                if (!Open(one, tab) || !Open(other, tab)) continue;
                for (int i = 0; i < 12; i++) { one.Tick(); other.Tick(); }
                string Names(string[] drawn) => string.Join(", ", drawn.GroupBy(n => n).Select(g => $"{g.Count()} {g.Key}"));
                var idle = other.Dirtied();
                check(idle.Length == 0, $"{effect} {tab}: at rest its card draws nothing again ({Names(idle)})");
                if (tab.Length > 0) continue;
                var was = Values(one);
                int moved = 0;
                string[] alone = [];
                for (int p = 0; p < was.Length; p++)
                {
                    one.Track.Devices.SetAudioEffectParameter(0, p, was[p] > 0.5f ? 0.1f : 0.9f);
                    if (one.Dirtied().Length > 0) moved++;
                    alone = [.. alone, .. other.Dirtied()];
                    one.Track.Devices.SetAudioEffectParameter(0, p, was[p]);
                    one.Dirtied();
                }
                check(moved > 0 && alone.Except(idle).Any() == false, $"{effect}: a change draws its own card and no other ({moved} of {was.Length}; {Names(alone)})");
            }
            one.Track.Devices.RemoveAudioEffect(0);
            for (int i = 0; i < 12; i++) one.Tick();
            var gone = one.Dirtied();
            check(gone.Length == 0, $"{effect}: without its device its card is not drawn any more ({string.Join(", ", gone.Distinct())})");
        }
    }

    // Vintage's dust is sprinkled at random.
    private static void Still(CardStage card)
    {
        for (int p = 0; p < card.Track.Devices.GetAudioEffectParameterCount(0); p++)
            if (card.Track.Devices.GetAudioEffectParameterName(0, p) == "Crackle") card.Track.Devices.SetAudioEffectParameter(0, p, 0);
    }

    // A graph that skips a drawing must have had nothing new. Only with --pixels.
    private static void Shown(Action<bool, string> check, Action pump)
    {
        foreach (var (kind, effect) in Kinds)
        {
            using var engine = Quiet();
            using var card = Effect(engine, kind, pump);
            var stale = new List<string>();
            int frames = 0;
            foreach (string tab in Tabs)
            {
                if (!Open(card, tab)) continue;
                var was = Values(card);
                for (int from = 0; from < was.Length; from += 6)
                {
                    for (int p = from; p < Math.Min(from + 6, was.Length); p++) card.Track.Devices.SetAudioEffectParameter(0, p, was[p] > 0.5f ? 0.2f : 0.8f);
                    Still(card);
                    card.Tick(); card.Tick();
                    byte[] ticked = CardStage.Frame(card.Window);
                    foreach (var v in card.Window.GetVisualDescendants()) v.InvalidateVisual();
                    pump();
                    if (CardStage.Differs(ticked, CardStage.Frame(card.Window), (int)card.Window.Width) is { } where)
                        stale.Add($"{tab}:{card.Track.Devices.GetAudioEffectParameterName(0, from)}… at {where}");
                    frames++;
                }
                Restore(card, was);
            }
            check(stale.Count == 0 && frames > 0, $"{effect}: after a change its card shows what a full redraw would ({frames} frames; not {string.Join(", ", stale.Take(12))})");
        }
    }

    private static void Remembered(Action<bool, string> check, Action pump)
    {
        using var engine = Quiet();
        foreach (var (kind, effect, tab) in new[] { (29, "Fusion", 1), (30, "Shifter", 1), (21, "Prism", 1), (31, "Transient", 1) })
        {
            // The open tab, as the picture of what the card shows.
            string Shown(CardStage card) => string.Join("|", card.Body.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
            string title = effect switch { "Fusion" => "Transients", "Shifter" => "MIDI", "Transient" => "Key", _ => "Band detail" };
            engine.Reset();
            string first, picked, rebuilt;
            int id;
            using (var card = Effect(engine, kind, pump))
            {
                id = card.Track.Id;
                first = Shown(card);
                card.Click(title);
                picked = Shown(card);
                card.Build(); pump(); card.Tick();
                rebuilt = Shown(card);
            }
            engine.Reset();
            using (var card = Effect(engine, kind, pump))
                check(picked != first && rebuilt == picked && card.Track.Id == id && Shown(card) == first,
                    $"{effect}: its tab stays through a rebuild, and the next project starts on the first ({picked != first}, {rebuilt == picked}, {Shown(card) == first})");

            // Moved along the chain, it is still the same device.
            engine.Reset();
            var track = engine.Tracks.AddInstrument();
            track.Devices.AddAudioEffect(kind);
            track.Devices.AddAudioEffect(2);
            int at = 0;
            using var moved = new CardStage(engine, track, pump, ctx => new DeviceCardFactory().Resolve(kind).Build(ctx, at));
            moved.Click(title);
            picked = Shown(moved);
            track.Devices.MoveAudioEffect(0, 1);
            at = 1;
            moved.Build(); pump(); moved.Tick();
            check(Shown(moved) == picked, $"{effect}: moved along the chain, it keeps its tab");
        }
    }
}
