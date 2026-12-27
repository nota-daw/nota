// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Nota.App;
using Nota.App.CustomDevices;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation.Devices;

// The shown cards' refresh lifetime in the real hosts (#1247, 038).
internal static class CardContextChecks
{
    internal static CardRefresh[] Cards(object host, string field = "_refresh")
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var refresh = host.GetType().GetField(field, hidden)!.GetValue(host)!;
        return ((List<CardRefresh>)typeof(CardRefreshHost).GetField("_cards", hidden)!.GetValue(refresh)!).ToArray();
    }

    internal static void Run(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var track = engine.Tracks.AddInstrument(InstrumentKind.Synth);
        track.Devices.AddAudioEffect(1);
        track.Devices.AddAudioEffect(19);
        var chain = new DeviceChainView(engine.Tracks, new FactoryPresetCatalog(), engine.Audio,
            midi: engine.Midi, transport: engine.Transport, mixer: engine.Mixer, history: engine.History);
        var window = new Window { Width = 1800, Height = 460, Content = chain };
        window.Show();
        chain.Show(track.Id);
        pump();
        var first = Cards(chain);
        int late = 0;
        for (int i = 0; i < 20; i++) chain.Show(track.Id);
        pump();
        var last = Cards(chain);
        foreach (var card in first) card.Add(() => late++);
        chain.RefreshSynthLive();
        check(first.Length > 2 && last.Length == first.Length && first.All(c => c.IsRetired) && !last.Any(c => c.IsRetired),
            "Rebuilt chain keeps one refresh owner per card and retires the replaced ones");
        check(late == 0, "A replaced card cannot join the shown cards' refresh");

        // The instrument's knobs still follow the engine after the rebuilds, one knob per parameter.
        var knobs = chain.GetVisualDescendants().OfType<Knob>().Where(k => k.IsEffectivelyVisible).ToArray();
        double[] Values() => knobs.Select(k => k.Value).ToArray();
        int followed = 0;
        for (int p = 0; p < track.Devices.GetPluginParameterCount(-1) && followed == 0; p++)
        {
            var before = Values();
            float was = track.Devices.GetPluginParameter(-1, p);
            track.Devices.SetPluginParameter(-1, p, was > 0.5f ? 0.2f : 0.8f);
            chain.RefreshSynthLive();
            followed = Values().Where((v, i) => Math.Abs(v - before[i]) > 1e-3).Count();
            track.Devices.SetPluginParameter(-1, p, was);
            chain.RefreshSynthLive();
            if (followed > 0) check(Values().Where((v, i) => Math.Abs(v - before[i]) > 1e-3).Count() == 0, "The instrument knob returns with its parameter");
        }
        check(followed == 1, "One instrument knob follows one changed parameter after rebuilds");

        engine.Tracks.Remove(track);
        bool gone = false;
        chain.RefreshSynthLive(() => gone = true);
        check(gone, "A removed track clears the panel instead of refreshing its cards");
        window.Close();
        pump();

        Action<Action>? stale = null;
        Action<Action>? live = null;
        int runs = 0;
        var popout = new DeviceWindow("Test", "", "", add =>
        {
            stale ??= add;
            live = add;
            add(() => runs++);
            return new DeviceWindowPage(new Border(), 300, 100);
        });
        var tick = typeof(DeviceWindow).GetMethod("Tick", BindingFlags.Instance | BindingFlags.NonPublic)!;
        popout.Refill();
        popout.Refill();
        stale!(() => runs += 100);
        popout.Show();
        runs = 0;
        tick.Invoke(popout, null);
        check(runs == 1, "A refilled device window runs only its current page");
        popout.Close();
        pump();
        runs = 0;
        live!(() => runs++);
        tick.Invoke(popout, null);
        check(runs == 0, "A closed device window runs nothing");

        RackParameterWindows(check, pump);

        using var pair = new Engine();
        CustomInstruments(check, pump, pair);

        // The Scope window's trace and controls end with their content.
        var audio = pair.Tracks.AddAudio();
        var modular = new ModularView(pair.Tracks, pair.Audio, pair.Midi, pair.Mixer, pair.Transport, pair.History);
        var endpoint = audio.Modulation.GetEndpoint(audio.Modulation.AddId((ModulatorKind)6));
        var scope = new ScopeWindow(modular, audio, endpoint, "Scope");
        CardRefresh Live() => (CardRefresh)typeof(ScopeWindow).GetField("_live", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(scope)!;
        scope.Show();
        pump();
        var opened = Live();
        typeof(ScopeWindow).GetMethod("Refill", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(scope, null);
        var refilled = Live();
        check(opened.IsRetired && !refilled.IsRetired, "A refilled Scope window retires its earlier content");
        scope.Close();
        pump();
        check(refilled.IsRetired, "A closed Scope window retires its content");
    }

    // A chain device's parameter window outlives the rack card it was opened from, so it owns its rows.
    private static void RackParameterWindows(Action<bool, string> check, Action pump)
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        using var engine = new Engine();
        var track = engine.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        int at = track.Rack.AddChain(0);
        int slot = track.Rack.AddChainDevice(at, 4);
        var chain = new DeviceChainView(engine.Tracks, new FactoryPresetCatalog(), engine.Audio,
            midi: engine.Midi, transport: engine.Transport, mixer: engine.Mixer, history: engine.History);
        var owner = new Window { Width = 1200, Height = 460, Content = chain };
        owner.Show();
        chain.Show(track.Id);
        pump();
        var effect = track.Rack.GetChainDeviceTarget(at, slot)!;
        var instrument = track.Rack.GetChainInstrumentTarget(at)!;
        var access = new InstrumentRackAccess(track.Rack);
        foreach (var (label, target, method, args) in new (string, DeviceEditTarget, string, object[])[]
        {
            ("effect", effect, "OpenChainDeviceParams", [access, at, slot, chain, effect]),
            ("instrument", instrument, "OpenChainInstrumentParams", [access, at, chain, instrument]),
        })
        {
            var card = new RackCardView((DeviceCardContext)typeof(DeviceChainView).GetMethod("NewCardContext", hidden)!.Invoke(chain, null)!);
            typeof(RackCardView).GetMethod(method, hidden)!.Invoke(card, args);
            pump();
            var popout = owner.OwnedWindows.OfType<DeviceWindow>().Single();
            // Which knobs move when parameter 0 changes and the app's timers tick.
            int Moved()
            {
                double[] Values() => popout.GetVisualDescendants().OfType<Knob>().Select(k => k.Value).ToArray();
                void Tick()
                {
                    chain.RefreshSynthLive();
                    typeof(DeviceWindow).GetMethod("Tick", hidden)!.Invoke(popout, null);
                }
                Tick();
                var before = Values();
                target.TryGetParameter(0, out float was);
                var (min, max) = target.GetParameterRange(0);
                target.TrySetParameter(0, was > (min + max) / 2 ? min : max);
                Tick();
                int moved = Values().Where((v, i) => Math.Abs(v - before[i]) > 1e-3).Count();
                target.TrySetParameter(0, was);
                Tick();
                return moved;
            }
            int opened = Moved();
            chain.Show(track.Id);
            pump();
            int rebuilt = Moved();
            popout.Refill();
            pump();
            int refilled = Moved();
            check((opened, rebuilt, refilled) == (1, 1, 1),
                $"A rack {label}'s parameter window follows its device when opened, after a chain rebuild and after a refill ({opened}, {rebuilt}, {refilled})");
            popout.Close();
            pump();
        }
        owner.Close();
        pump();
    }

    // Two custom instruments share one card strategy: each header and sample row acts on its own track.
    private static void CustomInstruments(Action<bool, string> check, Action pump, Engine engine)
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-card-context-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string kick = Path.Combine(dir, "kick.wav");
        using (var writer = new WavWriter(kick, 48000, 1, WavBitDepth.Float32))
            writer.WriteFrames(Enumerable.Repeat(0.25f, 72000).ToArray(), 72000);
        var svc = DevicePatchChecks.Scripts(engine, dir);
        Track Instrument(int voices)
        {
            var track = engine.Tracks.AddInstrument(InstrumentKind.Custom);
            svc.Apply(track.Id, CustomDeviceKinds.InstrumentDevice, $$"""
                const kick = sample();
                const snare = sample();
                export default device({ kind: "instrument", voices: {{voices}},
                  voice: { process() { return note.gate * (kick.play(1, 1) + snare.play(1, 1)); } } });
                """, false, 0);
            return track;
        }
        var one = Instrument(3);
        var two = Instrument(5);
        CustomDeviceUi.Use(() => svc, () => engine.CustomDevices);
        DeviceCardContext Context(Track t) => new(t.Id, _ => { }, () => { }, (_, _, _, _) => { }, _ => { }, _ => { },
            () => 0, _ => { }, _ => { }, () => { }, () => { }, _ => { }, () => { }, targetTrack: t);
        var card = new InstrumentCardFactory().Resolve((int)InstrumentKind.Custom, false);
        card.Build(Context(two));
        string? first = card.VoiceLabel(Context(one).EditInstrument(), 1), second = card.VoiceLabel(Context(two).EditInstrument(), 1);
        check(first == "1/3" && second == "1/5", $"Custom instrument cards read the voices of their own track ({first}, {second})");

        string? refused = svc.LoadSample(one.Id, 0, kick) ?? svc.LoadSample(two.Id, 0, kick);
        var samples = CustomSampleRows.Build(Context(two), svc, two.Id)!;
        var rows = new Window { Width = 420, Height = 120, Content = samples.Bottom };
        rows.Show();
        pump();
        string[] Texts() => samples.Bottom.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToArray();
        check(refused is null && Texts().Contains("kick") && Texts().Contains("snare") && Texts().Contains("1.50 s"),
            $"Custom instrument sample rows show each slot and its length ({refused}{string.Join(" | ", Texts())})");
        var clear = samples.Bottom.GetVisualDescendants().OfType<Button>().Single(b => b.IsVisible && Equals(b.Content, Loc.T("custom.card.sample_clear")));
        clear.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        pump();
        check(!clear.IsVisible && svc.SampleSeconds(two.Id, 0) == 0 && svc.SampleSeconds(one.Id, 0) == 1.5,
            "Clear empties the slot of the card's own track only");
        rows.Close();
        CustomDeviceUi.Use(() => null, () => null);
        Directory.Delete(dir, true);
    }
}
