// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Deactivated tracks in the window (specs/153, #545): the header menu, key 0 for clips and for
// tracks, the power key, a group and its members, and the Mixer, Session and device panel.

using System.Reflection;
using Avalonia;
using Avalonia.Automation;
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

internal static class TrackActivityChecks
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    internal static void Run(Action<bool, string> check, Action pump, string scratch, string? shots)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        Directory.CreateDirectory(scratch);
        var kick = engine.Tracks.AddAudio(); kick.Name = "Kick";
        var hats = engine.Tracks.AddAudio(); hats.Name = "Hats";
        var keys = engine.Tracks.AddInstrument(); keys.Name = "Keys";
        var voice = engine.Tracks.AddAudio(); voice.Name = "Voice";
        string wave = Path.Combine(scratch, "activity.wav");
        using (var writer = new WavWriter(wave, 48000, 1, WavBitDepth.Float32))
            writer.WriteFrames(Enumerable.Range(0, 96000).Select(i => (float)(Math.Sin(i * 0.02) * 0.7 * (1 - i % 24000 / 24000.0))).ToArray(), 96000);
        foreach (var t in new[] { kick, hats, voice }) t.Clips.AddAudio(wave, 0);
        int midi = keys.Clips.AddMidi(0, 4);
        keys.Clips.SetNotes(midi, Enumerable.Range(0, 8).Select(i => new MidiNote(60 + i * 2 % 12, i * 0.5, 0.4, 0.8f)).ToArray());
        keys.Devices.AddAudioEffect(1);
        engine.Session.AddMidiClip(keys, 0);
        var drums = engine.Tracks.Group([kick.Id, hats.Id])!; drums.Name = "Drums";
        voice.SetMute(true);
        engine.History.Clear();

        var window = new MainWindow { DataContext = vm, Width = 1280, Height = 860 };
        window.Show();
        pump();
        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, Flags)!.GetValue(window)!;
        void Call(string name, params object?[] args) => typeof(MainWindow).GetMethod(name, Flags)!.Invoke(window, args);
        var timeline = window.FindControl<ArrangementView>("Timeline")!;
        timeline.Refresh();
        timeline.SetTrackHeights([kick.Id, hats.Id, keys.Id, voice.Id, drums.Id], 64);
        pump();
        var cards = (System.Collections.IDictionary)typeof(ArrangementView).GetField("_headerCards", Flags)!.GetValue(timeline)!;
        Border Card(Track t) => ((ValueTuple<Border, TextBlock, bool, Border, Avalonia.Media.IBrush>)cards[t.Id]!).Item1;
        Control? Power(Visual root) => root.GetVisualDescendants().OfType<Control>()
            .FirstOrDefault(c => c is Border { Child: Glyph { Kind: GlyphKind.Power } });
        void Press(Visual target)
        {
            var at = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
            window.MouseDown(at, MouseButton.Left); window.MouseUp(at, MouseButton.Left); pump();
        }
        void Zero() { window.KeyPressQwerty(PhysicalKey.Digit0, RawInputModifiers.None); window.KeyReleaseQwerty(PhysicalKey.Digit0, RawInputModifiers.None); pump(); }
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
        MenuItem Item(MenuFlyout menu, string label) => menu.Items.OfType<MenuItem>().Single(i => i.Header as string == label);

        check(Power(Card(keys)) is null, "a track that is on has no power key");
        Press(NameOf(Card(keys)));
        Shot("on");

        // ---- the menu
        Item(timeline.BuildTrackMenu(timeline, keys.Id)!, Loc.T("track_power.deactivate")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        pump();
        check(keys.IsOff && Power(Card(keys)) is not null, "Deactivate track switches it off and shows the power key");
        check(ReferenceEquals(NameOf(Card(keys)).Foreground, NotaPalette.TextDisabled), "its name takes the unavailable ink");
        check(Item(timeline.BuildTrackMenu(timeline, keys.Id)!, Loc.T("track_power.activate")) is not null, "the menu now offers Activate track");
        Call("ShowDevices", keys.Id, true, false);
        pump();
        var chip = window.FindControl<ContentControl>("DetailChipHost")!;
        check(chip.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Loc.T("track_power.off")), "the device panel says the track is off");
        check(!window.FindControl<Button>("FreezeBtn")!.IsEnabled, "and can't freeze it");
        var freezeInk = window.FindControl<TextBlock>("FreezeLabel")!.Foreground;
        check(ReferenceEquals(freezeInk, NotaPalette.TextDisabled), $"the Freeze key is greyed ({freezeInk}, visible {window.FindControl<Button>("FreezeBtn")!.IsVisible})");
        check(window.GetVisualDescendants().OfType<DeviceChainView>().Single().GetVisualDescendants().OfType<Knob>().All(k => k.IsDim),
            "its device cards are greyed");
        Shot("off");
        chip.GetVisualDescendants().OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        pump();
        check(!keys.IsOff && Power(Card(keys)) is null && window.FindControl<Button>("FreezeBtn")!.IsEnabled, "Activate there brings it back");

        // ---- key 0
        Press(NameOf(Card(keys)));
        Zero();
        check(keys.IsOff, "0 switches the track off after a press on its header");
        Zero();
        check(!keys.IsOff, "and on again");
        check(engine.History.Undo() && keys.IsOff && engine.History.Redo(), "each is one undo step");
        Call("RefreshAfterUndoRedo");
        pump();
        timeline.SetSelection([(keys.Id, midi)]);
        pump();
        Zero();
        keys.Clips.TryGetSnapshot(midi, out var clip);
        check(!keys.IsOff && !clip.IsActive, "with a clip selected 0 still deactivates the clip");
        Zero();

        // ---- a mixed selection, then a group
        timeline.ToggleTracksActive([hats.Id]);
        check(timeline.ToggleTracksActive([hats.Id, voice.Id]) == false && hats.IsOff && voice.IsOff, "a mixed selection goes off first");
        check(timeline.ToggleTracksActive([hats.Id, voice.Id]) == true && !hats.IsOff && !voice.IsOff, "then all of it comes back");
        voice.TryGetSnapshot(out var v);
        check(v.IsMuted, "mute is left alone");
        timeline.ToggleTracksActive([drums.Id]);
        pump();
        check(kick.IsOff && kick.IsActive && Power(Card(kick)) is not null && Power(Card(drums)) is not null, "a group switches its members with it");
        check(Card(keys).Bounds.Height == Card(voice).Bounds.Height, "nothing changes size");
        Shot("group");

        // ---- Mixer and Session
        Call("ToggleMixer");
        pump();
        var mixer = Field<MixerView>("_mixer");
        mixer.Refresh();
        pump();
        Shot("mixer");
        check(mixer.GetVisualDescendants().OfType<Glyph>().Count(g => g.Kind == GlyphKind.Power) == 3, "the Mixer shows a power key on the three strips that are off");
        Call("ToggleMixer");
        var session = Field<SessionView>("_session");
        Call("SetView", Enum.Parse(typeof(MainWindow).GetMethod("SetView", Flags)!.GetParameters()[0].ParameterType, "Session"));
        session.Refresh();
        pump();
        Shot("session");
        check(session.GetVisualDescendants().OfType<Glyph>().Count(g => g.Kind == GlyphKind.Power) == 3, "and Session on their columns");
        check(session.GetVisualDescendants().OfType<MiniFader>().Any(f => f.IsDim) && session.GetVisualDescendants().OfType<MiniFader>().Any(f => !f.IsDim),
            "with their mixer rows greyed, the others not");
        timeline.ToggleTracksActive([keys.Id]);
        typeof(SessionView).GetMethod("LaunchSlotHere", Flags)!.Invoke(session, [keys.Id, 0, 1f]);
        check(engine.Session.GetPlayingSlot(keys) < 0, "a slot on a track that is off isn't launched");
        Call("SetView", Enum.Parse(typeof(MainWindow).GetMethod("SetView", Flags)!.GetParameters()[0].ParameterType, "Arrangement"));
        pump();

        // ---- the power key on a member brings the group back
        timeline.Refresh();
        pump();
        Press(Power(Card(kick))!);
        check(!drums.IsOff && !kick.IsOff && !hats.IsOff, "the power key of a member activates its group");
        window.Close();
    }

    private static TextBlock NameOf(Border card)
        => card.GetVisualDescendants().OfType<TextBlock>().First(t => t.FontWeight == Avalonia.Media.FontWeight.SemiBold && (t.Text?.Length ?? 0) > 1);
}
