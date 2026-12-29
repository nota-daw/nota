// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Solo and mute on tracks in the window (specs/156, #370): the tinted M, solo alone, solo safe and
// dimmed clips, the same in the Arrangement, the Mixer (compact too), the Session and the inspector.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;

internal static class TrackSoloChecks
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    internal static void Run(Action<bool, string> check, Action pump, string scratch, string? shots)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        Directory.CreateDirectory(scratch);
        string wave = Path.Combine(scratch, "solo.wav");
        using (var writer = new WavWriter(wave, 48000, 1, WavBitDepth.Float32))
            writer.WriteFrames(Enumerable.Range(0, 96000).Select(i => (float)(Math.Sin(i * 0.02) * 0.7 * (1 - i % 24000 / 24000.0))).ToArray(), 96000);
        Track Add(string name)
        {
            var t = engine.Tracks.AddAudio();
            t.Name = name;
            t.Clips.AddAudio(wave, 0);
            return t;
        }
        Track kick = Add("Kick"), hats = Add("Hats"), voice = Add("Voice"), guide = Add("Guide");
        var drums = engine.Tracks.Group([kick.Id, hats.Id])!;
        drums.Name = "Drums";
        guide.SetMute(true);
        engine.History.Clear();

        var window = new MainWindow { DataContext = vm, Width = 1280, Height = 860 };
        window.Show();
        pump();
        void Call(string name, params object?[] args) => typeof(MainWindow).GetMethod(name, Flags)!.Invoke(window, args);
        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, Flags)!.GetValue(window)!;
        var timeline = window.FindControl<ArrangementView>("Timeline")!;
        timeline.Refresh();
        timeline.SetTrackHeights([kick.Id, hats.Id, voice.Id, guide.Id, drums.Id], 64);
        pump();

        // The views follow the engine on their own ticks.
        void Tick()
        {
            typeof(ArrangementView).GetMethod("UpdateMeters", Flags)!.Invoke(timeline, null);
            pump();
        }
        var cards = (System.Collections.IDictionary)typeof(ArrangementView).GetField("_headerCards", Flags)!.GetValue(timeline)!;
        Border Card(Track t) => ((ValueTuple<Border, TextBlock, bool, Border, Avalonia.Media.IBrush>)cards[t.Id]!).Item1;
        TrackMixKey M(Track t) => Card(t).GetVisualDescendants().OfType<TrackMixKey>().First();
        TrackMixKey S(Track t) => Card(t).GetVisualDescendants().OfType<TrackMixKey>().Skip(1).First();
        void Press(Visual target, RawInputModifiers keys = RawInputModifiers.None)
        {
            var at = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
            window.MouseDown(at, MouseButton.Left, keys);
            window.MouseUp(at, MouseButton.Left, keys);
            Tick();
        }
        bool Solid(TrackMixKey key) => ReferenceEquals(key.Background, NotaPalette.Mute) || ReferenceEquals(key.Background, NotaPalette.Solo);
        bool Tinted(TrackMixKey key) => key.Background is Avalonia.Media.ISolidColorBrush { Color: { A: > 0 and < 0x80 } c }
            && (Same(c, NotaPalette.Mute.Color) || Same(c, NotaPalette.Solo.Color));
        static bool Same(Avalonia.Media.Color a, Avalonia.Media.Color b) => (a.R, a.G, a.B) == (b.R, b.G, b.B);
        bool Shield(TrackMixKey key) => key.Child is Glyph { Kind: GlyphKind.Shield };
        (bool Muted, bool Soloed) State(Track t) { t.TryGetSnapshot(out var s); return (s.IsMuted, s.IsSoloed); }
        void Reset()
        {
            foreach (var t in new[] { kick, hats, voice, guide, drums }) { t.SetSolo(false); t.SetSoloSafe(false); }
            Tick();
        }
        void Shot(string name)
        {
            if (shots is null) return;
            Directory.CreateDirectory(shots);
            foreach (string theme in new[] { "studio-light", "studio-dark" })
            {
                NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
                pump();
                using var frame = window.CaptureRenderedFrame()!;
                frame.Save(Path.Combine(shots, $"{name}-{theme}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }
        }

        // ---- a solo and the tinted M
        check(!Tinted(M(voice)) && Solid(M(guide)), "nothing is tinted at rest, and a muted track has a solid M");
        Shot("rest");
        double before = M(voice).Bounds.Width;
        Press(S(kick));
        check(State(kick).Soloed && Solid(S(kick)) && Tinted(M(voice)) && Tinted(M(hats)), "a solo tints M on the tracks it silences");
        check(!Tinted(M(kick)) && !Tinted(M(drums)), "not on the soloed track or the group that carries it");
        check(Solid(M(guide)), "a track's own mute keeps the solid fill");
        check(M(voice).Bounds.Width == before && ToolTip.GetTip(M(voice)) as string == Loc.T("track_mix.silenced_tip"), "the key keeps its size, and its tooltip says why");
        check(timeline.TrackKeys.Veil(voice.Id, on: true) is { } veil && !ReferenceEquals(veil, timeline.TrackKeys.Veil(voice.Id, on: false))
            && timeline.TrackKeys.Veil(kick.Id, on: true) is null, "their clips are dimmed, more lightly than when off, and the soloed track's are not");
        Shot("solo");
        Press(M(voice));
        check(!State(kick).Soloed && !State(voice).Muted && State(guide).Muted && !Tinted(M(voice)), "a press on a tinted M clears the solos and leaves mutes alone");
        Press(M(voice));
        check(State(voice).Muted && Solid(M(voice)), "a plain M still mutes");
        Press(M(voice));

        // ---- solo alone
        Press(S(kick));
        Press(S(voice));
        check(State(kick).Soloed && State(voice).Soloed, "plain clicks add solos");
        Press(S(guide), RawInputModifiers.Alt);
        check(State(guide) == (false, true) && !State(kick).Soloed && !State(voice).Soloed, "Alt-click solos one track alone");
        Press(S(guide), RawInputModifiers.Alt);
        check(State(guide) == (true, false), "Alt-click again clears it, and its mute is back");

        // ---- solo safe
        Press(S(voice), RawInputModifiers.Shift);
        check(voice.IsSoloSafe && !State(voice).Soloed && Shield(S(voice)) && Tinted(S(voice)), "Shift-click makes a track solo safe, with a shield");
        check(!Tinted(M(kick)), "which silences nothing");
        Press(S(kick));
        check(!Tinted(M(voice)) && Tinted(M(hats)) && timeline.TrackKeys.Veil(voice.Id, on: true) is null, "it stays heard under a solo");
        Shot("safe");
        Press(S(voice));
        check(Solid(S(voice)) && Shield(S(voice)), "soloed itself it is solid, still with the shield");
        Press(S(voice));
        Reset();
        MenuItem Safe(MenuFlyout menu) => menu.Items.OfType<MenuItem>().Single(i => i.Header as string == Loc.T("track_mix.solo_safe"));
        Safe(timeline.BuildTrackMenu(timeline, voice.Id)!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        check(voice.IsSoloSafe, "the track menu turns solo safe on");
        TrackMix.ToggleSoloSafe(engine.Tracks, [voice.Id, kick.Id]);
        check(voice.IsSoloSafe && kick.IsSoloSafe, "a mixed selection becomes solo safe");
        TrackMix.ToggleSoloSafe(engine.Tracks, [voice.Id, kick.Id]);
        check(!voice.IsSoloSafe && !kick.IsSoloSafe, "then none of it");

        // ---- changed elsewhere
        drums.SetSolo(true);
        Tick();
        check(Tinted(M(voice)) && !Tinted(M(kick)) && !Tinted(M(hats)), "a change made elsewhere shows, and a soloed group keeps its tracks heard");
        drums.SetSolo(false);
        drums.SetMute(true);
        Tick();
        check(!Tinted(M(kick)) && !Solid(M(kick)) && timeline.TrackKeys.Veil(kick.Id, on: true) is not null, "a muted group dims its tracks' clips and leaves their M plain");
        drums.SetMute(false);
        voice.SetSoloSafe(true);
        kick.SetSolo(true);
        Tick();

        // ---- the same in the other views
        void Same3(Visual view, string name)
        {
            TrackMixState[] mix = [];
            int n = engine.Tracks.ReadMix(ref mix);
            var all = mix.Take(n).ToList();
            int Of(TrackMixFlags with, TrackMixFlags without = TrackMixFlags.None) => all.Count(t => (t.Flags & with) == with && (t.Flags & without) == 0);
            int tinted = Of(TrackMixFlags.SoloSilenced, TrackMixFlags.Muted) + Of(TrackMixFlags.SoloSafe, TrackMixFlags.Soloed);
            int solid = Of(TrackMixFlags.Muted) + Of(TrackMixFlags.Soloed);
            var keys = view.GetVisualDescendants().OfType<TrackMixKey>().Where(k => k.IsEffectivelyVisible).ToList();
            check(tinted > 1 && solid > 1 && keys.Count(Shield) == 1 && keys.Count(Tinted) == tinted && keys.Count(Solid) == solid,
                $"{name}: one shield, {tinted} tinted and {solid} solid keys ({keys.Count(Shield)}, {keys.Count(Tinted)}, {keys.Count(Solid)})");
        }
        Call("ToggleMixer");
        pump();
        var mixer = Field<MixerView>("_mixer");
        mixer.Refresh();
        pump();
        Same3(mixer, "Mixer");
        Shot("mixer");
        mixer.Compact = true;
        mixer.Refresh();
        pump();
        Same3(mixer, "Compact strips");
        Shot("mixer-compact");
        mixer.Compact = false;
        mixer.Refresh();
        pump();
        var strip = mixer.GetVisualDescendants().OfType<TrackMixKey>().First(k => k.IsEffectivelyVisible && Tinted(k) && !Shield(k));
        Press(strip);
        check(!State(kick).Soloed && !mixer.GetVisualDescendants().OfType<TrackMixKey>().Any(k => Tinted(k) && !Shield(k)), "a tinted M in the Mixer clears the solos too");
        kick.SetSolo(true);
        Call("ToggleMixer");
        var session = Field<SessionView>("_session");
        Call("SetView", Enum.Parse(typeof(MainWindow).GetMethod("SetView", Flags)!.GetParameters()[0].ParameterType, "Session"));
        session.Refresh();
        pump();
        Same3(session, "Session");
        Shot("session");

        // ---- live freeze hands solo safe over with the sound
        FreezeMix.Start(voice, guide);
        check(guide.IsSoloSafe, "a frozen track takes solo safe from its source");
        window.Close();
    }
}
