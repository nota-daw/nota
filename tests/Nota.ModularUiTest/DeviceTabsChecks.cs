// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Engine;

// Ceiling, Auto Filter and Beat Repeat tab pages (slices 008 and 037): three real cards side by side
// on one track, in every built-in theme. A tab click highlights one tab of its own card, swaps
// the centre body and the right panel together and leaves the other cards and every parameter
// as they were. With a directory argument the cards are also captured per theme and page.
internal static partial class DeviceTabsChecks
{
    private const int AutoFilter = 7, Ceiling = 14;

    // Per page: the view its body hosts, a word its right panel shows and a word its read-out shows.
    private sealed record Page(string Tab, Type View, string Panel, string Readout);

    private sealed record Card(string Name, int Index, Page[] Pages, Control Root)
    {
        public string[] Tabs => Pages.Select(p => p.Tab).ToArray();
    }

    private static readonly Page[] CeilingPages =
    [
        new("Level", typeof(CeLevelView), "True peak", "window 4 s"),
        new("Reduction", typeof(CeReductionView), "Detector", "release"),
        new("Loudness", typeof(CeLoudnessView), "Integrated", "LRA"),
    ];

    private static readonly Page[] AutoFilterPages =
    [
        new("Filter", typeof(AutoFilterCurve), Nota.Application.Localization.Loc.T("device.auto_filter.modulation"), "¢"),
        new("Envelope", typeof(AfEnvView), "Up", "threshold"),
        new("LFO", typeof(AfLfoView), "Retrig", "period"),
    ];

    private static readonly Page[] RepeatPages =
    [
        new("Timeline", typeof(BrTimelineView), "Latch", "BPM"),
        new("Slices", typeof(BrSlicesView), "Interval", "slice"),
        new("Filter", typeof(BrFilterView), "Pitch", "repeat"),
    ];

    internal static void Run(Action<bool, string> check, Action pump, string? captures)
    {
        CardContextChecks.Run(check, pump);
        MidiCardsChecks.Run(check, pump);
        InstrumentTabsChecks.Run(check, pump);
        if (captures is not null) Directory.CreateDirectory(captures);
        using var engine = new Engine();
        var track = engine.Tracks.AddAudio();
        var devices = track.Devices;
        int filterIndex = Insert(devices, AutoFilter), ceilingIndex = Insert(devices, Ceiling);
        int repeatIndex = Insert(devices, 11);
        int shifter = Insert(devices, 30);
        int transient = Insert(devices, 31);
        var refreshers = new List<Action>();
        var context = new DeviceCardContext(track.Id, refreshers.Add, () => { }, (_, _, _, _) => { }, _ => { }, _ => { },
            () => 0, _ => { }, _ => { }, () => { }, () => { }, _ => { }, () => { },
            targetTrack: track, tracks: engine.Tracks, audio: engine.Audio, history: engine.History, midi: engine.Midi);

        EffectsChecks.Run(check, pump);
        foreach (var theme in NotaThemes.BuiltInOrder)
        {
            NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
            refreshers.Clear();
            var cards = new[]
            {
                new Card("Beat Repeat", repeatIndex, RepeatPages, new BeatRepeatDeviceBody().Build(context, repeatIndex)),
                new Card("Ceiling", ceilingIndex, CeilingPages, new CeilingDeviceBody().Build(context, ceilingIndex)),
                new Card("Auto Filter", filterIndex, AutoFilterPages, new AutoFilterDeviceBody().Build(context, filterIndex)),
            };
            var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
            foreach (var card in cards) row.Children.Add(new Border { Width = 720, Height = 240, Child = card.Root });
            var window = new Window { Width = 2190, Height = 260, Content = row };
            CardStage.ShowWithoutTips(window);
            pump();
            try
            {
                var before = Parameters(devices, filterIndex, ceilingIndex, repeatIndex);
                engine.History.Clear();
                foreach (var card in cards)
                {
                    var others = cards.Where(c => c != card).ToArray();
                    check(Highlighted(card) == 0, $"{theme} T1 {card.Name} opens on {card.Tabs[0]}");
                    var bodies = new Dictionary<int, (Control? Centre, string Panel, string Extras)>();
                    var visits = new[] { 1, 2, 2, 0, 1, 0 };
                    foreach (int tab in visits)
                    {
                        var otherBefore = others.Select(Highlighted).ToArray();
                        Click(window, TabButton(card, tab), pump);
                        foreach (var refresh in refreshers) refresh();
                        pump();
                        var now = (Centre(card), PanelText(card), Extras(card));
                        bool same = !bodies.TryGetValue(tab, out var seen) || ReferenceEquals(seen.Centre, now.Item1) && seen.Panel == now.Item2;
                        bodies[tab] = now;
                        var page = card.Pages[tab];
                        bool matches = now.Item1 is { } centre && centre.GetVisualDescendants().Prepend(centre).Any(c => c.GetType() == page.View)
                            && now.Item2.Contains(page.Panel, StringComparison.Ordinal) && now.Item3.Contains(page.Readout, StringComparison.OrdinalIgnoreCase)
                            && card.Pages.Where(q => q != page).All(q => !now.Item2.Contains(q.Panel, StringComparison.Ordinal)
                                && !now.Item3.Contains(q.Readout, StringComparison.OrdinalIgnoreCase));
                        check(Highlighted(card) == tab && others.Select(Highlighted).SequenceEqual(otherBefore) && same && matches,
                            $"{theme} T1 {card.Name} → {card.Tabs[tab]}: one highlighted tab, its {page.View.Name}, panel and read-out, other pages stay selected"
                            + (matches ? "" : $" (panel '{now.Item2}', read-out '{now.Item3}')"));
                        if (captures is not null)
                            using (var frame = window.CaptureRenderedFrame()) frame?.Save(Path.Combine(captures, $"{theme}-{card.Name.Replace(' ', '-')}-{tab}.png"));
                    }
                    check(bodies.Values.Select(b => b.Centre).Distinct().Count() == card.Tabs.Length
                          && bodies.Values.Select(b => b.Panel).Distinct().Count() == card.Tabs.Length,
                        $"{theme} T1 {card.Name}: each page has its own body and panel");
                }
                check(Parameters(devices, filterIndex, ceilingIndex, repeatIndex).SequenceEqual(before) && !engine.History.CanUndo,
                    $"{theme} T2 Browsing pages leaves every parameter and the undo history as they were");
            }
            finally { window.Close(); pump(); }
            CheckShifter(context, shifter, refreshers, check, pump, theme);
            CheckTransient(context, transient, refreshers, check, pump, theme);
        }
        NotaThemeService.Set(new AppearanceChoice(false, "studio-dark", "studio-dark", "studio-dark"));
        MosaicWaveChecks.Run(check, pump);
        InstrumentsChecks.Run(check, pump);
    }

    private static int Insert(DeviceChain devices, int kind)
    {
        var effect = devices.AddAudioEffect(kind) ?? throw new InvalidOperationException($"Cannot insert effect {kind}.");
        if (!effect.TryGetIndex(out int index)) throw new InvalidOperationException("Cannot locate the effect.");
        DeviceView.SetSize(devices, index, CardSize.L);
        // A parameter away from its default, so a page switch that rewrote it would show.
        devices.SetAudioEffectParameter(index, 0, devices.GetAudioEffectParameterMax(index, 0));
        return index;
    }

    private static float[] Parameters(DeviceChain devices, params int[] indices) =>
        indices.SelectMany(i => Enumerable.Range(0, devices.GetAudioEffectParameterCount(i)).Select(p => devices.GetAudioEffectParameter(i, p))).ToArray();

    private static Border[] TabButtons(Card card) => card.Tabs
        .Select(label => card.Root.GetVisualDescendants().OfType<Border>()
            .First(b => b.Child is TextBlock t && t.Text == label && b.Cursor is not null && b.BorderThickness.Bottom == 2))
        .ToArray();

    private static Border TabButton(Card card, int tab) => TabButtons(card)[tab];

    // A highlighted tab has the accent underline, the card fill and semibold text; the rest none.
    private static int Highlighted(Card card)
    {
        var buttons = TabButtons(card);
        var on = buttons.Select((b, i) => (b, i)).Where(x => x.b.BorderBrush == DeviceCardKit.Brass
            && x.b.Background == DeviceCardKit.Card2 && ((TextBlock)x.b.Child!).FontWeight == FontWeight.SemiBold).ToArray();
        bool restOff = buttons.Where(b => !on.Any(x => x.b == b)).All(b => b.BorderBrush == Brushes.Transparent
            && b.Background == Brushes.Transparent && ((TextBlock)b.Child!).FontWeight == FontWeight.Normal);
        return on.Length == 1 && restOff ? on[0].i : -1;
    }

    // The tab bar's frame: its last child is the page host.
    private static Control? Centre(Card card)
    {
        var bar = TabButton(card, 0).GetVisualAncestors().OfType<DockPanel>().First(d => d.Height == 20);
        var frame = bar.GetVisualAncestors().OfType<DockPanel>().First(d => d.Children.Count == 2 && d.Children[1] is ContentControl);
        return (Control?)((ContentControl)frame.Children[1]).Content;
    }

    // The right column's head names the page it serves.
    private static string PanelText(Card card) => string.Join("|", card.Root.GetVisualDescendants().OfType<RuleSection>()
        .First(r => r.Width == 186).GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));

    private static string Extras(Card card)
    {
        var bar = TabButton(card, 0).GetVisualAncestors().OfType<DockPanel>().First(d => d.Height == 20);
        return string.Join("|", bar.Children.OfType<Border>().SelectMany(b => b.GetVisualDescendants().OfType<TextBlock>()).Select(t => t.Text));
    }

    private static void Click(Window window, Control control, Action pump)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        pump();
    }
}
